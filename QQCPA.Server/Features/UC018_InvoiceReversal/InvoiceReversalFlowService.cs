using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Features.Shared;
using QQCPA.Server.Features.UC012_ProjectDetail;
using QQCPA.Server.Features.UC017_Invoice;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC018_InvoiceReversal;

/// <summary>
/// 冲销流程适配器（模块 004005001）。实测该流程节点 Status 全为 NULL，
/// 因此流程结束时显式把冲销单置 251，再执行完成动作（原票 276 + 红字发票）。
/// </summary>
public sealed class InvoiceReversalFlowService : IFlowDialogOperations, IFlowEntityAdapter
{
    public const string ModuleIdValue = "004005001";

    private readonly SageLightDbContext _db;
    private readonly FlowEngine _engine;
    private readonly InvoiceReversalCompletionService _completion;
    private readonly PermissionService _permissions;

    public InvoiceReversalFlowService(SageLightDbContext db)
        : this(db, new FlowEngine(db), new InvoiceReversalCompletionService(db),
            PermissionService.FromClaims(new ClaimsPrincipal()))
    {
    }

    public InvoiceReversalFlowService(
        SageLightDbContext db, FlowEngine engine, InvoiceReversalCompletionService completion,
        PermissionService permissions)
    {
        _db = db;
        _engine = engine;
        _completion = completion;
        _permissions = permissions;
    }

    public Task<List<FlowCandidate>> GetStartCandidatesAsync(int reversalId)
        => _engine.GetStartCandidatesAsync(this, reversalId);

    public Task<FlowCurrentInfo?> GetCurrentInfoAsync(int reversalId)
        => _engine.GetCurrentInfoAsync(this, reversalId);

    public Task<FlowActionResult> StartAsync(int reversalId, int userId, int flowId, string? opinion)
        => _engine.StartAsync(this, reversalId, userId, flowId, opinion);

    public Task<FlowActionResult> GotoAsync(int reversalId, int userId, int? nextNodeId, string? opinion)
        => _engine.GotoAsync(this, reversalId, userId, nextNodeId, opinion);

    public Task<FlowActionResult> BackAsync(int reversalId, int userId, string? opinion)
        => _engine.BackAsync(this, reversalId, userId, opinion);

    public Task<bool> IsCurrentHandlerAsync(int reversalId, int userId)
        => _engine.IsCurrentHandlerAsync(this, reversalId, userId);

    // ---- IFlowEntityAdapter ----

    public string ModuleId => ModuleIdValue;

    public async Task<FlowEntityState?> LoadEntityAsync(int entityId)
    {
        var reversal = await _db.FinaInvoiceReversals.AsNoTracking()
            .FirstOrDefaultAsync(r => r.ReversalId == entityId);
        return reversal is null
            ? null
            : new FlowEntityState(reversal.TransationGuid ?? "", null, reversal.Title ?? "");
    }

    public async Task SaveTransactionGuidAsync(int entityId, string guid)
    {
        var reversal = await _db.FinaInvoiceReversals
            .FirstOrDefaultAsync(r => r.ReversalId == entityId);
        if (reversal is null) return;
        reversal.TransationGuid = guid;
        await _db.SaveChangesAsync();
    }

    public async Task SyncStatusAsync(int? flowId, int? nodeId, string guid)
    {
        if (nodeId is not int id || string.IsNullOrEmpty(guid)) return;

        var node = await _db.FlowNodes.AsNoTracking().FirstOrDefaultAsync(n => n.NodeId == id);
        if (node?.Status is not short status) return;

        var reversal = await _db.FinaInvoiceReversals
            .FirstOrDefaultAsync(r => r.TransationGuid == guid);
        if (reversal is not null) reversal.Status = status;
    }

    public Task<bool> CanStartAsync(int entityId, int userId)
        => Task.FromResult(_permissions.CanModify("004005") || _permissions.IsSuperUser);

    public async Task<bool> CanActAsync(int entityId, int userId)
        => await IsCurrentHandlerAsync(entityId, userId) || _permissions.IsSuperUser;

    public Task<string?> BeforeGotoAsync(int entityId, string guid) => Task.FromResult<string?>(null);

    public Task<string?> AfterEnterNodeAsync(int entityId, FlowNode? node, string guid)
        => Task.FromResult<string?>(null);

    public async Task<string?> OnFlowEndedAsync(int entityId, string guid, int userId)
    {
        var reversal = await _db.FinaInvoiceReversals
            .FirstOrDefaultAsync(r => r.TransationGuid == guid);
        if (reversal is null) return "冲销记录不存在。";

        // 先确认原发票存在，避免把冲销单置 251 后才发现无法完成。
        var original = await _db.FinaInvoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.InvoiceId == reversal.OriginalInvoiceId);
        if (original is null) return "冲销完成失败：原发票不存在。";

        reversal.Status = InvoiceStatusService.Completed;
        await _db.SaveChangesAsync();

        var completed = await _completion.CompleteAsync(guid, userId);
        return completed ? null : "冲销完成失败：红字发票未生成。";
    }
}
