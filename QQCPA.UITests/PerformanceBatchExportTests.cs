using System;
using System.Collections.Generic;
using System.IO;
using OfficeOpenXml;
using QQCPA.Services;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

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

    [Fact(DisplayName = "TC-PBATCH-PERM-01 权限判定：未登录放行、超管放行、无权限拒绝")]
    public void CanUse_PureRules()
    {
        Assert.True(PerformanceBatchService.CanUse(isLoggedIn: false, isSuperUser: false, hasPermission: false));
        Assert.True(PerformanceBatchService.CanUse(true, true, false));
        Assert.True(PerformanceBatchService.CanUse(true, false, true));
        Assert.False(PerformanceBatchService.CanUse(true, false, false));
    }
}
