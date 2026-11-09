using System;
using System.Linq;
using System.Threading;
using System.Windows.Threading;
using QQCPA.Services;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class PerformanceBatchLogWindowTests
{
    [Fact(DisplayName = "TC-PBATCH-UI-02 日志窗口加载批次与明细")]
    public void Window_LoadsBatchesAndDetails()
    {
        TestConfigBootstrap.Ensure();
        var batches = PerformanceBatchService.LoadBatches();
        var expectedDetails = batches.Count == 0
            ? 0
            : PerformanceBatchService.LoadDetails(batches[0].BatchId).Count;

        var observed = RunOnSta(() =>
        {
            var window = new PerformanceBatchLogWindow();
            var batchCount = window.BatchItemsForTest?.Cast<object>().Count() ?? 0;
            var detailCount = window.DetailItemsForTest?.Cast<object>().Count() ?? 0;
            window.Close();
            return (batchCount, detailCount);
        });

        Assert.Equal(batches.Count, observed.batchCount);
        Assert.Equal(expectedDetails, observed.detailCount);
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
