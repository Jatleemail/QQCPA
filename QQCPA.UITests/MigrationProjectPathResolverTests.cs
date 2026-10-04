using System;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.MigrationTool;
using Xunit;

namespace QQCPA.UITests;

/// <summary>项目文件迁移路径解析规则（spec 2026-10-04 §3 映射表）。
/// 纯规则用注入委托直测；两跳 SQL 用真库实证样例 ID（2026-10-04 库中验证过）。 </summary>
[Collection("QQCPA Backend")]
public class MigrationProjectPathResolverTests
{
    private static readonly Func<int, bool> Exists = _ => true;
    private static readonly Func<int, int?> NotFound = _ => null;

    // TC-MPR-04 构造 SageLightDbContext 需要连接串：testhost 下 ConfigurationManager
    // 读不到被测程序集 .config，须先注入（与仓库其他后端直测类的约定一致）。
    public MigrationProjectPathResolverTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-MPR-01 Base/Communication/Summary：id 即项目ID，分类映射中文目录名")]
    public void DirectCategories_MapToChineseFolder()
    {
        Assert.Equal(new ProjectTarget(47834, "基本信息"),
            ProjectPathResolver.Resolve("Base", 47834, Exists, NotFound, NotFound));
        Assert.Equal(new ProjectTarget(5, "沟通记录"),
            ProjectPathResolver.Resolve("Communication", 5, Exists, NotFound, NotFound));
        Assert.Equal(new ProjectTarget(6, "总结"),
            ProjectPathResolver.Resolve("Summary", 6, Exists, NotFound, NotFound));
    }

    [Fact(DisplayName = "TC-MPR-02 Base 分类带 # 编号：报告/报告修改")]
    public void ReportCategories_AppendId()
    {
        var report = ProjectPathResolver.Resolve("Report", 53696,
            Exists, _ => 48954, NotFound);
        Assert.NotNull(report);
        Assert.Equal(48954, report!.ProjectId);
        Assert.Equal("报告信息 # 53696", report.CategoryFolder);
        Assert.Equal("48954/历史文件/报告信息 # 53696", report.RelativePath);

        var mod = ProjectPathResolver.Resolve("ReportModification", 2333,
            Exists, rid => rid == 14406 ? 48954 : null, sid => sid == 2333 ? 14406 : null);
        Assert.NotNull(mod);
        Assert.Equal(48954, mod!.ProjectId);
        Assert.Equal("报告修改 # 2333", mod.CategoryFolder);
    }

    [Fact(DisplayName = "TC-MPR-03 解析失败 → null（孤儿）")]
    public void Unresolvable_ReturnsNull()
    {
        Assert.Null(ProjectPathResolver.Resolve("Base", 1, _ => false, NotFound, NotFound));
        Assert.Null(ProjectPathResolver.Resolve("Report", 2, Exists, NotFound, NotFound));
        Assert.Null(ProjectPathResolver.Resolve("ReportModification", 3, Exists, NotFound, NotFound));
        Assert.Null(ProjectPathResolver.Resolve("ReportModification", 4, Exists, _ => 100, _ => null));   // 第一跳断
        Assert.Null(ProjectPathResolver.Resolve("Unknown", 5, Exists, NotFound, NotFound));               // 未知分类
    }

    [Fact(DisplayName = "TC-MPR-04 真库两跳：报告 53696→项目 48954、签发报告 2333→报告 14406")]
    public void RealDb_TwoHopLookups()
    {
        var conn = new SageLightDbContext().Database.GetConnectionString();
        var lookup = new ProjectLookup(conn);
        Assert.True(lookup.ProjectExists(47834));
        Assert.Equal(48954, lookup.ReportToProject(53696));
        Assert.Equal(14406, lookup.SignReportToReport(2333));

        var mod = ProjectPathResolver.Resolve("ReportModification", 2333,
            lookup.ProjectExists, lookup.ReportToProject, lookup.SignReportToReport);
        Assert.NotNull(mod);
        Assert.Equal(lookup.ReportToProject(14406)!.Value, mod!.ProjectId);
    }
}
