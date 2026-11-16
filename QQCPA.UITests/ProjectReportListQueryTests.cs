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

    [Fact(DisplayName = "TC-RPTLIST-04 状态列：修改流程 open 行显示当前节点，终端节点按报告状态收口")]
    public void BaseSql_ShowsModifyFlowCurrentNode()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0;
        var reportIds = new List<int>();
        var guids = new List<string>();
        try
        {
            FlowNode nonTerminal1, nonTerminal2, terminal;
            using (var db = new SageLightDbContext())
            {
                // 夹具节点取自真实的 FlowID=15（报告修改流程）定义，避免硬编码节点名。
                var nodes = db.FlowNodes.AsNoTracking()
                    .Where(n => n.FlowId == ModifyFlowId)
                    .OrderBy(n => n.NodeId)
                    .ToList();
                var nonTerminals = nodes.Where(n => !IsTerminalNextNode(n.NextNode)).ToList();
                nonTerminal1 = nonTerminals[0];
                nonTerminal2 = nonTerminals[1];
                terminal = nodes.First(n => IsTerminalNextNode(n.NextNode));

                var project = new ProjBaseInfo
                {
                    Name = "UITEST_报告状态流程_" + Guid.NewGuid().ToString("N")[..8],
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

                // 1) 非终端 open 行 → 节点名。
                var r1 = CreateReport(db, projectId, reportIds);
                guids.Add(AddSign(db, r1.ReportId, DateTime.Now.AddMinutes(-5)));
                AddFlowRow(db, guids[^1], ModifyFlowId, nonTerminal1.NodeId,
                    DateTime.Now.AddMinutes(-5), open: true);

                // 2) 终端节点仍挂 open 行，但报告 Status=94（完成类）→「已结束」。
                var r2 = CreateReport(db, projectId, reportIds);
                db.Database.ExecuteSqlRaw(
                    "UPDATE Proj_ReportInfo SET Status = 94 WHERE ReportID = {0}", r2.ReportId);
                guids.Add(AddSign(db, r2.ReportId, DateTime.Now.AddMinutes(-4)));
                AddFlowRow(db, guids[^1], ModifyFlowId, terminal.NodeId,
                    DateTime.Now.AddMinutes(-4), open: true);

                // 3) 终端节点 + Status 仍在进行中(90) → 不吞节点名。
                var r3 = CreateReport(db, projectId, reportIds);
                guids.Add(AddSign(db, r3.ReportId, DateTime.Now.AddMinutes(-3)));
                AddFlowRow(db, guids[^1], ModifyFlowId, terminal.NodeId,
                    DateTime.Now.AddMinutes(-3), open: true);

                // 4) 多条签署记录：取 CreateTime 最新的那条（先插入的记录 SignReportID 更小，
                //    但仍应胜出），证明排序是 CreateTime 优先、SignReportID 兜底。
                var r4 = CreateReport(db, projectId, reportIds);
                guids.Add(AddSign(db, r4.ReportId, DateTime.Now.AddMinutes(-1)));
                AddFlowRow(db, guids[^1], ModifyFlowId, nonTerminal1.NodeId,
                    DateTime.Now.AddMinutes(-1), open: true);
                guids.Add(AddSign(db, r4.ReportId, DateTime.Now.AddMinutes(-9)));
                AddFlowRow(db, guids[^1], ModifyFlowId, nonTerminal2.NodeId,
                    DateTime.Now.AddMinutes(-9), open: true);

                // 5) 最新签署记录没有 open 行时，不回退旧签署记录的节点。
                var r5 = CreateReport(db, projectId, reportIds);
                guids.Add(AddSign(db, r5.ReportId, DateTime.Now.AddMinutes(-10)));
                AddFlowRow(db, guids[^1], ModifyFlowId, nonTerminal1.NodeId,
                    DateTime.Now.AddMinutes(-10), open: true);
                guids.Add(AddSign(db, r5.ReportId, DateTime.Now.AddMinutes(-2)));
                AddFlowRow(db, guids[^1], ModifyFlowId, nonTerminal2.NodeId,
                    DateTime.Now.AddMinutes(-2), open: false);

                // 6) 同一 TransationGUID 多个 open 行（老库存在 21 个这种 GUID）→ 取 CreateTime 最新。
                //    另插入 IsCurrentDeal=false 且 CompleteTime IS NULL 的更新行，验证它不参与竞争。
                var r6 = CreateReport(db, projectId, reportIds);
                guids.Add(AddSign(db, r6.ReportId, DateTime.Now.AddMinutes(-8)));
                AddFlowRow(db, guids[^1], ModifyFlowId, nonTerminal1.NodeId,
                    DateTime.Now.AddMinutes(-8), open: true);
                AddFlowRow(db, guids[^1], ModifyFlowId, nonTerminal2.NodeId,
                    DateTime.Now.AddMinutes(-7), open: true);
                AddFlowRow(db, guids[^1], ModifyFlowId, terminal.NodeId,
                    DateTime.Now.AddMinutes(-6), open: true, isCurrentDeal: false);

                // 7) 最新签署记录 GUID 为 NULL：不回退更早的签署记录，也不匹配老库 NULL GUID 流转行。
                var r7 = CreateReport(db, projectId, reportIds);
                guids.Add(AddSign(db, r7.ReportId, DateTime.Now.AddMinutes(-11)));
                AddFlowRow(db, guids[^1], ModifyFlowId, nonTerminal1.NodeId,
                    DateTime.Now.AddMinutes(-11), open: true);
                AddSignWithNullGuid(db, r7.ReportId, DateTime.Now.AddMinutes(-2));
            }

            using (var db = new SageLightDbContext())
            {
                var sql = ProjectReportListPage.BaseSql
                          + " WHERE r.ReportID IN ({0},{1},{2},{3},{4},{5},{6})";
                var rows = db.ProjectReportListRows
                    .FromSqlRaw(sql, reportIds[0], reportIds[1], reportIds[2],
                        reportIds[3], reportIds[4], reportIds[5], reportIds[6])
                    .AsNoTracking()
                    .ToDictionary(r => r.ReportId);

                Assert.Equal(nonTerminal1.NodeName, rows[reportIds[0]].StatusName);
                Assert.Equal("已结束", rows[reportIds[1]].StatusName);
                Assert.Equal(terminal.NodeName, rows[reportIds[2]].StatusName);
                Assert.Equal(nonTerminal1.NodeName, rows[reportIds[3]].StatusName);
                Assert.Equal("潜在", rows[reportIds[4]].StatusName);      // Status=90 回退
                Assert.Equal(nonTerminal2.NodeName, rows[reportIds[5]].StatusName); // 忽略 IsCurrentDeal=false 的更新行
                Assert.Equal("潜在", rows[reportIds[6]].StatusName);      // NULL GUID 最新签署 → 回退
            }
        }
        finally
        {
            Cleanup(projectId, reportIds, guids);
        }
    }

    [Fact(DisplayName = "TC-RPTLIST-05 状态列：其他流程的 open 行不串显")]
    public void BaseSql_IgnoresOpenRowsFromOtherFlows()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0;
        var reportIds = new List<int>();
        var guids = new List<string>();
        try
        {
            FlowNode otherFlowNode, modifyFlowNode;
            using (var db = new SageLightDbContext())
            {
                // 报告项目流程 FlowID=3195（模块 003007）的节点，用于构造跨流程 open 行。
                otherFlowNode = db.FlowNodes.AsNoTracking()
                    .First(n => n.FlowId == OtherReportFlowId);
                modifyFlowNode = db.FlowNodes.AsNoTracking()
                    .First(n => n.FlowId == ModifyFlowId && n.NextNode != null);

                var project = new ProjBaseInfo
                {
                    Name = "UITEST_报告跨流程_" + Guid.NewGuid().ToString("N")[..8],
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

                // Status NULL 的报告：现有回退语义是「完结」。
                var report = CreateReport(db, projectId, reportIds);
                db.Database.ExecuteSqlRaw(
                    "UPDATE Proj_ReportInfo SET Status = NULL WHERE ReportID = {0}", report.ReportId);

                guids.Add(AddSign(db, report.ReportId, DateTime.Now.AddMinutes(-2)));
                // 同一 TransationGUID 在别的流程有 open 当前行 → 不能显示该节点名。
                AddFlowRow(db, guids[^1], OtherReportFlowId, otherFlowNode.NodeId,
                    DateTime.Now.AddMinutes(-2), open: true);
                // 修改流程里有行但已办结（CompleteTime 非空）→ 也不算 open。
                AddFlowRow(db, guids[^1], ModifyFlowId, modifyFlowNode.NodeId,
                    DateTime.Now.AddMinutes(-3), open: false);
            }

            using (var db = new SageLightDbContext())
            {
                var row = db.ProjectReportListRows
                    .FromSqlRaw(ProjectReportListPage.BaseSql + " WHERE r.ReportID = {0}",
                        reportIds[0])
                    .AsNoTracking().First();

                Assert.Equal("完结", row.StatusName);
                Assert.NotEqual(otherFlowNode.NodeName, row.StatusName);
                Assert.NotEqual(modifyFlowNode.NodeName, row.StatusName);
            }
        }
        finally
        {
            Cleanup(projectId, reportIds, guids);
        }
    }

    private const int ModifyFlowId = 15;        // 报告修改流程（模块 003002003）
    private const int OtherReportFlowId = 3195; // 报告项目流程（模块 003007）

    /// <summary>NextNode 为空或仅含 0（含逗号分隔的多个 0）→ 终端节点。</summary>
    private static bool IsTerminalNextNode(string? nextNode) =>
        string.IsNullOrWhiteSpace(nextNode)
        || nextNode.Replace(",", "").Replace("0", "").Trim().Length == 0;

    private static ProjReportInfo CreateReport(
        SageLightDbContext db, int projectId, List<int> reportIds)
    {
        var report = ReportInfoService.Create(db, projectId, 211);
        reportIds.Add(report.ReportId);
        return report;
    }

    /// <summary>插入一条签署记录并保存（SaveChanges 保证 SignReportID 按调用顺序分配）。</summary>
    private static string AddSign(SageLightDbContext db, int reportId, DateTime createTime)
    {
        var guid = Guid.NewGuid().ToString();
        db.ProjSignReports.Add(new ProjSignReport
        {
            ReportId = reportId,
            Title = "UITEST_修改",
            CreateTime = createTime,
            TransationGuid = guid
        });
        db.SaveChanges();
        return guid;
    }

    /// <summary>插入一条 TransationGUID 为 NULL 的签署记录（对齐真实库：NULL 2,245 行 / 空串 0 行）。</summary>
    private static void AddSignWithNullGuid(
        SageLightDbContext db, int reportId, DateTime createTime)
    {
        db.ProjSignReports.Add(new ProjSignReport
        {
            ReportId = reportId,
            Title = "UITEST_修改",
            CreateTime = createTime,
            TransationGuid = null!
        });
        db.SaveChanges();
    }

    private static void AddFlowRow(
        SageLightDbContext db, string guid, int flowId, int nodeId, DateTime createTime,
        bool open, bool isCurrentDeal = true)
    {
        db.FlowDealTransations.Add(new FlowDealTransation
        {
            TransationGuid = guid,
            FlowId = flowId,
            NodeId = nodeId,
            IsCurrentDeal = isCurrentDeal,
            CompleteTime = open ? null : createTime.AddMinutes(1),
            CreateTime = createTime,
            DealFlag = 0
        });
        db.SaveChanges();
    }

    private static void Cleanup(int projectId, List<int> reportIds, List<string> guids)
    {
        using var db = new SageLightDbContext();
        foreach (var guid in guids)
        {
            db.Database.ExecuteSqlRaw(
                "DELETE FROM Flow_DealTransation WHERE TransationGUID = {0}", guid);
        }
        foreach (var id in reportIds)
        {
            foreach (var sign in db.ProjSignReports.Where(s => s.ReportId == id).ToList())
                db.ProjSignReports.Remove(sign);
        }
        db.SaveChanges();
        foreach (var id in reportIds)
        {
            var r = db.ProjReportInfos.Find(id);
            if (r != null) db.ProjReportInfos.Remove(r);
        }
        var p = db.ProjBaseInfos.Find(projectId);
        if (p != null) db.ProjBaseInfos.Remove(p);
        db.SaveChanges();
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
