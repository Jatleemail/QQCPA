using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ProFinanceKeywordSearchTests
{
    [Fact(DisplayName = "TC-PROFIN-SEARCH-01 关键字按编号/名称过滤，清空恢复")]
    public void Keyword_FiltersRows_AndClears()
    {
        TestConfigBootstrap.Ensure();
        var observed = RunOnSta(() =>
        {
            var page = new ProFinanceDataSummaryPage();
            var window = new Window
            {
                Width = 1400, Height = 900, ShowActivated = false, Content = page
            };
            window.Show();
            page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

            var total = page.DisplayRowsForTest.Count;
            var sample = page.DisplayRowsForTest.First(r =>
                !string.IsNullOrWhiteSpace(r.ProjectNumber) || !string.IsNullOrWhiteSpace(r.Name));
            var keyword = !string.IsNullOrWhiteSpace(sample.ProjectNumber)
                ? sample.ProjectNumber
                : sample.Name;

            page.ApplyKeywordFilter(keyword);
            var filtered = page.DisplayRowsForTest.ToList();

            page.ApplyKeywordFilter("");
            var restored = page.DisplayRowsForTest.Count;

            window.Close();
            return (total, keyword, filtered, restored,
                    summary: page.SummaryReceiveableForTest);
        });

        Assert.True(observed.total > 0, "库中没有项目数据");
        Assert.NotEmpty(observed.filtered);
        Assert.True(observed.filtered.Count <= observed.total);
        Assert.All(observed.filtered, r =>
            Assert.True(
                (r.ProjectNumber ?? "").Contains(observed.keyword, StringComparison.OrdinalIgnoreCase) ||
                (r.Name ?? "").Contains(observed.keyword, StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(observed.total, observed.restored);
    }

    [Fact(DisplayName = "TC-PROFIN-SEARCH-02 过滤态全选只作用于当前展示行")]
    public void SelectAll_InFilteredView_OnlyWritesDisplayedRows()
    {
        TestConfigBootstrap.Ensure();

        var captured = new List<int>();
        var originalSave = ProFinanceDataSummaryPage.SavePerformanceBatch;
        try
        {
            var observed = RunOnSta(() =>
            {
                var page = new ProFinanceDataSummaryPage();
                var window = new Window
                {
                    Width = 1400, Height = 900, ShowActivated = false, Content = page
                };
                window.Show();
                page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

                var all = page.DisplayRowsForTest.ToList();
                var keyword = FindSmallSubsetKeyword(all);

                page.ApplyKeywordFilter(keyword);
                var displayed = page.DisplayRowsForTest.ToList();

                // 统一初始态为未勾：保证全选覆盖当前展示的全部行，captured 数量可确定。
                foreach (var row in displayed)
                    row.IsPerformance = false;

                ProFinanceDataSummaryPage.SavePerformanceBatch = (ids, value) => captured.AddRange(ids);
                page.SelectAllPerformanceForTest();
                var state = page.SelectAllStateForTest;

                ProFinanceDataSummaryPage.SavePerformanceBatch = originalSave;
                window.Close();

                return (
                    total: all.Count,
                    displayedIds: displayed.Select(r => r.ProjectId).ToList(),
                    displayedCount: displayed.Count,
                    keyword,
                    state);
            });

            Assert.True(observed.total > 0, "库中没有项目数据");
            Assert.False(string.IsNullOrWhiteSpace(observed.keyword), "库中没有可按编号/名称筛出子集的项目");
            Assert.NotEmpty(observed.displayedIds);
            Assert.True(observed.displayedCount < observed.total,
                $"过滤后子集 {observed.displayedCount} 应小于全量 {observed.total}");
            Assert.NotEmpty(captured);
            Assert.Equal(observed.displayedCount, captured.Count);
            Assert.Equal(observed.displayedCount, captured.Distinct().Count());
            Assert.All(captured, id => Assert.Contains(id, observed.displayedIds));
            Assert.True(observed.state == true, "全选后表头三态应为已勾");
        }
        finally
        {
            ProFinanceDataSummaryPage.SavePerformanceBatch = originalSave;
        }
    }

    /// <summary>找一个能筛出真子集且尽量小的关键字（优先只命中 1 行的编号）。</summary>
    private static string FindSmallSubsetKeyword(List<ProFinanceSummaryDisplayRow> all)
    {
        string? best = null;
        var bestCount = int.MaxValue;
        foreach (var candidate in all.Take(50))
        {
            var keyword = !string.IsNullOrWhiteSpace(candidate.ProjectNumber)
                ? candidate.ProjectNumber
                : candidate.Name;
            if (string.IsNullOrWhiteSpace(keyword)) continue;

            var count = all.Count(r =>
                (r.ProjectNumber ?? "").Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                (r.Name ?? "").Contains(keyword, StringComparison.OrdinalIgnoreCase));
            if (count == 0 || count >= all.Count) continue;
            if (count == 1) return keyword;
            if (count < bestCount)
            {
                best = keyword;
                bestCount = count;
            }
        }

        return best ?? throw new InvalidOperationException("库中没有可按编号/名称筛出真子集的项目");
    }

    private static T RunOnSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                result = action();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(TimeSpan.FromSeconds(180)))
            throw new TimeoutException("STA 线程未在 180 秒内完成");
        if (error != null) throw new InvalidOperationException("STA 执行失败", error);
        return result;
    }
}
