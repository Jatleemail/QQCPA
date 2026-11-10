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
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        using var pkg = new ExcelPackage(new FileInfo(path));
        var realSheet = GetSheet(pkg, RealSheetName);
        var detailSheet = GetSheet(pkg, DetailSheetName);

        var preview = new RealCollectionImportPreview();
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

    private static ExcelWorksheet GetSheet(ExcelPackage pkg, string name)
    {
        var sheet = pkg.Workbook.Worksheets
            .FirstOrDefault(s => Normalize(s.Name) == name);
        if (sheet == null)
            throw new InvalidDataException($"Excel 中缺少工作表「{name}」");
        if (sheet.Dimension == null)
            throw new InvalidDataException($"工作表「{name}」为空");
        return sheet;
    }

    private static string Normalize(string? text)
        => (text ?? "").Replace(" ", "").Replace("　", "").Trim();

    private static int FindColumn(ExcelWorksheet sheet, string header)
    {
        var target = Normalize(header);
        for (var c = 1; c <= sheet.Dimension!.End.Column; c++)
        {
            if (Normalize(sheet.Cells[1, c].Text) == target) return c;
        }
        return 0;
    }

    private static int RequireColumn(ExcelWorksheet sheet, string header)
    {
        var col = FindColumn(sheet, header);
        if (col == 0)
            throw new InvalidDataException($"工作表「{sheet.Name}」缺少必需列「{header}」");
        return col;
    }

    private sealed class ParsedMaster
    {
        public int RowNo { get; init; }
        public string Identifier { get; init; } = "";
        public string Title { get; init; } = "";
        public decimal? Amount { get; init; }
        public DateTime? Date { get; init; }
        public byte? InstitutionId { get; init; }
        public int? AccountId { get; init; }
        public string SerialNumber { get; init; } = "";
        public string Description { get; init; } = "";
        public List<string> Errors { get; init; } = new();
    }

    private sealed class ParsedDetail
    {
        public int RowNo { get; init; }
        public string Identifier { get; init; } = "";
        public int ProjectId { get; init; }
        public decimal? Amount { get; init; }
        public DateTime? BeginTime { get; init; }
        public DateTime? EndTime { get; init; }
        public string Description { get; init; } = "";
        public List<string> Errors { get; init; } = new();
    }

    private static List<ParsedMaster> ReadMasters(ExcelWorksheet sheet, List<string> fileErrors)
    {
        var idCol = RequireColumn(sheet, "实收单标识");
        var titleCol = RequireColumn(sheet, "实收内容");
        var amountCol = RequireColumn(sheet, "实收金额");
        var dateCol = FindColumn(sheet, "收款日期");
        var institutionCol = FindColumn(sheet, "收款机构ID");
        var accountCol = FindColumn(sheet, "收款账户ID");
        var serialCol = FindColumn(sheet, "流水号");
        var descCol = FindColumn(sheet, "说明");

        var rows = new List<ParsedMaster>();
        for (var row = 2; row <= sheet.Dimension!.End.Row; row++)
        {
            var id = (sheet.Cells[row, idCol].Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(id) && IsRowEmpty(sheet, row))
                continue;
            if (string.IsNullOrWhiteSpace(id))
            {
                fileErrors.Add($"实收信息 第 {row} 行：实收单标识为空");
                continue;
            }

            var errors = new List<string>();
            if (id.Length > 50) errors.Add("实收单标识不能超过 50 个字符");
            var title = (sheet.Cells[row, titleCol].Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(title))
                errors.Add("实收内容不能为空");
            else if (title.Length > 100)
                errors.Add("实收内容不能超过 100 个字符");

            decimal? amount = null;
            if (!TryReadDecimal(sheet.Cells[row, amountCol], out var parsedAmount)
                || parsedAmount <= 0)
                errors.Add("实收金额必须为大于 0 的数字");
            else
                amount = parsedAmount;

            DateTime? date = null;
            if (dateCol > 0 && !IsBlank(sheet.Cells[row, dateCol]))
            {
                if (TryReadDate(sheet.Cells[row, dateCol], out var parsedDate))
                    date = parsedDate;
                else
                    errors.Add("收款日期格式不正确");
            }
            date ??= DateTime.Today;

            byte? institutionId = null;
            if (institutionCol > 0 && !IsBlank(sheet.Cells[row, institutionCol]))
            {
                if (TryReadByte(sheet.Cells[row, institutionCol], out var parsedInstitution))
                    institutionId = parsedInstitution;
                else
                    errors.Add("收款机构ID必须为 0-255 的整数");
            }

            int? accountId = null;
            if (accountCol > 0 && !IsBlank(sheet.Cells[row, accountCol]))
            {
                if (TryReadInt(sheet.Cells[row, accountCol], out var parsedAccount))
                    accountId = parsedAccount;
                else
                    errors.Add("收款账户ID必须为整数");
            }

            var serial = serialCol > 0
                ? (sheet.Cells[row, serialCol].Text ?? "").Trim() : "";
            if (serial.Length > 50) errors.Add("流水号不能超过 50 个字符");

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
                InstitutionId = institutionId,
                AccountId = accountId,
                SerialNumber = serial,
                Description = description,
                Errors = errors
            });
        }
        return rows;
    }

    private static List<ParsedDetail> ReadDetails(ExcelWorksheet sheet, List<string> fileErrors)
    {
        var idCol = RequireColumn(sheet, "实收单标识");
        var projectCol = RequireColumn(sheet, "项目ID（勿修改）");
        var amountCol = RequireColumn(sheet, "金额");
        var beginCol = FindColumn(sheet, "开始时间");
        var endCol = FindColumn(sheet, "结束时间");
        var descCol = FindColumn(sheet, "说明");

        var rows = new List<ParsedDetail>();
        for (var row = 2; row <= sheet.Dimension!.End.Row; row++)
        {
            var id = (sheet.Cells[row, idCol].Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(id) && IsRowEmpty(sheet, row))
                continue;
            if (string.IsNullOrWhiteSpace(id))
            {
                fileErrors.Add($"已收信息 第 {row} 行：实收单标识为空");
                continue;
            }

            var errors = new List<string>();
            if (id.Length > 50) errors.Add("实收单标识不能超过 50 个字符");
            if (!TryReadInt(sheet.Cells[row, projectCol], out var projectId) || projectId <= 0)
                errors.Add("项目ID必须为大于 0 的整数");

            if (!TryReadDecimal(sheet.Cells[row, amountCol], out var amount) || amount <= 0)
                errors.Add("金额必须为大于 0 的数字");

            DateTime? begin = null;
            if (beginCol > 0 && !IsBlank(sheet.Cells[row, beginCol]))
            {
                if (TryReadDate(sheet.Cells[row, beginCol], out var parsedBegin))
                    begin = parsedBegin;
                else
                    errors.Add("开始时间格式不正确");
            }

            DateTime? end = null;
            if (endCol > 0 && !IsBlank(sheet.Cells[row, endCol]))
            {
                if (TryReadDate(sheet.Cells[row, endCol], out var parsedEnd))
                    end = parsedEnd;
                else
                    errors.Add("结束时间格式不正确");
            }

            var description = descCol > 0
                ? (sheet.Cells[row, descCol].Text ?? "").Trim() : "";
            if (description.Length > 200) errors.Add("说明不能超过 200 个字符");

            rows.Add(new ParsedDetail
            {
                RowNo = row,
                Identifier = id,
                ProjectId = projectId,
                Amount = amount,
                BeginTime = begin,
                EndTime = end,
                Description = description,
                Errors = errors
            });
        }
        return rows;
    }

    private static void BuildGroups(List<ParsedMaster> masters, List<ParsedDetail> details,
        RealCollectionImportPreview preview)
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
                errors.Add("实收单标识重复");
            if (groupDetails.Count == 0)
                errors.Add("未拆分任何明细");
            foreach (var detail in groupDetails)
                errors.AddRange(detail.Errors);

            preview.Groups.Add(new RealCollectionImportGroup
            {
                SourceRowNo = master.RowNo,
                Identifier = master.Identifier,
                Title = master.Title,
                Amount = master.Amount,
                RealCollectionDate = master.Date,
                InstitutionId = master.InstitutionId,
                AccountId = master.AccountId,
                SerialNumber = master.SerialNumber,
                Description = master.Description,
                DetailCount = groupDetails.Count,
                DetailAmount = groupDetails.Sum(d => d.Amount ?? 0),
                Details = groupDetails.Select(d => new RealCollectionImportDetail
                {
                    SourceRowNo = d.RowNo,
                    ProjectId = d.ProjectId,
                    Amount = d.Amount ?? 0,
                    BeginTime = d.BeginTime,
                    EndTime = d.EndTime,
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
            var errors = new List<string> { "明细引用的实收单标识在实收信息中不存在" };
            errors.AddRange(list.SelectMany(d => d.Errors));

            preview.Groups.Add(new RealCollectionImportGroup
            {
                SourceRowNo = list[0].RowNo,
                Identifier = orphan.Key,
                DetailCount = list.Count,
                DetailAmount = list.Sum(d => d.Amount ?? 0),
                Details = list.Select(d => new RealCollectionImportDetail
                {
                    SourceRowNo = d.RowNo,
                    ProjectId = d.ProjectId,
                    Amount = d.Amount ?? 0,
                    BeginTime = d.BeginTime,
                    EndTime = d.EndTime,
                    Description = d.Description
                }).ToList(),
                CanImport = false,
                Message = string.Join("；", errors)
            });
        }
    }

    private static void ValidateGroups(SageLightDbContext db, RealCollectionImportPreview preview)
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

    private static string? ValidateGroup(SageLightDbContext db, RealCollectionImportGroup group,
        IReadOnlyDictionary<int, decimal>? pendingByProject)
    {
        if (group.Amount is not decimal masterAmount || masterAmount <= 0)
            return "实收金额无效";
        if (group.Details.Count == 0)
            return "未拆分任何明细";

        var errors = new List<string>();
        var sum = group.Details.Sum(d => d.Amount);
        if (sum != masterAmount)
            errors.Add($"明细合计 {sum:F2} 不等于实收金额 {masterAmount:F2}");

        var projectIds = group.Details.Select(d => d.ProjectId).Distinct().ToList();
        var projects = db.ProjBaseInfos.AsNoTracking()
            .Where(p => projectIds.Contains(p.ProjectId))
            .Select(p => new { p.ProjectId, p.ContractId, p.ServiceTypeId, p.Name })
            .ToDictionary(p => p.ProjectId);

        foreach (var detail in group.Details)
        {
            if (!projects.TryGetValue(detail.ProjectId, out var project))
                errors.Add($"项目ID {detail.ProjectId} 不存在");
            else if (project.ContractId <= 0)
                errors.Add($"项目「{project.Name}」没有关联合同");
        }

        var validDetails = group.Details
            .Where(d => projects.ContainsKey(d.ProjectId))
            .ToList();
        if (validDetails.Count > 0)
        {
            var entries = validDetails.Select(d =>
                new RealCollectionSplitService.SplitEntry(
                    projects[d.ProjectId].ContractId, d.ProjectId, d.Amount, 0,
                    d.BeginTime, d.EndTime)).ToList();

            var serviceTypes = projects.Values
                .ToDictionary(p => p.ProjectId, p => p.ServiceTypeId);
            var periodError = RealCollectionSplitService.ValidateFinancialPeriods(
                entries, serviceTypes);
            if (periodError != null) errors.Add(periodError);

            if (sum == masterAmount)
            {
                var receivableError = RealCollectionSplitService.ValidateProjectReceivable(
                    entries, realCollectionId: 0, db: db,
                    pendingByProject: pendingByProject);
                if (receivableError != null) errors.Add(receivableError);
            }
        }

        if (group.InstitutionId is byte institutionId
            && !db.SysInstitutions.AsNoTracking()
                .Any(i => i.InstitutionId == institutionId))
            errors.Add($"收款机构ID {institutionId} 不存在");

        if (group.AccountId is int accountId
            && !db.BankAccounts.AsNoTracking()
                .Any(a => a.AccountId == accountId))
            errors.Add($"收款账户ID {accountId} 不存在");

        return errors.Count == 0 ? null : string.Join("；", errors);
    }

    private static bool IsRowEmpty(ExcelWorksheet sheet, int row)
    {
        for (var c = 1; c <= sheet.Dimension!.End.Column; c++)
        {
            if (!IsBlank(sheet.Cells[row, c])) return false;
        }
        return true;
    }

    private static bool IsBlank(ExcelRange cell)
        => string.IsNullOrWhiteSpace(cell.Text) && cell.Value == null;

    private static bool TryReadDecimal(ExcelRange cell, out decimal value)
    {
        switch (cell.Value)
        {
            case decimal d: value = RoundMoney(d); return true;
            case double dbl: value = RoundMoney((decimal)dbl); return true;
            case int i: value = i; return true;
            case long l: value = l; return true;
            case float f: value = RoundMoney((decimal)f); return true;
        }

        var text = (cell.Text ?? "").Trim()
            .Replace("￥", "").Replace("¥", "").Replace(",", "");
        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value)
            || decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out value))
        {
            value = RoundMoney(value);
            return true;
        }
        value = 0;
        return false;
    }

    private static decimal RoundMoney(decimal value)
        => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    private static bool TryReadDate(ExcelRange cell, out DateTime value)
    {
        if (cell.Value is DateTime dt)
        {
            value = dt.Date;
            return true;
        }

        // EPPlus 只在单元格带日期格式时把数字还原成 DateTime；
        // 未设格式的日期会以 Excel OADate 序列号（double）读回。
        if (cell.Value is double serial && serial is >= 1 and <= 2958465)
        {
            value = DateTime.FromOADate(serial).Date;
            return true;
        }

        var text = (cell.Text ?? "").Trim();
        var formats = new[]
        {
            "yyyy-MM-dd", "yyyy/M/d", "yyyy-MM-dd HH:mm:ss",
            "yyyy/M/d H:mm:ss", "yyyy年M月d日"
        };
        if (DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out dt)
            || DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.None, out dt))
        {
            value = dt.Date;
            return true;
        }
        value = default;
        return false;
    }

    private static bool TryReadInt(ExcelRange cell, out int value)
    {
        if (cell.Value is double d && d == Math.Floor(d)) { value = (int)d; return true; }
        if (cell.Value is int i) { value = i; return true; }
        if (cell.Value is long l && l is >= int.MinValue and <= int.MaxValue)
        {
            value = (int)l;
            return true;
        }
        return int.TryParse((cell.Text ?? "").Trim(), out value);
    }

    private static bool TryReadByte(ExcelRange cell, out byte value)
    {
        if (TryReadInt(cell, out var i) && i is >= byte.MinValue and <= byte.MaxValue)
        {
            value = (byte)i;
            return true;
        }
        value = 0;
        return false;
    }

    public static RealCollectionImportResult Commit(RealCollectionImportPreview preview,
        int userId, IProgress<RealCollectionImportProgress>? progress = null)
    {
        var rows = new List<RealCollectionImportResultRow>();
        var total = preview.Groups.Count(g => g.CanImport);
        var done = 0;

        using var db = new SageLightDbContext();
        foreach (var group in preview.Groups)
        {
            if (!group.CanImport)
            {
                rows.Add(ToFailureRow(group));
                continue;
            }

            progress?.Report(new RealCollectionImportProgress(done, total,
                $"正在导入：{group.Identifier} {group.Title}"));
            rows.Add(CommitOne(db, group, userId));
            done++;
        }

        progress?.Report(new RealCollectionImportProgress(done, total, ""));
        return new RealCollectionImportResult { Rows = rows };
    }

    private static RealCollectionImportResultRow ToFailureRow(
        RealCollectionImportGroup group, string? message = null)
        => new()
        {
            Identifier = group.Identifier,
            Title = group.Title,
            Amount = group.Amount,
            DetailCount = group.DetailCount,
            DetailAmount = group.DetailAmount,
            RealCollectionId = null,
            IsSuccess = false,
            Message = Truncate(message ?? group.Message, 1000)
        };

    private static RealCollectionImportResultRow CommitOne(
        SageLightDbContext db, RealCollectionImportGroup group, int userId)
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

            var receivedDate = group.RealCollectionDate ?? DateTime.Today;
            var master = new FinaRealCollection
            {
                Title = group.Title,
                Amount = group.Amount,
                RealCollectionTime = receivedDate,
                InstitutionId = group.InstitutionId,
                AccountId = group.AccountId,
                SerialNumber = group.SerialNumber,
                Description = group.Description,
                CreateTime = DateTime.Now,
                CreateUserId = userId,
                RelationId = Guid.NewGuid().ToString()
            };
            db.FinaRealCollections.Add(master);
            db.SaveChanges();

            var details = group.Details.Select(d => new FinaHasReceived
            {
                HasReceivedId = 0,
                ContractId = projects[d.ProjectId].ContractId,
                ProjectId = d.ProjectId,
                Amount = d.Amount,
                BalanceAmount = d.Amount,
                BeginTime = d.BeginTime,
                EndTime = d.EndTime,
                Description = d.Description,
                Title = Truncate(projects[d.ProjectId].Name ?? "", 100)
            }).ToList();

            RealCollectionSplitService.ApplyPendingDetails(
                db, master.RealCollectionId, details, receivedDate, userId);

            tx.Commit();
            db.ChangeTracker.Clear();
            return new RealCollectionImportResultRow
            {
                Identifier = group.Identifier,
                Title = group.Title,
                Amount = group.Amount,
                DetailCount = group.DetailCount,
                DetailAmount = group.DetailAmount,
                RealCollectionId = master.RealCollectionId,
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

    private static string Truncate(string? value, int max)
        => string.IsNullOrEmpty(value) || value.Length <= max ? value ?? "" : value[..max];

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
