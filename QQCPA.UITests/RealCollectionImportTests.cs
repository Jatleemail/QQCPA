using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class RealCollectionImportTests
{
    public RealCollectionImportTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-RC-IMP-02 同文件已保留金额会扣减应收余额")]
    public void ValidateProjectReceivable_WithPendingAllocation_BlocksOverAllocation()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        using var db = new SageLightDbContext();
        // 先保留一半，再分配全额：余额仍为正，因此命中「超过应收余额」而非「已收满」。
        var pending = new Dictionary<int, decimal>
        {
            [project.ProjectId] = project.Remaining / 2m
        };

        var error = RealCollectionSplitService.ValidateProjectReceivable(
            new[] { new RealCollectionSplitService.SplitEntry(
                project.ContractId, project.ProjectId, project.Remaining) },
            realCollectionId: 0,
            db: db,
            pendingByProject: pending);

        Assert.NotNull(error);
        Assert.Contains("超过项目应收余额", error);
    }

    [Fact(DisplayName = "TC-RC-IMP-03 模板包含四个 sheet 与表头")]
    public void CreateTemplate_WritesFourSheetsWithHeaders()
    {
        var path = Path.Combine(Path.GetTempPath(), $"rc-template-{Guid.NewGuid():N}.xlsx");
        try
        {
            RealCollectionImportService.CreateTemplate(path);

            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var pkg = new ExcelPackage(new FileInfo(path));
            Assert.Equal(
                new[] { "实收信息", "已收信息", "项目参考", "机构账户参考" },
                pkg.Workbook.Worksheets.Select(s => s.Name).ToArray());

            var real = pkg.Workbook.Worksheets["实收信息"];
            Assert.Equal("实收单标识", real.Cells[1, 1].Text);
            Assert.Equal("实收金额", real.Cells[1, 3].Text);
            Assert.Contains("A001", real.Cells[2, 1].Text);

            var detail = pkg.Workbook.Worksheets["已收信息"];
            Assert.Equal("项目ID（勿修改）", detail.Cells[1, 2].Text);

            Assert.True(pkg.Workbook.Worksheets["项目参考"].Dimension.End.Row >= 1);
            Assert.True(pkg.Workbook.Worksheets["机构账户参考"].Dimension.End.Row >= 1);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
