using System;
using System.IO;
using System.Linq;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class RealCollectionImportLogTests
{
    public RealCollectionImportLogTests() => TestConfigBootstrap.Ensure();

    private static RealCollectionImportResult BuildResult()
        => new()
        {
            Rows = new()
            {
                new RealCollectionImportResultRow
                {
                    Identifier = "A001", Title = "UITEST_导入_日志",
                    Amount = 10m, DetailCount = 1, DetailAmount = 10m,
                    RealCollectionId = 123, IsSuccess = true, Message = ""
                },
                new RealCollectionImportResultRow
                {
                    Identifier = "A002", Title = "UITEST_导入_日志失败",
                    Amount = 100m, DetailCount = 1, DetailAmount = 90m,
                    RealCollectionId = null, IsSuccess = false,
                    Message = "明细合计 90.00 不等于实收金额 100.00"
                }
            }
        };

    [Fact(DisplayName = "TC-RC-IMP-LOG-01 批次头与明细落库")]
    public void SaveBatch_PersistsHeaderAndDetails()
    {
        var batchId = RealCollectionImportLogService.SaveBatch(
            BuildResult(), "UITEST_导入_日志.xlsx", 1, "tester");
        try
        {
            var header = RealCollectionImportLogService.LoadBatches()
                .Single(b => b.BatchId == batchId);
            Assert.Equal(2, header.TotalCount);
            Assert.Equal(1, header.SuccessCount);
            Assert.Equal(1, header.FailCount);
            Assert.Equal("tester", header.UserName);
            Assert.Equal("UITEST_导入_日志.xlsx", header.FileName);

            var details = RealCollectionImportLogService.LoadDetails(batchId);
            Assert.Equal(2, details.Count);
            Assert.True(details[0].IsSuccess);
            Assert.Equal(123, details[0].RealCollectionId);
            Assert.False(details[1].IsSuccess);
            Assert.Contains("不等于实收金额", details[1].Message);
            Assert.Equal("失败", details[1].ResultText);
        }
        finally
        {
            DeleteBatch(batchId);
        }
    }

    [Fact(DisplayName = "TC-RC-IMP-LOG-02 导出当前批次 Excel")]
    public void ExportBatch_WritesExcel()
    {
        var batchId = RealCollectionImportLogService.SaveBatch(
            BuildResult(), "UITEST_导入_日志.xlsx", 1, "tester");
        var path = Path.Combine(Path.GetTempPath(), $"rc-log-{Guid.NewGuid():N}.xlsx");
        try
        {
            RealCollectionImportLogService.ExportBatch(batchId, path);
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var pkg = new ExcelPackage(new FileInfo(path));
            var sheet = pkg.Workbook.Worksheets["导入日志"];
            Assert.Equal("标识", sheet.Cells[1, 1].Text);
            Assert.Equal("A001", sheet.Cells[2, 1].Text);
            Assert.Equal("成功", sheet.Cells[2, 7].Text);
            Assert.Equal("A002", sheet.Cells[3, 1].Text);
            Assert.Equal("失败", sheet.Cells[3, 7].Text);
            Assert.Contains("不等于实收金额", sheet.Cells[3, 8].Text);
        }
        finally
        {
            DeleteBatch(batchId);
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact(DisplayName = "TC-RC-IMP-LOG-03 日志权限纯函数规则")]
    public void CanUse_PureRules()
    {
        Assert.True(RealCollectionImportLogService.CanUse(false, false, false));
        Assert.True(RealCollectionImportLogService.CanUse(true, true, false));
        Assert.True(RealCollectionImportLogService.CanUse(true, false, true));
        Assert.False(RealCollectionImportLogService.CanUse(true, false, false));
    }

    private static void DeleteBatch(int batchId)
    {
        using var db = new SageLightDbContext();
        db.SysRealCollectionImportBatchDetails
            .RemoveRange(db.SysRealCollectionImportBatchDetails.Where(d => d.BatchId == batchId));
        db.SysRealCollectionImportBatches
            .RemoveRange(db.SysRealCollectionImportBatches.Where(b => b.BatchId == batchId));
        db.SaveChanges();
    }
}
