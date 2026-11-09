using System;
using System.Collections;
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
