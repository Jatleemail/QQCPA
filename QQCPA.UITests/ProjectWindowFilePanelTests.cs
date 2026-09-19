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

    [Fact(DisplayName = "TC-PFWIN-03 右列为双页签：群聊 + 文件管理，且默认停在文件管理")]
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
                // 已存项目（ProjectId > 0）的可见性分支：群聊可用 → 面板可见、提示折叠。
                // 不钉这一对，把 InitRightColumn 的可见性写死成未保存态也能全绿（评审 Important 1）。
                ChatPanelVis = ((FrameworkElement)window.FindName("ChatPanel")).Visibility,
                HintVis = ((FrameworkElement)window.FindName("ChatNotSavedHint")).Visibility,
            };
        });

        Assert.Equal(new[] { "群聊", "文件管理" }, state.Headers);
        Assert.Equal("文件管理", state.Selected);
        Assert.True(state.ChatPanel, "窗口未挂载 ProjectChatPanel");
        Assert.True(state.FilePanel, "窗口未挂载 ProjectFilePanel");
        Assert.Equal(Visibility.Visible, state.ChatPanelVis);
        Assert.Equal(Visibility.Collapsed, state.HintVis);
    }

    [Fact(DisplayName = "TC-PFWIN-04 新建未保存项目：群聊页签显示提示且面板折叠")]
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

    [Fact(DisplayName = "TC-PFWIN-05 群聊惰性打开：构造窗口不 Join，切到「群聊」页签才打开，关窗退群")]
    public void Window_ChatOpensLazily_OnTabSelection_AndClosesWithWindow()
    {
        BackendSession.LoginAsTestUser();
        ProjBaseInfo project;
        using (var db = new SageLightDbContext())
            project = db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == ProjectId);

        var state = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            var window = new ProjectWindow(project);
            var panel = (ProjectChatPanel)window.FindName("ChatPanel");
            var tabs = (DevExpress.Xpf.Core.DXTabControl)window.FindName("RightTabControl");

            // 1) 仅构造窗口不得打开群聊（spec §5.1）——若把打开逻辑误接进 InitRightColumn 或加载流程，这里非 0
            var onCtor = panel.CurrentProjectIdForTest;

            // 2) 切到「群聊」页签才是打开的触发点。OpenProjectAsync 在首个 await 前同步写入 _projectId，
            //    故同步断言即可（无需 DispatcherFrame 泵）。
            tabs.SelectedItem = tabs.Items.OfType<DevExpress.Xpf.Core.DXTabItem>()
                .First(t => t.Header?.ToString() == "群聊");
            var afterSelect = panel.CurrentProjectIdForTest;
            var loadStamp = panel.LoadStampForTest;

            // 3) 关窗即退群（spec §5.2）。订阅在 InitRightColumn（构造期）挂上，故本套件「只构造不 Show()」
            //    也足够观察，不必驱动 Window_Loaded。ClosedRaised 单独探测 WPF 对「从未 Show() 的窗口」
            //    是否真的引发 Closed，以便区分「事件没触发」与「订阅没挂上」两种失败原因。
            var closedRaised = false;
            window.Closed += (_, _) => closedRaised = true;
            window.Close();

            return new
            {
                OnCtor = onCtor,
                AfterSelect = afterSelect,
                LoadStamp = loadStamp,
                ClosedRaised = closedRaised,
                AfterClose = panel.CurrentProjectIdForTest,
            };
        });

        Assert.Equal(0, state.OnCtor);
        Assert.Equal(ProjectId, state.AfterSelect);
        Assert.True(state.LoadStamp > 0, "切页签未触发真实加载");
        Assert.True(state.AfterClose == 0,
            $"关窗未退群：AfterClose={state.AfterClose}，ClosedRaised={state.ClosedRaised}");
    }

    [Fact(DisplayName = "TC-PFWIN-06 项目列表页不再挂群聊面板，表格占据原右列宽度")]
    public void ProjectListPage_NoChatPanel()
    {
        // 未登录/登录都行：列表页 SetToolbar 有「未登录 → 全部显示」分支，本用例只做 XAML 结构断言。
        BackendSession.LoginAsTestUser();

        var state = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            var page = new ProjectListPage();
            var rootGrid = (System.Windows.Controls.Grid)page.FindName("RootGrid");
            return new
            {
                ChatPanel = page.FindName("ChatPanel"),
                RootColumns = rootGrid.ColumnDefinitions.Count,
                // 只数列数看不出 * → Auto 的回归：表格要让出原右列宽度就必须是星号列（spec §2）
                LastColumnIsStar = rootGrid.ColumnDefinitions[2].Width.IsStar,
            };
        });

        // 群聊唯一入口在项目编辑窗口（spec §2）：列表页残留面板会让第二个 ChatService 永久留在群组里，
        // 每个广播都被投递进一个已丢弃的消息集合（spec §5.4）。
        Assert.Null(state.ChatPanel);
        Assert.Equal(3, state.RootColumns);   // 原 5 列（含 GridSplitter 列与 380 宽右列）→ 3 列
        Assert.True(state.LastColumnIsStar, "第 3 列必须是 *：否则表格填不满原右列腾出的宽度");
    }

    [Fact(DisplayName = "TC-PFWIN-07 群聊页签内挂载面板与未保存提示；已保存项目面板可见（渲染层）")]
    public void Window_ChatTab_HasPanelAndHint()
    {
        BackendSession.LoginAsTestUser();
        ProjBaseInfo project;
        using (var db = new SageLightDbContext())
            project = db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == ProjectId);

        var state = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            var window = new ProjectWindow(project);
            var chatTab = ((DevExpress.Xpf.Core.DXTabControl)window.FindName("RightTabControl"))
                .Items.OfType<DevExpress.Xpf.Core.DXTabItem>()
                .First(t => t.Header?.ToString() == "群聊");
            var panel = window.FindName("ChatPanel");
            var hint = window.FindName("ChatNotSavedHint");
            return new
            {
                Panel = panel is ProjectChatPanel,
                Hint = hint is System.Windows.Controls.TextBlock,
                PanelVis = ((FrameworkElement)panel!).Visibility,
                // 群聊唯一入口在项目编辑窗口（spec §2）：两个控件都必须落在「群聊」页签的子树上，
                // 散落窗口别处（例如误留列表页）会让它们永远不被用户看到。
                PanelInChatTab = IsLogicalDescendant(chatTab, panel),
                HintInChatTab = IsLogicalDescendant(chatTab, hint),
                // 反向对照：FilePanel 在「文件管理」页签下，若上面的查找函数恒真（断言形同虚设），本项会失败
                FilePanelNotInChatTab = !IsLogicalDescendant(chatTab, window.FindName("FilePanel")),
            };
        });

        Assert.True(state.Panel);
        Assert.True(state.Hint);
        Assert.Equal(Visibility.Visible, state.PanelVis);   // 已保存项目：面板可见（spec §5.3）
        Assert.True(state.PanelInChatTab, "ChatPanel 不在「群聊」页签子树内");
        Assert.True(state.HintInChatTab, "ChatNotSavedHint 不在「群聊」页签子树内");
        Assert.True(state.FilePanelNotInChatTab, "页签归属查找函数失效（FilePanel 也被判在群聊页签内）");
    }

    // 本机为 RDP 会话：SendInput 被系统拒绝、SetCursorPos 返回 False，无法注入合成鼠标/键盘输入；
    // 且折叠（未选中页签）的 WPF 容器在 UIA 树中只呈现为无子元素的空壳，FlaUI 找不到可点的页签/可双击的行。
    // 以下三项因此如实标注为 Skip，不假装跑通；需交互式桌面会话执行。
    [Fact(Skip = "本机为 RDP 会话，无法注入合成输入（SendInput 被拒/SetCursorPos 返回 False），" +
                 "且折叠的 WPF 容器在 UIA 树中是无子元素的空壳，无法点击页签或双击下钻；需交互式桌面会话执行。",
          DisplayName = "TC-PFWIN-UI1 切到「群聊」页签 → 面板 Join 并显示最近消息 → 标已读")]
    public void UI1_SwitchToChatTab_LazyLoads() { }

    [Fact(Skip = "双击下钻需要合成鼠标输入（RDP 会话下 SendInput 被拒）；需交互式桌面会话执行。",
          DisplayName = "TC-PFWIN-UI2 双击聊天文件夹 → 下钻 → 面包屑出现该层 → 文件可下载")]
    public void UI2_DrillIntoChatFolder() { }

    [Fact(Skip = "拖拽与原生文件对话框无法在 RDP 会话下驱动；需交互式桌面会话执行。",
          DisplayName = "TC-PFWIN-UI3 聊天域内拖拽被拒绝且状态栏提示「群聊文件只读」")]
    public void UI3_DragRejectedInChatDomain() { }

    /// <summary>逻辑树向下查找（含 root 自身）。不 Show() 也能用：折叠容器的视觉树可能未构建，
    /// 但 XAML 解析出的逻辑树始终完整，故这是「挂载在哪个页签下」唯一可靠的断言方式。</summary>
    private static bool IsLogicalDescendant(DependencyObject root, object? candidate)
    {
        if (candidate is not DependencyObject target) return false;
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject node) continue;
            if (ReferenceEquals(node, target) || IsLogicalDescendant(node, target)) return true;
        }
        return false;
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
