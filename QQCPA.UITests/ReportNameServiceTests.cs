using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ReportNameServiceTests
{
    [Theory]
    [InlineData("北京全企2026审计", "年报审计", "北京全企2026审计-年报审计")]
    [InlineData("北京全企2026审计", null, "北京全企2026审计")]
    [InlineData(null, "年报审计", "年报审计")]
    [InlineData("", "", "")]
    public void Build_CombinesProjectAndSubService(string? project, string? sub, string expected)
    {
        Assert.Equal(expected, ReportNameService.Build(project, sub));
    }

    [Fact(DisplayName = "TC-RPTNAME-01 报告子类为空时回退项目子服务类型")]
    public void RefreshForReport_FallsBackToProjectSubService()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0, reportId = 0;
        try
        {
            string expected;
            using (var db = new SageLightDbContext())
            {
                var sub = db.SysFileDictionaries.AsNoTracking()
                    .Where(d => d.FileType == "ServiceSystem" && d.ParentId != null)
                    .OrderBy(d => d.FileDictionaryId)
                    .First();
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_报告名称_" + Guid.NewGuid().ToString("N")[..8],
                    InstitutionId = 1,
                    ReferenceId = 1,
                    Annual = "2026",
                    ServiceTypeId = sub.ParentId!.Value,
                    SubServiceTypeId = sub.FileDictionaryId,
                    CreateTime = DateTime.Now,
                    Status = 0
                };
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                var report = new ProjReportInfo
                {
                    ProjectId = projectId,
                    CreateTime = DateTime.Now
                };
                db.ProjReportInfos.Add(report);
                db.SaveChanges();
                reportId = report.ReportId;

                expected = project.Name + "-" + sub.Name;
                ReportNameService.RefreshForReport(db, report);
                db.SaveChanges();
            }

            using (var db = new SageLightDbContext())
            {
                Assert.Equal(expected, db.ProjReportInfos.Find(reportId)!.ReportName);
            }
        }
        finally
        {
            using var db = new SageLightDbContext();
            var r = db.ProjReportInfos.Find(reportId);
            if (r != null) db.ProjReportInfos.Remove(r);
            var p = db.ProjBaseInfos.Find(projectId);
            if (p != null) db.ProjBaseInfos.Remove(p);
            db.SaveChanges();
        }
    }

    [Fact(DisplayName = "TC-RPTNAME-02 RefreshForProject 更新项目全部报告并返回数量")]
    public void RefreshForProject_UpdatesAllReportsAndReturnsCount()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0;
        var reportIds = new List<int>();
        try
        {
            string expected;
            using (var db = new SageLightDbContext())
            {
                var sub = db.SysFileDictionaries.AsNoTracking()
                    .Where(d => d.FileType == "ServiceSystem" && d.ParentId != null)
                    .OrderBy(d => d.FileDictionaryId)
                    .First();
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_报告名称_批次_" + Guid.NewGuid().ToString("N")[..8],
                    InstitutionId = 1,
                    ReferenceId = 1,
                    Annual = "2026",
                    ServiceTypeId = sub.ParentId!.Value,
                    SubServiceTypeId = sub.FileDictionaryId,
                    CreateTime = DateTime.Now,
                    Status = 0
                };
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                for (var i = 0; i < 2; i++)
                {
                    var report = new ProjReportInfo
                    {
                        ProjectId = projectId,
                        CreateTime = DateTime.Now
                    };
                    db.ProjReportInfos.Add(report);
                    db.SaveChanges();
                    reportIds.Add(report.ReportId);
                }

                // 改名并清空子服务类型，验证刷新会重新生成全部报告名称。
                var newName = project.Name + "_改名";
                project.Name = newName;
                project.SubServiceTypeId = null;
                db.SaveChanges();
                expected = newName;

                var count = ReportNameService.RefreshForProject(db, projectId);
                Assert.Equal(2, count);
                db.SaveChanges();
            }

            using (var db = new SageLightDbContext())
            {
                var rows = db.ProjReportInfos.AsNoTracking()
                    .Where(r => r.ProjectId == projectId)
                    .ToList();
                Assert.Equal(2, rows.Count);
                Assert.All(rows, r => Assert.Equal(expected, r.ReportName));
            }
        }
        finally
        {
            using var db = new SageLightDbContext();
            foreach (var id in reportIds)
            {
                var r = db.ProjReportInfos.Find(id);
                if (r != null) db.ProjReportInfos.Remove(r);
            }
            var p = db.ProjBaseInfos.Find(projectId);
            if (p != null) db.ProjBaseInfos.Remove(p);
            db.SaveChanges();
        }
    }
}
