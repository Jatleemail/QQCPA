using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using DevExpress.Xpf.Grid;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 财务总表「利润」列 / 「利润合计」保持隐藏（commit 483232c 已落地、业务尚未确认开放）。
///
/// 这两处在 XAML 里是被注释掉的，注释不是行为：任何人把注释解开，页面就悄悄多出利润数据。
/// 本文件把「隐藏」这一现状钉住：只要 Profit 列重新可见、底部汇总栏重新出现「利润合计」，
/// 用例即红，从而迫使开放利润时同步更新本用例（并经过业务确认）。
///
/// 只构造页面、不 Show：XAML 树在 InitializeComponent 后即完整存在，
/// 不触发 Loaded 的数据库加载（同 ContractFinanceSummaryFormatTests 的轻量直测法）。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class ProFinanceProfitColumnHiddenTests
{
    [Fact(DisplayName = "TC-PFDS-01 利润列与利润合计保持隐藏")]
    public void ProfitColumnAndSummaryFooter_StayHidden()
    {
        var state = RunOnSta(() =>
        {
            var page = new ProFinanceDataSummaryPage();
            var grid = (GridControl?)page.FindName("gridControl")
                       ?? throw new InvalidOperationException("找不到 gridControl");

            // 1) 网格列：FieldName=Profit（或表头写作「利润」）的列不得可见。
            //    只断言「不存在」会在未来「保留列但 Visible=false」时误报；
            //    断言「存在则必须隐藏」两种情况都覆盖。
            var profitColumns = grid.Columns
                .Where(c => c.FieldName == "Profit"
                            || (c.Header?.ToString() ?? "").Trim() == "利润")
                .ToList();
            var visibleProfitColumns = profitColumns
                .Where(c => c.Visible)
                .Select(c => $"{c.FieldName}/{c.Header}")
                .ToList();

            // 2) 底部汇总栏：逻辑树里不得有可见的「利润合计」文本。
            //    列在 XAML 里时即使页面未 Show，Visibility 也已是 Visible，
            //    因此这里能真实区分「根本没声明」与「声明了但显式 Collapsed」。
            var visibleProfitTexts = Descendants(page)
                .OfType<TextBlock>()
                .Where(t => (t.Text ?? "").Contains("利润合计", StringComparison.Ordinal)
                            && t.Visibility == Visibility.Visible)
                .Select(t => t.Text)
                .ToList();

            // 3) 汇总字段本身不应再注册到页面的名字域：TxtSumProfit 一恢复注释即出现。
            var sumProfitRegistered = page.FindName("TxtSumProfit") != null;

            return (visibleProfitColumns, visibleProfitTexts, sumProfitRegistered);
        });

        Assert.True(state.visibleProfitColumns.Count == 0,
            "利润列应保持隐藏（或直接不声明），实际可见列：" +
            string.Join(", ", state.visibleProfitColumns));
        Assert.True(state.visibleProfitTexts.Count == 0,
            "底部汇总栏不应出现可见的「利润合计」，实际：" +
            string.Join(" / ", state.visibleProfitTexts));
        Assert.False(state.sumProfitRegistered,
            "TxtSumProfit 不应注册在页面名字域（利润合计暂不开放）");
    }

    /// <summary>按逻辑树递归枚举子元素。</summary>
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }

    private static T RunOnSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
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
        if (!done.Wait(TimeSpan.FromSeconds(60)))
            throw new TimeoutException("STA 线程未在 60 秒内完成");
        if (error != null) throw new InvalidOperationException("STA 执行失败", error);
        return result;
    }
}
