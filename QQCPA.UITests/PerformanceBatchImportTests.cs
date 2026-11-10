using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class PerformanceBatchImportTests
{
    private readonly ITestOutputHelper _out;
    public PerformanceBatchImportTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-PBATCH-IMP-01 逐行继续：成功/无变化/非法值/不存在/重复")]
    public void Import_ContinuesPerRow_AndReportsFailures()
    {
        TestConfigBootstrap.Ensure();
        using var db = new SageLightDbContext();
        var samples = db.ProjBaseInfos.AsNoTracking()
            .OrderBy(p => p.ProjectId).Take(4)
            .Select(p => new { p.ProjectId, p.ProjectNumber, p.Name, p.IsPerformance })
            .ToList();
        Assert.Equal(4, samples.Count);

        var originals = samples.ToDictionary(s => s.ProjectId, s => s.IsPerformance);
        var path = Path.Combine(Path.GetTempPath(), $"perf-imp-{Guid.NewGuid():N}.xlsx");
        try
        {
            var a = samples[0];
            var b = samples[1];
            var c = samples[2];
            var d = samples[3];

            WriteXlsx(path, new (string id, string perf)[]
            {
                (a.ProjectId.ToString(), !(a.IsPerformance ?? false) ? "是" : "否"), // 成功
                (b.ProjectId.ToString(), (b.IsPerformance ?? false) ? "是" : "否"),  // 无变化
                (c.ProjectId.ToString(), "随便"),                                     // 非法值
                ("999999999", "是"),                                                   // 不存在
                ("999999998", "随便"),                                                 // 不存在 + 非法值 → 先报项目不存在
                (d.ProjectId.ToString(), "是"),                                        // 重复1
                (d.ProjectId.ToString(), "否"),                                        // 重复2
            });

            // 用同步收集器：xUnit 线程没有 SynchronizationContext，Progress<T> 会异步投递，
            // 断言时列表可能还没填完。
            var reports = new CollectProgress();
            var result = PerformanceBatchService.Import(path, reports);

            _out.WriteLine(string.Join("\n", result.Rows.Select(
                r => $"{r.RowNo}:{r.ProjectId}:{r.IsSuccess}:{r.Message}")));

            Assert.Equal(7, result.Total);
            Assert.Equal(2, result.Success);
            Assert.Equal(5, result.Fail);
            Assert.Contains(result.Rows, r => r.Message == "文件内项目ID重复" && !r.IsSuccess);
            Assert.Contains(result.Rows, r => r.Message == "项目不存在" && !r.IsSuccess);
            Assert.Contains(result.Rows, r => r.Message == "绩效值应为 是/否" && !r.IsSuccess);
            // 校验顺序：不存在的项目 + 非法绩效值 → 报「项目不存在」而非「绩效值非法」。
            Assert.Contains(result.Rows,
                r => r.ProjectId == 999999998 && r.Message == "项目不存在" && !r.IsSuccess);
            Assert.NotEmpty(reports.Items);
            Assert.Equal(7, reports.Items.Last().Done);
            Assert.Equal(7, reports.Items.Last().Total);
            Assert.Contains(reports.Items, p => p.Current?.StartsWith("正在更新：") == true);

            using var check = new SageLightDbContext();
            var aNow = check.ProjBaseInfos.AsNoTracking()
                .Where(p => p.ProjectId == a.ProjectId).Select(p => p.IsPerformance).Single();
            Assert.Equal(!(a.IsPerformance ?? false), aNow);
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

    [Fact(DisplayName = "TC-PBATCH-IMP-02 混合值：两个项目分别写入是/否")]
    public void Import_MixedValues_UpdatesBothProjects()
    {
        TestConfigBootstrap.Ensure();
        using var db = new SageLightDbContext();
        var samples = db.ProjBaseInfos.AsNoTracking()
            .OrderBy(p => p.ProjectId).Take(2)
            .Select(p => new { p.ProjectId, p.IsPerformance })
            .ToList();
        Assert.Equal(2, samples.Count);

        var originals = samples.ToDictionary(s => s.ProjectId, s => s.IsPerformance);
        var path = Path.Combine(Path.GetTempPath(), $"perf-mix-{Guid.NewGuid():N}.xlsx");
        try
        {
            // 同一文件内相反值：一个 是、一个 否。
            WriteXlsx(path, new (string id, string perf)[]
            {
                (samples[0].ProjectId.ToString(), "是"),
                (samples[1].ProjectId.ToString(), "否"),
            });

            var result = PerformanceBatchService.Import(path);
            Assert.Equal(2, result.Total);
            Assert.Equal(2, result.Success);

            using var check = new SageLightDbContext();
            var values = check.ProjBaseInfos.AsNoTracking()
                .Where(p => p.ProjectId == samples[0].ProjectId
                         || p.ProjectId == samples[1].ProjectId)
                .Select(p => new { p.ProjectId, p.IsPerformance })
                .ToList();
            Assert.True(values.Single(v => v.ProjectId == samples[0].ProjectId).IsPerformance);
            Assert.False(values.Single(v => v.ProjectId == samples[1].ProjectId).IsPerformance);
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

    private static void WriteXlsx(string path, IEnumerable<(string id, string perf)> rows)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        using var pkg = new ExcelPackage();
        var sheet = pkg.Workbook.Worksheets.Add("Sheet1");
        sheet.Cells[1, 1].Value = "绩效";
        sheet.Cells[1, 2].Value = "项目编号";
        sheet.Cells[1, 3].Value = "项目ID（勿修改）";
        var r = 2;
        foreach (var (id, perf) in rows)
        {
            sheet.Cells[r, 1].Value = perf;
            sheet.Cells[r, 3].Value = id;
            r++;
        }
        pkg.SaveAs(new FileInfo(path));
    }

    private sealed class CollectProgress : IProgress<PerformanceBatchProgress>
    {
        public List<PerformanceBatchProgress> Items { get; } = new();
        public void Report(PerformanceBatchProgress value) => Items.Add(value);
    }
}
