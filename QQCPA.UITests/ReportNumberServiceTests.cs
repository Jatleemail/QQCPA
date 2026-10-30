using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ReportNumberServiceTests
{
    public ReportNumberServiceTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-RPTNUM-01 报告编号格式 = 项目名称+服务子类+四位序号")]
    public void BuildReportNumber_Format()
    {
        Assert.Equal("苏伊士环境科技(北京)有限公司2026审计审计0001",
            ReportNumberService.BuildReportNumber(
                "苏伊士环境科技(北京)有限公司2026审计", "审计", 1));
        Assert.Equal("甲乙丙工程咨询0007",
            ReportNumberService.BuildReportNumber("甲乙丙", "工程咨询", 7));
        Assert.Equal("0000", ReportNumberService.BuildReportNumber(null, null, 0));
    }

    [Fact(DisplayName = "TC-RPTNUM-02 修改编号格式 = 报告编号-修NN")]
    public void BuildModifyNumber_Format()
    {
        Assert.Equal("甲乙丙工程咨询0007-修01",
            ReportNumberService.BuildModifyNumber("甲乙丙工程咨询0007", 1));
        Assert.Equal("甲乙丙工程咨询0007-修12",
            ReportNumberService.BuildModifyNumber("甲乙丙工程咨询0007", 12));
    }

    [Fact(DisplayName = "TC-RPTNUM-03 超长文件夹名截断且保留序号")]
    public void TruncateFolderName_KeepsSuffix()
    {
        var number = new string('项', 260) + "0001";
        var truncated = ReportNumberService.TruncateFolderName(number);
        Assert.Equal(200, truncated.Length);
        Assert.EndsWith("0001", truncated);

        var modify = new string('项', 260) + "0001-修01";
        var modifyTruncated = ReportNumberService.TruncateFolderName(modify);
        Assert.Equal(200, modifyTruncated.Length);
        Assert.EndsWith("-修01", modifyTruncated);
    }

    [Fact(DisplayName = "TC-RPTNUM-04 同项目同子类序号递增，不同子类互不影响，生成后不变")]
    public void EnsureReportNumber_SequencePerProjectAndSubService()
    {
        int projectId = 0;
        try
        {
            using var db = new SageLightDbContext();
            var project = new ProjBaseInfo
            {
                Name = "UITEST_编号_" + Guid.NewGuid().ToString("N")[..6],
                InstitutionId = 1,
                ReferenceId = 1,
                Annual = "2026",
                ServiceTypeId = 5,
                SubServiceTypeId = 5,
                CreateTime = DateTime.Now,
                Status = 90
            };
            db.ProjBaseInfos.Add(project);
            db.SaveChanges();
            projectId = project.ProjectId;

            var a = ReportInfoService.Create(db, projectId, 211);
            a.SunServiceTypeId = 5;
            var numA = ReportNumberService.EnsureReportNumber(db, a);

            var b = ReportInfoService.Create(db, projectId, 211);
            b.SunServiceTypeId = 5;
            var numB = ReportNumberService.EnsureReportNumber(db, b);

            var c = ReportInfoService.Create(db, projectId, 211);
            c.SunServiceTypeId = 6;
            var numC = ReportNumberService.EnsureReportNumber(db, c);

            Assert.NotNull(numA);
            Assert.NotNull(numB);
            Assert.EndsWith("0001", numA);
            Assert.EndsWith("0002", numB);
            Assert.EndsWith("0001", numC);
            Assert.NotEqual(numA, numB);

            // 改子类后编号不变
            a.SunServiceTypeId = 6;
            Assert.Equal(numA, ReportNumberService.EnsureReportNumber(db, a));
        }
        finally
        {
            CleanupProject(projectId);
        }
    }

    [Fact(DisplayName = "TC-RPTNUM-05 修改编号按报告内递增")]
    public void NextModifyNumber_SequencePerReport()
    {
        int projectId = 0;
        try
        {
            using var db = new SageLightDbContext();
            var project = new ProjBaseInfo
            {
                Name = "UITEST_修改编号_" + Guid.NewGuid().ToString("N")[..6],
                InstitutionId = 1, ReferenceId = 1, Annual = "2026",
                ServiceTypeId = 5, SubServiceTypeId = 5,
                CreateTime = DateTime.Now, Status = 90
            };
            db.ProjBaseInfos.Add(project);
            db.SaveChanges();
            projectId = project.ProjectId;

            var report = ReportInfoService.Create(db, projectId, 211);
            report.SunServiceTypeId = 5;
            var reportNumber = ReportNumberService.EnsureReportNumber(db, report);
            Assert.NotNull(reportNumber);

            Assert.Equal(reportNumber + "-修01", ReportNumberService.NextModifyNumber(db, report));
            db.ProjSignReports.Add(new ProjSignReport
            {
                ReportId = report.ReportId, Title = "第一次修改",
                ModifyNumber = reportNumber + "-修01", CreateTime = DateTime.Now
            });
            db.SaveChanges();
            Assert.Equal(reportNumber + "-修02", ReportNumberService.NextModifyNumber(db, report));
        }
        finally
        {
            CleanupProject(projectId);
        }
    }

    private static void CleanupProject(int projectId)
    {
        if (projectId == 0) return;
        using var db = new SageLightDbContext();
        var reportIds = db.ProjReportInfos.Where(r => r.ProjectId == projectId)
            .Select(r => r.ReportId).ToList();
        db.ProjSignReports.Where(s => reportIds.Contains(s.ReportId)).ExecuteDelete();
        db.ProjReportInfos.Where(r => r.ProjectId == projectId).ExecuteDelete();
        db.ProjBaseInfos.Where(p => p.ProjectId == projectId).ExecuteDelete();
    }
}
