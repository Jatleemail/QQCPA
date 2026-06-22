using System;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Views.CustomerManagement;

namespace QQCPA.Helpers;

/// <summary>
/// EPPlus 列表导出，移植自老系统 CustomerDomainService.ExportCustExcelFile 等。
/// 桌面端无 HttpContext，改为落地 %TEMP%/QQCPA_Export/{guid}.xlsx 并返回路径，
/// 由调用方用默认程序打开。
/// </summary>
public static class ExcelExporter
{
    /// <summary>
    /// 导出客户列表（9 列：名称/服务类型/销售渠道/业务人员/联系人/组织形式/所属行业/状态/创建日期）。
    /// where 为 CombinationFilter.BuildWhere 输出；为空导出全部。
    /// </summary>
    public static string ExportCustomers(string where)
    {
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
        sheet.Cells[1, 1].Value = "名称";
        sheet.Cells[1, 2].Value = "服务类型";
        sheet.Cells[1, 3].Value = "销售渠道";
        sheet.Cells[1, 4].Value = "业务人员";
        sheet.Cells[1, 5].Value = "联系人";
        sheet.Cells[1, 6].Value = "组织形式";
        sheet.Cells[1, 7].Value = "所属行业";
        sheet.Cells[1, 8].Value = "状态";
        sheet.Cells[1, 9].Value = "创建日期";

        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            var row = i + 2;
            sheet.Cells[row, 1].Value = r.Name;
            sheet.Cells[row, 2].Value = r.CustomerTypeName;
            sheet.Cells[row, 3].Value = r.ChannelName;
            sheet.Cells[row, 4].Value = r.SalesName;
            sheet.Cells[row, 5].Value = r.ConnectionPersonNames;
            sheet.Cells[row, 6].Value = r.OrganizationTypeName;
            sheet.Cells[row, 7].Value = r.TradeName;
            sheet.Cells[row, 8].Value = r.StatusName;
            sheet.Cells[row, 9].Value = r.CreateTime?.ToString("yyyy-MM-dd");
        }
        pkg.SaveAs(new FileInfo(fullPath));
        return fullPath;
    }
}
