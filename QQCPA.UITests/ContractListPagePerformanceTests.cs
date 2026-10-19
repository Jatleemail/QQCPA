using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Threading;
using QQCPA.Helpers;
using QQCPA.Views.CustomerManagement;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// ContractListPage 首次加载性能回归：
/// 1) 筛选下拉初始化不得触发多次 ReloadData（修复前 3 次重复全量查询，约 10 秒）。
/// 2) 默认排序必须按主键，SQL Server 只计算当前页的合同编号（修复前 3 秒，修复后约 0.1 秒）。
/// </summary>
[Collection("QQCPA App")]
public sealed class ContractListPagePerformanceTests
{
    private readonly ITestOutputHelper _out;

    public ContractListPagePerformanceTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "PERF-CONTRACT-LIST-01 首次加载 < 5 秒")]
    public void First_Load_Under_Five_Seconds()
    {
        BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.ContractModuleId;

        var result = RunOnSta(() =>
        {
            // 预热 DevExpress 控件程序集，避免首实例的 JIT/程序集加载污染测量
            _ = new ContractListPage();

            var total = Stopwatch.StartNew();
            var page = new ContractListPage();
            var constructMs = total.ElapsedMilliseconds;

            var type = typeof(ContractListPage);
            const System.Reflection.BindingFlags flags =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            type.GetMethod("InitializeFilters", flags)!.Invoke(page, null);
            var filtersMs = total.ElapsedMilliseconds;

            type.GetMethod("InitializeServerMode", flags)!.Invoke(page, null);
            var serverMs = total.ElapsedMilliseconds;

            page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            var idleMs = total.ElapsedMilliseconds;

            return (constructMs, filtersMs, serverMs, idleMs);
        });

        _out.WriteLine($"预热后：构造={result.constructMs}ms；Filters 累计={result.filtersMs}ms；" +
                       $"ServerMode 累计={result.serverMs}ms；Idle 累计={result.idleMs}ms");

        Assert.True(result.filtersMs - result.constructMs < 1000,
            $"筛选器初始化耗时 {result.filtersMs - result.constructMs}ms，疑似重复触发了 ReloadData");
        Assert.True(result.serverMs - result.filtersMs < 1000,
            $"首屏取数耗时 {result.serverMs - result.filtersMs}ms，疑似默认排序未走主键");
        Assert.True(result.idleMs < 5000,
            $"ContractListPage 首次加载 {result.idleMs}ms，超过 5 秒目标");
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

        if (!done.Wait(TimeSpan.FromSeconds(120)))
            throw new TimeoutException("STA 线程未在 120 秒内完成");
        if (error != null)
            throw new InvalidOperationException("STA 线程执行失败：" + error.Message, error);
        return result;
    }
}
