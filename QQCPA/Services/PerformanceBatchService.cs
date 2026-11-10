using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Views.FinanceManagement;

namespace QQCPA.Services;

/// <summary>导入进度：Done/Total + 当前处理的项目描述。</summary>
public sealed record PerformanceBatchProgress(int Done, int Total, string Current = null);

/// <summary>导入结果的一行。</summary>
public sealed record PerformanceImportRow(
    int RowNo, int? ProjectId, string ProjectNumber, string ProjectName,
    bool? OldValue, bool? NewValue, bool IsSuccess, string Message);

public sealed class PerformanceImportResult
{
    public int Total { get; init; }
    public int Success { get; init; }
    public int Fail { get; init; }
    public List<PerformanceImportRow> Rows { get; init; } = new();
}

/// <summary>绩效已写库、但批处理日志落库失败。Result 携带已经发生的导入结果，
/// 让 UI 能如实告知用户「数据已更新、只是审计日志失败」。</summary>
public sealed class PerformanceBatchLogException : Exception
{
    public PerformanceImportResult Result { get; }

    public PerformanceBatchLogException(PerformanceImportResult result, Exception inner)
        : base(inner.Message, inner)
    {
        Result = result;
    }
}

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
        var headerRange = sheet.Cells[1, 1, 1, headers.Length];
        headerRange.Style.Font.Bold = true;
        headerRange.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
        headerRange.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.LightGray);
        if (rows.Count > 0)
        {
            // 没有数据行时不写数字格式/数据有效性，避免空文件出现格式区间与校验下拉。
            sheet.Cells[2, 4, lastRow, 12].Style.Numberformat.Format = "#,##0.00";

            var validation = sheet.DataValidations.AddListValidation($"A2:A{rows.Count + 1}");
            validation.Formula.Values.Add("是");
            validation.Formula.Values.Add("否");
            validation.ShowErrorMessage = true;
            validation.ErrorTitle = "绩效";
            validation.Error = "请选择 是 或 否";

            // 只按前 200 行估宽：2 万行全量 AutoFit 会变成秒级操作。
            var fitRows = Math.Min(rows.Count + 1, 200);
            sheet.Cells[1, 1, fitRows, headers.Length].AutoFitColumns(10, 40);
        }
        sheet.View.FreezePanes(2, 1);

        pkg.SaveAs(new FileInfo(path));
    }

    /// <summary>读取第一个工作表，逐行校验并更新；单行失败不影响其他行。</summary>
    public static PerformanceImportResult Import(
        string path, IProgress<PerformanceBatchProgress> progress = null)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;

        using var pkg = new ExcelPackage(new FileInfo(path));
        var sheet = pkg.Workbook.Worksheets.FirstOrDefault()
            ?? throw new InvalidDataException("Excel 中没有工作表");
        if (sheet.Dimension == null)
            throw new InvalidDataException("Excel 工作表为空");

        var idCol = FindHeaderColumn(sheet, t =>
            t.StartsWith("项目ID", StringComparison.OrdinalIgnoreCase));
        var perfCol = FindHeaderColumn(sheet, t => t == PerformanceHeader);
        if (idCol == 0 || perfCol == 0)
            throw new InvalidDataException("缺少必需列：项目ID / 绩效");

        var raw = new List<(int RowNo, int? ProjectId, string PerfText, bool? PerfBool)>();
        for (var row = 2; row <= sheet.Dimension.End.Row; row++)
        {
            var idCell = sheet.Cells[row, idCol];
            var perfCell = sheet.Cells[row, perfCol];
            var perfText = perfCell.Text?.Trim() ?? "";
            if (string.IsNullOrEmpty(idCell.Text?.Trim()) && string.IsNullOrEmpty(perfText))
                continue;

            TryReadProjectId(idCell, out var id, out var idValid);
            bool? perfBool = perfCell.Value is bool b ? b : null;
            raw.Add((row, idValid ? id : (int?)null, perfText, perfBool));
        }

        var duplicateIds = raw.Where(x => x.ProjectId.HasValue)
            .GroupBy(x => x.ProjectId!.Value)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet();

        using var db = new SageLightDbContext();
        var projects = LoadProjectSnapshots(db,
            raw.Where(x => x.ProjectId.HasValue).Select(x => x.ProjectId!.Value).Distinct().ToList());

        var rows = new List<PerformanceImportRow>(raw.Count);
        var success = 0;
        var total = raw.Count;

        for (var i = 0; i < raw.Count; i++)
        {
            var item = raw[i];
            var label = $"正在更新：第 {item.RowNo} 行";
            if (item.ProjectId.HasValue && projects.TryGetValue(item.ProjectId.Value, out var snap))
                label = $"正在更新：{snap.ProjectNumber} {snap.Name}".Trim();

            progress?.Report(new PerformanceBatchProgress(i, total, label));

            projects.TryGetValue(item.ProjectId ?? -1, out var project);
            var rowResult = ImportOne(db, item, project, duplicateIds);
            rows.Add(rowResult);
            if (rowResult.IsSuccess) success++;
        }
        progress?.Report(new PerformanceBatchProgress(total, total, ""));

        return new PerformanceImportResult
        {
            Total = total,
            Success = success,
            Fail = total - success,
            Rows = rows
        };
    }

    private sealed record ProjectSnapshot(
        int ProjectId, string ProjectNumber, string Name, bool? IsPerformance);

    private static Dictionary<int, ProjectSnapshot> LoadProjectSnapshots(
        SageLightDbContext db, List<int> ids)
    {
        var result = new Dictionary<int, ProjectSnapshot>();
        foreach (var chunk in ids.Chunk(1000))
        {
            var chunkIds = chunk.ToList();
            var rows = db.ProjBaseInfos.AsNoTracking()
                .Where(p => chunkIds.Contains(p.ProjectId))
                .Select(p => new { p.ProjectId, p.ProjectNumber, p.Name, p.IsPerformance })
                .ToList();
            foreach (var r in rows)
                result[r.ProjectId] = new ProjectSnapshot(
                    r.ProjectId, r.ProjectNumber ?? "", r.Name ?? "", r.IsPerformance);
        }
        return result;
    }

    private static PerformanceImportRow ImportOne(
        SageLightDbContext db,
        (int RowNo, int? ProjectId, string PerfText, bool? PerfBool) item,
        ProjectSnapshot project,
        HashSet<int> duplicateIds)
    {
        string number = project?.ProjectNumber ?? "";
        string name = project?.Name ?? "";
        bool? oldValue = project?.IsPerformance;

        PerformanceImportRow Fail(string message) => new(
            item.RowNo, item.ProjectId, number, name, oldValue, null, false, message);

        // 校验顺序按 spec §5.2：ID 无效 → 项目不存在 → 绩效值非法 → 文件内重复。
        // 不存在的项目先报「项目不存在」，避免非法绩效值掩盖真正的问题。
        if (!item.ProjectId.HasValue)
            return Fail("项目ID无效");

        if (project == null)
            return Fail("项目不存在");

        if (!TryParsePerformance(item.PerfBool, item.PerfText, out var target))
            return Fail("绩效值应为 是/否");

        if (duplicateIds.Contains(item.ProjectId.Value))
            return Fail("文件内项目ID重复");

        if ((project.IsPerformance ?? false) == target)
            return new PerformanceImportRow(item.RowNo, item.ProjectId, number, name,
                oldValue, target, true, "成功（无变化）");

        try
        {
            var affected = db.Database.ExecuteSqlRaw(
                "UPDATE Proj_BaseInfo SET IsPerformance = @p0 WHERE ProjectID = @p1",
                target, item.ProjectId.Value);
            // 快照之后项目被删/改 ID：未命中任何行，按「项目不存在」处理而不是假装成功。
            if (affected == 0)
                return Fail("项目不存在");
            return new PerformanceImportRow(item.RowNo, item.ProjectId, number, name,
                oldValue, target, true, "成功");
        }
        catch (Exception ex)
        {
            var message = ex.Message.Length > 200 ? ex.Message[..200] : ex.Message;
            return new PerformanceImportRow(item.RowNo, item.ProjectId, number, name,
                oldValue, null, false, message);
        }
    }

    private static int FindHeaderColumn(ExcelWorksheet sheet, Func<string, bool> match)
    {
        for (var c = 1; c <= sheet.Dimension.End.Column; c++)
        {
            var text = sheet.Cells[1, c].Text?.Trim() ?? "";
            if (match(text)) return c;
        }
        return 0;
    }

    private static void TryReadProjectId(ExcelRange cell, out int id, out bool valid)
    {
        id = 0;
        valid = false;
        switch (cell.Value)
        {
            case int i:
                id = i;
                valid = true;
                break;
            case double d when d == Math.Floor(d) && d >= int.MinValue && d <= int.MaxValue:
                id = (int)d;
                valid = true;
                break;
            default:
                valid = int.TryParse((cell.Text ?? "").Trim(), out id);
                break;
        }
    }

    private static bool TryParsePerformance(bool? boolValue, string text, out bool value)
    {
        if (boolValue.HasValue)
        {
            value = boolValue.Value;
            return true;
        }
        switch ((text ?? "").Trim().ToLowerInvariant())
        {
            case "是": case "y": case "yes": case "true": case "1":
                value = true; return true;
            case "否": case "n": case "no": case "false": case "0":
                value = false; return true;
            default:
                value = false; return false;
        }
    }

    /// <summary>把一次导入结果写成批次头 + 明细，返回批次ID。</summary>
    public static int SaveBatch(PerformanceImportResult result, string fileName,
        int? userId, string userName)
    {
        using var db = new SageLightDbContext();
        using var tx = db.Database.BeginTransaction();
        try
        {
            var header = new SysPerformanceBatchLog
            {
                CreateTime = DateTime.Now,
                UserId = userId,
                UserName = Truncate(userName, 50),
                FileName = Truncate(fileName, 260),
                // 计数一律从明细派生，不信任调用方传入的聚合字段。
                TotalCount = result.Rows.Count,
                SuccessCount = result.Rows.Count(r => r.IsSuccess),
                FailCount = result.Rows.Count(r => !r.IsSuccess)
            };
            db.SysPerformanceBatchLogs.Add(header);
            db.SaveChanges();

            foreach (var chunk in result.Rows.Chunk(1000))
            {
                var details = chunk.Select(r => new SysPerformanceBatchLogDetail
                {
                    BatchId = header.BatchId,
                    RowNo = r.RowNo,
                    ProjectId = r.ProjectId,
                    // 列宽按 DDL/实体约束截断：单条超长值不应让整批日志回滚。
                    ProjectNumber = Truncate(r.ProjectNumber, 100),
                    ProjectName = Truncate(r.ProjectName, 200),
                    OldValue = r.OldValue,
                    NewValue = r.NewValue,
                    IsSuccess = r.IsSuccess,
                    Message = Truncate(r.Message, 200)
                }).ToList();
                db.SysPerformanceBatchLogDetails.AddRange(details);
                db.SaveChanges();
                db.ChangeTracker.Clear();
            }

            tx.Commit();
            return header.BatchId;
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    private static string Truncate(string value, int max)
        => string.IsNullOrEmpty(value) || value.Length <= max ? value : value[..max];

    /// <summary>导入 + 落库，返回批次ID。UI 的进度框直接消费 progress。
    /// 日志落库失败时抛 <see cref="PerformanceBatchLogException"/>，携带已完成的导入结果。</summary>
    public static int RunImport(string path, IProgress<PerformanceBatchProgress> progress,
        string fileName, int? userId, string userName)
    {
        var result = Import(path, progress);
        try
        {
            return SaveBatch(result, fileName, userId, userName);
        }
        catch (Exception ex)
        {
            throw new PerformanceBatchLogException(result, ex);
        }
    }

    public static List<SysPerformanceBatchLog> LoadBatches()
    {
        using var db = new SageLightDbContext();
        return db.SysPerformanceBatchLogs.AsNoTracking()
            .OrderByDescending(b => b.BatchId)
            .ToList();
    }

    public static List<SysPerformanceBatchLogDetail> LoadDetails(int batchId)
    {
        using var db = new SageLightDbContext();
        return db.SysPerformanceBatchLogDetails.AsNoTracking()
            .Where(d => d.BatchId == batchId)
            .OrderBy(d => d.RowNo)
            .ToList();
    }

    /// <summary>由明细实时生成可下载的日志 Excel。</summary>
    public static void ExportBatchLog(int batchId, string path)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        var details = LoadDetails(batchId);

        using var pkg = new ExcelPackage();
        var sheet = pkg.Workbook.Worksheets.Add("批处理日志");
        var headers = new[] { "行号", "项目ID", "项目编号", "项目名称", "原绩效", "新绩效", "结果", "失败原因" };
        for (var c = 0; c < headers.Length; c++)
            sheet.Cells[1, c + 1].Value = headers[c];

        for (var i = 0; i < details.Count; i++)
        {
            var d = details[i];
            var row = i + 2;
            sheet.Cells[row, 1].Value = d.RowNo;
            sheet.Cells[row, 2].Value = d.ProjectId;
            sheet.Cells[row, 3].Value = d.ProjectNumber;
            sheet.Cells[row, 4].Value = d.ProjectName;
            sheet.Cells[row, 5].Value = d.OldText;
            sheet.Cells[row, 6].Value = d.NewText;
            sheet.Cells[row, 7].Value = d.ResultText;
            sheet.Cells[row, 8].Value = d.Message;
        }
        sheet.Cells[1, 1, 1, headers.Length].Style.Font.Bold = true;
        sheet.View.FreezePanes(2, 1);
        var fitRows = Math.Min(details.Count + 1, 200);
        sheet.Cells[1, 1, fitRows, headers.Length].AutoFitColumns(10, 60);

        pkg.SaveAs(new FileInfo(path));
    }
}
