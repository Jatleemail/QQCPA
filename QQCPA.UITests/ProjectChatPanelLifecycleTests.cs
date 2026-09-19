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

/// <summary>spec 2026-09-19 §5.2：生命周期从 Loaded/Unloaded 搬到显式方法。
/// 切页签不再 Leave 群组（Loaded/Unloaded 只订阅/退订 Manager 事件），窗口关闭才 Close。
///
/// 观察手段：注入 <see cref="RecordingChatService"/> 录制「退群请求」本身，而不是读面板字段——
/// `_projectId` 只有 Open/Close 两个写入点，`Panel_Unloaded` 若把 LeaveProjectAsync 加回去也读不出差别；
/// 且本机无 hub，真实 ChatService.LeaveProjectAsync 会在 `if (!IsConnected) return;` 处静默返回，
/// 行为结构性不可观测。录制请求则不依赖任何连接。</summary>
[Collection("QQCPA Backend")]
public class ProjectChatPanelLifecycleTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(60);

    public ProjectChatPanelLifecycleTests() => TestConfigBootstrap.Ensure();

    /// <summary>录制「被请求退群」与「被请求标已读」的次数，与是否连上 hub 无关。</summary>
    private sealed class RecordingChatService : ChatService
    {
        public List<int> LeaveRequests { get; } = new();
        public List<int> MarkReadRequests { get; } = new();

        public override async Task LeaveProjectAsync(int projectId)
        {
            LeaveRequests.Add(projectId);
            await base.LeaveProjectAsync(projectId);
        }

        public override async Task MarkReadAsync(int projectId)
        {
            MarkReadRequests.Add(projectId);
            await base.MarkReadAsync(projectId);
        }
    }

    [Fact(DisplayName = "TC-PCLIFE-01 Unloaded 不发退群请求（切页签不会断群组），CloseProjectAsync 才退群")]
    public void Unloaded_DoesNotLeaveProject()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new RecordingChatService();
            var panel = new ProjectChatPanel(chat);
            await panel.OpenProjectAsync(52987, "生命周期探针");
            var joined = panel.CurrentProjectIdForTest;

            panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
            // 退群是异步 fire-and-forget，等一拍再读
            await Task.Delay(300);
            var leaveCountAfterUnload = chat.LeaveRequests.Count;
            var projectIdAfterUnload = panel.CurrentProjectIdForTest;

            await panel.CloseProjectAsync();
            return (joined, leaveCountAfterUnload, projectIdAfterUnload, chat.LeaveRequests.ToArray());
        });

        Assert.Equal(52987, observed.joined);
        // 本任务的要点：Unloaded 一次退群请求都不许发
        Assert.Equal(0, observed.leaveCountAfterUnload);
        Assert.Equal(52987, observed.projectIdAfterUnload);   // Unloaded 后仍停留在该项目
        // 退群只能由 CloseProjectAsync 发起，且只发一次、退的是本项目
        Assert.Equal(new[] { 52987 }, observed.Item4);
    }

    [Fact(DisplayName = "TC-PCLIFE-02 同项目二次打开不推进加载序号（幂等）")]
    public void OpenProjectAsync_Idempotent()
    {
        BackendSession.LoginAsTestUser();
        var counts = RunOnSta(async () =>
        {
            var panel = new ProjectChatPanel();
            await panel.OpenProjectAsync(52987, "生命周期探针");
            var first = panel.LoadedMessageCountForTest;
            var firstStamp = panel.LoadStampForTest;

            await panel.OpenProjectAsync(52987, "生命周期探针");
            return (first, firstStamp, panel.LoadedMessageCountForTest, panel.LoadStampForTest);
        });

        // 前置条件（非本用例的探针）：LoadInitial 是对同一批行的确定性读取，
        // 消息条数无论守卫是否存在都会相等，故这条断言不可能失败。
        Assert.Equal(counts.Item1, counts.Item3);
        // 真正的探针：命中幂等守卫时加载序号不得推进（守卫若被挪到 _loadStamp++ 之后也会在这里失败）
        Assert.Equal(counts.Item2, counts.Item4);   // 未重新加载
    }

    [Fact(DisplayName = "TC-PCLIFE-03 CloseProjectAsync 退出项目上下文")]
    public async Task CloseProjectAsync_LeavesProject()
    {
        BackendSession.LoginAsTestUser();
        var after = RunOnSta(async () =>
        {
            var panel = new ProjectChatPanel();
            await panel.OpenProjectAsync(52987, "生命周期探针");
            await panel.CloseProjectAsync();
            return panel.CurrentProjectIdForTest;
        });

        Assert.Equal(0, after);
    }

    [Fact(DisplayName = "TC-PCLIFE-04 PrepareProjectAsync 只入群拉消息，不标已读（D2：点开页签才标）")]
    public void Prepare_DoesNotMarkRead()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new RecordingChatService();
            var panel = new ProjectChatPanel(chat);

            var prepared = await panel.PrepareProjectAsync(52987, "生命周期探针");
            return (prepared, projectId: panel.CurrentProjectIdForTest,
                    loads: panel.LoadStampForTest, markReads: chat.MarkReadRequests.ToArray());
        });

        Assert.True(observed.prepared);
        Assert.Equal(52987, observed.projectId);
        Assert.Equal(1, observed.loads);                        // 真的加载了
        Assert.Empty(observed.markReads);                       // 但一次都没标
    }

    [Fact(DisplayName = "TC-PCLIFE-05 MarkReadCurrentAsync 在已打开且有权时标一次")]
    public void MarkReadCurrent_MarksOpenProject()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new RecordingChatService();
            var panel = new ProjectChatPanel(chat);
            await panel.PrepareProjectAsync(52987, "生命周期探针");

            await panel.MarkReadCurrentAsync();
            return chat.MarkReadRequests.ToArray();
        });

        Assert.Equal(new[] { 52987 }, observed);
    }

    [Fact(DisplayName = "TC-PCLIFE-06 OpenProjectAsync 净语义不变：有权 → 标了已读")]
    public void OpenProject_StillMarksRead()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new RecordingChatService();
            var panel = new ProjectChatPanel(chat);

            await panel.OpenProjectAsync(52987, "生命周期探针");   // 编辑窗路径
            var afterFirst = chat.MarkReadRequests.Count;
            await panel.OpenProjectAsync(52987, "生命周期探针");   // 幂等命中
            return (afterFirst, afterSecond: chat.MarkReadRequests.Count);
        });

        // 有权 → 标一次
        Assert.Equal(1, observed.afterFirst);
        // 幂等命中（Prepare 返回 false）→ 不再标第二次，与拆分前的守卫语义一致
        Assert.Equal(1, observed.afterSecond);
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
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(dispatcher));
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
}
