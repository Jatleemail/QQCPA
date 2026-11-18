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

    public static RealPayableImportPreview ParseAndValidate(string path,
        SageLightDbContext? db = null)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        using var pkg = new ExcelPackage(new FileInfo(path));
        var realSheet = ExcelImportHelper.GetSheet(pkg, RealSheetName);
        var detailSheet = ExcelImportHelper.GetSheet(pkg, DetailSheetName);

        var preview = new RealPayableImportPreview();
        var masters = ReadMasters(realSheet, preview.FileErrors);
        var details = ReadDetails(detailSheet, preview.FileErrors);
        BuildGroups(masters, details, preview);

        var owned = db == null;
        db ??= new SageLightDbContext();
        try
        {
            ValidateGroups(db, preview);
        }
        finally
        {
            if (owned) db.Dispose();
        }

        return preview;
    }

    private sealed class ParsedMaster
    {
        public int RowNo { get; init; }
        public string Identifier { get; init; } = "";
        public string Title { get; init; } = "";
        public decimal? Amount { get; init; }
        public DateTime? Date { get; init; }
        public short? PayWay { get; init; }
        public byte? InstitutionId { get; init; }
        public int? AccountId { get; init; }
        public string SerialNumber { get; init; } = "";
        public string PayableTarget { get; init; } = "";
        public string Description { get; init; } = "";
        public List<string> Errors { get; init; } = new();
    }

    private sealed class ParsedDetail
    {
        public int RowNo { get; init; }
        public string Identifier { get; init; } = "";
        public int ProjectId { get; init; }
        public decimal? Amount { get; init; }
        public short? HasPayableType { get; init; }
        public string Title { get; init; } = "";
        public string Description { get; init; } = "";
        public List<string> Errors { get; init; } = new();
    }

    private static List<ParsedMaster> ReadMasters(ExcelWorksheet sheet, List<string> fileErrors)
    {
        var idCol = ExcelImportHelper.RequireColumn(sheet, "实付单标识");
        var titleCol = ExcelImportHelper.RequireColumn(sheet, "实付内容");
        var amountCol = ExcelImportHelper.RequireColumn(sheet, "实付金额");
        var dateCol = ExcelImportHelper.FindColumn(sheet, "付款日期");
        var payWayCol = ExcelImportHelper.FindColumn(sheet, "付款方式ID");
        var institutionCol = ExcelImportHelper.FindColumn(sheet, "付款机构ID");
        var accountCol = ExcelImportHelper.FindColumn(sheet, "付款账户ID");
        var serialCol = ExcelImportHelper.FindColumn(sheet, "流水号");
        var targetCol = ExcelImportHelper.FindColumn(sheet, "收款对象");
        var descCol = ExcelImportHelper.FindColumn(sheet, "说明");

        var rows = new List<ParsedMaster>();
        for (var row = 2; row <= sheet.Dimension!.End.Row; row++)
        {
            var id = (sheet.Cells[row, idCol].Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(id) && ExcelImportHelper.IsRowEmpty(sheet, row))
                continue;
            if (string.IsNullOrWhiteSpace(id))
            {
                fileErrors.Add($"实付信息 第 {row} 行：实付单标识为空");
                continue;
            }

            var errors = new List<string>();
            if (id.Length > 50) errors.Add("实付单标识不能超过 50 个字符");

            var title = (sheet.Cells[row, titleCol].Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(title))
                errors.Add("实付内容不能为空");
            else if (title.Length > 100)
                errors.Add("实付内容不能超过 100 个字符");

            decimal? amount = null;
            if (!ExcelImportHelper.TryReadDecimal(sheet.Cells[row, amountCol], out var parsedAmount)
                || parsedAmount <= 0)
                errors.Add("实付金额必须为大于 0 的数字");
            else
                amount = parsedAmount;

            DateTime? date = null;
            if (dateCol > 0 && !ExcelImportHelper.IsBlank(sheet.Cells[row, dateCol]))
            {
                if (ExcelImportHelper.TryReadDate(sheet.Cells[row, dateCol], out var parsedDate))
                    date = parsedDate;
                else
                    errors.Add("付款日期格式不正确");
            }
            date ??= DateTime.Today;

            short? payWay = null;
            if (payWayCol > 0 && !ExcelImportHelper.IsBlank(sheet.Cells[row, payWayCol]))
            {
                if (ExcelImportHelper.TryReadInt(sheet.Cells[row, payWayCol], out var parsedPayWay)
                    && parsedPayWay is >= short.MinValue and <= short.MaxValue)
                    payWay = (short)parsedPayWay;
                else
                    errors.Add("付款方式ID必须为整数");
            }

            byte? institutionId = null;
            if (institutionCol > 0 && !ExcelImportHelper.IsBlank(sheet.Cells[row, institutionCol]))
            {
                if (ExcelImportHelper.TryReadByte(sheet.Cells[row, institutionCol], out var parsedInstitution))
                    institutionId = parsedInstitution;
                else
                    errors.Add("付款机构ID必须为 0-255 的整数");
            }

            int? accountId = null;
            if (accountCol > 0 && !ExcelImportHelper.IsBlank(sheet.Cells[row, accountCol]))
            {
                if (ExcelImportHelper.TryReadInt(sheet.Cells[row, accountCol], out var parsedAccount))
                    accountId = parsedAccount;
                else
                    errors.Add("付款账户ID必须为整数");
            }

            var serial = serialCol > 0
                ? (sheet.Cells[row, serialCol].Text ?? "").Trim() : "";
            if (serial.Length > 50) errors.Add("流水号不能超过 50 个字符");

            var target = targetCol > 0
                ? (sheet.Cells[row, targetCol].Text ?? "").Trim() : "";
            if (target.Length > 100) errors.Add("收款对象不能超过 100 个字符");

            var description = descCol > 0
                ? (sheet.Cells[row, descCol].Text ?? "").Trim() : "";
            if (description.Length > 200) errors.Add("说明不能超过 200 个字符");

            rows.Add(new ParsedMaster
            {
                RowNo = row,
                Identifier = id,
                Title = title,
                Amount = amount,
                Date = date,
                PayWay = payWay,
                InstitutionId = institutionId,
                AccountId = accountId,
                SerialNumber = serial,
                PayableTarget = target,
                Description = description,
                Errors = errors
            });
        }
        return rows;
    }

    private static List<ParsedDetail> ReadDetails(ExcelWorksheet sheet, List<string> fileErrors)
    {
        var idCol = ExcelImportHelper.RequireColumn(sheet, "实付单标识");
        var projectCol = ExcelImportHelper.RequireColumn(sheet, "项目ID（勿修改）");
        var amountCol = ExcelImportHelper.RequireColumn(sheet, "金额");
        var payTypeCol = ExcelImportHelper.FindColumn(sheet, "付款类型ID");
        var titleCol = ExcelImportHelper.FindColumn(sheet, "已付内容");
        var descCol = ExcelImportHelper.FindColumn(sheet, "说明");

        var rows = new List<ParsedDetail>();
        for (var row = 2; row <= sheet.Dimension!.End.Row; row++)
        {
            var id = (sheet.Cells[row, idCol].Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(id) && ExcelImportHelper.IsRowEmpty(sheet, row))
                continue;
            if (string.IsNullOrWhiteSpace(id))
            {
                fileErrors.Add($"已付信息 第 {row} 行：实付单标识为空");
                continue;
            }

            var errors = new List<string>();
            if (id.Length > 50) errors.Add("实付单标识不能超过 50 个字符");

            if (!ExcelImportHelper.TryReadInt(sheet.Cells[row, projectCol], out var projectId)
                || projectId <= 0)
                errors.Add("项目ID必须为大于 0 的整数");

            if (!ExcelImportHelper.TryReadDecimal(sheet.Cells[row, amountCol], out var amount)
                || amount <= 0)
                errors.Add("金额必须为大于 0 的数字");

            short? payType = null;
            if (payTypeCol > 0 && !ExcelImportHelper.IsBlank(sheet.Cells[row, payTypeCol]))
            {
                if (ExcelImportHelper.TryReadInt(sheet.Cells[row, payTypeCol], out var parsedPayType)
                    && parsedPayType is >= short.MinValue and <= short.MaxValue)
                    payType = (short)parsedPayType;
                else
                    errors.Add("付款类型ID必须为整数");
            }

            var title = titleCol > 0
                ? (sheet.Cells[row, titleCol].Text ?? "").Trim() : "";
            if (title.Length > 100) errors.Add("已付内容不能超过 100 个字符");

            var description = descCol > 0
                ? (sheet.Cells[row, descCol].Text ?? "").Trim() : "";
            if (description.Length > 200) errors.Add("说明不能超过 200 个字符");

            rows.Add(new ParsedDetail
            {
                RowNo = row,
                Identifier = id,
                ProjectId = projectId,
                Amount = amount,
                HasPayableType = payType,
                Title = title,
                Description = description,
                Errors = errors
            });
        }
        return rows;
    }

    private static void BuildGroups(List<ParsedMaster> masters, List<ParsedDetail> details,
        RealPayableImportPreview preview)
    {
        var detailByIdentifier = details
            .GroupBy(d => d.Identifier, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        foreach (var masterGroup in masters.GroupBy(m => m.Identifier, StringComparer.Ordinal))
        {
            var master = masterGroup.First();
            detailByIdentifier.TryGetValue(master.Identifier, out var groupDetails);
            groupDetails ??= new List<ParsedDetail>();

            var errors = new List<string>(master.Errors);
            if (masterGroup.Count() > 1)
                errors.Add($"实付信息 第 {string.Join("、", masterGroup.Select(m => m.RowNo))} 行：实付单标识重复");
            if (groupDetails.Count == 0)
                errors.Add("未拆分任何明细");
            foreach (var detail in groupDetails)
                errors.AddRange(detail.Errors);

            preview.Groups.Add(new RealPayableImportGroup
            {
                SourceRowNo = master.RowNo,
                Identifier = master.Identifier,
                Title = master.Title,
                Amount = master.Amount,
                PayableDate = master.Date,
                RealPayableWay = master.PayWay,
                InstitutionId = master.InstitutionId,
                AccountId = master.AccountId,
                SerialNumber = master.SerialNumber,
                PayableTarget = master.PayableTarget,
                Description = master.Description,
                DetailCount = groupDetails.Count,
                DetailAmount = groupDetails.Sum(d => d.Amount ?? 0),
                Details = groupDetails.Select(d => new RealPayableImportDetail
                {
                    SourceRowNo = d.RowNo,
                    ProjectId = d.ProjectId,
                    Amount = d.Amount ?? 0,
                    HasPayableType = d.HasPayableType,
                    Title = d.Title,
                    Description = d.Description
                }).ToList(),
                CanImport = errors.Count == 0,
                Message = string.Join("；", errors)
            });
        }

        var masterIds = masters.Select(m => m.Identifier)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var orphan in details
                     .Where(d => !masterIds.Contains(d.Identifier))
                     .GroupBy(d => d.Identifier, StringComparer.Ordinal))
        {
            var list = orphan.ToList();
            var errors = new List<string>
            {
                $"已付信息 第 {string.Join("、", list.Select(d => d.RowNo))} 行：" +
                "明细引用的实付单标识在实付信息中不存在"
            };
            errors.AddRange(list.SelectMany(d => d.Errors));

            preview.Groups.Add(new RealPayableImportGroup
            {
                SourceRowNo = list[0].RowNo,
                Identifier = orphan.Key,
                DetailCount = list.Count,
                DetailAmount = list.Sum(d => d.Amount ?? 0),
                Details = list.Select(d => new RealPayableImportDetail
                {
                    SourceRowNo = d.RowNo,
                    ProjectId = d.ProjectId,
                    Amount = d.Amount ?? 0,
                    HasPayableType = d.HasPayableType,
                    Title = d.Title,
                    Description = d.Description
                }).ToList(),
                CanImport = false,
                Message = string.Join("；", errors)
            });
        }
    }

    private static void ValidateGroups(SageLightDbContext db, RealPayableImportPreview preview)
    {
        var pending = new Dictionary<int, decimal>();
        foreach (var group in preview.Groups)
        {
            if (!group.CanImport) continue;
            var error = ValidateGroup(db, group, pending);
            if (error != null)
            {
                group.CanImport = false;
                group.Message = string.IsNullOrWhiteSpace(group.Message)
                    ? error
                    : group.Message + "；" + error;
                continue;
            }

            foreach (var detail in group.Details)
                pending[detail.ProjectId] =
                    pending.GetValueOrDefault(detail.ProjectId) + detail.Amount;
        }
    }

    private static string? ValidateGroup(SageLightDbContext db, RealPayableImportGroup group,
        IReadOnlyDictionary<int, decimal>? pendingByProject)
    {
        if (group.Amount is not decimal masterAmount || masterAmount <= 0)
            return "实付金额无效";
        if (group.Details.Count == 0)
            return "未拆分任何明细";

        var errors = new List<string>();
        var sum = group.Details.Sum(d => d.Amount);
        if (sum != masterAmount)
            errors.Add($"明细合计 {sum:F2} 不等于实付金额 {masterAmount:F2}");

        var projectIds = group.Details.Select(d => d.ProjectId).Distinct().ToList();
        var projects = db.ProjBaseInfos
            .Where(p => projectIds.Contains(p.ProjectId))
            .Select(p => new { p.ProjectId, p.ContractId, p.Name })
            .ToDictionary(p => p.ProjectId);

        foreach (var detail in group.Details)
        {
            if (!projects.TryGetValue(detail.ProjectId, out var project))
                errors.Add($"项目ID {detail.ProjectId} 不存在");
            else if (project.ContractId <= 0)
                errors.Add($"项目「{project.Name}」没有关联合同");
        }

        var payTypeIds = group.Details
            .Where(d => d.HasPayableType.HasValue)
            .Select(d => d.HasPayableType!.Value)
            .Distinct()
            .ToList();
        foreach (var payTypeId in payTypeIds)
        {
            if (!db.SysDictionaries.Any(d => d.TableName == "Fina_HasPayableType"
                                             && d.Type == "HasPayableType"
                                             && d.DictionaryId == payTypeId))
                errors.Add($"付款类型ID {payTypeId} 不存在");
        }

        if (group.RealPayableWay is short payWay
            && !db.SysDictionaries.Any(d => d.TableName == "Fina_RealPayable"
                                            && d.Type == "RealPayableWay"
                                            && d.DictionaryId == payWay))
            errors.Add($"付款方式ID {payWay} 不存在");

        if (group.InstitutionId is byte institutionId
            && !db.SysInstitutions.Any(i => i.InstitutionId == institutionId))
            errors.Add($"付款机构ID {institutionId} 不存在");

        if (group.AccountId is int accountId
            && !db.BankAccounts.Any(a => a.AccountId == accountId))
            errors.Add($"付款账户ID {accountId} 不存在");

        var validDetails = group.Details
            .Where(d => projects.ContainsKey(d.ProjectId))
            .ToList();
        if (validDetails.Count > 0 && sum == masterAmount)
        {
            var entries = validDetails.Select(d =>
                new RealPayableSplitService.SplitEntry(
                    projects[d.ProjectId].ContractId, d.ProjectId, d.Amount)).ToList();

            var payableError = RealPayableSplitService.ValidateProjectPayable(
                entries, realPayableId: 0, db: db, pendingByProject: pendingByProject);
            if (payableError != null) errors.Add(payableError);
        }

        return errors.Count == 0 ? null : string.Join("；", errors);
    }

    public static RealPayableImportResult Commit(RealPayableImportPreview preview,
        int userId, IProgress<RealPayableImportProgress>? progress = null)
    {
        var rows = new List<RealPayableImportResultRow>();
        var total = preview.Groups.Count(g => g.CanImport);
        var done = 0;

        using var db = new SageLightDbContext();
        using var auditScope = UserAuditLogService.Suppress();
        foreach (var group in preview.Groups)
        {
            if (!group.CanImport)
            {
                rows.Add(ToFailureRow(group));
                continue;
            }

            progress?.Report(new RealPayableImportProgress(done, total,
                $"正在导入：{group.Identifier} {group.Title}"));
            rows.Add(CommitOne(db, group, userId));
            done++;
        }

        progress?.Report(new RealPayableImportProgress(done, total, ""));

        var success = rows.Count(r => r.IsSuccess);
        if (success > 0)
            UserAuditLogService.WriteExplicit("付款管理", "新增", "实付款项",
                $"导入成功 {success} 组（共 {total} 组）");

        return new RealPayableImportResult { Rows = rows };
    }

    private static RealPayableImportResultRow ToFailureRow(
        RealPayableImportGroup group, string? message = null)
        => new()
        {
            Identifier = group.Identifier,
            Title = group.Title,
            Amount = group.Amount,
            DetailCount = group.DetailCount,
            DetailAmount = group.DetailAmount,
            RealPayableId = null,
            IsSuccess = false,
            Message = ExcelImportHelper.Truncate(message ?? group.Message, 1000)
        };

    private static RealPayableImportResultRow CommitOne(
        SageLightDbContext db, RealPayableImportGroup group, int userId)
    {
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? tx = null;
        try
        {
            tx = db.Database.BeginTransaction();

            var error = ValidateGroup(db, group, pendingByProject: null);
            if (error != null)
            {
                tx.Rollback();
                return ToFailureRow(group, error);
            }

            var projectIds = group.Details.Select(d => d.ProjectId).Distinct().ToList();
            var projects = db.ProjBaseInfos.AsNoTracking()
                .Where(p => projectIds.Contains(p.ProjectId))
                .Select(p => new { p.ProjectId, p.ContractId, p.Name })
                .ToDictionary(p => p.ProjectId);

            var payableDate = group.PayableDate ?? DateTime.Today;
            var master = new FinaRealPayable
            {
                Title = group.Title,
                Amount = group.Amount,
                RealPayableWay = group.RealPayableWay,
                PayableTarget = group.PayableTarget,
                InstitutionId = group.InstitutionId,
                AccountId = group.AccountId,
                SerialNumber = group.SerialNumber,
                PayableTime = payableDate,
                Description = group.Description,
                CreateTime = DateTime.Now,
                CreateUserId = userId,
                RelationId = Guid.NewGuid().ToString()
            };
            db.FinaRealPayables.Add(master);
            db.SaveChanges();

            var details = group.Details.Select(d =>
            {
                var project = projects[d.ProjectId];
                var title = string.IsNullOrWhiteSpace(d.Title)
                    ? project.Name ?? ""
                    : d.Title;
                return new FinaHasPayable
                {
                    HasPayableId = 0,
                    ContractId = project.ContractId,
                    ProjectId = d.ProjectId,
                    Title = ExcelImportHelper.Truncate(title, 100),
                    Amount = d.Amount,
                    BalanceAmount = d.Amount,
                    HasPayableType = d.HasPayableType,
                    Description = d.Description
                };
            }).ToList();

            RealPayableSplitService.ApplyPendingDetails(
                db, master.RealPayableId, details, payableDate, userId);

            tx.Commit();
            db.ChangeTracker.Clear();
            return new RealPayableImportResultRow
            {
                Identifier = group.Identifier,
                Title = group.Title,
                Amount = group.Amount,
                DetailCount = group.DetailCount,
                DetailAmount = group.DetailAmount,
                RealPayableId = master.RealPayableId,
                IsSuccess = true,
                Message = ""
            };
        }
        catch (Exception ex)
        {
            try { tx?.Rollback(); } catch { }
            db.ChangeTracker.Clear();
            return ToFailureRow(group, ex.Message);
        }
        finally
        {
            tx?.Dispose();
        }
    }
}
