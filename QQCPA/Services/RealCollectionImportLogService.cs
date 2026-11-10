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

/// <summary>实收批量导入批次日志：保存、查询、导出、权限判定。</summary>
public static class RealCollectionImportLogService
{
    /// <summary>导入日志权限模块码（Sys_Module 004002003）。</summary>
    public const string ModuleCode = "004002003";

    public static bool CanUse(bool isLoggedIn, bool isSuperUser, bool hasPermission)
        => !isLoggedIn || isSuperUser || hasPermission;

    public static bool CanUse(SageLightDbContext db)
        => CanUse(Session.IsLoggedIn, ProjectFilePermission.IsSuperUser(db),
                  Session.HasPermission(ModuleCode));

    public static int SaveBatch(RealCollectionImportResult result, string fileName,
        int? userId, string userName)
    {
        using var db = new SageLightDbContext();
        using var tx = db.Database.BeginTransaction();
        try
        {
            var header = new SysRealCollectionImportBatch
            {
                CreateTime = DateTime.Now,
                UserId = userId,
                UserName = Truncate(userName, 50),
                FileName = Truncate(fileName, 260),
                TotalCount = result.Total,
                SuccessCount = result.Success,
                FailCount = result.Fail
            };
            db.SysRealCollectionImportBatches.Add(header);
            db.SaveChanges();

            foreach (var chunk in result.Rows.Chunk(1000))
            {
                db.SysRealCollectionImportBatchDetails.AddRange(
                    chunk.Select(r => new SysRealCollectionImportBatchDetail
                    {
                        BatchId = header.BatchId,
                        Identifier = Truncate(r.Identifier, 50),
                        Title = Truncate(r.Title, 100),
                        Amount = r.Amount,
                        DetailCount = r.DetailCount,
                        DetailAmount = r.DetailAmount,
                        RealCollectionId = r.RealCollectionId,
                        IsSuccess = r.IsSuccess,
                        Message = Truncate(r.Message, 1000)
                    }));
                db.SaveChanges();
                db.ChangeTracker.Clear();
            }

            tx.Commit();
            return header.BatchId;
        }
        catch
        {
            try { tx.Rollback(); } catch { }
            throw;
        }
    }

    public static List<SysRealCollectionImportBatch> LoadBatches()
    {
        using var db = new SageLightDbContext();
        return db.SysRealCollectionImportBatches.AsNoTracking()
            .OrderByDescending(b => b.BatchId)
            .ToList();
    }

    public static List<SysRealCollectionImportBatchDetail> LoadDetails(int batchId)
    {
        using var db = new SageLightDbContext();
        return db.SysRealCollectionImportBatchDetails.AsNoTracking()
            .Where(d => d.BatchId == batchId)
            .OrderBy(d => d.DetailId)
            .ToList();
    }

    public static void ExportBatch(int batchId, string path)
    {
        using var db = new SageLightDbContext();
        var batch = db.SysRealCollectionImportBatches.AsNoTracking()
            .FirstOrDefault(b => b.BatchId == batchId);
        Export(LoadDetails(batchId).Select(d => new LogRow(
            d.Identifier ?? "", d.Title ?? "", d.Amount, d.DetailCount,
            d.DetailAmount, d.RealCollectionId, d.IsSuccess, d.Message ?? "")),
            batch?.FileName ?? "", path);
    }

    public static void ExportResult(RealCollectionImportResult result,
        string fileName, string path)
        => Export(result.Rows.Select(r => new LogRow(
            r.Identifier, r.Title, r.Amount, r.DetailCount,
            r.DetailAmount, r.RealCollectionId, r.IsSuccess, r.Message)), fileName, path);

    private sealed record LogRow(string Identifier, string Title, decimal? Amount,
        int DetailCount, decimal? DetailAmount, int? RealCollectionId,
        bool IsSuccess, string Message);

    private static void Export(IEnumerable<LogRow> rows, string fileName, string path)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        using var pkg = new ExcelPackage();
        var sheet = pkg.Workbook.Worksheets.Add("导入日志");
        var headers = new[]
        {
            "标识", "实收内容", "金额", "明细数", "明细合计",
            "实收单ID", "结果", "失败原因"
        };
        for (var i = 0; i < headers.Length; i++)
        {
            var cell = sheet.Cells[1, i + 1];
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
            cell.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.LightGray);
        }

        var row = 2;
        foreach (var item in rows)
        {
            sheet.Cells[row, 1].Value = item.Identifier;
            sheet.Cells[row, 2].Value = item.Title;
            if (item.Amount.HasValue)
            {
                sheet.Cells[row, 3].Value = item.Amount.Value;
                sheet.Cells[row, 3].Style.Numberformat.Format = "N2";
            }
            sheet.Cells[row, 4].Value = item.DetailCount;
            if (item.DetailAmount.HasValue)
            {
                sheet.Cells[row, 5].Value = item.DetailAmount.Value;
                sheet.Cells[row, 5].Style.Numberformat.Format = "N2";
            }
            if (item.RealCollectionId.HasValue)
                sheet.Cells[row, 6].Value = item.RealCollectionId.Value;
            sheet.Cells[row, 7].Value = item.IsSuccess ? "成功" : "失败";
            sheet.Cells[row, 8].Value = item.Message;
            row++;
        }

        sheet.View.FreezePanes(2, 1);
        sheet.Cells[1, 1, Math.Min(row, 200), headers.Length].AutoFitColumns(10, 60);
        if (!string.IsNullOrWhiteSpace(fileName))
            sheet.Cells[1, 1].AddComment($"导入文件：{fileName}", "QQCPA");
        pkg.SaveAs(new FileInfo(path));
    }

    private static string Truncate(string? value, int max)
        => string.IsNullOrEmpty(value) || value.Length <= max ? value ?? "" : value[..max];
}
