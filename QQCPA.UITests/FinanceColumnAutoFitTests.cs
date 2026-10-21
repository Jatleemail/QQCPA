using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using DevExpress.Xpf.Grid;
using QQCPA.Helpers;
using QQCPA.Views.FinanceManagement;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 财务汇总页列宽自适应回归：
/// · 项目财务总表「项目编号」「项目名称」需按最长内容撑开（默认 130/150 会截断名称）；
/// · 合同财务总表「合同编号」需容下「客户[年度][未分配编号]」与长编号（默认 220 不足）。
/// 数据来自真实库，故断言下限取明显大于默认值的量级。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class FinanceColumnAutoFitTests
{
    private readonly ITestOutputHelper _out;

    public FinanceColumnAutoFitTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-FIT-01 项目财务总表：项目编号/项目名称列按内容自适应")]
    public void TC_FIT_01_ProjectColumns_AutoFit()
    {
        TestConfigBootstrap.Ensure();

        var (numberWidth, nameWidth) = RunOnSta(() =>
        {
            var page = new ProFinanceDataSummaryPage();
            var window = NewWindow(page);
            try
            {
                var grid = (GridControl)page.FindName("gridControl");
                return (grid.Columns["ProjectNumber"].ActualWidth,
                        grid.Columns["Name"].ActualWidth);
            }
            finally { window.Close(); }
        });

        _out.WriteLine($"项目编号列宽={numberWidth:0.#}；项目名称列宽={nameWidth:0.#}");
        Assert.True(numberWidth > 180,
            $"项目编号列宽 {numberWidth:0.#}，未按最长编号自适应（默认 130）");
        Assert.True(nameWidth > 400,
            $"项目名称列宽 {nameWidth:0.#}，未按最长名称自适应（默认 150）");
    }

    [Fact(DisplayName = "TC-FIT-02 合同财务总表：合同编号列按内容自适应")]
    public void TC_FIT_02_ContractNumberColumn_AutoFit()
    {
        TestConfigBootstrap.Ensure();

        var width = RunOnSta(() =>
        {
            var page = new ContractFinanceDataSummaryPage();
            var window = NewWindow(page);
            try
            {
                var grid = (GridControl)page.FindName("gridControl");
                return grid.Columns["DisplayNumber"].ActualWidth;
            }
            finally { window.Close(); }
        });

        _out.WriteLine($"合同编号列宽={width:0.#}");
        Assert.True(width > 300,
            $"合同编号列宽 {width:0.#}，未按最长编号/未分配回退串自适应（默认 220）");
    }

    [Fact(DisplayName = "TC-FIT-03 宽字符串的列宽随字符数增长，不会按表头截断")]
    public void TC_FIT_03_ComputeWidth_GrowsWithWideChars()
    {
        var (shortWidth, longWidth) = RunOnSta(() =>
            (GridColumnWidthFitter.ComputeWidth(new[] { "项目" }, "编号"),
             GridColumnWidthFitter.ComputeWidth(new[] { new string('项', 40) }, "编号")));

        _out.WriteLine($"2 个汉字={shortWidth:0.#}；40 个汉字={longWidth:0.#}");
        Assert.True(longWidth > shortWidth * 4,
            $"宽字符串未按字符数增长：短={shortWidth:0.#}，长={longWidth:0.#}");
        Assert.True(longWidth >= 40 * 12,
            $"40 个汉字的列宽 {longWidth:0.#} 小于字体宽度下限");
    }

    private static Window NewWindow(FrameworkElement page)
    {
        var window = new Window
        {
            Width = 1600, Height = 900, ShowActivated = false, Content = page
        };
        window.Show();
        page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        return window;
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
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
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
