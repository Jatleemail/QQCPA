using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Features.UC012_ProjectDetail;
using QQCPA.Server.Services.Auth;
using QQCPA.Server.Services.Finance;

namespace QQCPA.Server.Features.UC016_Payable;

public sealed class PayableEditModel
{
    public int RealPayableId { get; set; }
    public string? Title { get; set; }
    public decimal? Amount { get; set; }
    public short? RealPayableWay { get; set; }
    public string? PayableTarget { get; set; }
    public byte? InstitutionId { get; set; }
    public int? AccountId { get; set; }
    public string? SerialNumber { get; set; }
    public DateTime? PayableTime { get; set; }
    public string? Description { get; set; }
    public List<PayableSplitModel> Details { get; set; } = new();
}

public sealed record PayableSplitModel(
    int HasPayableId,
    int? ProjectId,
    int? ContractId,
    string? Title,
    decimal? Amount,
    short? HasPayableType,
    string? Description);

public sealed record PayableProjectOption(
    int ProjectId,
    string Name,
    string ProjectNumber,
    int ContractId,
    string ContractName,
    int ServiceTypeId)
{
    public string DisplayName
        => string.IsNullOrWhiteSpace(ProjectNumber) ? Name : $"{Name}（{ProjectNumber}）";
}

public sealed record PayableProjectInfo(decimal Payable, decimal Paid, decimal Remaining);

/// <summary>UC-016 实付主单编辑：主单 + 拆分明细单事务保存；明细新增生成 FK 编号。</summary>
public sealed class PayableEditService
{
    private readonly SageLightDbContext _db;
    private readonly AuditLogService _audit;
    private readonly ILogger<PayableEditService>? _logger;

    public PayableEditService(
        SageLightDbContext db, AuditLogService audit, ILogger<PayableEditService>? logger = null)
    {
        _db = db;
        _audit = audit;
        _logger = logger;
    }

    public async Task<PayableEditModel?> LoadAsync(int id)
    {
        var master = await _db.FinaRealPayables.AsNoTracking()
            .FirstOrDefaultAsync(p => p.RealPayableId == id);
        if (master is null) return null;

        var details = await _db.FinaHasPayables.AsNoTracking()
            .Where(h => h.RealPayableId == id)
            .OrderBy(h => h.HasPayableId)
            .Select(h => new PayableSplitModel(
                h.HasPayableId, h.ProjectId, h.ContractId, h.Title, h.Amount,
                h.HasPayableType, h.Description))
            .ToListAsync();

        return new PayableEditModel
        {
            RealPayableId = master.RealPayableId,
            Title = master.Title,
            Amount = master.Amount,
            RealPayableWay = master.RealPayableWay,
            PayableTarget = master.PayableTarget,
            InstitutionId = master.InstitutionId,
            AccountId = master.AccountId,
            SerialNumber = master.SerialNumber,
            PayableTime = master.PayableTime,
            Description = master.Description,
            Details = details,
        };
    }

