using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Models;

namespace QQCPA.Services;

public sealed record RealCollectionImportProgress(int Done, int Total, string Current = "");

public sealed class RealCollectionImportPreview
{
    public List<RealCollectionImportGroup> Groups { get; init; } = new();
    public List<string> FileErrors { get; init; } = new();
    public int ImportableCount => Groups.Count(g => g.CanImport);
}

public sealed class RealCollectionImportGroup
{
    public int SourceRowNo { get; init; }
    public string Identifier { get; init; } = "";
    public string Title { get; init; } = "";
    public decimal? Amount { get; init; }
    public DateTime? RealCollectionDate { get; init; }
    public byte? InstitutionId { get; init; }
    public int? AccountId { get; init; }
    public string SerialNumber { get; init; } = "";
    public string Description { get; init; } = "";
    public int DetailCount { get; init; }
    public decimal DetailAmount { get; init; }
    public List<RealCollectionImportDetail> Details { get; init; } = new();
    public bool CanImport { get; set; }
    public string Message { get; set; } = "";
}

public sealed class RealCollectionImportDetail
{
    public int SourceRowNo { get; init; }
    public int ProjectId { get; init; }
    public decimal Amount { get; init; }
    public DateTime? BeginTime { get; init; }
    public DateTime? EndTime { get; init; }
    public string Description { get; init; } = "";
}

public sealed class RealCollectionImportResult
{
    public List<RealCollectionImportResultRow> Rows { get; init; } = new();
    public int Total => Rows.Count;
    public int Success => Rows.Count(r => r.IsSuccess);
    public int Fail => Total - Success;
}

public sealed class RealCollectionImportResultRow
{
    public string Identifier { get; init; } = "";
    public string Title { get; init; } = "";
    public decimal? Amount { get; init; }
    public int DetailCount { get; init; }
    public decimal DetailAmount { get; init; }
    public int? RealCollectionId { get; init; }
    public bool IsSuccess { get; init; }
    public string Message { get; init; } = "";
}

public static class RealCollectionImportService
{
    public const string RealSheetName = "实收信息";
    public const string DetailSheetName = "已收信息";
    public const string ProjectSheetName = "项目参考";
    public const string AccountSheetName = "机构账户参考";

