using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Threading;
using DevExpress.Xpf.Grid;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Views.SystemManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// DX 导出通道（Task 5）的纯逻辑部分，不真导出文件：
/// · 勾选清单只含 Header 非空的列（图标/操作等无表头列不进对话框）；
/// · 未勾选列在 chooseFilePath 回调期间被隐藏，无论回调取消保存还是抛异常，
///   finally 都必须把所有列还原到导出前的 Visible 值。
/// 通过 helper 的「选择器」可选参数注入勾选结果，避免在测试里弹模态对话框。
/// </summary>
public class GridExportHelperTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(60);

    [Fact(DisplayName = "TC-GRIDEXP-01 取消保存对话框：未勾选列在回调期间隐藏，finally 后全部还原")]
    public void CancelSave_RestoresColumns()
    {
        var state = RunOnSta(() =>
        {
            var (view, columns) = CreateView(
                ("No", "编号"), ("Name", "名称"), ("Amount", "金额"));

            var offered = new List<ExportFieldOption>();
            var hiddenDuringCallback = false;

            var result = GridExportHelper.ExportWithFieldSelection(
                view,
                "选择导出字段",
                () =>
                {
                    hiddenDuringCallback = !columns[2].Visible;
                    return null; // 用户取消保存对话框
                },
                options =>
                {
                    offered.AddRange(options);
                    return new[] { "0", "1" }; // 第 3 列未勾选
                });

            return (result, offered, hiddenDuringCallback,
                column0Visible: columns[0].Visible,
                column1Visible: columns[1].Visible,
                column2Visible: columns[2].Visible);
        });

        Assert.False(state.result, "取消保存对话框应返回 false");
        Assert.Equal(3, state.offered.Count);
        Assert.Equal("编号", state.offered[0].Header);
        Assert.Equal("名称", state.offered[1].Header);
        Assert.Equal("金额", state.offered[2].Header);
        Assert.True(state.hiddenDuringCallback, "未勾选列应在 chooseFilePath 回调期间被隐藏");
        Assert.True(state.column0Visible);
        Assert.True(state.column1Visible);
        Assert.True(state.column2Visible, "finally 必须还原未勾选列导出前的可见性");
    }

    [Fact(DisplayName = "TC-GRIDEXP-02 导出回调抛异常：列仍被还原且异常向上抛")]
    public void CallbackThrows_RestoresColumns()
    {
        var state = RunOnSta(() =>
        {
            var (view, columns) = CreateView(
                ("No", "编号"), ("Name", "名称"), ("Amount", "金额"));

            var hiddenDuringCallback = false;
            var error = string.Empty;

            try
            {
                GridExportHelper.ExportWithFieldSelection(
                    view,
                    "选择导出字段",
                    () =>
                    {
                        hiddenDuringCallback = !columns[2].Visible;
                        throw new InvalidOperationException("boom");
                    },
                    _ => new[] { "0", "1" });
            }
            catch (InvalidOperationException ex)
            {
                error = ex.Message;
            }

            return (error, hiddenDuringCallback,
                column0Visible: columns[0].Visible,
                column1Visible: columns[1].Visible,
                column2Visible: columns[2].Visible);
        });

        Assert.Equal("boom", state.error);
        Assert.True(state.hiddenDuringCallback, "异常路径下未勾选列也应先被隐藏");
        Assert.True(state.column0Visible);
        Assert.True(state.column1Visible);
        Assert.True(state.column2Visible, "导出抛异常时 finally 必须还原列可见性");
    }

    [Fact(DisplayName = "TC-GRIDEXP-03 字段勾选对话框取消：返回 false，不改列可见性、不调用保存框")]
    public void FieldSelectionCancelled_DoesNotTouchColumns()
    {
        var state = RunOnSta(() =>
        {
            var (view, columns) = CreateView(
                ("No", "编号"), ("Name", "名称"));

            var chooseCalled = false;
            var result = GridExportHelper.ExportWithFieldSelection(
                view,
                "选择导出字段",
                () => { chooseCalled = true; return "never.xlsx"; },
                _ => null); // 模拟弹窗点取消

            return (result, chooseCalled,
                column0Visible: columns[0].Visible,
                column1Visible: columns[1].Visible);
        });

        Assert.False(state.result);
        Assert.False(state.chooseCalled, "字段勾选被取消时不应弹保存对话框");
        Assert.True(state.column0Visible);
        Assert.True(state.column1Visible);
    }

    [Fact(DisplayName = "TC-GRIDEXP-06 全不选（零字段）：按取消处理，不导出、不改列")]
    public void EmptySelection_IsTreatedAsCancel()
    {
        var state = RunOnSta(() =>
        {
            var (view, columns) = CreateView(
                ("No", "编号"), ("Name", "名称"));

            var chooseCalled = false;
            var result = GridExportHelper.ExportWithFieldSelection(
                view,
                "选择导出字段",
                () => { chooseCalled = true; return "never.xlsx"; },
                _ => Array.Empty<string>()); // 模拟「全不选」后确定

            return (result, chooseCalled,
                column0Visible: columns[0].Visible,
                column1Visible: columns[1].Visible);
        });

        Assert.False(state.result, "零字段应按取消处理返回 false");
        Assert.False(state.chooseCalled, "零字段时不应弹保存对话框/导出");
        Assert.True(state.column0Visible);
        Assert.True(state.column1Visible);
    }

    [Fact(DisplayName = "TC-GRIDEXP-05 页面真实 Grid：gridControl.View 能给出勾选列清单")]
    public void LogPage_View_ExposesColumns()
    {
        var headers = RunOnSta(() =>
        {
            var page = new LogPage();
            var grid = (GridControl?)page.FindName("gridControl")
                       ?? throw new InvalidOperationException("找不到 gridControl");
            var view = (TableView?)grid.View
                       ?? throw new InvalidOperationException("gridControl.View 不是 TableView");

            var captured = new List<ExportFieldOption>();
            GridExportHelper.ExportWithFieldSelection(
                view,
                "选择导出字段",
                () => null,
                options =>
                {
                    captured.AddRange(options);
                    return options.Select(o => o.Key).ToList();
                });

            return captured.Select(o => o.Header).ToList();
        });

        Assert.Equal(7, headers.Count);
        Assert.Contains("日志ID", headers);
        Assert.Contains("记录时间", headers);
    }

    [Fact(DisplayName = "TC-GRIDEXP-04 勾选清单排除无表头列")]
    public void Options_ExcludeHeaderlessColumns()
    {
        var headers = RunOnSta(() =>
        {
            // 第 2 列模拟行内图标/操作列（无 Header），不应出现在勾选清单。
            var (view, _) = CreateView(
                ("No", "编号"), ("", ""), ("Amount", "金额"));

            var captured = new List<ExportFieldOption>();
            GridExportHelper.ExportWithFieldSelection(
                view,
                "选择导出字段",
                () => null,
                options =>
                {
                    captured.AddRange(options);
                    return options.Select(o => o.Key).ToList();
                });

            return captured.Select(o => o.Header).ToList();
        });

        Assert.Equal(new[] { "编号", "金额" }, headers);
    }

    private static (TableView View, GridColumn[] Columns) CreateView(
        params (string FieldName, string Header)[] definitions)
    {
        // TableView.Columns 在 DX 是非公开成员；列挂在 GridControl.Columns 上，
        // helper 经 view.Grid 取同一集合。这里按真实页面结构（GridControl + View）构造。
        var grid = new GridControl();
        var view = new TableView();
        grid.View = view;

        var columns = new GridColumn[definitions.Length];
        for (var i = 0; i < definitions.Length; i++)
        {
            var column = new GridColumn
            {
                FieldName = definitions[i].FieldName,
                Header = definitions[i].Header
            };
            columns[i] = column;
            grid.Columns.Add(column);
        }

        return (view, columns);
    }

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
        if (error is not null) throw new InvalidOperationException("STA 执行失败", error);
        return result;
    }
}
