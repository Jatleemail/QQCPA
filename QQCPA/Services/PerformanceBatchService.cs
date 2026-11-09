using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Views.FinanceManagement;

namespace QQCPA.Services;

/// <summary>
/// 项目财务总表的绩效导出/导入与批处理日志。
/// 所有方法不依赖 UI，测试直接传临时文件路径。
/// </summary>
public static class PerformanceBatchService
{
    /// <summary>批处理日志权限模块码（Sys_Module 004001002）。</summary>
    public const string ModuleCode = "004001002";

    public const string PerformanceHeader = "绩效";
    public const string ProjectIdHeader = "项目ID（勿修改）";

    /// <summary>权限判定（纯函数，便于直测）。未登录放行，其余看超管或模块权限。</summary>
    public static bool CanUse(bool isLoggedIn, bool isSuperUser, bool hasPermission)
        => !isLoggedIn || isSuperUser || hasPermission;

    public static bool CanUse(SageLightDbContext db)
        => CanUse(Session.IsLoggedIn, ProjectFilePermission.IsSuperUser(db),
                  Session.HasPermission(ModuleCode));

    /// <summary>导出全部展示字段；绩效列写「是/否」并带下拉校验，最后一列为项目ID。</summary>
    public static void Export(IReadOnlyList<ProFinanceSummaryDisplayRow> rows, string path)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;

        using var pkg = new ExcelPackage();
        var sheet = pkg.Workbook.Worksheets.Add("项目财务绩效");

        var headers = new[]
        {
            PerformanceHeader, "项目编号", "项目名称",
            "应收金额", "已收金额", "未收金额", "收款结算",
            "应付金额", "已付金额", "未付金额", "付款结算", "利润",
            ProjectIdHeader
        };
        for (var c = 0; c < headers.Length; c++)
            sheet.Cells[1, c + 1].Value = headers[c];

        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            var row = i + 2;
            sheet.Cells[row, 1].Value = r.IsPerformance ? "是" : "否";
            sheet.Cells[row, 2].Value = r.ProjectNumber;
            sheet.Cells[row, 3].Value = r.Name;
            sheet.Cells[row, 4].Value = r.AccountReceiveable;
            sheet.Cells[row, 5].Value = r.HasAmount;
            sheet.Cells[row, 6].Value = r.NotHasAmount;
            sheet.Cells[row, 7].Value = r.RecivedBalanceAmount;
            sheet.Cells[row, 8].Value = r.Payable;
            sheet.Cells[row, 9].Value = r.HasPayable;
            sheet.Cells[row, 10].Value = r.NotPayable;
            sheet.Cells[row, 11].Value = r.PayableBalanceAmount;
            sheet.Cells[row, 12].Value = r.Profit;
            sheet.Cells[row, 13].Value = r.ProjectId;
        }

        var lastRow = Math.Max(rows.Count + 1, 2);
        sheet.Cells[2, 4, lastRow, 12].Style.Numberformat.Format = "#,##0.00";

        var headerRange = sheet.Cells[1, 1, 1, headers.Length];
        headerRange.Style.Font.Bold = true;
        headerRange.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
        headerRange.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.LightGray);
        if (rows.Count > 0)
        {
            var validation = sheet.DataValidations.AddListValidation($"A2:A{rows.Count + 1}");
            validation.Formula.Values.Add("是");
            validation.Formula.Values.Add("否");
            validation.ShowErrorMessage = true;
            validation.ErrorTitle = "绩效";
            validation.Error = "请选择 是 或 否";
        }
        sheet.View.FreezePanes(2, 1);
        // 只按前 200 行估宽：2 万行全量 AutoFit 会变成秒级操作。
        var fitRows = Math.Min(rows.Count + 1, 200);
        sheet.Cells[1, 1, fitRows, headers.Length].AutoFitColumns(10, 40);

        pkg.SaveAs(new FileInfo(path));
    }
}
