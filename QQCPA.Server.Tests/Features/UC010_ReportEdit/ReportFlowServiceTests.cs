using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using QQCPA.Server.Data;
using QQCPA.Server.Features.UC007_ProjectEdit;
using QQCPA.Server.Features.UC010_ReportEdit;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC010_ReportEdit;

/// <summary>报告流程引擎（启动/流转/退回/进度）与 WPF ReportFlowService 同库同表。</summary>
public class ReportFlowServiceTests
{
    private const int HandlerUserId = 211;
    private const int ReportFlowId = 3195;

    private static PermissionService Permissions(params string[] flags) =>
        PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag)), "Test")));

    private static async Task<int> CreateProjectAsync(SageLightDbContext db)
    {
        var customerId = await db.CustOrganizations.AsNoTracking().Select(c => c.CustId).FirstAsync();
        var serviceTypeId = await db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileType == "ServiceSystem" && d.Level == 2)
            .Select(d => d.FileDictionaryId).FirstAsync();
        var referenceId = await db.SysReferenceNumbers.AsNoTracking().Select(r => r.ReferenceId).FirstAsync();
        var institutionId = await db.SysInstitutions.AsNoTracking().Select(i => i.InstitutionId).FirstAsync();

        var edit = new ProjectEditService(db, new AuditLogService(db, NullLogger<AuditLogService>.Instance));
        var result = await edit.SaveAsync(new ProjectEditModel
        {
            CustomerIds = customerId.ToString(),
            ServiceTypeId = serviceTypeId,
            ReferenceId = referenceId,
            InstitutionId = institutionId,
            Annual = "2099",
        }, Permissions("003002:LC"), HandlerUserId);

        Assert.Equal(SaveProjectStatus.Ok, result.Status);
        return result.ProjectId;
    }

    private static async Task<int> CreateReportAsync(SageLightDbContext db)
    {
        var projectId = await CreateProjectAsync(db);
        var edit = new ReportEditService(db, new AuditLogService(db, NullLogger<AuditLogService>.Instance));
        var result = await edit.SaveAsync(new ReportEditModel
        {
            ProjectId = projectId,
            ReportNum = 1,
            SunReportNumber = "FLOW-子编号",
        }, Permissions("003002002:LC"), HandlerUserId);

        Assert.Equal(SaveReportStatus.Ok, result.Status);
        return result.ReportId;
    }

    [Fact]
    public async Task Start_creates_current_node_and_sets_report_status()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var reportId = await CreateReportAsync(db);
        var service = new ReportFlowService(db);

        var candidates = await service.GetStartCandidatesAsync(reportId);
        var candidate = Assert.Single(candidates, c => c.FlowId == ReportFlowId);
        Assert.Equal("报告发起", candidate.StartNodeName);

        var result = await service.StartAsync(reportId, HandlerUserId, candidate.FlowId, "发起");
        Assert.True(result.Success, result.Error);

        var state = await service.LoadAsync(reportId);
        Assert.True(state.HasRecords);
        Assert.True(state.HasCurrent);
        Assert.Equal("报告发起", state.CurrentNodeName);
        Assert.Contains(state.CurrentToDoUserIds.Split(','), id => id == HandlerUserId.ToString());
        Assert.Contains(state.Progress, n => n.IsCurrent && n.NodeName == "报告发起");
        Assert.Equal("发起", Assert.Single(state.History).Opinion);

        var report = await db.ProjReportInfos.AsNoTracking().FirstAsync(r => r.ReportId == reportId);
        Assert.Equal((short)92, report.Status);
    }

    [Fact]
    public async Task Goto_advances_then_back_returns_to_previous_node()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var reportId = await CreateReportAsync(db);
        var service = new ReportFlowService(db);
        Assert.True((await service.StartAsync(reportId, HandlerUserId, ReportFlowId, null)).Success);

        var current = await service.GetCurrentInfoAsync(reportId);
        Assert.NotNull(current);
        var nextNode = Assert.Single(current!.NextNodes, n => n.NodeName == "报告审核");

        var gotoResult = await service.GotoAsync(reportId, HandlerUserId, nextNode.NodeId, "提交审核");
        Assert.True(gotoResult.Success, gotoResult.Error);

        var afterGoto = await service.LoadAsync(reportId);
        Assert.Equal("报告审核", afterGoto.CurrentNodeName);
        Assert.Contains(afterGoto.Progress, n => n.IsCompleted && n.NodeName == "报告发起");
        var report = await db.ProjReportInfos.AsNoTracking().FirstAsync(r => r.ReportId == reportId);
        Assert.Equal((short)93, report.Status);

        var backResult = await service.BackAsync(reportId, HandlerUserId, "退回修改");
        Assert.True(backResult.Success, backResult.Error);

        var afterBack = await service.LoadAsync(reportId);
        Assert.Equal("报告发起", afterBack.CurrentNodeName);
        report = await db.ProjReportInfos.AsNoTracking().FirstAsync(r => r.ReportId == reportId);
        Assert.Equal((short)92, report.Status);
    }

    [Fact]
    public async Task Goto_rejects_user_who_is_not_current_handler()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var reportId = await CreateReportAsync(db);
        var service = new ReportFlowService(db);
        Assert.True((await service.StartAsync(reportId, HandlerUserId, ReportFlowId, null)).Success);

        var result = await service.GotoAsync(reportId, 999999, null, null);

        Assert.False(result.Success);
        Assert.Contains("待处理人", result.Error);
    }

    [Fact]
    public async Task Load_without_records_uses_single_status_progress_cell()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var reportId = await CreateReportAsync(db);
        var state = await new ReportFlowService(db).LoadAsync(reportId);

        Assert.True(state.HasGuid);
        Assert.False(state.HasRecords);
        var cell = Assert.Single(state.Progress);
        Assert.Equal("报告流程", cell.NodeName);
        Assert.Equal("潜在", cell.StatusText);
        Assert.True(cell.IsPending);
    }
}
