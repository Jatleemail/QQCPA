using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using QQCPA.Controls;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>ProjectWindow 集成直测：构造即建树（不触发 Loaded 的 DB 流程），
/// 用 FindName 断言面板挂载与旧控件移除。spec 2026-09-16 §3。</summary>
[Collection("QQCPA Backend")]
public class ProjectWindowFilePanelTests
{
    private const int ProjectId = 52987;
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);

    private readonly ITestOutputHelper _out;
    public ProjectWindowFilePanelTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-PFWIN-02 构造期不得触发 SetCurrentUserControl 的 FilePanel 空引用（解析期 Tab 首选）")]
    public void Ctor_NoSwallowedNre_FromEarlyTabSelection()
    {
        BackendSession.LoginAsTestUser();
        ProjBaseInfo project;
        using (var db = new SageLightDbContext())
            project = db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == ProjectId);

        // DXTabControl 在 InitializeComponent 解析期因首个 Tab 被选中而触发 SelectionChanged，
        // 此时位于其后的 FilePanel 尚未创建；SetCurrentUserControl 的 catch 会吞掉 NRE，
        // 用 FirstChanceException 观察（= 调试器 first-chance 所见）。
        var nres = new ConcurrentQueue<Exception>();
        EventHandler<FirstChanceExceptionEventArgs> probe = (_, e) =>
        {
            if (e.Exception is NullReferenceException
                && e.Exception.StackTrace?.Contains("SetCurrentUserControl") == true)
                nres.Enqueue(e.Exception);
        };
        AppDomain.CurrentDomain.FirstChanceException += probe;
        try
        {
            RunOnSta(() =>
            {
                TestConfigBootstrap.Ensure();
                new ProjectWindow(project);
                return 0;
            });
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= probe;
        }

        Assert.Empty(nres);
    }

    [Fact(DisplayName = "TC-PFWIN-01 窗口挂载文件面板；旧双列表与报告文件按钮已移除")]
    public void Window_MountsFilePanel_OldListBoxesGone()
    {
        BackendSession.LoginAsTestUser();
        ProjBaseInfo project;
        using (var db = new SageLightDbContext())
            project = db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == ProjectId);

        var ok = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            // 只构造不 Show：InitializeComponent 已填好 NameScope，FindName 可用且不触发 Loaded 的 DB 加载
            var window = new ProjectWindow(project);
            return new WindowState(
                window.FindName("FilePanel") is ProjectFilePanel,
                window.FindName("FileListBox") is null,
                window.FindName("ReportFileListBox") is null,
                window.FindName("UploadReportFileBtn") is null);
        });

        Assert.Multiple(() =>
        {
            Assert.True(ok.HasPanel, "窗口未挂载 ProjectFilePanel");
            Assert.True(ok.NoFileListBox, "FileListBox 仍存在");
            Assert.True(ok.NoReportFileListBox, "ReportFileListBox 仍存在");
            Assert.True(ok.NoUploadReportBtn, "UploadReportFileBtn 仍存在");
        });
    }

    [Fact(DisplayName = "TC-PFWIN-02 右列为双页签：群聊 + 文件管理，且默认停在文件管理")]
    public void Window_RightColumn_HasTwoTabs()
    {
        BackendSession.LoginAsTestUser();
        ProjBaseInfo project;
        using (var db = new SageLightDbContext())
            project = db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == ProjectId);

        var state = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            var window = new ProjectWindow(project);
            var tabs = (DevExpress.Xpf.Core.DXTabControl)window.FindName("RightTabControl");
            var headers = tabs.Items.OfType<DevExpress.Xpf.Core.DXTabItem>()
                .Select(t => t.Header?.ToString()).ToArray();
            return new
            {
                Headers = headers,
                Selected = (tabs.SelectedItem as DevExpress.Xpf.Core.DXTabItem)?.Header?.ToString(),
                ChatPanel = window.FindName("ChatPanel") is ProjectChatPanel,
                FilePanel = window.FindName("FilePanel") is ProjectFilePanel,
            };
        });

        Assert.Equal(new[] { "群聊", "文件管理" }, state.Headers);
        Assert.Equal("文件管理", state.Selected);
        Assert.True(state.ChatPanel, "窗口未挂载 ProjectChatPanel");
        Assert.True(state.FilePanel, "窗口未挂载 ProjectFilePanel");
    }

    [Fact(DisplayName = "TC-PFWIN-03 新建未保存项目：群聊页签显示提示且面板折叠")]
    public void Window_NewProject_ShowsChatNotSavedHint()
    {
        var state = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            var window = new ProjectWindow();          // 无参构造 = 新建
            return new
            {
                Hint = ((FrameworkElement)window.FindName("ChatNotSavedHint")).Visibility,
                Panel = ((FrameworkElement)window.FindName("ChatPanel")).Visibility,
            };
        });

        Assert.Equal(Visibility.Visible, state.Hint);
        Assert.Equal(Visibility.Collapsed, state.Panel);
    }

    private sealed record WindowState(bool HasPanel, bool NoFileListBox,
        bool NoReportFileListBox, bool NoUploadReportBtn);

    private T RunOnSta<T>(Func<T> action)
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
                result = action();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(StaTimeout))
            throw new TimeoutException($"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成");
        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }
}
