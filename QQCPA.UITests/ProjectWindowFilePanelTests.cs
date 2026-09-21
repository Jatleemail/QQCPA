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
/// 用 FindName 断言**旧控件已移除**，用 <see cref="ColumnOf"/> + <see cref="IsLogicalDescendant"/>
/// 断言**面板挂载**（FindName 查不到程序化加入可视树的面板，见下）。spec 2026-09-16 §3。
/// 「右列」自 Task 6 起是共用控件 <see cref="ProjectRightColumn"/>：窗口 NameScope 里只有它本身，
/// 其内部 XAML 名（RightTabControl / ChatNotSavedHint）与程序化加入的面板都在**控件自己的**
/// NameScope 里（UserControl 有独立 NameScope，且程序化加入的元素不进任何 NameScope），
/// 故取值一律经 <see cref="ColumnOf"/> 下沉一层。</summary>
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
            var column = ColumnOf(window);
            return new WindowState(
                // 「窗口挂载了右列控件」：名字不在窗口的 NameScope 里（例如把 Step 2 退回内联双页签
                // 并去掉 x:Name="RightColumn"）时 FindName 返回 null，本项即红。
                // 别写成 `column.FilePanel is ProjectFilePanel`——那是属性声明类型，恒真。
                MountsRightColumn: column is not null,
                // 「右列里真的挂了文件面板」：控件构造器删掉 FileHostGrid.Children.Add(_filePanel) 即红（M1 实测）。
                FilePanelInRightColumn: column is not null
                    && IsLogicalDescendant(column, column.FilePanel),
                // 下面三项是**缺席**断言：它们没有阳性对照——若 FindName 本身失效（例如 NameScope
                // 查询被改坏），三项会一起「通过」。补阳性对照只能靠再造一个同名元素，
                // 那是为了测试而改产品结构，不做；这里只如实记下这条覆盖脆弱性（见 spec §12 第 9 条同类）。
                NoFileListBox: window.FindName("FileListBox") is null,
                NoReportFileListBox: window.FindName("ReportFileListBox") is null,
                NoUploadReportBtn: window.FindName("UploadReportFileBtn") is null);
        });

        Assert.Multiple(() =>
        {
            Assert.True(ok.MountsRightColumn, "窗口未挂载 ProjectRightColumn");
            Assert.True(ok.FilePanelInRightColumn, "右列未挂载 ProjectFilePanel");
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
            var column = ColumnOf(window)!;
            var tabs = RightTabsOf(column);
            var headers = tabs.Items.OfType<DevExpress.Xpf.Core.DXTabItem>()
                .Select(t => t.Header?.ToString()).ToArray();
            return new
            {
                Headers = headers,
                Selected = (tabs.SelectedItem as DevExpress.Xpf.Core.DXTabItem)?.Header?.ToString(),
                // 两个面板必须真的在右列的**可视树里**才算挂上：控件构造器删掉任一行
                // Children.Add(...) 即红（M1 / M3 两次实测）。别写成 `column.ChatPanel is ProjectChatPanel`——恒真。
                ChatPanelInColumn = IsLogicalDescendant(column, column.ChatPanel),
                FilePanelInColumn = IsLogicalDescendant(column, column.FilePanel),
                // 已存项目（ProjectId > 0）的可见性分支：群聊可用 → 面板可见、提示折叠。
                // 不钉这一对，把 InitRightColumn 的可见性写死成未保存态也能全绿（评审 Important 1）。
                ChatPanelVis = column.ChatPanel.Visibility,
                HintVis = ChatHintOf(column).Visibility,
            };
        });

        Assert.Equal(new[] { "群聊", "文件管理" }, state.Headers);
        Assert.Equal("文件管理", state.Selected);
        Assert.True(state.ChatPanelInColumn, "群聊面板不在右列内");
        Assert.True(state.FilePanelInColumn, "文件面板不在右列内");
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
            var column = ColumnOf(window)!;
            return new
            {
                Hint = ChatHintOf(column).Visibility,
                Panel = column.ChatPanel.Visibility,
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
            var column = ColumnOf(window)!;
            var panel = column.ChatPanel;
            var tabs = RightTabsOf(column);

            // 1) 仅构造窗口不得打开群聊（spec §5.1）——若把打开逻辑误接进 InitRightColumn 或加载流程，这里非 0。
            //    注意本断言的边界：InitRightColumn 自 Task 6 起还会写「项目身份」（SetProjectIdentity），
            //    那是只记身份、不入群的，LazyOnTab 下也不会顺带 prepare，故本项钉的是「构造期不打开群聊」，
            //    而不是「构造期不写身份」——后者没有可观察量。
            var onCtor = panel.CurrentProjectIdForTest;

            // 2) 切到「群聊」页签才是打开的触发点。OpenProjectAsync 在首个 await 前同步写入 _projectId，
            //    故同步断言即可（无需 DispatcherFrame 泵）。
            //    本套件「只构造不 Show」→ Window_Loaded / MountRightColumn 不跑，故身份必须由构造期的
            //    InitRightColumn 供给；改回「等 MountRightColumn 再给」的话这里 AfterSelect 会是 0（实测）。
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

    // 本用例由 Task 7（spec 2026-09-19B §6.1）**supersede**：它的旧断言（`RootColumns == 3`、
    // 列表页 `FindName("ChatPanel") == null`）是上一份 spec §5.4「列表页不放群聊」的钉子，
    // 而 2026-09-19B **明文取代**了那条决策（列表页现在就是群聊 + 文件管理的宿主）。
    // 旧断言因此按其设计失效，**不**保留（保留就只能靠删掉右列来换绿），也**不**改成空壳：
    // 这里改钉新结构——5 列、右列在末列且初始折叠、群聊模式为 EagerOnSelect。
    // 行为面由 `TC-PLIST-01`（构造期状态）与 `TC-PLIST-02`（选中行 → 右列指向该项目）承接。
    [Fact(DisplayName = "TC-PFWIN-06 项目列表页：5 列布局，右列挂在末列且初始折叠、EagerOnSelect")]
    public void ProjectListPage_HostsRightColumn()
    {
        // 未登录/登录都行：列表页 SetToolbar 有「未登录 → 全部显示」分支，本用例只做 XAML 结构断言。
        BackendSession.LoginAsTestUser();

        var state = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            var page = new ProjectListPage();
            var rootGrid = (System.Windows.Controls.Grid)page.FindName("RootGrid");
            var column = page.FindName("RightColumn") as ProjectRightColumn;
            var splitter = page.FindName("RightSplitter") as System.Windows.FrameworkElement;
            return new
            {
                RootColumns = rootGrid.ColumnDefinitions.Count,
                // 只数列数看不出 * → Auto 的回归：右列是 Auto（300 宽），表格要把剩余宽度全吃掉（spec §2）
                TableColumnIsStar = rootGrid.ColumnDefinitions[2].Width.IsStar,
                // 别写成 `column is ProjectRightColumn`：那是声明类型，恒真（Task 6 评审四次点名）。
                // 取不到（x:Name 被删/改名）时这里是 false。
                RightColumnMounted = column is not null,
                // 右列必须在**末列**（第 5 列）：放到第 2 列会压在表格上
                RightColumnAtLastColumn = column is not null
                    && System.Windows.Controls.Grid.GetColumn(column) == 4,
                // 分隔条在第 4 列（表格与右列之间）
                SplitterAtColumn3 = splitter is not null
                    && System.Windows.Controls.Grid.GetColumn(splitter) == 3,
                // 初始折叠：本 RunOnSta **不**泵消息（`Task.FromResult(action())` 恒已完成 → 从不 PushFrame），
                // LoadData 的续体不跑 → ItemsSource 未回填、无焦点行，故读到的是「XAML 默认 + 构造器同步部分」。
                // 边界：本用例**不**声称这就是加载落地后的稳态 —— 那由 TC-PLIST-01 断言。
                // 旧注释曾在这里说「加载落地后 DXGrid 会隐式聚焦首行、右列随之展开」，那句**已被本分支的
                // `_suppressFocusEvents` 修复证伪**：加载期的隐式聚焦被屏蔽、复位把焦点行设成 -1，
                // 故稳态仍是折叠的（TC-PLIST-01 实测：visibility=Collapsed、FocusedRowHandle=int.MinValue）。
                ColumnVisibility = column?.Visibility,
                // 列表页是「选中即加载」（spec §4.3 / 决策 D1），与编辑窗的 LazyOnTab 相反：
                // 若两处共用一个默认值，这里红。
                ChatMode = column?.ChatLoadMode,
            };
        });

        Assert.Equal(5, state.RootColumns);   // 3 列（搜索面板|分隔条|表格）→ 5 列（+分隔条+右列）
        Assert.True(state.TableColumnIsStar, "第 3 列必须是 *：右列是 Auto，剩余宽度只能由这一列吃掉");
        Assert.True(state.RightColumnMounted, "列表页未挂载 ProjectRightColumn");
        Assert.True(state.RightColumnAtLastColumn, "右列不在第 5 列（末列）");
        Assert.True(state.SplitterAtColumn3, "右列分隔条不在第 4 列");
        Assert.Equal(Visibility.Collapsed, state.ColumnVisibility);
        Assert.Equal(ChatLoadMode.EagerOnSelect, state.ChatMode);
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
            var column = ColumnOf(window)!;
            var chatTab = RightTabsOf(column)
                .Items.OfType<DevExpress.Xpf.Core.DXTabItem>()
                .First(t => t.Header?.ToString() == "群聊");
            var hint = ChatHintOf(column);
            return new
            {
                Hint = hint is System.Windows.Controls.TextBlock,
                PanelVis = column.ChatPanel.Visibility,
                // 群聊唯一入口在项目编辑窗口（spec §2）：两个控件都必须落在「群聊」页签的子树上，
                // 散落窗口别处（例如误留列表页）会让它们永远不被用户看到。
                // 这条同时承担了「面板真的挂在右列里」：控件构造器不把面板加进可视树（M3 实测）
                // 或加错页签，本项即红。
                PanelInChatTab = IsLogicalDescendant(chatTab, column.ChatPanel),
                HintInChatTab = IsLogicalDescendant(chatTab, hint),
                // 反向对照：FilePanel 在「文件管理」页签下，若上面的查找函数恒真（断言形同虚设），本项会失败
                FilePanelNotInChatTab = !IsLogicalDescendant(chatTab, column.FilePanel),
            };
        });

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

    /// <summary>窗口挂载的右列控件。用 `as` 而非强制转换：TC-PFWIN-01 据此断言「窗口挂载了右列」，
    /// 取不到时呈现为断言失败而不是 NRE；其余用例直接解引用，取不到即为 NRE → 同样变红。</summary>
    private static ProjectRightColumn? ColumnOf(Window window) =>
        window.FindName("RightColumn") as ProjectRightColumn;

    /// <summary>右列内的页签控件：名字注册在控件的 NameScope 里，宿主的 FindName 查不到
    /// （Task 6 抽共用控件后的固有代价，见类注释）。
    /// **耦合提醒**：这里绑的是 `ProjectRightColumn` 的**私有 XAML 名** `RightTabControl` ——
    /// 在控件内部改名（或把页签换成别种控件）会**连带打断本套件**：`FindName` 返回 null，
    /// 强转抛 NRE，TC-PFWIN-03/05/07 一起红。这是「控件不暴露访问器」的既有代价；
    /// 改控件内部名字时，请同步搜本仓测试里的这两个字符串。</summary>
    private static DevExpress.Xpf.Core.DXTabControl RightTabsOf(ProjectRightColumn column) =>
        (DevExpress.Xpf.Core.DXTabControl)column.FindName("RightTabControl");

    /// <summary>右列内的未保存提示：同上，须经控件自己的 NameScope 取。
    /// **耦合提醒**：绑的是控件的私有 XAML 名 `ChatNotSavedHint`，控件内改名会打断本套件（见上）。</summary>
    private static FrameworkElement ChatHintOf(ProjectRightColumn column) =>
        (FrameworkElement)column.FindName("ChatNotSavedHint");

    /// <summary>逻辑树向下查找：判定 candidate 是否是 root 的**后代**（**不含** root 自身——
    /// 循环从 root 的子节点开始，故 candidate == root 时返回 false）。
    /// 不 Show() 也能用：折叠容器的视觉树可能未构建，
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

    private sealed record WindowState(bool MountsRightColumn, bool FilePanelInRightColumn,
        bool NoFileListBox, bool NoReportFileListBox, bool NoUploadReportBtn);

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
