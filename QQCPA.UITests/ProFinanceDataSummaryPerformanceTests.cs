using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Threading;
using QQCPA.Data;
using QQCPA.Views.FinanceManagement;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 项目财务总表首次加载性能：分阶段计时（构造 / 筛选器 / 取数 / 绑定+渲染），
/// 用于定位 20 秒加载的耗时点并防止回归。
/// </summary>
[Collection("QQCPA App")]
public sealed class ProFinanceDataSummaryPerformanceTests
{
    private readonly ITestOutputHelper _out;

    public ProFinanceDataSummaryPerformanceTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "PERF-PRO-FIN-01 项目财务总表首次加载 < 3 秒")]
    public void First_Load_Under_Three_Seconds()
    {
        TestConfigBootstrap.Ensure();

        var result = RunOnSta(() =>
        {
            // 预热 DevExpress 控件程序集与 JIT，避免首实例开销污染测量
            _ = new ProFinanceDataSummaryPage();

            var total = Stopwatch.StartNew();
            var page = new ProFinanceDataSummaryPage();
            var constructMs = total.ElapsedMilliseconds;

            // 挂进真实窗口并显示：TabControl 里的页面就是这样触发 Loaded
            // （InitializeFilters + LoadData + 网格绑定渲染）。
            var window = new System.Windows.Window
            {
                Width = 1400, Height = 900, ShowActivated = false, Content = page
            };
            window.Show();
            var shownMs = total.ElapsedMilliseconds;

            page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            var idleMs = total.ElapsedMilliseconds;
            window.Close();

            return (constructMs, shownMs, idleMs);
        });

        _out.WriteLine($"预热后：构造={result.constructMs}ms；" +
                       $"Show(含 Loaded 取数)=累计 {result.shownMs}ms（{result.shownMs - result.constructMs}ms）；" +
                       $"Idle 累计={result.idleMs}ms（{result.idleMs - result.shownMs}ms）");

        Assert.True(result.idleMs < 3000,
            $"ProFinanceDataSummaryPage 首次加载 {result.idleMs}ms，超过 3 秒目标");
    }

    [Fact(DisplayName = "PERF-PRO-FIN-02 打印加载 SQL 与分层耗时")]
    public void Dump_Sql_And_Query_Timing()
    {
        TestConfigBootstrap.Ensure();

        using var db = new SageLightDbContext();

        _out.WriteLine("=== SQL ===");
        _out.WriteLine(ProFinanceDataSummaryPage.BaseSql);

        var cold = Stopwatch.StartNew();
        var rows = ProFinanceDataSummaryPage.QuerySummary(db);
        cold.Stop();
        _out.WriteLine($"冷/首次查询：{cold.ElapsedMilliseconds}ms，行数={rows.Count}");

        var warm = Stopwatch.StartNew();
        var rows2 = ProFinanceDataSummaryPage.QuerySummary(db);
        warm.Stop();
        _out.WriteLine($"第二次查询：{warm.ElapsedMilliseconds}ms，行数={rows2.Count}");
    }

    [Fact(DisplayName = "PERF-PROBE-03 第二次打开与合同财务页对比")]
    public void Probe_Second_Open_And_Contract_Page()
    {
        TestConfigBootstrap.Ensure();

        var result = RunOnSta(() =>
        {
            _ = new ProFinanceDataSummaryPage();
            var pro1 = TimeShow(new ProFinanceDataSummaryPage());
            var pro2 = TimeShow(new ProFinanceDataSummaryPage());
            var contract = TimeShow(new ContractFinanceDataSummaryPage());
            return (pro1, pro2, contract);
        });

        _out.WriteLine($"项目财务总表 第一次显示={result.pro1}ms；第二次显示={result.pro2}ms；" +
                       $"合同财务总表 显示={result.contract}ms");

        static long TimeShow(System.Windows.FrameworkElement page)
        {
            var sw = Stopwatch.StartNew();
            var window = new System.Windows.Window
            {
                Width = 1400, Height = 900, ShowActivated = false, Content = page
            };
            window.Show();
            page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            var ms = sw.ElapsedMilliseconds;
            window.Close();
            return ms;
        }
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
                var dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(dispatcher));
                result = action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                done.Set();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();

        if (!done.Wait(TimeSpan.FromSeconds(180)))
            throw new TimeoutException("STA 线程未在 180 秒内完成");
        if (error != null)
            throw new InvalidOperationException("STA 线程执行失败：" + error.Message, error);
        return result;
    }
}