    public async Task<FinanceSaveResult> SaveAsync(
        PayableEditModel model, PermissionService permissions, int userId)
    {
        var isNew = model.RealPayableId == 0;
        if (isNew && !(permissions.CanCreate("004004002") || permissions.CanCreate("004004")))
            return new FinanceSaveResult(FinanceSaveStatus.Denied, "没有新增实付记录的权限。", 0);
        if (!isNew && !(permissions.CanModify("004004002") || permissions.CanModify("004004")))
            return new FinanceSaveResult(FinanceSaveStatus.Denied, "没有修改实付记录的权限。", 0);

        if (string.IsNullOrWhiteSpace(model.Title))
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError, "款项不能为空。", 0);
        if (model.Amount is null || model.Amount < 0)
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError, "金额不能为空或小于 0。", 0);

        var entries = model.Details
            .Select(d => new PayableSplitEntry(d.HasPayableId, d.ContractId, d.ProjectId,
                d.Amount, d.HasPayableType, d.Description, d.Title))
            .ToList();

        var entryError = PayableSplitRules.ValidateEntries(entries, model.Amount.Value);
        if (entryError is not null)
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError, entryError, 0);

        var projectIds = entries.Where(e => e.ProjectId != null)
            .Select(e => e.ProjectId!.Value).Distinct().ToList();
        var projects = await _db.ProjBaseInfos.AsNoTracking()
            .Where(p => projectIds.Contains(p.ProjectId))
            .ToDictionaryAsync(p => p.ProjectId, p => new { p.Name, p.ContractId });

        var ownsTransaction = _db.Database.CurrentTransaction is null;
        await using var tx = ownsTransaction
            ? await _db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable)
            : null;
        try
        {
            var payableError = await PayableSplitRules.ValidateProjectPayableAsync(
                _db, entries, model.RealPayableId);
            if (payableError is not null)
            {
                if (ownsTransaction) await tx!.RollbackAsync();
                return new FinanceSaveResult(FinanceSaveStatus.ValidationError, payableError, 0);
            }

            if (model.Details.Any(d => d.HasPayableId > 0))
            {
                var existingIds = model.RealPayableId > 0
                    ? await _db.FinaHasPayables.AsNoTracking()
                        .Where(h => h.RealPayableId == model.RealPayableId)
                        .Select(h => h.HasPayableId)
                        .ToListAsync()
                    : new List<int>();
                if (model.Details.Any(d => d.HasPayableId > 0 && !existingIds.Contains(d.HasPayableId)))
                {
                    if (ownsTransaction) await tx!.RollbackAsync();
                    return new FinanceSaveResult(FinanceSaveStatus.ValidationError,
                        "明细不存在或不属于当前实付单。", 0);
                }
            }

            FinaRealPayable master;
            if (isNew)
            {
                master = new FinaRealPayable
                {
                    Title = model.Title.Trim(),
                    Amount = model.Amount,
                    RealPayableWay = model.RealPayableWay,
                    PayableTarget = model.PayableTarget,
                    InstitutionId = model.InstitutionId,
                    AccountId = model.AccountId,
                    SerialNumber = model.SerialNumber,
                    PayableTime = model.PayableTime ?? DateTime.Now,
                    Description = model.Description,
                    CreateTime = DateTime.Now,
                    CreateUserId = userId,
                    RelationId = Guid.NewGuid().ToString(),
                };
                _db.FinaRealPayables.Add(master);
                await _db.SaveChangesAsync();
            }
            else
            {
                master = await _db.FinaRealPayables
                    .FirstOrDefaultAsync(p => p.RealPayableId == model.RealPayableId)
                    ?? throw new InvalidOperationException("实付记录不存在。");
                master.Title = model.Title.Trim();
                master.Amount = model.Amount;
                master.RealPayableWay = model.RealPayableWay;
                master.PayableTarget = model.PayableTarget;
                master.InstitutionId = model.InstitutionId;
                master.AccountId = model.AccountId;
                master.SerialNumber = model.SerialNumber;
                master.PayableTime = model.PayableTime;
                master.Description = model.Description;
                await _db.SaveChangesAsync();
            }

            var submittedIds = model.Details.Where(d => d.HasPayableId > 0)
                .Select(d => d.HasPayableId).ToList();
            var dbDetails = await _db.FinaHasPayables
                .Where(h => h.RealPayableId == master.RealPayableId)
                .ToListAsync();

            foreach (var removed in dbDetails.Where(d => !submittedIds.Contains(d.HasPayableId)))
                _db.FinaHasPayables.Remove(removed);

            var paidDate = model.PayableTime ?? DateTime.Now;
            foreach (var detail in model.Details)
            {
                var project = detail.ProjectId is int projectId
                    ? projects.GetValueOrDefault(projectId)
                    : null;

                if (detail.HasPayableId > 0)
                {
                    var entity = dbDetails.FirstOrDefault(d => d.HasPayableId == detail.HasPayableId);
                    if (entity is null) continue;
                    entity.ProjectId = detail.ProjectId;
                    entity.ContractId = detail.ContractId ?? project?.ContractId;
                    entity.Title = detail.Title;
                    entity.Amount = detail.Amount;
                    entity.BalanceAmount = detail.Amount;
                    entity.HasPayableType = detail.HasPayableType;
                    entity.Description = detail.Description;
                    entity.HasPayableDate ??= paidDate;
                }
                else
                {
                    _db.FinaHasPayables.Add(new FinaHasPayable
                    {
                        RealPayableId = master.RealPayableId,
                        Title = detail.Title ?? project?.Name ?? master.Title,
                        ProjectId = detail.ProjectId,
                        ContractId = detail.ContractId ?? project?.ContractId,
                        Amount = detail.Amount,
                        BalanceAmount = detail.Amount,
                        HasPayableType = detail.HasPayableType,
                        HasPayableDate = paidDate,
                        Description = detail.Description,
                        CreateTime = DateTime.Now,
                        CreateUserId = userId,
                        HasPayableNumber = await FinanceNumberService.NextNumberAsync(
                            _db, FinanceRecordKind.HasPayable),
                    });
                }
            }

            await _db.SaveChangesAsync();
            if (ownsTransaction) await tx!.CommitAsync();

            await _audit.WriteAsync(userId, "付款管理", isNew ? "新增" : "修改",
                $"实付ID={master.RealPayableId}，金额={model.Amount:F2}");

            return new FinanceSaveResult(FinanceSaveStatus.Ok, null, master.RealPayableId);
        }
        catch (Exception ex)
        {
            if (ownsTransaction) await tx!.RollbackAsync();
            _logger?.LogError(ex, "保存实付失败：RealPayableId={Id}", model.RealPayableId);
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError,
                "保存失败，请稍后重试。", 0);
        }
    }

    public async Task<FinanceDeleteResult> DeleteAsync(
        int id, PermissionService permissions, int userId)
    {
        if (!(permissions.CanDelete("004004002") || permissions.CanDelete("004004")))
            return new FinanceDeleteResult(false, "没有删除实付记录的权限。");

        var master = await _db.FinaRealPayables.FirstOrDefaultAsync(p => p.RealPayableId == id);
        if (master is null) return new FinanceDeleteResult(false, "实付记录不存在。");

        var ownsTransaction = _db.Database.CurrentTransaction is null;
        await using var tx = ownsTransaction ? await _db.Database.BeginTransactionAsync() : null;
        var details = await _db.FinaHasPayables
            .Where(h => h.RealPayableId == id)
            .ToListAsync();
        _db.FinaHasPayables.RemoveRange(details);
        _db.FinaRealPayables.Remove(master);
        await _db.SaveChangesAsync();
        if (ownsTransaction) await tx!.CommitAsync();

        await _audit.WriteAsync(userId, "付款管理", "删除", $"实付ID={id}");
        return new FinanceDeleteResult(true, null);
    }

    public async Task<List<PayableProjectOption>> GetProjectOptionsAsync()
    {
        var contracts = await _db.ContractBaseInfos.AsNoTracking()
            .Select(c => new { c.ContractId, c.Name })
            .ToDictionaryAsync(c => c.ContractId, c => c.Name ?? "");

        var projects = await _db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ContractId > 0)
            .OrderBy(p => p.Name)
            .ToListAsync();

        return projects.Select(p => new PayableProjectOption(
            p.ProjectId, p.Name ?? "", p.ProjectNumber ?? "", p.ContractId,
            contracts.GetValueOrDefault(p.ContractId, ""), p.ServiceTypeId)).ToList();
    }

    public async Task<PayableProjectInfo> GetProjectInfoAsync(int projectId, int realPayableId)
    {
        var payable = await _db.ContractPayables.AsNoTracking()
            .Where(p => p.ProjectId == projectId)
            .SumAsync(p => p.Amount ?? 0);
        var paid = await _db.FinaHasPayables.AsNoTracking()
            .Where(h => h.ProjectId == projectId
                        && (realPayableId <= 0 || h.RealPayableId != realPayableId))
            .SumAsync(h => h.Amount ?? 0);

        return new PayableProjectInfo(payable, paid, payable - paid);
    }
}
