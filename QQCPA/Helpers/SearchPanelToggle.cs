using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Helpers;

/// <summary>搜索面板显隐切换（本仓列表页共用：面板 + GridSplitter + 所在列三者一起切）。
///
/// 为什么列宽要跟着归零/恢复、而不是只切子元素可见性：Grid 的固定列不会因子元素
/// Collapsed 而消失（ProjectListPage 右列实测过同一坑），拖过 Splitter 后列宽已是
/// 固定值，只藏面板会在页面左侧留一个空列。MinWidth 必须与列宽一起归零，否则
/// 收起时列被 MinWidth 顶住收不回去。
///
/// 面板内容的自适应（拖 Splitter 时内部控件跟着变宽变窄）由各页 XAML 保证：
/// ScrollViewer 型面板须写 HorizontalScrollBarVisibility="Disabled"，否则内容按
/// 自然宽度测量、不按列宽约束测量，拖动时内部 * 列不回流。</summary>
public static class SearchPanelToggle
{
    /// <summary>展开态的列宽下限：再窄组合框就没法用了，也防止拖到接近 0 之后「找不到面板」。</summary>
    private const double ExpandedMinWidth = 220;

    /// <summary>记用户拖出来的面板宽度（收起时写、展开时读；0 = 没拖过，用默认宽）。
    /// 挂在面板上而不是调用方字段里，各页的点击处理就能一行写完。</summary>
    public static readonly DependencyProperty RememberedWidthProperty =
        DependencyProperty.RegisterAttached(
            "RememberedWidth", typeof(double), typeof(SearchPanelToggle),
            new PropertyMetadata(0d));

    public static double GetRememberedWidth(DependencyObject obj)
        => (double)obj.GetValue(RememberedWidthProperty);

    public static void SetRememberedWidth(DependencyObject obj, double value)
        => obj.SetValue(RememberedWidthProperty, value);

    /// <summary>切换搜索面板显隐（面板、配套 Splitter、所在列一起切），返回切换后是否可见。</summary>
    /// <param name="panel">面板容器（任意 FrameworkElement）。</param>
    /// <param name="splitter">面板右侧配套的 GridSplitter。</param>
    /// <param name="column">面板所在的列定义。</param>
    /// <param name="defaultWidth">没拖过 Splitter 时的展开宽度。</param>
    public static bool Toggle(FrameworkElement panel, GridSplitter splitter,
        ColumnDefinition column, double defaultWidth)
    {
        if (panel.Visibility == Visibility.Visible)
        {
            // 收起前记住当前实际宽度：拖过 Splitter 的话这是用户拖出来的宽度，展开时恢复；
            // 没拖过（= 默认宽）记下也无妨，恢复出同样的值。面板从未布局过时 ActualWidth 为 0，
            // 按「没拖过」处理，展开用默认宽。
            SetRememberedWidth(panel, column.ActualWidth);
            panel.Visibility = Visibility.Collapsed;
            splitter.Visibility = Visibility.Collapsed;
            column.MinWidth = 0;
            column.Width = new GridLength(0);
            return false;
        }

        panel.Visibility = Visibility.Visible;
        splitter.Visibility = Visibility.Visible;
        column.MinWidth = ExpandedMinWidth;
        var remembered = GetRememberedWidth(panel);
        column.Width = new GridLength(remembered > 0 ? remembered : defaultWidth);
        return true;
    }
}
