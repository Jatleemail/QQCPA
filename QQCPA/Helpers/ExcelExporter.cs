using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.CustomerManagement;

namespace QQCPA.Helpers;

/// <summary>
/// 客户列表导出的单列定义：Key 为稳定字段标识（勾选对话框/测试按它映射），
/// Header 为 xlsx 表头文本，ValueSelector 从查询行取单元格值。
/// </summary>
public sealed class CustomerExportColumn
{
    public CustomerExportColumn(string key, string header, Func<CustomerListRow, object> valueSelector)
    {
        Key = key ?? throw new ArgumentNullException(nameof(key));
        Header = header ?? string.Empty;
        ValueSelector = valueSelector ?? throw new ArgumentNullException(nameof(valueSelector));
    }

    public string Key { get; }

    public string Header { get; }

    public Func<CustomerListRow, object> ValueSelector { get; }
}

/// <summary>
/// EPPlus 列表导出，移植自老系统 CustomerDomainService.ExportCustExcelFile 等。
/// 桌面端无 HttpContext，改为落地 %TEMP%/QQCPA_Export/{guid}.xlsx 并返回路径，
/// 由调用方用默认程序打开。
/// </summary>
public static class ExcelExporter
{
    /// <summary>
    /// 客户列表导出列元数据，顺序 = 原有 9 列顺序：
    /// 名称/服务类型/销售渠道/业务人员/联系人/组织形式/所属行业/状态/创建日期。
    /// 勾选对话框、导出标题/数据行与测试都复用这份定义。
    /// </summary>
    public static IReadOnlyList<CustomerExportColumn> CustomerColumns { get; } = new[]
    {
        new CustomerExportColumn("Name", "名称", r => r.Name),
        new CustomerExportColumn("CustomerType", "服务类型", r => r.CustomerTypeName),
        new CustomerExportColumn("Channel", "销售渠道", r => r.ChannelName),
        new CustomerExportColumn("Sales", "业务人员", r => r.SalesName),
        new CustomerExportColumn("ContactPerson", "联系人", r => r.ConnectionPersonNames),
        new CustomerExportColumn("OrganizationType", "组织形式", r => r.OrganizationTypeName),
        new CustomerExportColumn("Trade", "所属行业", r => r.TradeName),
        new CustomerExportColumn("Status", "状态", r => r.StatusName),
        new CustomerExportColumn("CreateTime", "创建日期", r => r.CreateTime?.ToString("yyyy-MM-dd"))
    };

    /// <summary>
    /// 构造字段勾选对话框所需的选项（默认全选；本任务无锁定必选列）。
    /// </summary>
    public static IReadOnlyList<ExportFieldOption> BuildCustomerFieldOptions()
        => CustomerColumns
            .Select(c => new ExportFieldOption(c.Key, c.Header))
            .ToList();

    /// <summary>
    /// 按勾选字段导出客户列表。标题与数据行均按 <see cref="CustomerColumns"/> 的元数据顺序
    /// 过滤 <paramref name="selectedKeys"/>（传入顺序不影响输出顺序）。
    /// where 为 CombinationFilter.BuildWhere 输出；为空导出全部。
    /// </summary>
    /// <returns>导出文件路径；<paramref name="selectedKeys"/> 为空/null 或无任何已知键时返回 null，不写文件。</returns>
    public static string ExportCustomers(string where, IReadOnlyList<string> selectedKeys)
    {
        if (selectedKeys == null || selectedKeys.Count == 0)
            return null; // 防御：调用方应在弹窗阶段已拦截「全不选」

        var selected = new HashSet<string>(selectedKeys, StringComparer.Ordinal);
        var columns = CustomerColumns.Where(c => selected.Contains(c.Key)).ToList();
        if (columns.Count == 0)
            return null; // 全是未知键，避免产出只有空 sheet 的文件

        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;

        var sql = CustomerListPage.BuildListSql(where);
        var dir = Path.Combine(Path.GetTempPath(), "QQCPA_Export");
        Directory.CreateDirectory(dir);
        var fileName = Guid.NewGuid() + ".xlsx";
        var fullPath = Path.Combine(dir, fileName);

        using var db = new SageLightDbContext();
        var rows = db.CustomerListRows.FromSqlRaw(sql).ToList();

        using var pkg = new ExcelPackage();
        var sheet = pkg.Workbook.Worksheets.Add("客户");

        for (var col = 0; col < columns.Count; col++)
            sheet.Cells[1, col + 1].Value = columns[col].Header;

        for (var i = 0; i < rows.Count; i++)
        {
            var row = i + 2;
            for (var col = 0; col < columns.Count; col++)
                sheet.Cells[row, col + 1].Value = columns[col].ValueSelector(rows[i]);
        }

        pkg.SaveAs(new FileInfo(fullPath));
        return fullPath;
    }
}
