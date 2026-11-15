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
public sealed class RealPayableImportTests
{
    public RealPayableImportTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-RP-IMP-02 同文件已保留金额会扣减应付余额")]
    public void ValidateProjectPayable_WithPendingAllocation_BlocksOverAllocation()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        using var db = new SageLightDbContext();
        var pending = new Dictionary<int, decimal>
        {
            [project.ProjectId] = project.Remaining / 2m
        };

        var error = RealPayableSplitService.ValidateProjectPayable(
            new[] { new RealPayableSplitService.SplitEntry(
                project.ContractId, project.ProjectId, project.Remaining) },
            realPayableId: 0,
            db: db,
            pendingByProject: pending);

        Assert.NotNull(error);
        Assert.Contains("超过项目应付余额", error);
    }

    [Fact(DisplayName = "TC-RP-IMP-03 模板包含五个 sheet 与表头")]
    public void CreateTemplate_WritesFiveSheetsWithHeaders()
    {
        var path = Path.Combine(Path.GetTempPath(), $"rp-template-{Guid.NewGuid():N}.xlsx");
        try
        {
            RealPayableImportService.CreateTemplate(path);
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var pkg = new ExcelPackage(new FileInfo(path));
            Assert.Equal(
                new[] { "实付信息", "已付信息", "项目参考", "机构账户参考", "付款方式类型参考" },
                pkg.Workbook.Worksheets.Select(s => s.Name).ToArray());

            var master = pkg.Workbook.Worksheets["实付信息"];
            Assert.Equal("实付单标识", master.Cells[1, 1].Text);
            Assert.Equal("实付金额", master.Cells[1, 3].Text);
            Assert.Contains("A001", master.Cells[2, 1].Text);

            var detail = pkg.Workbook.Worksheets["已付信息"];
            Assert.Equal("项目ID（勿修改）", detail.Cells[1, 2].Text);
            Assert.Equal("付款类型ID", detail.Cells[1, 4].Text);

            Assert.True(pkg.Workbook.Worksheets["项目参考"].Dimension.End.Row >= 1);
            Assert.True(pkg.Workbook.Worksheets["机构账户参考"].Dimension.End.Row >= 1);
            Assert.True(pkg.Workbook.Worksheets["付款方式类型参考"].Dimension.End.Row >= 1);
        }
        finally { File.Delete(path); }
    }
}
