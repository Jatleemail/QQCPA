using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ReportFlowServiceTests
{
    [Fact(DisplayName = "TC-RPTFLOW-01 无流程记录返回历史状态；有记录返回进度与当前处理人")]
    public void Load_ReportsState()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0, reportId = 0, transationId = 0;
        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_报告流程_" + Guid.NewGuid().ToString("N")[..8],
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

                var report = ReportInfoService.Create(db, projectId, 211);
                reportId = report.ReportId;

                // 历史数据：无 GUID；启动前 EnsureGuid 补 GUID。
                report.TransationGuid = null;
                db.SaveChanges();
                var historical = ReportFlowService.Load(db, report);
                Assert.False(historical.HasGuid);
                // 无流程记录也有兜底节点：新建报告 Status=90 → “报告流程 / 潜在”未开始
                var historicalNode = Assert.Single(historical.Progress);
                Assert.Equal("报告流程", historicalNode.NodeName);
                Assert.Equal("潜在", historicalNode.StatusText);
                Assert.True(historicalNode.IsPending);
                ReportFlowService.EnsureGuid(db, report);
                Assert.False(string.IsNullOrWhiteSpace(report.TransationGuid));

                var noFlow = ReportFlowService.Load(db, report);
                Assert.True(noFlow.HasGuid);
                Assert.False(noFlow.HasRecords);
                Assert.Single(noFlow.Progress);

                var flow = db.FlowBaseInfos.AsNoTracking()
                    .First(f => f.FlowName == "项目报告流程");
                var start = db.FlowNodes.AsNoTracking()
                    .First(n => n.FlowId == flow.FlowId && n.IsStartNode);

                var trans = new FlowDealTransation
                {
                    TransationGuid = report.TransationGuid,
                    FlowId = flow.FlowId,
                    NodeId = start.NodeId,
                    IsCurrentDeal = true,
                    ToDoUser = "211",
                    CreateTime = DateTime.Now,
                    CreateUserId = 211
                };
                db.FlowDealTransations.Add(trans);
                db.SaveChanges();
                transationId = trans.TransationId;

                var state = ReportFlowService.Load(db, report);
                Assert.True(state.HasRecords);
                Assert.True(state.HasCurrent);
                Assert.True(state.Progress.Count >= 4);
                Assert.Equal("报告发起", state.CurrentNodeName);
                Assert.True(ReportFlowService.IsCurrentHandler(state, 211));
                Assert.False(ReportFlowService.IsCurrentHandler(state, 999));

                ReportFlowService.ApplyStatus(db, report.TransationGuid, 93);
                db.SaveChanges();
                Assert.Equal((short)93, db.ProjReportInfos.Find(reportId)!.Status);
            }
        }
        finally
        {
            using var db = new SageLightDbContext();
            var t = db.FlowDealTransations.Find(transationId);
            if (t != null) db.FlowDealTransations.Remove(t);
            var r = db.ProjReportInfos.Find(reportId);
            if (r != null) db.ProjReportInfos.Remove(r);
            var p = db.ProjBaseInfos.Find(projectId);
            if (p != null) db.ProjBaseInfos.Remove(p);
            db.SaveChanges();
        }
    }

    [Fact(DisplayName = "TC-RPTFLOW-04 历史数据（Status=NULL）无流程记录：兜底节点为“完结”")]
    public void Load_HistoricalWithoutStatus_ShowsCompletedFallback()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0, reportId = 0;
        try
        {
            using var db = new SageLightDbContext();
            var project = new ProjBaseInfo
            {
                Name = "UITEST_报告流程_历史_" + Guid.NewGuid().ToString("N")[..8],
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

            var report = ReportInfoService.Create(db, projectId, 211);
            reportId = report.ReportId;
            report.Status = null;
            report.TransationGuid = null;
            db.SaveChanges();

            var state = ReportFlowService.Load(db, report);
            Assert.False(state.HasGuid);
            Assert.False(state.HasRecords);

            var node = Assert.Single(state.Progress);
            Assert.Equal("完结", node.NodeName);
            Assert.True(node.IsCompleted);
            Assert.False(node.IsPending);
            Assert.False(node.IsCurrent);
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

    [Fact(DisplayName = "TC-RPTFLOW-03 只认 003002002 的流程；GUID 被修改流程占用时换新")]
    public void LoadAndEnsureGuid_IgnoreOtherFlowRecords()
    {
        BackendSession.LoginAsTestUser();
        const int modificationFlowId = 15; // 修改报告流程（003002003）
        int projectId = 0, reportId = 0, transationId = 0;
        var sharedGuid = Guid.NewGuid().ToString().ToUpperInvariant();
        string freshGuid = "";
        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_报告流程_GUID_" + Guid.NewGuid().ToString("N")[..8],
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

                var report = ReportInfoService.Create(db, projectId, 211);
                reportId = report.ReportId;
                report.TransationGuid = sharedGuid;
                db.SaveChanges();

                // 历史遗留：修改报告流程（FlowID 15）与报告共用同一个 GUID。
                Assert.True(db.FlowBaseInfos.Any(f => f.FlowId == modificationFlowId),
                    "前置数据缺失：FlowID 15（修改报告流程）不存在");
                var modificationTrans = new FlowDealTransation
                {
                    TransationGuid = sharedGuid,
                    FlowId = modificationFlowId,
                    IsCurrentDeal = true,
                    ToDoUser = "211",
                    CreateTime = DateTime.Now,
                    CreateUserId = 211
                };
                db.FlowDealTransations.Add(modificationTrans);
                db.SaveChanges();
                transationId = modificationTrans.TransationId;

                var state = ReportFlowService.Load(db, report);
                Assert.True(state.HasGuid);
                Assert.False(state.HasRecords, "修改报告流程的记录不能被当成本报告流程");

                freshGuid = ReportFlowService.EnsureGuid(db, report);
                Assert.False(string.IsNullOrWhiteSpace(freshGuid));
                Assert.NotEqual(sharedGuid, freshGuid);
                Assert.Equal(freshGuid, report.TransationGuid);
            }

            using (var db = new SageLightDbContext())
            {
                var stored = db.ProjReportInfos.AsNoTracking()
                    .First(r => r.ReportId == reportId);
                Assert.Equal(freshGuid, stored.TransationGuid);

                // 旧 GUID 下的修改流程记录不能被改写/删除。
                var oldTrans = db.FlowDealTransations.AsNoTracking()
                    .First(t => t.TransationId == transationId);
                Assert.Equal(sharedGuid, oldTrans.TransationGuid);
                Assert.Equal(modificationFlowId, oldTrans.FlowId);
            }
        }
        finally
        {
            using var db = new SageLightDbContext();
            var t = db.FlowDealTransations.Find(transationId);
            if (t != null) db.FlowDealTransations.Remove(t);
            var r = db.ProjReportInfos.Find(reportId);
            if (r != null) db.ProjReportInfos.Remove(r);
            var p = db.ProjBaseInfos.Find(projectId);
            if (p != null) db.ProjBaseInfos.Remove(p);
            db.SaveChanges();
        }
    }

    [Fact(DisplayName = "TC-RPTFLOW-02 EnsureGuid 对 AsNoTracking 报告也落库")]
    public void EnsureGuid_PersistsForDetachedReport()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0, reportId = 0;
        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_报告流程_" + Guid.NewGuid().ToString("N")[..8],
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

                var report = ReportInfoService.Create(db, projectId, 211);
                reportId = report.ReportId;
                report.TransationGuid = null;
                db.SaveChanges();
            }

            // 模拟 Task 6 调用点：报告以 AsNoTracking 读出，实例未被跟踪。
            string guid;
            using (var db = new SageLightDbContext())
            {
                var detached = db.ProjReportInfos.AsNoTracking()
                    .First(r => r.ReportId == reportId);
                Assert.True(string.IsNullOrWhiteSpace(detached.TransationGuid));

                guid = ReportFlowService.EnsureGuid(db, detached);
                Assert.False(string.IsNullOrWhiteSpace(guid));
            }

            // 用全新上下文验证确实写进了数据库，而不是只改了内存实例。
            using (var db = new SageLightDbContext())
            {
                var stored = db.ProjReportInfos.AsNoTracking()
                    .First(r => r.ReportId == reportId);
                Assert.Equal(guid, stored.TransationGuid);
                Assert.Equal(stored.TransationGuid!.ToUpperInvariant(), stored.TransationGuid);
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
