using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Features.Shared;
using QQCPA.Server.Features.UC012_ProjectDetail;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC017_Invoice;

/// <summary>
/// 发票流程适配器（模块 004003001）：流程机制委托 FlowEngine，
/// 节点 Status 回写 Fina_Invoice.Status；不生成编号。
/// </summary>
public sealed class InvoiceFlowService : IFlowDialogOperations, IFlowEntityAdapter
{
    public const string ModuleIdValue = "004003001";

    private readonly SageLightDbContext _db;
    private readonly FlowEngine _engine;
    private readonly PermissionService _permissions;

    public InvoiceFlowService(SageLightDbContext db)
        : this(db, new FlowEngine(db), PermissionService.FromClaims(new ClaimsPrincipal()))
    {
    }

    public InvoiceFlowService(SageLightDbContext db, FlowEngine engine, PermissionService permissions)
    {
        _db = db;
        _engine = engine;
        _permissions = permissions;
    }

    public Task<List<FlowCandidate>> GetStartCandidatesAsync(int invoiceId)
        => _engine.GetStartCandidatesAsync(this, invoiceId);

    public Task<FlowCurrentInfo?> GetCurrentInfoAsync(int invoiceId)
        => _engine.GetCurrentInfoAsync(this, invoiceId);

    public Task<FlowActionResult> StartAsync(int invoiceId, int userId, int flowId, string? opinion)
        => _engine.StartAsync(this, invoiceId, userId, flowId, opinion);

    public Task<FlowActionResult> GotoAsync(int invoiceId, int userId, int? nextNodeId, string? opinion)
        => _engine.GotoAsync(this, invoiceId, userId, nextNodeId, opinion);

    public Task<FlowActionResult> BackAsync(int invoiceId, int userId, string? opinion)
        => _engine.BackAsync(this, invoiceId, userId, opinion);

    public Task<bool> IsCurrentHandlerAsync(int invoiceId, int userId)
        => _engine.IsCurrentHandlerAsync(this, invoiceId, userId);

    // ---- IFlowEntityAdapter ----

    public string ModuleId => ModuleIdValue;

    public async Task<FlowEntityState?> LoadEntityAsync(int entityId)
    {
        var invoice = await _db.FinaInvoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.InvoiceId == entityId);
        return invoice is null
            ? null
            : new FlowEntityState(invoice.TransationGuid ?? "", null, invoice.Title ?? "");
    }

    public async Task SaveTransactionGuidAsync(int entityId, string guid)
    {
        var invoice = await _db.FinaInvoices.FirstOrDefaultAsync(i => i.InvoiceId == entityId);
        if (invoice is null) return;
        invoice.TransationGuid = guid;
        await _db.SaveChangesAsync();
    }

    public async Task SyncStatusAsync(int? flowId, int? nodeId, string guid)
    {
        if (nodeId is not int id || string.IsNullOrEmpty(guid)) return;

        var node = await _db.FlowNodes.AsNoTracking().FirstOrDefaultAsync(n => n.NodeId == id);
        if (node?.Status is not short status) return;

        var invoice = await _db.FinaInvoices.FirstOrDefaultAsync(i => i.TransationGuid == guid);
        if (invoice is not null) invoice.Status = status;
    }

    public async Task<bool> CanStartAsync(int entityId, int userId)
    {
        var invoice = await _db.FinaInvoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.InvoiceId == entityId);
        return invoice is not null
               && (invoice.CreateUserId == userId || _permissions.IsSuperUser);
    }

    public async Task<bool> CanActAsync(int entityId, int userId)
        => await IsCurrentHandlerAsync(entityId, userId) || _permissions.IsSuperUser;

    public Task<string?> BeforeGotoAsync(int entityId, string guid) => Task.FromResult<string?>(null);

    public Task<string?> AfterEnterNodeAsync(int entityId, FlowNode? node, string guid)
        => Task.FromResult<string?>(null);

    public Task<string?> OnFlowEndedAsync(int entityId, string guid, int userId)
        => Task.FromResult<string?>(null);
}
