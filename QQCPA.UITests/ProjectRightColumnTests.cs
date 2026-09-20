using QQCPA.Controls;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19B §4 / TC-PRCOL-*：共用右列的页签策略与生命周期。
/// 群聊加载的真实网络副作用由注入的录制替身观察（ChatService.MarkReadAsync 已 virtual）。</summary>
[Collection("QQCPA Backend")]
public class ProjectRightColumnTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(60);

    public ProjectRightColumnTests() => TestConfigBootstrap.Ensure();

    private sealed class RecordingChatService : ChatService
    {
        public List<int> MarkReadRequests { get; } = new();
        public override async Task MarkReadAsync(int projectId)
        {
            MarkReadRequests.Add(projectId);
            await base.MarkReadAsync(projectId);
        }
    }

    [Fact(DisplayName = "TC-PRCOL-01 默认停在「文件管理」；LazyOnTab 下选中项目不 prepare 群聊")]
    public void LazyOnTab_DefaultsToFileTab_AndDoesNotPrepare()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var column = new ProjectRightColumn(new ProjectChatPanel(new RecordingChatService()), null)
            {
                ChatLoadMode = ChatLoadMode.LazyOnTab
            };

            // 构造后默认停在「文件管理」：DXTabControl 在解析期会选中**第一个**页签（群聊），
            // 是构造器显式改回 FileTabItem 才成为既定行为（spec §5 第 1 条）。
            // 声明顺序是「群聊」在前，故这条断言真的能咬住 —— 删掉构造器那一行就会失败。
            var defaultIsFileTab = !column.IsChatTabSelected;

            await column.SelectProjectAsync(52987, "右列探针");
            return (defaultIsFileTab,
                    chatProject: column.ChatPanel.CurrentProjectIdForTest,
                    current: column.CurrentProjectId);
        });

        Assert.True(observed.defaultIsFileTab);      // 默认页签 = 文件管理
        Assert.Equal(52987, observed.current);       // 文件面板照常加载（CurrentProjectId 已置）
        Assert.Equal(0, observed.chatProject);       // 但群聊一次都没碰
    }

    [Fact(DisplayName = "TC-PRCOL-02 EagerOnSelect：选中即 prepare 群聊，但不标已读（D1 + D2）")]
    public void EagerOnSelect_PreparesWithoutMarkingRead()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new RecordingChatService();
            var column = new ProjectRightColumn(new ProjectChatPanel(chat), null)
            {
                ChatLoadMode = ChatLoadMode.EagerOnSelect
            };

            await column.SelectProjectAsync(52987, "右列探针");
            return (chatProject: column.ChatPanel.CurrentProjectIdForTest, markReads: chat.MarkReadRequests.Count);
        });

        Assert.Equal(52987, observed.chatProject);   // 已 prepare（已入群、消息已就绪）
        Assert.Equal(0, observed.markReads);         // 但没标已读
    }

    [Fact(DisplayName = "TC-PRCOL-03 点开「群聊」页签 → 标已读，且只标一次")]
    public void ChatTabSelected_MarksReadOnce()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new RecordingChatService();
            var column = new ProjectRightColumn(new ProjectChatPanel(chat), null)
            {
                ChatLoadMode = ChatLoadMode.EagerOnSelect
            };

            await column.SelectProjectAsync(52987, "右列探针");
            var afterSelect = chat.MarkReadRequests.Count;

            await column.OpenChatTabForTestAsync();      // 模拟用户点开群聊页签
            var afterOpen = chat.MarkReadRequests.Count;

            await column.OpenChatTabForTestAsync();      // 再点一次（幂等）
            return (afterSelect, afterOpen, afterSecondOpen: chat.MarkReadRequests.Count);
        });

        Assert.Equal(0, observed.afterSelect);        // D2：选中时不标
        Assert.Equal(1, observed.afterOpen);          // 点开页签才标，且只标一次
        Assert.Equal(1, observed.afterSecondOpen);    // 再点幂等
    }

    [Fact(DisplayName = "TC-PRCOL-04 SetChatAvailable(false) 折叠群聊面板、显示提示，且页签仍在")]
    public void ChatUnavailable_CollapsesPanelKeepsTab()
    {
        var observed = RunOnSta(() =>
        {
            var column = new ProjectRightColumn();
            column.SetChatAvailable(false, "保存项目后可用");
            return (chatVisible: column.ChatPanel.Visibility,
                    tabVisible: column.ChatTabVisibilityForTest,
                    hint: column.ChatHintTextForTest);
        });

        Assert.Equal(Visibility.Collapsed, observed.chatVisible);
        Assert.Equal(Visibility.Visible, observed.tabVisible);   // 页签仍在：不可用时只折叠面板
        Assert.Equal("保存项目后可用", observed.hint);
    }

    [Fact(DisplayName = "TC-PRCOL-05 群聊不可用时，即便 EagerOnSelect 也不 prepare")]
    public void ChatUnavailable_NeverPrepares()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var column = new ProjectRightColumn { ChatLoadMode = ChatLoadMode.EagerOnSelect };
            column.SetChatAvailable(false, "保存项目后可用");
            await column.SelectProjectAsync(52987, "右列探针");
            return column.ChatPanel.CurrentProjectIdForTest;
        });

        Assert.Equal(0, observed);
    }

    [Fact(DisplayName = "TC-PRCOL-06 CloseAsync 释放项目上下文（群聊面板归零）")]
    public void CloseAsync_ReleasesContext()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var column = new ProjectRightColumn(new ProjectChatPanel(new RecordingChatService()), null)
            {
                ChatLoadMode = ChatLoadMode.EagerOnSelect
            };
            await column.SelectProjectAsync(52987, "右列探针");
            await column.CloseAsync();
            return (current: column.CurrentProjectId, chatProject: column.ChatPanel.CurrentProjectIdForTest);
        });

        Assert.Equal(0, observed.current);
        Assert.Equal(0, observed.chatProject);
    }

    private T RunOnSta<T>(Func<Task<T>> action)
    {
        Exception? error = null;
        T result = default!;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
                var task = action();
                var frame = new DispatcherFrame();
                _ = task.ContinueWith(_ => frame.Continue = false, CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                if (!task.IsCompleted) Dispatcher.PushFrame(frame);
                result = task.GetAwaiter().GetResult();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(StaTimeout))
            throw new TimeoutException($"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成");
        if (error is not null) throw new InvalidOperationException("STA 动作抛出", error);
        return result;
    }

    private T RunOnSta<T>(Func<T> action) => RunOnSta(() => Task.FromResult(action()));
}
