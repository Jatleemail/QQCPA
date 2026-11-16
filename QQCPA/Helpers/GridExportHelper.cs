using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using DevExpress.Xpf.Grid;
using QQCPA.Controls;
using QQCPA.Models;
using QQCPA.Views.KnowledgeManagement;

namespace QQCPA.Helpers;

/// <summary>
/// DX Grid 通用导出通道：先弹「选择导出字段」对话框，导出时临时隐藏未勾选列，
/// 导出结束（含取消保存与异常）后由 finally 还原所有列的 Visible。
///
/// 用法：
/// <code>
/// if (!GridExportHelper.ExportWithFieldSelection(gridView, "选择导出字段", ChoosePath))
///     return;
/// MessageBox.Show("导出成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
/// </code>
/// </summary>
public static class GridExportHelper
{
    /// <summary>
    /// 弹字段勾选 → 临时隐藏未勾选列 → 导出 xlsx → 还原列可见性。
    /// </summary>
    /// <param name="view">被导出的 TableView（须已挂接在 GridControl 上）。</param>
    /// <param name="title">字段勾选对话框标题。</param>
    /// <param name="chooseFilePath">弹保存对话框并返回路径；返回 null 表示用户取消保存。</param>
    /// <returns>true 表示实际执行了导出；false 表示字段勾选或保存对话框被取消。</returns>
    public static bool ExportWithFieldSelection(
        TableView view,
        string title,
        Func<string?> chooseFilePath)
        => ExportWithFieldSelection(view, title, chooseFilePath, null);

    /// <summary>
    /// 带选择器注入的重载：<paramref name="selectFields"/> 非 null 时替代弹窗，
    /// 返回 null 表示「用户取消」。供测试与自动化复用同一套「隐藏 → 导出 → 还原」逻辑，
    /// 避免测试里弹模态对话框（本仓无 InternalsVisibleTo，故公开）。
    /// </summary>
    public static bool ExportWithFieldSelection(
        TableView view,
        string title,
        Func<string?> chooseFilePath,
        Func<IReadOnlyList<ExportFieldOption>, IReadOnlyList<string>?>? selectFields)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(chooseFilePath);

        var grid = view.Grid
                   ?? throw new InvalidOperationException(
                       "TableView 未挂接到 GridControl，无法取得列清单");
        if (grid.Columns == null)
            throw new InvalidOperationException("GridControl 没有列集合");

        // 参与勾选的列：有表头的列。无表头的列是行内图标/操作列（选择器与指示器列
        // 由 GridControl 另行渲染，不在 Columns 里），导出它们没有业务意义。
        var columns = grid.Columns
            .Where(c => !string.IsNullOrWhiteSpace(HeaderText(c)))
            .ToList();

        // Key 用列下标：既稳定又能直接映射回 GridColumn（FieldName 可为空、也可能重复）。
        var options = columns
            .Select((column, index) => new ExportFieldOption(
                index.ToString(), HeaderText(column)))
            .ToList();

        var selectedKeys = selectFields != null
            ? selectFields(options)
            : ShowSelectionDialog(options, title);
        if (selectedKeys == null)
            return false; // 用户在字段勾选对话框点了取消

        // 全不选等价于取消：不导出只有空数据列的表格。
        if (selectedKeys.Count == 0)
        {
            if (selectFields == null) // 注入选择器仅测试/自动化用，不弹提示框
                MessageBox.Show("至少选择一个字段", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }

        var selected = new HashSet<string>(selectedKeys, StringComparer.Ordinal);

        // 先记录原值：取消保存与导出异常两条路径都由 finally 还原到这里。
        var original = columns
            .Select(column => (Column: column, Visible: column.Visible))
            .ToList();

        try
        {
            for (var i = 0; i < columns.Count; i++)
                columns[i].Visible = original[i].Visible && selected.Contains(i.ToString());

            var path = chooseFilePath();
            if (path == null)
                return false; // 用户在保存对话框点了取消

            view.ExportToXlsx(path);
            return true;
        }
        finally
        {
            foreach (var entry in original)
                entry.Column.Visible = entry.Visible;
        }
    }

    private static IReadOnlyList<string>? ShowSelectionDialog(
        IReadOnlyList<ExportFieldOption> options,
        string title)
    {
        var window = new ExportFieldSelectionWindow(options, title);

        // Owner 不能认 Application.MainWindow：本应用它是登录后已关闭的 LoginWindow，
        // 传它会抛「无法将 Owner 属性设置为之前未显示的 Window」。复用 ProgressDialog 的挑法。
        window.Owner = ProgressDialog.PickOwnerWindow(
            Application.Current?.Windows?.OfType<Window>() ?? Enumerable.Empty<Window>());

        return window.ShowDialog() == true ? window.GetSelectedKeys() : null;
    }

    private static string HeaderText(GridColumn column)
        => (column.Header?.ToString() ?? string.Empty).Trim();
}
