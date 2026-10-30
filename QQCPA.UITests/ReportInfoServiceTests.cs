using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ReportInfoServiceTests
{
    [Fact(DisplayName = "TC-RPTCRUD-01 新增报告写入未启动状态与流程GUID")]
    public void Create_SetsNotStartAndGuid()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0, reportId = 0;
        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = TestProject(db);
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                var report = ReportInfoService.Create(db, projectId, BackendSession.LoginAsTestUser().UserId);
                reportId = report.ReportId;
                Assert.Equal((short)90, report.Status);
                Assert.False(string.IsNullOrWhiteSpace(report.TransationGuid));
                Assert.Equal(project.Name, report.ReportName);
            }
        }
        finally { Cleanup(reportId, projectId); }
    }

    [Fact(DisplayName = "TC-RPTCRUD-02 保存报告重算名称；有修改记录时拒绝删除")]
    public void Save_RecalculatesName_AndDeleteProtectsSignRecords()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0, reportId = 0;
        try
        {
            using (var db = new SageLightDbContext())
            {
                var sub = db.SysFileDictionaries.AsNoTracking()
                    .First(d => d.FileType == "ServiceSystem" && d.ParentId != null);
                var project = TestProject(db);
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                var report = ReportInfoService.Create(db, projectId, 211);
                reportId = report.ReportId;

                ReportInfoService.Save(db, report, new ReportInfoInput
                {
                    SunReportNumber = "UITEST-SUB-01",
                    SunServiceTypeId = sub.FileDictionaryId,
                    ReportNum = 3,
                    PreventMark = "UITEST-FM-01"
                });

                Assert.Equal(project.Name + "-" + sub.Name, report.ReportName);
                Assert.Equal(3, report.ReportNum);

                db.ProjSignReports.Add(new ProjSignReport
                {
                    ReportId = reportId,
                    Title = "UITEST_修改",
                    CreateTime = DateTime.Now
                });
                db.SaveChanges();
                Assert.True(ReportInfoService.HasSignRecords(db, reportId));
                Assert.False(ReportInfoService.Delete(db, reportId));
            }
        }
        finally { Cleanup(reportId, projectId); }
    }

    [Fact(DisplayName = "TC-RPTCRUD-NUM-01 保存报告自动生成编号且再次保存不变")]
    public void Save_AssignsImmutableReportNumber()
    {
        var user = BackendSession.LoginAsTestUser();
        int projectId = 0, reportId = 0;
        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = TestProject(db);
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                var report = ReportInfoService.Create(db, projectId, user.UserId);
                reportId = report.ReportId;

                ReportInfoService.Save(db, report, new ReportInfoInput
                {
                    SunServiceTypeId = 5,
                    SunReportNumber = "UITEST-主报告"
                });
                Assert.False(string.IsNullOrWhiteSpace(report.ReportNumber));
                Assert.EndsWith("0001", report.ReportNumber);
                Assert.False(string.IsNullOrWhiteSpace(report.ReportFolderName));
                var first = report.ReportNumber;

                ReportInfoService.Save(db, report, new ReportInfoInput
                {
                    SunServiceTypeId = 5,
                    SunReportNumber = "UITEST-主报告"
                });
                Assert.Equal(first, report.ReportNumber);
            }
        }
        finally { Cleanup(reportId, projectId); }
    }

    private static ProjBaseInfo TestProject(SageLightDbContext db) => new()
    {
        Name = "UITEST_报告CRUD_" + Guid.NewGuid().ToString("N")[..8],
        InstitutionId = 1,
        ReferenceId = 1,
        Annual = "2026",
        ServiceTypeId = db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileType == "ServiceSystem" && d.Level == 2)
            .Select(d => d.FileDictionaryId).First(),
        CreateTime = DateTime.Now,
        Status = 0
    };

    private static void Cleanup(int reportId, int projectId)
    {
        using var db = new SageLightDbContext();
        foreach (var s in db.ProjSignReports.Where(s => s.ReportId == reportId).ToList())
            db.ProjSignReports.Remove(s);
        var r = db.ProjReportInfos.Find(reportId);
        if (r != null) db.ProjReportInfos.Remove(r);
        var p = db.ProjBaseInfos.Find(projectId);
        if (p != null) db.ProjBaseInfos.Remove(p);
        db.SaveChanges();
    }
}
