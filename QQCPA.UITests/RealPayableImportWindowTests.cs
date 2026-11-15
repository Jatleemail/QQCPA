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
public sealed class RealPayableImportWindowTests
{
    public RealPayableImportWindowTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-RP-IMP-WIN-01 兜底模式显示本次结果")]
    public void LogWindow_FallbackMode_ShowsSyntheticBatch()
    {
        var result = new RealPayableImportResult
        {
            Rows = new List<RealPayableImportResultRow>
            {
                new RealPayableImportResultRow
                {
                    Identifier = "A001", Title = "UITEST_实付导入_窗口",
                    Amount = 10m, DetailCount = 1, DetailAmount = 10m,
                    RealPayableId = 1, IsSuccess = true, Message = ""
                }
            }
        };

        var counts = RealPayableImportTestData.RunOnSta(() =>
        {
            var window = new RealPayableImportLogWindow(result, "test.xlsx");
            try
            {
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

    [Fact(DisplayName = "TC-RP-IMP-WIN-02 历史模式选中指定批次")]
    public void LogWindow_HistoryMode_SelectsBatch()
    {
        var result = new RealPayableImportResult
        {
            Rows = new List<RealPayableImportResultRow>
            {
                new RealPayableImportResultRow
                {
                    Identifier = "A001", Title = "UITEST_实付导入_历史",
                    Amount = 10m, DetailCount = 1, DetailAmount = 10m,
                    RealPayableId = 2, IsSuccess = true, Message = ""
                }
            }
        };
        var batchId = RealPayableImportLogService.SaveBatch(result, "history.xlsx", 1, "tester");
        try
        {
            var state = RealPayableImportTestData.RunOnSta(() =>
            {
                var window = new RealPayableImportLogWindow(batchId);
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
            db.SysRealPayableImportBatchDetails
                .RemoveRange(db.SysRealPayableImportBatchDetails.Where(d => d.BatchId == batchId));
            db.SysRealPayableImportBatches
                .RemoveRange(db.SysRealPayableImportBatches.Where(b => b.BatchId == batchId));
            db.SaveChanges();
        }
    }

    [Fact(DisplayName = "TC-RP-IMP-WIN-03 预览窗口显示汇总与可导入状态")]
    public void PreviewWindow_ShowsSummaryAndRows()
    {
        var preview = new RealPayableImportPreview
        {
            Groups = new List<RealPayableImportGroup>
            {
                new()
                {
                    Identifier = "A001", Title = "可导入", Amount = 10m,
                    DetailCount = 1, DetailAmount = 10m, CanImport = true
                },
                new()
                {
                    Identifier = "A002", Title = "失败", Amount = 100m,
                    DetailCount = 1, DetailAmount = 90m, CanImport = false,
                    Message = "明细合计 90.00 不等于实付金额 100.00"
                }
            }
        };

        var state = RealPayableImportTestData.RunOnSta(() =>
        {
            var window = new RealPayableImportPreviewWindow(preview);
            try
            {
                var summary = (System.Windows.Controls.TextBlock)window.FindName("TxtSummary");
                var confirm = (DevExpress.Xpf.Core.SimpleButton)window.FindName("BtnConfirm");
                return (
                    Rows: window.RowsForTest.Count,
                    Summary: summary.Text,
                    ConfirmEnabled: confirm.IsEnabled);
            }
            finally { window.Close(); }
        });

        Assert.Equal(2, state.Rows);
        Assert.Contains("可导入 1", state.Summary);
        Assert.Contains("失败 1", state.Summary);
        Assert.True(state.ConfirmEnabled);
    }

    [Fact(DisplayName = "TC-RP-IMP-WIN-04 无任何可导入组时禁用确认")]
    public void PreviewWindow_NoImportable_DisablesConfirm()
    {
        var preview = new RealPayableImportPreview
        {
            Groups = new List<RealPayableImportGroup>
            {
                new()
                {
                    Identifier = "A001", Title = "失败", Amount = 100m,
                    DetailCount = 1, DetailAmount = 90m, CanImport = false,
                    Message = "明细合计 90.00 不等于实付金额 100.00"
                }
            }
        };

        var enabled = RealPayableImportTestData.RunOnSta(() =>
        {
            var window = new RealPayableImportPreviewWindow(preview);
            try
            {
                var confirm = (DevExpress.Xpf.Core.SimpleButton)window.FindName("BtnConfirm");
                return confirm.IsEnabled;
            }
            finally { window.Close(); }
        });

        Assert.False(enabled);
    }
}
