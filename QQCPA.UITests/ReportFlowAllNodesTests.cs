using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 项目报告流程（模块 003007，FlowID=3195）全节点测试：
/// 报告发起(5761)→报告审核(5762)→报告出具(5763)→报告完成(5764)→结束，状态 92→93→94→94；
/// 以及退回上一步、首节点退回拒绝。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class ReportFlowAllNodesTests
{
    private const string Prefix = "UITEST_报告全流程_";
    private const string FlowName = "项目报告流程";
    private const int FlowId = 3195;

    private readonly int _userId;

    public ReportFlowAllNodesTests()
    {
        TestConfigBootstrap.Ensure();
        _userId = BackendSession.LoginAsTestUser().UserId;
    }

    [Fact(DisplayName = "TC-RPTFLOW-01 项目报告流程全节点与结束")]
    public void FullPath_AllNodes_And_End()
    {
        var (projectId, reportId, guid) = CreateReport();
        try
        {
            var start = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Start(
                ReportFlowService.ModuleId, guid, 5, FlowName, "发起报告", "报告"));
            Assert.True(start.Success, $"启动失败：{start.Error}");
            AssertStatus(reportId, 92);
            AssertCurrent(guid, 5761, "报告发起");

            AssertGoto(guid, "报告审核");
            AssertStatus(reportId, 93);
            AssertCurrent(guid, 5762, "报告审核");

            AssertGoto(guid, "报告出具");
            AssertStatus(reportId, 94);
            AssertCurrent(guid, 5763, "报告出具");

            AssertGoto(guid, "报告完成");
            AssertStatus(reportId, 94);
            AssertCurrent(guid, 5764, "报告完成");

            AssertGoto(guid, null); // 结束流程
            AssertStatus(reportId, 94);
            using var db = new SageLightDbContext();
            var trans = db.FlowDealTransations.AsNoTracking()
                .Where(t => t.TransationGuid == guid).ToList();
            Assert.Equal(4, trans.Count);
            Assert.All(trans, t => Assert.Equal(FlowId, t.FlowId));
            Assert.DoesNotContain(trans, t => t.IsCurrentDeal == true);
        }
        finally { Cleanup(projectId, reportId, guid); }
    }

    [Fact(DisplayName = "TC-RPTFLOW-02 退回上一步回到报告发起；首节点退回被拒")]
    public void Back_ReturnsToStart_And_RejectsAtStart()
    {
        var (projectId, reportId, guid) = CreateReport();
        try
        {
            var start = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Start(
                ReportFlowService.ModuleId, guid, 5, FlowName, "发起报告", "报告"));
            Assert.True(start.Success, $"启动失败：{start.Error}");
            AssertGoto(guid, "报告审核");
            AssertCurrent(guid, 5762, "报告审核");

            var back = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Back(
                ReportFlowService.ModuleId, guid, 5, "退回修改", "报告"));
            Assert.True(back.Success, $"退回失败：{back.Error}");
            AssertCurrent(guid, 5761, "报告发起");
            AssertStatus(reportId, 92);

            var again = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Back(
                ReportFlowService.ModuleId, guid, 5, "再次退回", "报告"));
            Assert.False(again.Success);
            Assert.Contains("第一步", again.Error ?? "");
        }
        finally { Cleanup(projectId, reportId, guid); }
    }

    private static void AssertGoto(string guid, string? nextNodeName)
    {
        var result = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Goto(
            ReportFlowService.ModuleId, guid, 5, nextNodeName, "审核意见", "报告"));
        Assert.True(result.Success, $"流转到「{nextNodeName ?? "结束"}」失败：{result.Error}");
    }

    private static void AssertStatus(int reportId, short expected)
    {
        using var db = new SageLightDbContext();
        Assert.Equal(expected,
            db.ProjReportInfos.AsNoTracking().Single(r => r.ReportId == reportId).Status);
    }

    private static void AssertCurrent(string guid, int nodeId, string nodeName)
    {
        using var db = new SageLightDbContext();
        var current = db.FlowDealTransations.AsNoTracking()
            .Single(t => t.TransationGuid == guid && t.IsCurrentDeal);
        var node = db.FlowNodes.AsNoTracking().Single(n => n.NodeId == current.NodeId);
        Assert.Equal(FlowId, current.FlowId);
        Assert.Equal(nodeId, current.NodeId);
        Assert.Equal(nodeName, node.NodeName?.Trim());
    }

    private (int ProjectId, int ReportId, string Guid) CreateReport()
    {
        using var db = new SageLightDbContext();
        var project = new ProjBaseInfo
        {
            Name = Prefix + Guid.NewGuid().ToString("N")[..8],
            InstitutionId = 1,
            ReferenceId = 1,
            Annual = "2026",
            ServiceTypeId = 5,
            CreateTime = DateTime.Now,
            Status = 90
        };
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        var report = ReportInfoService.Create(db, project.ProjectId, _userId);
        report.TransationGuid = null;
        db.SaveChanges();
        var guid = ReportFlowService.EnsureGuid(db, report);
        return (project.ProjectId, report.ReportId, guid);
    }

    private static void Cleanup(int projectId, int reportId, string guid)
    {
        using var db = new SageLightDbContext();
        var trans = db.FlowDealTransations.Where(t => t.TransationGuid == guid).ToList();
        var ids = trans.Select(t => t.TransationId).ToList();
        db.FlowOpinions.RemoveRange(db.FlowOpinions.Where(o => o.TransationId != null && ids.Contains(o.TransationId.Value)));
        db.FlowDealTransations.RemoveRange(trans);
        db.ProjSignReports.RemoveRange(db.ProjSignReports.Where(s => s.ReportId == reportId));
        var report = db.ProjReportInfos.Find(reportId);
        if (report != null) db.ProjReportInfos.Remove(report);
        var project = db.ProjBaseInfos.Find(projectId);
        if (project != null) db.ProjBaseInfos.Remove(project);
        db.SaveChanges();
    }
}
