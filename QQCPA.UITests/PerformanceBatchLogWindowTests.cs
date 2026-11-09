using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class PerformanceBatchLogWindowTests
{
    [Fact(DisplayName = "TC-PBATCH-UI-02 日志窗口定位种子批次并加载明细")]
    public void Window_LoadsSeededBatchAndDetails()
    {
        TestConfigBootstrap.Ensure();

        using var db = new SageLightDbContext();
        var sample = db.ProjBaseInfos.AsNoTracking().OrderBy(p => p.ProjectId)
            .Select(p => new { p.ProjectId, p.IsPerformance }).First();
        var original = sample.IsPerformance;

        var importPath = Path.Combine(Path.GetTempPath(), $"perf-ui-{Guid.NewGuid():N}.xlsx");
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
                // 写成与库中当前值相反的目标值，保证本次导入产生 1 条真实更新。
                sheet.Cells[2, 1].Value = (original ?? false) ? "否" : "是";
                sheet.Cells[2, 3].Value = sample.ProjectId;
                pkg.SaveAs(new FileInfo(importPath));
            }

            batchId = PerformanceBatchService.RunImport(
                importPath, null, fileName, 211, "刘建伟");
            var seededBatchId = batchId.Value;

            var observed = RunOnSta(() =>
            {
                var window = new PerformanceBatchLogWindow(seededBatchId);
                var batches = window.BatchItemsForTest?.Cast<SysPerformanceBatchLog>().ToList()
                              ?? new List<SysPerformanceBatchLog>();
                var selected = window.SelectedBatchForTest;
                var details = window.DetailItemsForTest?.Cast<SysPerformanceBatchLogDetail>().ToList()
                              ?? new List<SysPerformanceBatchLogDetail>();
                window.Close();
                return (batches, selected, details);
            });

            Assert.NotEmpty(observed.batches);
            Assert.Contains(observed.batches, b => b.BatchId == seededBatchId);
            Assert.NotNull(observed.selected);
            Assert.Equal(seededBatchId, observed.selected.BatchId);
            Assert.Single(observed.details);
            Assert.Equal(sample.ProjectId, observed.details[0].ProjectId);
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
        }
    }

    private static T RunOnSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                result = action();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(TimeSpan.FromSeconds(180)))
            throw new TimeoutException("STA 线程未在 180 秒内完成");
        if (error != null) throw new InvalidOperationException("STA 执行失败", error);
        return result;
    }
}
