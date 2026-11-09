using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class FinanceSummaryToolsTests
{
    [Fact(DisplayName = "TC-PBATCH-UI-01 项目 tab 启用，合同 tab 禁用；管理员可见批处理按钮")]
    public void ToolbarButtons_FollowSelectedTab()
    {
        TestConfigBootstrap.Ensure();
        BackendSession.LoginAsTestUser();

        var observed = RunOnSta(() =>
        {
            var page = new FinanceSummaryPage();
            // 必须真正挂进窗口：TabItem 的 IsSelected 联动依赖 TabControl 生成容器。
            var window = new Window
            {
                Width = 1200, Height = 800, ShowActivated = false, Content = page
            };
            window.Show();
            page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            page.UpdateProjectToolsState();

            var initial = (export: page.PerformanceExportButtonForTest.IsEnabled,
                           importEnabled: page.PerformanceImportButtonForTest.IsEnabled,
                           importVisible: page.PerformanceImportButtonForTest.IsVisible,
                           logVisible: page.PerformanceLogButtonForTest.IsVisible);

            page.ContractTabForTest.IsSelected = true;
            page.UpdateProjectToolsState();
            var onContract = (export: page.PerformanceExportButtonForTest.IsEnabled,
                              import: page.PerformanceImportButtonForTest.IsEnabled,
                              log: page.PerformanceLogButtonForTest.IsEnabled);

            page.ProjectTabForTest.IsSelected = true;
            page.UpdateProjectToolsState();
            var back = (export: page.PerformanceExportButtonForTest.IsEnabled,
                        import: page.PerformanceImportButtonForTest.IsEnabled);

            window.Close();
            return (initial, onContract, back);
        });

        Assert.True(observed.initial.export);
        Assert.True(observed.initial.importVisible);
        Assert.True(observed.initial.logVisible);
        Assert.True(observed.initial.importEnabled);

        Assert.False(observed.onContract.export);
        Assert.False(observed.onContract.import);
        Assert.False(observed.onContract.log);

        Assert.True(observed.back.export);
        Assert.True(observed.back.import);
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