    public static void CreateTemplate(string path, SageLightDbContext? db = null)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        var owned = db == null;
        db ??= new SageLightDbContext();
        try
        {
            using var pkg = new ExcelPackage();

            var real = pkg.Workbook.Worksheets.Add(RealSheetName);
            var realHeaders = new[]
            {
                "实收单标识", "实收内容", "实收金额", "收款日期",
                "收款机构ID", "收款账户ID", "流水号", "说明"
            };
            WriteHeaders(real, realHeaders);
            real.Cells[2, 1].Value = "示例-A001";
            real.Cells[2, 2].Value = "示例实收款项";
            real.Cells[2, 3].Value = 10000m;
            real.Cells[2, 4].Value = DateTime.Today;
            real.Cells[2, 8].Value = "示例，导入前请替换或删除";
            StyleExampleRow(real, 2, realHeaders.Length);
            real.Cells[1, 1].AddComment("文件内唯一，仅用于关联两个 sheet，不会写入数据库", "QQCPA");
            real.Cells[1, 5].AddComment("填写 Sys_Institution 的机构ID，可留空", "QQCPA");
            real.Cells[1, 6].AddComment("填写 BankAccount 的账户ID，可留空", "QQCPA");
            real.View.FreezePanes(2, 1);
            real.Cells[1, 1, 2, realHeaders.Length].AutoFitColumns(10, 40);

            var detail = pkg.Workbook.Worksheets.Add(DetailSheetName);
            var detailHeaders = new[]
            {
                "实收单标识", "项目ID（勿修改）", "项目编号", "项目名称",
                "合同名称", "金额", "开始时间", "结束时间", "说明"
            };
            WriteHeaders(detail, detailHeaders);
            detail.Cells[2, 1].Value = "示例-A001";
            detail.Cells[2, 2].Value = 999999;
            detail.Cells[2, 3].Value = "示例-项目编号";
            detail.Cells[2, 4].Value = "示例-项目名称";
            detail.Cells[2, 5].Value = "示例-合同名称";
            detail.Cells[2, 6].Value = 10000m;
            detail.Cells[2, 9].Value = "示例，导入前请替换或删除";
            StyleExampleRow(detail, 2, detailHeaders.Length);
            detail.Cells[1, 2].AddComment("填写 Proj_BaseInfo.ProjectID；合同由项目自动带出", "QQCPA");
            detail.Cells[1, 7].AddComment("项目的服务类型为财务服务(68)时必填", "QQCPA");
            detail.Cells[1, 8].AddComment("项目的服务类型为财务服务(68)时必填", "QQCPA");
            detail.View.FreezePanes(2, 1);
            detail.Cells[1, 1, 2, detailHeaders.Length].AutoFitColumns(10, 40);

            var projects = db.ProjBaseInfos.AsNoTracking()
                .Where(p => p.ContractId > 0)
                .Select(p => new { p.ProjectId, p.ProjectNumber, p.Name, p.ContractId })
                .ToList();
            var contractNames = db.ContractBaseInfos.AsNoTracking()
                .Select(c => new { c.ContractId, c.Name })
                .ToDictionary(c => c.ContractId, c => c.Name ?? "");

            var projectSheet = pkg.Workbook.Worksheets.Add(ProjectSheetName);
            WriteHeaders(projectSheet, new[] { "项目ID", "项目编号", "项目名称", "合同名称" });
            for (var i = 0; i < projects.Count; i++)
            {
                var row = i + 2;
                projectSheet.Cells[row, 1].Value = projects[i].ProjectId;
                projectSheet.Cells[row, 2].Value = projects[i].ProjectNumber;
                projectSheet.Cells[row, 3].Value = projects[i].Name;
                projectSheet.Cells[row, 4].Value =
                    contractNames.GetValueOrDefault(projects[i].ContractId, "");
            }
            projectSheet.View.FreezePanes(2, 1);
            projectSheet.Cells[1, 1, Math.Min(projects.Count + 1, 200), 4]
                .AutoFitColumns(10, 50);

            var accountSheet = pkg.Workbook.Worksheets.Add(AccountSheetName);
            WriteHeaders(accountSheet, new[] { "机构ID", "机构名称", "账户ID", "账户名称（账号）" });
            var institutions = db.SysInstitutions.AsNoTracking()
                .OrderBy(i => i.Name)
                .Select(i => new { i.InstitutionId, i.Name })
                .ToList();
            var accounts = db.BankAccounts.AsNoTracking()
                .OrderBy(a => a.AccountName)
                .Select(a => new { a.AccountId, a.AccountName, a.AccountNumber })
                .ToList();
            var max = Math.Max(institutions.Count, accounts.Count);
            for (var i = 0; i < max; i++)
            {
                var row = i + 2;
                if (i < institutions.Count)
                {
                    accountSheet.Cells[row, 1].Value = institutions[i].InstitutionId;
                    accountSheet.Cells[row, 2].Value = institutions[i].Name;
                }
                if (i < accounts.Count)
                {
                    accountSheet.Cells[row, 3].Value = accounts[i].AccountId;
                    accountSheet.Cells[row, 4].Value =
                        $"{accounts[i].AccountName} ({accounts[i].AccountNumber})";
                }
            }
            accountSheet.View.FreezePanes(2, 1);
            accountSheet.Cells[1, 1, Math.Min(max + 1, 200), 4].AutoFitColumns(10, 50);

            pkg.SaveAs(new FileInfo(path));
        }
        finally
        {
            if (owned) db.Dispose();
        }
    }

    public static RealCollectionImportPreview ParseAndValidate(string path,
        SageLightDbContext? db = null)
        => throw new NotImplementedException("Task 4 实现解析与分组");

    public static RealCollectionImportResult Commit(RealCollectionImportPreview preview,
        int userId, IProgress<RealCollectionImportProgress>? progress = null)
        => throw new NotImplementedException("Task 6 实现提交");

    private static void WriteHeaders(ExcelWorksheet sheet, string[] headers)
    {
        for (var i = 0; i < headers.Length; i++)
        {
            var cell = sheet.Cells[1, i + 1];
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
            cell.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.LightGray);
        }
    }

    private static void StyleExampleRow(ExcelWorksheet sheet, int row, int columns)
    {
        var range = sheet.Cells[row, 1, row, columns];
        range.Style.Font.Italic = true;
        range.Style.Font.Color.SetColor(System.Drawing.Color.Gray);
    }
}
