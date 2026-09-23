using QQCPA.Views.CustomerManagement;
using QQCPA.Views.ProjectManagement;
using QQCPA.Views.SystemManagement;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>各列表页「搜索面板」显隐的接线（helper 的纯逻辑由 SearchPanelToggleTests 覆盖，
/// 这里钉三件事：页面默认隐藏、走页面入口切换后列宽联动、各页各自的修复点——
/// ProjectListPage/UserPage 的 HorizontalScrollBarVisibility=Disabled（拖 Splitter 时
/// 面板内容自适应的必要条件）和 CustomerListPage 的 BarButtonItem Content 切换。
/// 拖动本身需要合成鼠标输入（本机没有），用「直接改列宽 + 重排」模拟拖过，留给
/// 人工验收的只有拖拽手感。构造 ProjectListPage 会真库查询，沿用后端集合串行跑。
///
/// 布局手法：直接对**宿主 Grid** Measure+Arrange，不是对页面。列宽变化（DefinitionBase）
/// 弄脏的是宿主 Grid 而不是 UserControl，页面对同尺寸的第二次 Measure 会因「仍有效」
/// 被短路——同一页面实例上多次断言必须以 Grid 为布局根。</summary>
[Collection("QQCPA Backend")]
public class SearchPanelPageTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(90);
    private readonly ITestOutputHelper _out;

    public SearchPanelPageTests(ITestOutputHelper output)
    {
        _out = output;
        TestConfigBootstrap.Ensure();
    }

    [Fact(DisplayName = "TC-SPP-01 项目列表页：默认隐藏；切换后列宽联动 + HSBV=Disabled；拖动宽度收起再展开不丢")]
    public void ProjectListPage_SearchPanel_TogglesWithColumn()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var page = new ProjectListPage();
            var grid = page.ProjectGridForTest;
            // 等 LoadData 落地读稳态（门同 TC-PLIST-01），搜索面板的断言虽不依赖数据，
            // 但稳态下跑可以把「加载过程把面板/列宽动过」这类意外一并钉住。
            for (var i = 0; i < 300 && grid.ItemsSource is null; i++)
                await Task.Delay(50);
            if (grid.ItemsSource is null)
                throw new InvalidOperationException("LoadData 未在 15 秒内落地，读不到稳态");

            var root = (Grid)page.FindName("RootGrid")!;
            var column = page.SearchColumnForTest;

            // (1) 默认隐藏：列宽 0、表格拿满
            Layout(root);
            var initial = (vis: page.SearchPanelForTest.Visibility,
                           hsbv: page.SearchPanelForTest.HorizontalScrollBarVisibility,
                           colWidth: column.ActualWidth,
                           tableWidth: root.ColumnDefinitions[2].ActualWidth);

            // (2) 展开：走真实入口（按钮点击调用的就是它）
            var shown = page.ToggleSearchPanel();
            Layout(root);
            var expanded = (vis: page.SearchPanelForTest.Visibility,
                            width: column.ActualWidth,
                            minWidth: column.MinWidth,
                            tableWidth: root.ColumnDefinitions[2].ActualWidth);

            // (3) 模拟拖动（列宽 480）→ 收起：列宽必须归零，不留空列
            column.Width = new GridLength(480);
            Layout(root);
            var hidden = page.ToggleSearchPanel();
            Layout(root);
            var collapsed = (vis: page.SearchPanelForTest.Visibility,
                             colWidth: column.ActualWidth,
                             tableWidth: root.ColumnDefinitions[2].ActualWidth);

            // (4) 再展开：恢复拖出来的 480，不是默认 300
            page.ToggleSearchPanel();
            Layout(root);
            var restoredWidth = column.ActualWidth;

            return (initial, shown, expanded, hidden, collapsed, restoredWidth);
        });

        _out.WriteLine($"初始：vis={observed.initial.vis} HSBV={observed.initial.hsbv} " +
                       $"列宽={observed.initial.colWidth} 表格={observed.initial.tableWidth}；" +
                       $"展开：shown={observed.shown} vis={observed.expanded.vis} 列宽={observed.expanded.width} " +
                       $"MinWidth={observed.expanded.minWidth} 表格={observed.expanded.tableWidth}；" +
                       $"收起：hidden={observed.hidden} vis={observed.collapsed.vis} " +
                       $"列宽={observed.collapsed.colWidth} 表格={observed.collapsed.tableWidth}；" +
                       $"再展开列宽={observed.restoredWidth}");

        // 默认隐藏 + 表格拿满
        Assert.Equal(Visibility.Collapsed, observed.initial.vis);
        Assert.Equal(0, observed.initial.colWidth);
        Assert.Equal(1600, observed.initial.tableWidth);
        // 本次需求的核心：HSBV=Disabled（拖 Splitter 时内容按列宽约束回流；
        // 默认 Auto 时内容按自然宽度测量，拖动只会裁剪/出横向滚动条）
        Assert.Equal(ScrollBarVisibility.Disabled, observed.initial.hsbv);

        Assert.True(observed.shown);
        Assert.Equal(Visibility.Visible, observed.expanded.vis);
        Assert.Equal(300, observed.expanded.width);
        Assert.Equal(220, observed.expanded.minWidth);
        Assert.Equal(1600 - 300 - 3, observed.expanded.tableWidth);

        Assert.False(observed.hidden);
        Assert.Equal(Visibility.Collapsed, observed.collapsed.vis);
        // 拖过之后收起不留空列（固定列不因子元素 Collapsed 消失，列宽必须一起归零）
        Assert.Equal(0, observed.collapsed.colWidth);
        Assert.Equal(1600, observed.collapsed.tableWidth);

        Assert.Equal(480, observed.restoredWidth);
    }

    [Fact(DisplayName = "TC-SPP-02 用户管理页：默认隐藏；列宽归宿主列（280）且 HSBV=Disabled；收起归零")]
    public void UserPage_SearchPanel_TogglesWithColumn()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(() =>
        {
            var page = new UserPage();   // 构造期不查库（Page_Loaded 才查），无需等加载
            var column = page.SearchColumnForTest;
            var root = (Grid)column.Parent!;

            Layout(root);
            var initial = (vis: page.SearchPanelForTest.Visibility,
                           hsbv: page.SearchPanelForTest.HorizontalScrollBarVisibility,
                           colWidth: column.ActualWidth);

            var shown = page.ToggleSearchPanel();
            Layout(root);
            var expanded = (width: column.ActualWidth, minWidth: column.MinWidth);

            var hidden = page.ToggleSearchPanel();
            Layout(root);
            var collapsedWidth = column.ActualWidth;

            return (initial, shown, expanded, hidden, collapsedWidth);
        });

        _out.WriteLine($"初始：vis={observed.initial.vis} HSBV={observed.initial.hsbv} 列宽={observed.initial.colWidth}；" +
                       $"展开：shown={observed.shown} 列宽={observed.expanded.width} MinWidth={observed.expanded.minWidth}；" +
                       $"收起：hidden={observed.hidden} 列宽={observed.collapsedWidth}");

        // 本页原有的两处病灶一并钉住：宽度写死在 ScrollViewer 上（拖 Splitter 无效）→
        // 现在归宿主列；HSBV 默认 Auto → 现在 Disabled。
        Assert.Equal(Visibility.Collapsed, observed.initial.vis);
        Assert.Equal(0, observed.initial.colWidth);
        Assert.Equal(ScrollBarVisibility.Disabled, observed.initial.hsbv);

        Assert.True(observed.shown);
        Assert.Equal(280, observed.expanded.width);   // 原先写死的 280，现在由列定义兜底
        Assert.Equal(220, observed.expanded.minWidth);

        Assert.False(observed.hidden);
        Assert.Equal(0, observed.collapsedWidth);
    }

    [Fact(DisplayName = "TC-SPP-03 客户列表页（BarManager 工具栏代表）：默认隐藏；切换后列宽 310 且 BarButtonItem 文案随显隐切换")]
    public void CustomerListPage_SearchPanel_TogglesWithColumn()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(() =>
        {
            var page = new CustomerListPage();   // 构造期不查库（Loaded 才初始化 ServerMode）
            var column = page.SearchColumnForTest;
            var root = (Grid)column.Parent!;

            Layout(root);
            var initial = (vis: page.SearchPanelForTest.Visibility,
                           colWidth: column.ActualWidth,
                           buttonContent: page.SearchToggleButtonForTest.Content?.ToString());

            var shown = page.ToggleSearchPanel();
            Layout(root);
            var expanded = (width: column.ActualWidth,
                            minWidth: column.MinWidth,
                            buttonContent: page.SearchToggleButtonForTest.Content?.ToString());

            var hidden = page.ToggleSearchPanel();
            Layout(root);
            var collapsed = (colWidth: column.ActualWidth,
                             buttonContent: page.SearchToggleButtonForTest.Content?.ToString());

            return (initial, shown, expanded, hidden, collapsed);
        });

        _out.WriteLine($"初始：vis={observed.initial.vis} 列宽={observed.initial.colWidth} " +
                       $"按钮「{observed.initial.buttonContent}」；展开：shown={observed.shown} " +
                       $"列宽={observed.expanded.width} MinWidth={observed.expanded.minWidth} " +
                       $"按钮「{observed.expanded.buttonContent}」；收起：hidden={observed.hidden} " +
                       $"列宽={observed.collapsed.colWidth} 按钮「{observed.collapsed.buttonContent}」");

        Assert.Equal(Visibility.Collapsed, observed.initial.vis);
        Assert.Equal(0, observed.initial.colWidth);

        Assert.True(observed.shown);
        Assert.Equal(310, observed.expanded.width);
        Assert.Equal(220, observed.expanded.minWidth);
        // BarButtonItem 的 Content 在运行时切换并反映到 UI——DevExpress BarItem 的
        // Content 是带通知的依赖属性，这里钉的就是它真的变了
        Assert.Equal("收起面板", observed.expanded.buttonContent);

        Assert.False(observed.hidden);
        Assert.Equal(0, observed.collapsed.colWidth);
        Assert.Equal("搜索面板", observed.collapsed.buttonContent);
    }

    #region 测试脚手架

    /// <summary>手动 Measure+Arrange：不建窗也能让 ColumnDefinition.ActualWidth 落地
    ///（与 TC-PLIST-03 同一手法；本机 RDP 不渲染，但 Measure/Arrange 照常跑）。
    /// 注意以宿主 Grid 为布局根，理由见类注释。</summary>
    private static void Layout(Grid root)
    {
        root.Measure(new Size(1600, 900));
        root.Arrange(new Rect(0, 0, 1600, 900));
    }

    private T RunOnSta<T>(Func<T> action)
    {
        Exception? error = null;
        T result = default!;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try { result = action(); }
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

    /// <summary>异步版：在 PushFrame 里泵消息，使 LoadData 的 DB 续体得以推进（同
    /// ProjectListPageRightColumnTests 的泵版）。</summary>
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

    #endregion
}
