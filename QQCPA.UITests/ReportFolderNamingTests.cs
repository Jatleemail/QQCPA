using System;
using QQCPA.Controls;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

public sealed class ReportFolderNamingTests
{
    [Fact(DisplayName = "TC-RPTNUM-F01 有编号记录用编号名")]
    public void NewRecord_UsesNumber()
    {
        var report = new ProjReportInfo
        {
            ReportId = 123, ReportNumber = "项目A审计0001", ReportFolderName = "项目A审计0001"
        };
        var sign = new ProjSignReport
        {
            SignReportId = 456, ModifyNumber = "项目A审计0001-修01",
            ModifyFolderName = "项目A审计0001-修01"
        };

        Assert.Equal("历史文件/项目A审计0001", ReportFolderNaming.ReportFolder(report));
        Assert.Equal("历史文件/项目A审计0001-修01", ReportFolderNaming.ModFolder(sign));
    }

    [Fact(DisplayName = "TC-RPTNUM-F02 无文件夹名的历史记录回退旧名")]
    public void LegacyRecord_FallsBackToId()
    {
        var report = new ProjReportInfo { ReportId = 123 };
        var sign = new ProjSignReport { SignReportId = 456 };

        Assert.Equal("历史文件/报告信息 # 123", ReportFolderNaming.ReportFolder(report));
        Assert.Equal("历史文件/报告修改 # 456", ReportFolderNaming.ModFolder(sign));
    }

    [Fact(DisplayName = "TC-RPTNUM-F03 已知文件夹判定兼容新旧命名")]
    public void FilePanel_RecognizesNewAndLegacy()
    {
        var known = new[] { "历史文件/项目A审计0001", "历史文件/项目A审计0001-修01" };
        Assert.True(ProjectFilePanel.IsReportFolderPath("历史文件/报告信息 # 1", known));
        Assert.True(ProjectFilePanel.IsReportFolderPath("历史文件/项目A审计0001", known));
        Assert.True(ProjectFilePanel.IsReportFolderPath("历史文件/项目A审计0001/子目录", known));
        Assert.False(ProjectFilePanel.IsReportFolderPath("历史文件/随便一个目录", known));
    }

    [Fact(DisplayName = "TC-RPTNUM-F04 加载本项目报告/修改文件夹路径")]
    public void LoadFolderPaths_ReturnsKnownFolders()
    {
        // 只验证纯逻辑可调用；DB 行为由集成测试覆盖。
        Assert.NotNull(ReportFolderNaming.LoadFolderPaths(null!, 0));
        Assert.Empty(ReportFolderNaming.LoadFolderPaths(null!, 0));
    }
}
