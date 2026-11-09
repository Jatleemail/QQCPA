using System;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class PerformanceBatchLogTests
{
    [Fact(DisplayName = "TC-PBATCH-LOG-01 批次头/明细落库，日志可再导出")]
    public void RunImport_PersistsBatch_AndExportsLog()
    {
        TestConfigBootstrap.Ensure();
        using var db = new SageLightDbContext();
        var sample = db.ProjBaseInfos.AsNoTracking().OrderBy(p => p.ProjectId)
            .Select(p => new { p.ProjectId, p.IsPerformance }).First();
        var original = sample.IsPerformance;

        var importPath = Path.Combine(Path.GetTempPath(), $"perf-log-{Guid.NewGuid():N}.xlsx");
        var exportPath = Path.Combine(Path.GetTempPath(), $"perf-log-out-{Guid.NewGuid():N}.xlsx");
        // 与 RunImport 传入的文件名一致，用于 SaveBatch 中途失败时按唯一文件名兜底清理。
        var fileName = Path.GetFileName(importPath);
        int? batchId = null;
        try
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using (var pkg = new ExcelPackage())
            {
                var sheet = pkg.Workbook.Worksheets.Add("Sheet1");
                sheet.Cells[1, 1].Value = "绩效";
                sheet.Cells[1, 3].Value = "项目ID（勿修改）";
                sheet.Cells[2, 1].Value = (original ?? false) ? "否" : "是";
                sheet.Cells[2, 3].Value = sample.ProjectId;
                pkg.SaveAs(new FileInfo(importPath));
            }

            batchId = PerformanceBatchService.RunImport(
                importPath, null, fileName, 211, "刘建伟");

            var header = PerformanceBatchService.LoadBatches().Single(b => b.BatchId == batchId);
            Assert.Equal(1, header.TotalCount);
            Assert.Equal(1, header.SuccessCount);
            Assert.Equal(0, header.FailCount);
            Assert.Equal("刘建伟", header.UserName);

            var details = PerformanceBatchService.LoadDetails(batchId.Value);
            Assert.Single(details);
            Assert.True(details[0].IsSuccess);
            Assert.Equal(sample.ProjectId, details[0].ProjectId);

            PerformanceBatchService.ExportBatchLog(batchId.Value, exportPath);
            using var outPkg = new ExcelPackage(new FileInfo(exportPath));
            var outSheet = outPkg.Workbook.Worksheets[0];
            Assert.Equal("行号", outSheet.Cells[1, 1].Text);
            Assert.Equal(2, outSheet.Dimension.End.Row);
        }
        finally
        {
            if (batchId.HasValue)
            {
                using var cleanup = new SageLightDbContext();
                cleanup.SysPerformanceBatchLogDetails
                    .Where(d => d.BatchId == batchId.Value)
                    .ExecuteDelete();
                cleanup.SysPerformanceBatchLogs
                    .Where(b => b.BatchId == batchId.Value)
                    .ExecuteDelete();
            }
            // SaveBatch 中途失败时 batchId 仍为 null，按本次唯一文件名兜底清理。
            using (var cleanup = new SageLightDbContext())
            {
                cleanup.SysPerformanceBatchLogDetails
                    .Where(d => cleanup.SysPerformanceBatchLogs
                        .Any(b => b.BatchId == d.BatchId && b.FileName == fileName))
                    .ExecuteDelete();
                cleanup.SysPerformanceBatchLogs
                    .Where(b => b.FileName == fileName)
                    .ExecuteDelete();
            }
            using (var restore = new SageLightDbContext())
            {
                restore.Database.ExecuteSqlRaw(
                    "UPDATE Proj_BaseInfo SET IsPerformance = @p0 WHERE ProjectID = @p1",
                    original, sample.ProjectId);
            }
            if (File.Exists(importPath)) File.Delete(importPath);
            if (File.Exists(exportPath)) File.Delete(exportPath);
        }
    }
}
