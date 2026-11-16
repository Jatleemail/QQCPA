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
    /// <summary>改造前硬编码的 13 列顺序；元数据/全选导出都必须逐列一致。</summary>
    private static readonly string[] ExpectedAllHeaders =
    {
        "绩效", "项目编号", "项目名称",
        "应收金额", "已收金额", "未收金额", "收款结算",
        "应付金额", "已付金额", "未付金额", "付款结算", "利润",
        "项目ID（勿修改）"
    };

    private static List<ProFinanceSummaryDisplayRow> SampleRows() => new()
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

    private static string NewTempPath()
        => Path.Combine(Path.GetTempPath(), $"perf-exp-{Guid.NewGuid():N}.xlsx");

    [Fact(DisplayName = "TC-PBATCH-EXP-02 字段元数据 13 项且仅回导必需列锁定")]
    public void FieldOptions_MatchExportColumns_TwoRequired()
    {
        var options = PerformanceBatchService.GetExportFieldOptions();

        Assert.Equal(13, options.Count);
        Assert.Equal(ExpectedAllHeaders, options.Select(o => o.Header).ToArray());
        Assert.Equal(13, options.Select(o => o.Key).Distinct().Count());
        Assert.All(options, o => Assert.False(string.IsNullOrWhiteSpace(o.Key)));
        Assert.Equal(new[] { "Performance", "ProjectId" },
            options.Where(o => o.IsRequired).Select(o => o.Key).ToArray());
        Assert.Equal(2, options.Count(o => o.IsRequired));
    }

    [Fact(DisplayName = "TC-PBATCH-EXP-03 BuildHeaders 按元数据顺序过滤、忽略未知键")]
    public void BuildHeaders_SubsetFollowsMetadataOrder()
    {
        var allKeys = PerformanceBatchService.GetExportFieldOptions()
            .Select(o => o.Key).ToList();

        Assert.Equal(ExpectedAllHeaders, PerformanceBatchService.BuildHeaders(allKeys));

        // 故意逆序传入：输出列序仍以元数据为准。
        Assert.Equal(new[] { "绩效", "项目名称", "利润", "项目ID（勿修改）" },
            PerformanceBatchService.BuildHeaders(
                new[] { "Profit", "ProjectId", "Name", "Performance" }));

        Assert.Equal(new[] { "绩效", "项目ID（勿修改）" },
            PerformanceBatchService.BuildHeaders(
                new[] { "NoSuchField", "ProjectId", "Performance" }));

        Assert.Throws<ArgumentException>(
            () => PerformanceBatchService.BuildHeaders(new[] { "Name" }));
    }

    [Fact(DisplayName = "TC-PBATCH-EXP-04 勾选子集：标题/数据列序正确，金额格式与校验随列下标重建")]
    public void Export_Subset_RebuildsHeadersValuesAndFormats()
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        var path = NewTempPath();
        try
        {
            // 锁定两列 + 项目名称 + 利润（原本第 3/12 列，过滤后变为第 2/3 列）。
            PerformanceBatchService.Export(SampleRows(), path,
                new[] { "Profit", "ProjectId", "Name", "Performance" });

            using var pkg = new ExcelPackage(new FileInfo(path));
            var sheet = pkg.Workbook.Worksheets[0];

            Assert.Equal(4, sheet.Dimension.End.Column);
            Assert.Equal(new[] { "绩效", "项目名称", "利润", "项目ID（勿修改）" },
                Enumerable.Range(1, 4).Select(c => sheet.Cells[1, c].Text).ToArray());

            Assert.Equal("是", sheet.Cells[2, 1].Text);
            Assert.Equal("甲项目", sheet.Cells[2, 2].Text);
            Assert.Equal(600m, Convert.ToDecimal(sheet.Cells[2, 3].Value));
            Assert.Equal(101d, sheet.Cells[2, 4].GetValue<double>());

            Assert.Equal("否", sheet.Cells[3, 1].Text);
            Assert.Equal("乙项目", sheet.Cells[3, 2].Text);
            Assert.Equal(1500m, Convert.ToDecimal(sheet.Cells[3, 3].Value));
            Assert.Equal(102d, sheet.Cells[3, 4].GetValue<double>());

            // 金额格式按实际勾选列下标重建：利润原第 12 列 → 现第 3 列。
            Assert.Equal("#,##0.00", sheet.Cells[2, 3].Style.Numberformat.Format);

            // 绩效列仍是第 1 列：是/否下拉覆盖全部数据行。
            Assert.Single(sheet.DataValidations);
            Assert.Equal(1, sheet.DataValidations.First().Address.Start.Column);
            Assert.Equal(3, sheet.DataValidations.First().Address.End.Row);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact(DisplayName = "TC-PBATCH-EXP-05 缺锁定列/空/null 勾选 → 参数异常且不写文件")]
    public void Export_MissingRequiredKeys_ThrowsArgumentException()
    {
        var path = NewTempPath();
        try
        {
            var rows = SampleRows();
            Assert.Throws<ArgumentException>(
                () => PerformanceBatchService.Export(rows, path, new[] { "Name", "Profit" }));
            Assert.Throws<ArgumentException>(
                () => PerformanceBatchService.Export(rows, path, new[] { "Performance" }));
            Assert.Throws<ArgumentException>(
                () => PerformanceBatchService.Export(rows, path, Array.Empty<string>()));
            Assert.Throws<ArgumentNullException>(
                () => PerformanceBatchService.Export(rows, path, null!));

            Assert.False(File.Exists(path));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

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
