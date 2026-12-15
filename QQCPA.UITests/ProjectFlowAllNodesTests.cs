using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 项目信息（模块 003002001）流程全节点测试：通过真实 FlowWindow 启动「财务报表审计流程」
/// （FlowID=1）并逐节点流转，覆盖主路径、二次分配/项目终止/上传工商分支、退回与首节点退回拒绝。
/// 数据用唯一前缀自建，结束清理流程行/项目/自动合同/编号规则。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class ProjectFlowAllNodesTests : IDisposable
{
    private const string Prefix = "UITEST_项目流程_";
    private const string TempAnnual = "9999";
    private const int FlowId = 1;
    private const string FlowName = "财务报表审计流程";
    private const string FlowModuleId = "003002001";
    private const int ServiceTypeId = 5;

    private readonly int _userId;

    public ProjectFlowAllNodesTests()
    {
        TestConfigBootstrap.Ensure();
        _userId = BackendSession.LoginAsTestUser().UserId;
        CleanupAll();
        SeedRules();
    }

    [Fact(DisplayName = "TC-PROJFLOW-01 项目流程主路径全节点（1262→58→80→92→1264→104→116→122→127→结束）")]
    public void FullPath_AllNodes()
    {
        var (projectId, contractId, guid) = CreateProject();
        try
        {
            var start = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Start(
                FlowModuleId, guid, ServiceTypeId, FlowName, "启动项目", "项目"));
            Assert.True(start.Success, $"启动失败：{start.Error}");

            AssertProject(projectId, status: 90);
            AssertCurrent(guid, 1262, "项目开始");

            AssertGoto(guid, "项目分配");
            AssertProject(projectId, status: 92);
            AssertCurrent(guid, 58, "项目分配");

            // 项目分配 isCreateNumber=1：进入时生成项目编号 + 合同编号。
            using (var db = new SageLightDbContext())
            {
                var p = db.ProjBaseInfos.AsNoTracking().Single(x => x.ProjectId == projectId);
                Assert.False(string.IsNullOrWhiteSpace(p.ProjectNumber), "进入项目分配应生成项目编号");
                var c = db.ContractBaseInfos.AsNoTracking().Single(x => x.ContractId == contractId);
                Assert.False(string.IsNullOrWhiteSpace(c.ContractNumber), "进入项目分配应生成合同编号");
                Assert.Equal((short)208, c.Status);
            }

            foreach (var (nodeId, nodeName) in new[]
                     {
                         (80, "项目提交"),
                         (92, "项目审核"),
                         (1264, "客户确认"),
                         (104, "项目终审"),
                         (116, "出具报告"),
                         (122, "报告完成"),
                     })
            {
                AssertGoto(guid, nodeName);
                AssertCurrent(guid, nodeId, nodeName);
                var expectedStatus = nodeId switch
                {
                    80 => (short)92,
                    92 or 1264 or 104 => (short)93,
                    116 or 122 => (short)94,
                    _ => throw new InvalidOperationException(),
                };
                AssertProject(projectId, expectedStatus);
            }

            AssertGoto(guid, "项目结束");
            AssertProject(projectId, status: 95);
            AssertCurrent(guid, 127, "项目结束");

            // 终态再确认一次：无可选下一节点，流程结束（不再新建处理行）。
            AssertGoto(guid, null);
            AssertProject(projectId, status: 95);
            using (var db = new SageLightDbContext())
            {
                var trans = db.FlowDealTransations.AsNoTracking()
                    .Where(t => t.TransationGuid == guid).OrderBy(t => t.TransationId).ToList();
                Assert.Equal(9, trans.Count);
                Assert.DoesNotContain(trans, t => t.IsCurrentDeal == true);
                Assert.Equal(1262, trans[0].NodeId);
                Assert.Equal(127, trans[^1].NodeId);
                Assert.All(trans, t => Assert.Equal(FlowId, t.FlowId));
            }
        }
        finally { CleanupProject(projectId, contractId, guid); }
    }

    [Fact(DisplayName = "TC-PROJFLOW-02 分支：二次分配回到项目提交；项目提交→项目终止结束")]
    public void Branches_Reassign_And_Terminate()
    {
        var (projectId, contractId, guid) = CreateProject();
        try
        {
            var start = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Start(
                FlowModuleId, guid, ServiceTypeId, FlowName, "启动", "项目"));
            Assert.True(start.Success, $"启动失败：{start.Error}");

            AssertGoto(guid, "项目分配");
            AssertProject(projectId, 92);
            AssertGoto(guid, "二次分配");
            AssertProject(projectId, 92);
            AssertCurrent(guid, 2302, "二次分配");
            AssertGoto(guid, "项目提交");
            AssertProject(projectId, 92);
            AssertCurrent(guid, 80, "项目提交");
            AssertGoto(guid, "项目终止");
            AssertProject(projectId, 96);
            AssertCurrent(guid, 139, "项目终止");
            AssertGoto(guid, null); // 结束流程
            AssertProject(projectId, 96);
            using var db = new SageLightDbContext();
            Assert.DoesNotContain(db.FlowDealTransations.AsNoTracking()
                .Where(t => t.TransationGuid == guid), t => t.IsCurrentDeal == true);
        }
        finally { CleanupProject(projectId, contractId, guid); }
    }

    [Fact(DisplayName = "TC-PROJFLOW-03 分支：出具报告→上传工商→报告完成→项目结束")]
    public void Branch_UploadIndustry()
    {
        var (projectId, contractId, guid) = CreateProject();
        try
        {
            var start = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Start(
                FlowModuleId, guid, ServiceTypeId, FlowName, "启动", "项目"));
            Assert.True(start.Success, $"启动失败：{start.Error}");

            foreach (var name in new[] { "项目分配", "项目提交", "项目审核", "客户确认", "项目终审", "出具报告" })
                AssertGoto(guid, name);

            AssertGoto(guid, "上传工商");
            AssertProject(projectId, 94);
            AssertCurrent(guid, 1271, "上传工商");
            AssertGoto(guid, "报告完成");
            AssertProject(projectId, 94);
            AssertCurrent(guid, 122, "报告完成");
            AssertGoto(guid, "项目结束");
            AssertProject(projectId, 95);
        }
        finally { CleanupProject(projectId, contractId, guid); }
    }

    [Fact(DisplayName = "TC-PROJFLOW-04 退回上一步成功；首节点退回被拒")]
    public void Back_ReturnsToPrevious_And_RejectsAtStart()
    {
        var (projectId, contractId, guid) = CreateProject();
        try
        {
            var start = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Start(
                FlowModuleId, guid, ServiceTypeId, FlowName, "启动", "项目"));
            Assert.True(start.Success, $"启动失败：{start.Error}");
            AssertGoto(guid, "项目分配");
            AssertCurrent(guid, 58, "项目分配");

            var back = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Back(
                FlowModuleId, guid, ServiceTypeId, "退回重做", "项目"));
            Assert.True(back.Success, $"退回失败：{back.Error}");
            AssertCurrent(guid, 1262, "项目开始");
            AssertProject(projectId, 90);

            var again = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Back(
                FlowModuleId, guid, ServiceTypeId, "再次退回", "项目"));
            Assert.False(again.Success);
            Assert.Contains("第一步", again.Error ?? "");
            AssertCurrent(guid, 1262, "项目开始");
        }
        finally { CleanupProject(projectId, contractId, guid); }
    }

    private static void AssertGoto(string guid, string? nextNodeName)
    {
        var result = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Goto(
            FlowModuleId, guid, ServiceTypeId, nextNodeName, "流转意见", "项目"));
        Assert.True(result.Success, $"流转到「{nextNodeName ?? "结束"}」失败：{result.Error}");
    }

    private static void AssertProject(int projectId, short status)
    {
        using var db = new SageLightDbContext();
        var p = db.ProjBaseInfos.AsNoTracking().Single(x => x.ProjectId == projectId);
        Assert.Equal(status, p.Status);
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

    private (int ProjectId, int ContractId, string Guid) CreateProject()
    {
        using var db = new SageLightDbContext();
        var customerId = db.CustOrganizations.OrderBy(c => c.CustId)
            .Select(c => c.CustId).First().ToString();
        var project = new ProjBaseInfo
        {
            Name = Prefix + Guid.NewGuid().ToString("N")[..8],
            ContractId = 0,
            ReferenceId = 1,
            InstitutionId = 1,
            ServiceTypeId = ServiceTypeId,
            Annual = TempAnnual,
            Status = 90,
            CustomerIds = customerId,
            ServiceTargetIds = customerId,
            TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant(),
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        var contract = ProjectContractService.EnsureContractForProject(project, db, _userId)!;
        db.SaveChanges();
        return (project.ProjectId, contract.ContractId, project.TransationGuid!);
    }

    private void SeedRules()
    {
        using var db = new SageLightDbContext();
        db.Database.ExecuteSqlRaw("DELETE FROM dbo.Proj_NumberRule WHERE Annual = {0}", TempAnnual);
        db.ProjNumberRules.Add(new ProjNumberRule
        {
            ReferenceId = 1,
            InstitutionId = 1,
            Annual = TempAnnual,
            ServiceTypeId = ServiceTypeId,
            MarkName = "T",
            DigitCapacity = 4,
            InitialNumber = 1,
            SequenceNumber = 0,
            ReserveNumber = "",
            Expression = "{Reference}{Institution}[{MarkName}][{Annual}]{SequenceNumber}"
        });
        db.SaveChanges();

        db.Database.ExecuteSqlRaw("DELETE FROM dbo.Contract_NumberRule WHERE Annual = {0}", TempAnnual);
        db.Database.ExecuteSqlRaw(
            @"INSERT INTO dbo.Contract_NumberRule
              (InstitutionID, Annual, DigitCapacity, InitialNumber, SequenceNumber, ReserveNumber, Expression)
              VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6})",
            1, TempAnnual, 4, 1, 0, "", "{CustomerName}[{Annual}]{SequenceNumber}");
    }

    private void CleanupAll()
    {
        using var db = new SageLightDbContext();
        var projects = db.ProjBaseInfos.Where(p => p.Name.StartsWith(Prefix)).ToList();
        var guids = projects.Select(p => p.TransationGuid).Where(g => !string.IsNullOrEmpty(g)).ToList();
        var trans = db.FlowDealTransations.Where(t => guids.Contains(t.TransationGuid)).ToList();
        var ids = trans.Select(t => t.TransationId).ToList();
        db.FlowOpinions.RemoveRange(db.FlowOpinions.Where(o => o.TransationId != null && ids.Contains(o.TransationId.Value)));
        db.FlowDealTransations.RemoveRange(trans);
        var contractIds = projects.Select(p => p.ContractId).Where(id => id > 0).Distinct().ToList();
        db.ProjBaseInfos.RemoveRange(projects);
        foreach (var id in contractIds)
        {
            var c = db.ContractBaseInfos.Find(id);
            if (c != null) db.ContractBaseInfos.Remove(c);
        }
        db.SaveChanges();
    }

    private void CleanupProject(int projectId, int contractId, string guid)
    {
        using var db = new SageLightDbContext();
        var trans = db.FlowDealTransations.Where(t => t.TransationGuid == guid).ToList();
        var ids = trans.Select(t => t.TransationId).ToList();
        db.FlowOpinions.RemoveRange(db.FlowOpinions.Where(o => o.TransationId != null && ids.Contains(o.TransationId.Value)));
        db.FlowDealTransations.RemoveRange(trans);
        var project = db.ProjBaseInfos.Find(projectId);
        if (project != null) db.ProjBaseInfos.Remove(project);
        if (contractId > 0)
        {
            var contract = db.ContractBaseInfos.Find(contractId);
            if (contract != null) db.ContractBaseInfos.Remove(contract);
        }
        db.SaveChanges();
    }

    public void Dispose()
    {
        CleanupAll();
        using var db = new SageLightDbContext();
        db.Database.ExecuteSqlRaw("DELETE FROM dbo.Proj_NumberRule WHERE Annual = {0}", TempAnnual);
        db.Database.ExecuteSqlRaw("DELETE FROM dbo.Contract_NumberRule WHERE Annual = {0}", TempAnnual);
    }
}
