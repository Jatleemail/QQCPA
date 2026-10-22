using QQCPA.MigrationTool;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>“主报告”判定：老库没有结构化字段，只能按子编号文本识别（含忽略空白）。</summary>
public class ReportRulesTests
{
    [Theory(DisplayName = "TC-RPTRULE-03 项目列表报告修改文案：0 次留空，其余显示修改N次")]
    [InlineData(0, "")]
    [InlineData(1, "修改1次")]
    [InlineData(12, "修改12次")]
    public void FormatReportChange_Rule(int count, string expected)
    {
        Assert.Equal(expected, ReportRules.FormatReportChange(count));
    }

    [Fact(DisplayName = "TC-RPTRULE-02 报告文件夹命名与迁移工具落点一致")]
    public void ProjectFileLayout_MatchesMigrationTool()
    {
        Assert.Equal(ProjectPathResolver.HistoryRootName, ProjectFileLayout.HistoryRoot);
        Assert.Equal(ProjectPathResolver.ReportCategoryPrefix, ProjectFileLayout.ReportCategoryPrefix);
        Assert.Equal(ProjectPathResolver.ReportModCategoryPrefix, ProjectFileLayout.ReportModCategoryPrefix);
    }

    [Theory(DisplayName = "TC-RPTRULE-01 子编号含“主报告”即主报告，忽略空白")]
    [InlineData("主报告", true)]
    [InlineData("A神州普天主报告", true)]
    [InlineData("主 报告", true)]
    [InlineData("主  报  告", true)]
    [InlineData("子报告", false)]
    [InlineData("主报告补充", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsMainReport_TextRule(string? sunReportNumber, bool expected)
    {
        Assert.Equal(expected, ReportRules.IsMainReport(sunReportNumber));
    }
}
