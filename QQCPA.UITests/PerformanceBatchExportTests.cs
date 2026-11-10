using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Services;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class PerformanceBatchExportTests
{
    [Fact(DisplayName = "TC-PBATCH-EXP-01 绩效导出含全部字段、是/否与下拉校验")]
    public void Export_WritesAllColumnsAndValidation()
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        var path = Path.Combine(Path.GetTempPath(), $"perf-exp-{Guid.NewGuid():N}.xlsx");
        try
        {
            var rows = new List<ProFinanceSummaryDisplayRow>
            {
                new()
                {
                    ProjectId = 101, ProjectNumber = "P-101", Name = "甲项目",
                    AccountReceiveable = 1000m, HasAmount = 300m,
                    Payable = 400m, HasPayable = 100m, IsPerformance = true
                },
                new()
                {
                    ProjectId = 102, ProjectNumber = "P-102", Name = "乙项目",
                    AccountReceiveable = 2000m, HasAmount = 0m,
                    Payable = 500m, HasPayable = 0m, IsPerformance = false
                }
            };

            PerformanceBatchService.Export(rows, path);

            using var pkg = new ExcelPackage(new FileInfo(path));
            var sheet = pkg.Workbook.Worksheets[0];
            Assert.Equal("绩效", sheet.Cells[1, 1].Text);
            Assert.Equal("项目ID（勿修改）", sheet.Cells[1, 13].Text);
            Assert.Equal(13, sheet.Dimension.End.Column);
            Assert.Equal("是", sheet.Cells[2, 1].Text);
            Assert.Equal("否", sheet.Cells[3, 1].Text);
            Assert.Equal("P-101", sheet.Cells[2, 2].Text);
            Assert.Equal("甲项目", sheet.Cells[2, 3].Text);
            Assert.Equal(101d, sheet.Cells[2, 13].GetValue<double>());
            Assert.Equal(700m, Convert.ToDecimal(sheet.Cells[2, 6].Value)); // 未收 = 1000 - 300
            Assert.Equal(600m, Convert.ToDecimal(sheet.Cells[2, 12].Value)); // 利润 = 1000 - 400
            Assert.NotEmpty(sheet.DataValidations);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact(DisplayName = "TC-PBATCH-RT-01 导出→改一行→导入 round-trip")]
    public void ExportThenImport_RoundTrip_UpdatesOnlyChangedRow()
    {
        TestConfigBootstrap.Ensure();
        using var db = new SageLightDbContext();
        var samples = db.ProjBaseInfos.AsNoTracking()
            .OrderBy(p => p.ProjectId).Take(2)
            .Select(p => new { p.ProjectId, p.ProjectNumber, p.Name, p.IsPerformance })
            .ToList();
        Assert.Equal(2, samples.Count);

        var originals = samples.ToDictionary(s => s.ProjectId, s => s.IsPerformance);
        var path = Path.Combine(Path.GetTempPath(), $"perf-rt-{Guid.NewGuid():N}.xlsx");
        try
        {
            var rows = samples.Select(s => new ProFinanceSummaryDisplayRow
            {
                ProjectId = s.ProjectId,
                ProjectNumber = s.ProjectNumber,
                Name = s.Name,
                IsPerformance = s.IsPerformance ?? false
            }).ToList();

            PerformanceBatchService.Export(rows, path);

            var changed = samples[1];
            var unchanged = samples[0];
            var expectedChanged = !(changed.IsPerformance ?? false);

            // 导出顺序与 rows 一致：第 3 行（第 2 个项目）改成相反值，另一行保持原值。
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using (var pkg = new ExcelPackage(new FileInfo(path)))
            {
                var sheet = pkg.Workbook.Worksheets[0];
                Assert.Equal(13, sheet.Dimension.End.Column);
                sheet.Cells[3, 1].Value = expectedChanged ? "是" : "否";
                pkg.Save();
            }

            var result = PerformanceBatchService.Import(path);
            Assert.Equal(2, result.Total);
            Assert.Equal(2, result.Success);

            using var check = new SageLightDbContext();
            var values = check.ProjBaseInfos.AsNoTracking()
                .Where(p => p.ProjectId == unchanged.ProjectId
                         || p.ProjectId == changed.ProjectId)
                .Select(p => new { p.ProjectId, p.IsPerformance })
                .ToList();
            Assert.Equal(expectedChanged,
                values.Single(v => v.ProjectId == changed.ProjectId).IsPerformance);
            Assert.Equal(unchanged.IsPerformance ?? false,
                values.Single(v => v.ProjectId == unchanged.ProjectId).IsPerformance);
        }
        finally
        {
            foreach (var (id, value) in originals)
            {
                using var restore = new SageLightDbContext();
                restore.Database.ExecuteSqlRaw(
                    "UPDATE Proj_BaseInfo SET IsPerformance = @p0 WHERE ProjectID = @p1", value, id);
            }
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact(DisplayName = "TC-PBATCH-PERM-01 权限判定：未登录放行、超管放行、无权限拒绝")]
    public void CanUse_PureRules()
    {
        Assert.True(PerformanceBatchService.CanUse(isLoggedIn: false, isSuperUser: false, hasPermission: false));
        Assert.True(PerformanceBatchService.CanUse(true, true, false));
        Assert.True(PerformanceBatchService.CanUse(true, false, true));
        Assert.False(PerformanceBatchService.CanUse(true, false, false));
    }
}
