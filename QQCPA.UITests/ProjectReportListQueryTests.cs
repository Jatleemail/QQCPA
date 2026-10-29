using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ProjectReportListQueryTests
{
    [Fact(DisplayName = "TC-RPTLIST-02 关键字查询只返回匹配报告")]
    public void BuildListSql_FiltersByKeyword()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0, matchReportId = 0, otherReportId = 0;
        var fragment = "UITEST-KW-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_报告列表_KW_" + Guid.NewGuid().ToString("N")[..8],
                    InstitutionId = 1,
                    ReferenceId = 1,
                    Annual = "2026",
                    ServiceTypeId = 5,
                    CreateTime = DateTime.Now,
                    Status = 0
                };
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                var match = ReportInfoService.Create(db, projectId, 211);
                matchReportId = match.ReportId;
                ReportInfoService.Save(db, match, new ReportInfoInput
                {
                    SunReportNumber = fragment + "-MATCH",
                    ReportNum = 1
                });

                var other = ReportInfoService.Create(db, projectId, 211);
                otherReportId = other.ReportId;
                ReportInfoService.Save(db, other, new ReportInfoInput
                {
                    SunReportNumber = "UITEST-KW-OTHER",
                    ReportNum = 2
                });
            }

            using (var db = new SageLightDbContext())
            {
                var sql = ProjectReportListPage.BuildListSql(fragment);
                Assert.Contains("LIKE @p0", sql);

                var rows = db.ProjectReportListRows
                    .FromSqlRaw(sql, $"%{fragment}%")
                    .AsNoTracking()
                    .ToList();

                var row = Assert.Single(rows);
                Assert.Equal(matchReportId, row.ReportId);
                Assert.NotEqual(otherReportId, row.ReportId);
            }
        }
        finally
        {
            using var db = new SageLightDbContext();
            foreach (var id in new[] { matchReportId, otherReportId })
            {
                var r = db.ProjReportInfos.Find(id);
                if (r != null) db.ProjReportInfos.Remove(r);
            }
            var p = db.ProjBaseInfos.Find(projectId);
            if (p != null) db.ProjBaseInfos.Remove(p);
            db.SaveChanges();
        }
    }

    [Fact(DisplayName = "TC-RPTLIST-03 状态列：90→潜在、93→审核、NULL→完结")]
    public void BaseSql_MapsStatusName()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0;
        var reportIds = new List<int>();
        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_报告状态_" + Guid.NewGuid().ToString("N")[..8],
                    InstitutionId = 1,
                    ReferenceId = 1,
                    Annual = "2026",
                    ServiceTypeId = 5,
                    CreateTime = DateTime.Now,
                    Status = 0
                };
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                for (var i = 0; i < 3; i++)
                {
                    var report = ReportInfoService.Create(db, projectId, 211);
                    reportIds.Add(report.ReportId);
                }

                db.Database.ExecuteSqlRaw(
                    "UPDATE Proj_ReportInfo SET Status = 93 WHERE ReportID = {0}", reportIds[1]);
                db.Database.ExecuteSqlRaw(
                    "UPDATE Proj_ReportInfo SET Status = NULL WHERE ReportID = {0}", reportIds[2]);
            }

            using (var db = new SageLightDbContext())
            {
                var rows = db.ProjectReportListRows
                    .FromSqlRaw(ProjectReportListPage.BaseSql
                        + " WHERE r.ReportID IN ({0},{1},{2})", reportIds[0], reportIds[1], reportIds[2])
                    .AsNoTracking()
                    .ToDictionary(r => r.ReportId);

                Assert.Equal("潜在", rows[reportIds[0]].StatusName);
                Assert.Equal("审核", rows[reportIds[1]].StatusName);
                Assert.Equal("完结", rows[reportIds[2]].StatusName);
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

    [Fact(DisplayName = "TC-RPTLIST-01 列表 SQL 映射报告名称/项目/客户/签字人")]
    public void BaseSql_MapsAllColumns()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0, reportId = 0;
        try
        {
            using (var db = new SageLightDbContext())
            {
                var sub = db.SysFileDictionaries.AsNoTracking()
                    .First(d => d.FileType == "ServiceSystem" && d.ParentId != null);
                var customer = db.CustOrganizations.AsNoTracking().First();
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_报告列表_" + Guid.NewGuid().ToString("N")[..8],
                    InstitutionId = 1,
                    ReferenceId = 1,
                    Annual = "2026",
                    ServiceTypeId = sub.ParentId!.Value,
                    SubServiceTypeId = sub.FileDictionaryId,
                    CustomerIds = customer.CustId.ToString(),
                    ProjectNumber = "UITEST-PN-01",
                    CreateTime = DateTime.Now,
                    Status = 0
                };
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                // Proj_BaseInfo 的 InsertProjectName 触发器会用 F_GetProjectNumber 覆盖
                // ProjectNumber（2026 年度无编号规则时写成 NULL）。这里在插入后显式回填，
                // 触发器只在 ReferenceID/InstitutionID/ServiceTypeID/Annual/SequenceNumber
                // 变化时才重算，故本 UPDATE 不会再被覆盖。
                db.Database.ExecuteSqlRaw(
                    "UPDATE Proj_BaseInfo SET ProjectNumber = {0} WHERE ProjectID = {1}",
                    "UITEST-PN-01", projectId);

                var report = ReportInfoService.Create(db, projectId, 211);
                reportId = report.ReportId;
                ReportInfoService.Save(db, report, new ReportInfoInput
                {
                    SunReportNumber = "UITEST-SUB-02",
                    SunServiceTypeId = sub.FileDictionaryId,
                    ReportNum = 2,
                    PreventMark = "UITEST-FM-02",
                    AccountantLeader = "211"
                });
            }

            using (var db = new SageLightDbContext())
            {
                var row = db.ProjectReportListRows
                    .FromSqlRaw(ProjectReportListPage.BaseSql + " WHERE r.ReportID = {0}", reportId)
                    .AsNoTracking().First();
                Assert.StartsWith("UITEST_报告列表_", row.ProjectName);
                Assert.Equal("UITEST-SUB-02", row.SunReportNumber);
                Assert.Equal(2, row.ReportNum);
                Assert.Equal("UITEST-FM-02", row.PreventMark);
                Assert.Equal("UITEST-PN-01", row.ProjectNumber);
                Assert.False(string.IsNullOrWhiteSpace(row.CustomerName));
                Assert.Contains("刘建伟", row.AccountantLeaderName);
                Assert.Contains("-", row.ReportName);
                Assert.Equal("潜在", row.StatusName);   // ReportInfoService.Create 默认 90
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
}
