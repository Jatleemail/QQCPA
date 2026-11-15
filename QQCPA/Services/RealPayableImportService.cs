using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;

namespace QQCPA.Services;

public sealed record RealPayableImportProgress(int Done, int Total, string Current = "");

public sealed class RealPayableImportResult
{
    public List<RealPayableImportResultRow> Rows { get; init; } = new();
    public int Total => Rows.Count;
    public int Success => Rows.Count(r => r.IsSuccess);
    public int Fail => Total - Success;
}

public sealed class RealPayableImportResultRow
{
    public string Identifier { get; init; } = "";
    public string Title { get; init; } = "";
    public decimal? Amount { get; init; }
    public int DetailCount { get; init; }
    public decimal DetailAmount { get; init; }
    public int? RealPayableId { get; init; }
    public bool IsSuccess { get; init; }
    public string Message { get; init; } = "";
}

public sealed class RealPayableImportPreview
{
    public List<RealPayableImportGroup> Groups { get; init; } = new();
    public List<string> FileErrors { get; init; } = new();
    public int ImportableCount => Groups.Count(g => g.CanImport);
}

public sealed class RealPayableImportGroup
{
    public int SourceRowNo { get; init; }
    public string Identifier { get; init; } = "";
    public string Title { get; init; } = "";
    public decimal? Amount { get; init; }
    public DateTime? PayableDate { get; init; }
    public short? RealPayableWay { get; init; }
    public byte? InstitutionId { get; init; }
    public int? AccountId { get; init; }
    public string SerialNumber { get; init; } = "";
    public string PayableTarget { get; init; } = "";
    public string Description { get; init; } = "";
    public int DetailCount { get; init; }
    public decimal DetailAmount { get; init; }
    public List<RealPayableImportDetail> Details { get; init; } = new();
    public bool CanImport { get; set; }
    public string Message { get; set; } = "";
}

public sealed class RealPayableImportDetail
{
    public int SourceRowNo { get; init; }
    public int ProjectId { get; init; }
    public decimal Amount { get; init; }
    public short? HasPayableType { get; init; }
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
}

public static class RealPayableImportService
{
    public const string RealSheetName = "实付信息";
    public const string DetailSheetName = "已付信息";
    public const string ProjectSheetName = "项目参考";
    public const string AccountSheetName = "机构账户参考";
    public const string DictionarySheetName = "付款方式类型参考";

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
                "实付单标识", "实付内容", "实付金额", "付款日期", "付款方式ID",
                "付款机构ID", "付款账户ID", "流水号", "收款对象", "说明"
            };
            ExcelImportHelper.WriteHeaders(real, realHeaders);
            real.Cells[2, 1].Value = "示例-A001";
            real.Cells[2, 2].Value = "示例实付款项";
            real.Cells[2, 3].Value = 10000m;
            real.Cells[2, 4].Value = DateTime.Today;
            real.Cells[2, 9].Value = "示例收款对象";
            real.Cells[2, 10].Value = "示例，导入前请替换或删除";
            ExcelImportHelper.StyleExampleRow(real, 2, realHeaders.Length);
            real.Cells[1, 1].AddComment("文件内唯一，仅用于关联两个 sheet，不会写入数据库", "QQCPA");
            real.Cells[1, 5].AddComment("填写字典中 Fina_RealPayable/RealPayableWay 的 ID，可留空", "QQCPA");
            real.Cells[1, 6].AddComment("填写 Sys_Institution 的机构ID，可留空", "QQCPA");
            real.Cells[1, 7].AddComment("填写 BankAccount 的账户ID，可留空", "QQCPA");
            real.View.FreezePanes(2, 1);
            real.Cells[1, 1, 2, realHeaders.Length].AutoFitColumns(10, 40);

            var detail = pkg.Workbook.Worksheets.Add(DetailSheetName);
            var detailHeaders = new[]
            {
                "实付单标识", "项目ID（勿修改）", "金额", "付款类型ID",
                "已付内容", "说明", "项目编号", "项目名称", "合同名称"
            };
            ExcelImportHelper.WriteHeaders(detail, detailHeaders);
            detail.Cells[2, 1].Value = "示例-A001";
            detail.Cells[2, 2].Value = 999999;
            detail.Cells[2, 3].Value = 10000m;
            detail.Cells[2, 6].Value = "示例，导入前请替换或删除";
            detail.Cells[2, 7].Value = "示例-项目编号";
            detail.Cells[2, 8].Value = "示例-项目名称";
            detail.Cells[2, 9].Value = "示例-合同名称";
            ExcelImportHelper.StyleExampleRow(detail, 2, detailHeaders.Length);
            detail.Cells[1, 2].AddComment("填写 Proj_BaseInfo.ProjectID；合同由项目自动带出", "QQCPA");
            detail.Cells[1, 4].AddComment("填写字典中 Fina_HasPayableType/HasPayableType 的 ID，可留空", "QQCPA");
            detail.Cells[1, 5].AddComment("留空时取数据库项目名称", "QQCPA");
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
            ExcelImportHelper.WriteHeaders(projectSheet,
                new[] { "项目ID", "项目编号", "项目名称", "合同名称" });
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
            ExcelImportHelper.WriteHeaders(accountSheet,
                new[] { "机构ID", "机构名称", "账户ID", "账户名称（账号）" });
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

            var payWays = db.SysDictionaries.AsNoTracking()
                .Where(d => d.TableName == "Fina_RealPayable" && d.Type == "RealPayableWay")
                .OrderBy(d => d.Sort)
                .Select(d => new { d.DictionaryId, d.Name })
                .ToList();
            var payTypes = db.SysDictionaries.AsNoTracking()
                .Where(d => d.TableName == "Fina_HasPayableType" && d.Type == "HasPayableType")
                .OrderBy(d => d.Sort)
                .Select(d => new { d.DictionaryId, d.Name })
                .ToList();

            var dictionarySheet = pkg.Workbook.Worksheets.Add(DictionarySheetName);
            ExcelImportHelper.WriteHeaders(dictionarySheet, new[] { "类别", "ID", "名称" });
            var dictRow = 2;
            foreach (var item in payWays)
            {
                dictionarySheet.Cells[dictRow, 1].Value = "付款方式";
                dictionarySheet.Cells[dictRow, 2].Value = item.DictionaryId;
                dictionarySheet.Cells[dictRow, 3].Value = item.Name;
                dictRow++;
            }
            foreach (var item in payTypes)
            {
                dictionarySheet.Cells[dictRow, 1].Value = "付款类型";
                dictionarySheet.Cells[dictRow, 2].Value = item.DictionaryId;
                dictionarySheet.Cells[dictRow, 3].Value = item.Name;
                dictRow++;
            }
            dictionarySheet.View.FreezePanes(2, 1);
            dictionarySheet.Cells[1, 1, Math.Min(dictRow, 200), 3].AutoFitColumns(10, 50);

            pkg.SaveAs(new FileInfo(path));
        }
        finally
        {
            if (owned) db.Dispose();
        }
    }
}
