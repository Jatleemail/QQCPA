using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using QQCPA.Data;
using QQCPA.Services;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class RealCollectionImportWindowTests
{
    public RealCollectionImportWindowTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-RC-IMP-WIN-01 兜底模式显示本次结果")]
    public void LogWindow_FallbackMode_ShowsSyntheticBatch()
    {
        var result = new RealCollectionImportResult
        {
            Rows = new List<RealCollectionImportResultRow>
            {
                new RealCollectionImportResultRow
                {
                    Identifier = "A001", Title = "UITEST_导入_窗口",
                    Amount = 10m, DetailCount = 1, DetailAmount = 10m,
                    RealCollectionId = 1, IsSuccess = true, Message = ""
                }
            }
        };

        var counts = RealCollectionImportTestData.RunOnSta(() =>
        {
            var window = new RealCollectionImportLogWindow(result, "test.xlsx");
            try
            {
                // x:Name 字段是 internal（本仓没有 InternalsVisibleTo），测试用 FindName。
                var refresh = (DevExpress.Xpf.Core.SimpleButton)window.FindName("BtnRefresh");
                return (
                    BatchCount: window.BatchItemsForTest.Cast<object>().Count(),
                    DetailCount: window.DetailItemsForTest.Cast<object>().Count(),
                    RefreshEnabled: refresh.IsEnabled);
            }
            finally { window.Close(); }
        });

        Assert.Equal(1, counts.BatchCount);
        Assert.Equal(1, counts.DetailCount);
        Assert.False(counts.RefreshEnabled);
    }

    [Fact(DisplayName = "TC-RC-IMP-WIN-02 历史模式选中指定批次")]
    public void LogWindow_HistoryMode_SelectsBatch()
    {
        var result = new RealCollectionImportResult
        {
            Rows = new List<RealCollectionImportResultRow>
            {
                new RealCollectionImportResultRow
                {
                    Identifier = "A001", Title = "UITEST_导入_历史",
                    Amount = 10m, DetailCount = 1, DetailAmount = 10m,
                    RealCollectionId = 2, IsSuccess = true, Message = ""
                }
            }
        };
        var batchId = RealCollectionImportLogService.SaveBatch(result, "history.xlsx", 1, "tester");
        try
        {
            var state = RealCollectionImportTestData.RunOnSta(() =>
            {
                var window = new RealCollectionImportLogWindow(batchId);
                try
                {
                    return (
                        Selected: window.SelectedBatchForTest?.BatchId,
                        DetailCount: window.DetailItemsForTest.Cast<object>().Count());
                }
                finally { window.Close(); }
            });

            Assert.Equal(batchId, state.Selected);
            Assert.Equal(1, state.DetailCount);
        }
        finally
        {
            using var db = new SageLightDbContext();
            db.SysRealCollectionImportBatchDetails
                .RemoveRange(db.SysRealCollectionImportBatchDetails.Where(d => d.BatchId == batchId));
            db.SysRealCollectionImportBatches
                .RemoveRange(db.SysRealCollectionImportBatches.Where(b => b.BatchId == batchId));
            db.SaveChanges();
        }
    }
}
