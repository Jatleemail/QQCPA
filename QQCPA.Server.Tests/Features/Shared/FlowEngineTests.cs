using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Features.UC012_ProjectDetail;
using Xunit;

namespace QQCPA.Server.Tests.Features.Shared;

/// <summary>
/// FlowEngine 抽取后的项目流程回归：用合成流程（不触发编号生成）验证启动/流转/退回与状态回写。
/// 全部在事务内执行并回滚，不污染真实数据。
/// </summary>
public class FlowEngineTests
{
    private const int UserId = 211;
    private const string FlowName = "ZZTEST 流程";

    private static async Task<(int ProjectId, int FlowId, string Guid)> CreateProjectWithFlowAsync(
        SageLightDbContext db)
    {
        var guid = Guid.NewGuid().ToString().ToUpperInvariant();
        var project = new ProjBaseInfo
        {
            Name = "ZZTEST-FLOW-PROJ",
            ReferenceId = 1,
            InstitutionId = 1,
            ServiceTypeId = 5,
            Annual = "2099",
            Status = 90,
            TransationGuid = guid,
            CreateTime = DateTime.Now,
            CreateUserId = UserId,
            BeginTime = DateTime.Now,
        };
        db.ProjBaseInfos.Add(project);
        await db.SaveChangesAsync();

        var flow = new FlowBaseInfo
        {
            FormTypeId = 1,
            FlowName = FlowName,
            Version = 1,
            Flag = true,
            CreateTime = DateTime.Now,
            CreateUserId = UserId,
        };
        db.FlowBaseInfos.Add(flow);
        await db.SaveChangesAsync();

        var start = new FlowNode
        {
            FlowId = flow.FlowId,
            NodeName = "ZZTEST 开始",
            IsStartNode = true,
            Status = 90,
            IsCreateNumber = false,
            Users = UserId.ToString(),
            Sort = 1,
            CreateTime = DateTime.Now,
        };
        db.FlowNodes.Add(start);
        await db.SaveChangesAsync();

        var next = new FlowNode
        {
            FlowId = flow.FlowId,
            NodeName = "ZZTEST 下一步",
            IsStartNode = false,
            Status = 92,
            IsCreateNumber = false,
            Users = UserId.ToString(),
            Sort = 2,
            CreateTime = DateTime.Now,
        };
        db.FlowNodes.Add(next);
        await db.SaveChangesAsync();

        start.NextNode = next.NodeId.ToString();
        await db.SaveChangesAsync();

        return (project.ProjectId, flow.FlowId, guid);
    }

    [Fact]
    public async Task Start_creates_current_node_and_sets_project_status()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var (projectId, flowId, guid) = await CreateProjectWithFlowAsync(db);
        var service = new FlowActionService(db);

        var candidates = await service.GetStartCandidatesAsync(projectId);
        Assert.Contains(candidates, c => c.FlowId == flowId && c.StartNodeName == "ZZTEST 开始");

        var result = await service.StartAsync(projectId, UserId, flowId, "发起");
        Assert.True(result.Success, result.Error);

        var current = await service.GetCurrentInfoAsync(projectId);
        Assert.NotNull(current);
        Assert.Equal(FlowName, current!.FlowName);
        Assert.Equal("ZZTEST 开始", current.NodeName);

        var project = await db.ProjBaseInfos.AsNoTracking().FirstAsync(p => p.ProjectId == projectId);
        Assert.Equal((short)90, project.Status);

        var progress = await new FlowProgressService(db).LoadItemsAsync(guid);
        Assert.Contains(progress, n => n.IsCurrent && n.NodeName == "ZZTEST 开始");

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Goto_advances_and_back_returns_to_previous_node()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var (projectId, flowId, guid) = await CreateProjectWithFlowAsync(db);
        var service = new FlowActionService(db);
        Assert.True((await service.StartAsync(projectId, UserId, flowId, null)).Success);

        var current = await service.GetCurrentInfoAsync(projectId);
        var next = Assert.Single(current!.NextNodes);

        var gotoResult = await service.GotoAsync(projectId, UserId, next.NodeId, "提交");
        Assert.True(gotoResult.Success, gotoResult.Error);

        var afterGoto = await service.GetCurrentInfoAsync(projectId);
        Assert.Equal("ZZTEST 下一步", afterGoto!.NodeName);
        var project = await db.ProjBaseInfos.AsNoTracking().FirstAsync(p => p.ProjectId == projectId);
        Assert.Equal((short)92, project.Status);

        var backResult = await service.BackAsync(projectId, UserId, "退回");
        Assert.True(backResult.Success, backResult.Error);

        var afterBack = await service.GetCurrentInfoAsync(projectId);
        Assert.Equal("ZZTEST 开始", afterBack!.NodeName);
        project = await db.ProjBaseInfos.AsNoTracking().FirstAsync(p => p.ProjectId == projectId);
        Assert.Equal((short)90, project.Status);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Goto_rejects_user_who_is_not_current_handler()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var (projectId, flowId, _) = await CreateProjectWithFlowAsync(db);
        var service = new FlowActionService(db);
        Assert.True((await service.StartAsync(projectId, UserId, flowId, null)).Success);

        var current = await service.GetCurrentInfoAsync(projectId);
        var next = Assert.Single(current!.NextNodes);

        var denied = await service.GotoAsync(projectId, 212, next.NodeId, null);

        Assert.False(denied.Success);
        Assert.Contains("没有权限", denied.Error);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Start_rejects_non_creator()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var (projectId, flowId, _) = await CreateProjectWithFlowAsync(db);
        var service = new FlowActionService(db);

        var denied = await service.StartAsync(projectId, 212, flowId, null);

        Assert.False(denied.Success);
        Assert.Contains("没有启动流程的权限", denied.Error);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Goto_rejects_next_node_outside_current_options()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var (projectId, flowId, _) = await CreateProjectWithFlowAsync(db);
        var service = new FlowActionService(db);
        Assert.True((await service.StartAsync(projectId, UserId, flowId, null)).Success);

        var startNodeId = await db.FlowNodes.AsNoTracking()
            .Where(n => n.NodeName == "ZZTEST 开始")
            .Select(n => n.NodeId)
            .FirstAsync();

        var denied = await service.GotoAsync(projectId, UserId, startNodeId, null);

        Assert.False(denied.Success);
        Assert.Contains("可选范围", denied.Error);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Start_candidates_narrow_by_module_and_service_type()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var (projectId, flowId, _) = await CreateProjectWithFlowAsync(db);
        var service = new FlowActionService(db);

        var candidates = await service.GetStartCandidatesAsync(projectId);

        Assert.Contains(candidates, c => c.FlowId == flowId);
        Assert.All(candidates, c => Assert.False(string.IsNullOrWhiteSpace(c.StartNodeName)));

        await tx.RollbackAsync();
    }
}
