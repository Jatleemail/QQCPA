using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Threading;
using QQCPA.Controls;
using QQCPA.Models;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 通用导出字段勾选对话框（Task 4）。后续 6 个导出改造任务都消费它，接口保持：
/// ExportFieldOption{Key,Header,IsRequired} + ExportFieldSelectionWindow(options, title)
/// .GetSelectedKeys()（顺序 = 传入顺序）。这里不 ShowDialog，直接构造实例操作公开成员断言纯逻辑。
/// </summary>
public class ExportFieldSelectionTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(60);

    [Fact(DisplayName = "TC-EXPFIELD-01 默认全部勾选，标题可传默认值")]
    public void Default_AllFieldsSelected()
    {
        var keys = RunOnSta(() =>
        {
            var window = new ExportFieldSelectionWindow(Options(
                ("no", "编号", false),
                ("name", "名称", true),
                ("date", "日期", false)));

            Assert.Equal("选择导出字段", window.Title);
            return window.GetSelectedKeys();
        });

        Assert.Equal(new[] { "no", "name", "date" }, keys);
    }

    [Fact(DisplayName = "TC-EXPFIELD-02 IsRequired 字段不可取消（全不选/单点取消均无效）")]
    public void Required_CannotBeUnchecked()
    {
        var result = RunOnSta(() =>
        {
            var window = new ExportFieldSelectionWindow(Options(
                ("no", "编号", false),
                ("name", "名称", true)), "自定义标题");

            Assert.Equal("自定义标题", window.Title);

            window.ClearAll();
            var afterClearAll = window.GetSelectedKeys();

            var singleUncheckApplied = window.SetChecked("name", false);
            var afterSingleUncheck = window.GetSelectedKeys();

            return (afterClearAll, singleUncheckApplied, afterSingleUncheck);
        });

        Assert.Equal(new[] { "name" }, result.afterClearAll);
        Assert.False(result.singleUncheckApplied);
        Assert.Equal(new[] { "name" }, result.afterSingleUncheck);
    }

    [Fact(DisplayName = "TC-EXPFIELD-03 GetSelectedKeys 保持传入顺序，只返回勾选项")]
    public void SelectedKeys_KeepInputOrder()
    {
        var keys = RunOnSta(() =>
        {
            var window = new ExportFieldSelectionWindow(Options(
                ("third", "丙", false),
                ("first", "甲", false),
                ("second", "乙", false)));

            Assert.True(window.SetChecked("second", false));
            return window.GetSelectedKeys();
        });

        Assert.Equal(new[] { "third", "first" }, keys);
    }

    [Fact(DisplayName = "TC-EXPFIELD-04 全不选后普通项全部取消、IsRequired 仍勾选；全选可恢复")]
    public void ClearAll_KeepsRequired_ThenSelectAllRestores()
    {
        var result = RunOnSta(() =>
        {
            var window = new ExportFieldSelectionWindow(Options(
                ("a", "甲", false),
                ("required", "必选", true),
                ("b", "乙", false)));

            window.ClearAll();
            var afterClearAll = window.GetSelectedKeys();

            window.SelectAll();
            var afterSelectAll = window.GetSelectedKeys();

            return (afterClearAll, afterSelectAll);
        });

        Assert.Equal(new[] { "required" }, result.afterClearAll);
        Assert.Equal(new[] { "a", "required", "b" }, result.afterSelectAll);
    }

    private static List<ExportFieldOption> Options(
        params (string Key, string Header, bool IsRequired)[] options)
        => options
            .Select(o => new ExportFieldOption(o.Key, o.Header, o.IsRequired))
            .ToList();

    private static T RunOnSta<T>(Func<T> action)
    {
        Exception? error = null;
        T result = default!;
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
        if (!done.Wait(StaTimeout))
            throw new TimeoutException($"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成");
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }
}
