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
                (d.ProjectId.ToString(), "是"),                                        // 重复1
                (d.ProjectId.ToString(), "否"),                                        // 重复2
            });

            // 用同步收集器：xUnit 线程没有 SynchronizationContext，Progress<T> 会异步投递，
            // 断言时列表可能还没填完。
            var reports = new CollectProgress();
            var result = PerformanceBatchService.Import(path, reports);

            _out.WriteLine(string.Join("\n", result.Rows.Select(
                r => $"{r.RowNo}:{r.ProjectId}:{r.IsSuccess}:{r.Message}")));

            Assert.Equal(6, result.Total);
            Assert.Equal(2, result.Success);
            Assert.Equal(4, result.Fail);
            Assert.Contains(result.Rows, r => r.Message == "文件内项目ID重复" && !r.IsSuccess);
            Assert.Contains(result.Rows, r => r.Message == "项目不存在" && !r.IsSuccess);
            Assert.Contains(result.Rows, r => r.Message == "绩效值应为 是/否" && !r.IsSuccess);
            Assert.NotEmpty(reports.Items);
            Assert.Equal(6, reports.Items.Last().Done);
            Assert.Equal(6, reports.Items.Last().Total);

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
