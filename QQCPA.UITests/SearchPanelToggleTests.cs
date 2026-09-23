using QQCPA.Helpers;
using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>搜索面板显隐切换 <see cref="SearchPanelToggle"/> 的配对关系。
/// 本类不碰数据库、不改任何静态缝——只在自己线程里搭一个「面板列 + Splitter 列 + 表格列」
/// 的迷你布局，断言切换前后列宽/可见性的联动。拖动本身需要合成鼠标输入（本机没有），
/// 故用「直接改列宽 + 重排」模拟拖过的状态，拖拽手感留给人工验收。</summary>
public class SearchPanelToggleTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(90);
    private readonly ITestOutputHelper _out;

    public SearchPanelToggleTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-SPT-01 隐藏态展开：面板/Splitter/列宽一起切，列宽=默认宽、下限 220")]
    public void Toggle_FromHidden_ExpandsPanelColumn()
    {
        var observed = RunOnSta(() =>
        {
            var (root, panel, splitter, column) = BuildPanelHost();
            Layout(root);
            var hiddenActual = column.ActualWidth;   // 隐藏态先量一次：必须是 0（不留空列）

            var visible = SearchPanelToggle.Toggle(panel, splitter, column, 310);
            Layout(root);

            return (hiddenActual, visible,
                    panelVis: panel.Visibility,
                    splitterVis: splitter.Visibility,
                    width: column.Width.Value,
                    unit: column.Width.GridUnitType,
                    minWidth: column.MinWidth,
                    actualAfter: column.ActualWidth,
                    tableActual: root.ColumnDefinitions[2].ActualWidth);
        });

        _out.WriteLine($"隐藏态列宽={observed.hiddenActual}；Toggle 返回={observed.visible}；" +
                       $"面板={observed.panelVis} Splitter={observed.splitterVis} " +
                       $"列宽={observed.width}({observed.unit}) MinWidth={observed.minWidth} " +
                       $"重排后列宽={observed.actualAfter} 表格列={observed.tableActual}");

        // 隐藏态：列实际占 0（固定列不因子元素 Collapsed 消失是这套切换存在的理由，先钉住起点）
        Assert.Equal(0, observed.hiddenActual);
        Assert.True(observed.visible);
        Assert.Equal(Visibility.Visible, observed.panelVis);
        Assert.Equal(Visibility.Visible, observed.splitterVis);
        Assert.Equal(310, observed.width);
        Assert.Equal(GridUnitType.Pixel, observed.unit);
        Assert.Equal(220, observed.minWidth);
        Assert.Equal(310, observed.actualAfter);
        // 表格列让出 310 + 3（分隔条），拿剩下的
        Assert.Equal(1000 - 310 - 3, observed.tableActual);
    }

    [Fact(DisplayName = "TC-SPT-02 展开态收起：列宽与 MinWidth 一起归零，重排后不留空列")]
    public void Toggle_FromVisible_CollapsesPanelColumn()
    {
        var observed = RunOnSta(() =>
        {
            var (root, panel, splitter, column) = BuildPanelHost();
            SearchPanelToggle.Toggle(panel, splitter, column, 310);
            Layout(root);

            var visible = SearchPanelToggle.Toggle(panel, splitter, column, 310);
            Layout(root);

            return (visible,
                    panelVis: panel.Visibility,
                    splitterVis: splitter.Visibility,
                    width: column.Width.Value,
                    minWidth: column.MinWidth,
                    actualAfter: column.ActualWidth,
                    tableActual: root.ColumnDefinitions[2].ActualWidth);
        });

        _out.WriteLine($"Toggle 返回={observed.visible}；面板={observed.panelVis} Splitter={observed.splitterVis} " +
                       $"列宽={observed.width} MinWidth={observed.minWidth} 重排后列宽={observed.actualAfter} " +
                       $"表格列={observed.tableActual}");

        Assert.False(observed.visible);
        Assert.Equal(Visibility.Collapsed, observed.panelVis);
        Assert.Equal(Visibility.Collapsed, observed.splitterVis);
        Assert.Equal(0, observed.width);
        Assert.Equal(0, observed.minWidth);
        // 「不留空列」要看重排后的实际占位，而不是只看 Width 赋值
        Assert.Equal(0, observed.actualAfter);
        Assert.Equal(1000, observed.tableActual);
    }

    [Fact(DisplayName = "TC-SPT-03 拖过的宽度不丢：收起再展开恢复拖动后的宽度（不是默认宽）")]
    public void Toggle_RemembersDraggedWidth()
    {
        var observed = RunOnSta(() =>
        {
            var (root, panel, splitter, column) = BuildPanelHost();
            SearchPanelToggle.Toggle(panel, splitter, column, 310);
            Layout(root);

            // 模拟拖动：用户把 310 拖成 480（拖拽本身要合成输入，测不了；列宽是 Splitter 拖动
            // 的落点，直接改它等价于「已经拖过」这个状态）
            column.Width = new GridLength(480);
            Layout(root);
            var draggedActual = column.ActualWidth;

            SearchPanelToggle.Toggle(panel, splitter, column, 310);   // 收起
            Layout(root);
            var hiddenActual = column.ActualWidth;

            SearchPanelToggle.Toggle(panel, splitter, column, 310);   // 展开
            Layout(root);

            return (draggedActual, hiddenActual,
                    restoredWidth: column.Width.Value,
                    restoredActual: column.ActualWidth);
        });

        _out.WriteLine($"拖动后列宽={observed.draggedActual}；收起重排后={observed.hiddenActual}；" +
                       $"再展开列宽={observed.restoredWidth}（重排后 {observed.restoredActual}）");

        Assert.Equal(480, observed.draggedActual);
        // 拖过之后列宽已是固定值：收起必须把它归零，否则左侧留一个 480 的空列
        Assert.Equal(0, observed.hiddenActual);
        // 再展开恢复的是用户拖出来的 480，不是默认 310
        Assert.Equal(480, observed.restoredWidth);
        Assert.Equal(480, observed.restoredActual);
    }

    #region 测试脚手架

    /// <summary>搭一个最小宿主：列0=面板列（隐藏态 0）、列1=分隔条列（Auto）、列2=表格列（*）。
    /// 与各列表页改造后的结构同构。</summary>
    private static (Grid Root, ScrollViewer Panel, GridSplitter Splitter, ColumnDefinition Column) BuildPanelHost()
    {
        var panel = new ScrollViewer { Visibility = Visibility.Collapsed };
        var splitter = new GridSplitter
        {
            Width = 3,
            Visibility = Visibility.Collapsed,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        var content = new TextBlock { Text = "表格" };

        var root = new Grid();
        var panelColumn = new ColumnDefinition { Width = new GridLength(0) };
        root.ColumnDefinitions.Add(panelColumn);
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(panel, 0);
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(content, 2);
        root.Children.Add(panel);
        root.Children.Add(splitter);
        root.Children.Add(content);
        return (root, panel, splitter, panelColumn);
    }

    /// <summary>手动 Measure+Arrange：不建窗也能让 ColumnDefinition.ActualWidth 落地
    ///（与 ProjectListPageRightColumnTests 的 TC-PLIST-03 同一手法）。</summary>
    private static void Layout(Grid root)
    {
        root.Measure(new Size(1000, 400));
        root.Arrange(new Rect(0, 0, 1000, 400));
    }

    private static T RunOnSta<T>(Func<T> action)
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

    #endregion
}
