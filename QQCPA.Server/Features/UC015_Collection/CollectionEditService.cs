using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Features.UC012_ProjectDetail;
using QQCPA.Server.Services.Auth;
using QQCPA.Server.Services.Finance;

namespace QQCPA.Server.Features.UC015_Collection;

public sealed class CollectionEditModel
{
    public int RealCollectionId { get; set; }
    public string? Title { get; set; }
    public decimal? Amount { get; set; }
    public DateTime? RealCollectionTime { get; set; }
    public byte? InstitutionId { get; set; }
    public int? AccountId { get; set; }
    public string? SerialNumber { get; set; }
    public string? Description { get; set; }
    public List<CollectionSplitModel> Details { get; set; } = new();
}

public sealed record CollectionSplitModel(
    int HasReceivedId,
    int? ProjectId,
    int? ContractId,
    decimal? Amount,
    DateTime? BeginTime,
    DateTime? EndTime,
    string? Description);

public sealed record SplitProjectOption(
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

public sealed record SplitProjectInfo(decimal Receivable, decimal Received, decimal Remaining);

/// <summary>
/// UC-015 实收主单编辑：主单 + 拆分明细单事务保存；明细新增生成 SK 编号；
/// 删除主单时同事务删除其明细。
/// </summary>
public sealed class CollectionEditService
{
    private readonly SageLightDbContext _db;
    private readonly AuditLogService _audit;
    private readonly ILogger<CollectionEditService>? _logger;

    public CollectionEditService(
        SageLightDbContext db, AuditLogService audit, ILogger<CollectionEditService>? logger = null)
    {
        _db = db;
        _audit = audit;
        _logger = logger;
    }

    public async Task<CollectionEditModel?> LoadAsync(int id)
    {
        var master = await _db.FinaRealCollections.AsNoTracking()
            .FirstOrDefaultAsync(c => c.RealCollectionId == id);
        if (master is null) return null;

        var details = await _db.FinaHasReceiveds.AsNoTracking()
            .Where(h => h.RealCollectionId == id)
            .OrderBy(h => h.HasReceivedId)
            .Select(h => new CollectionSplitModel(
                h.HasReceivedId, h.ProjectId, h.ContractId, h.Amount,
                h.BeginTime, h.EndTime, h.Description))
            .ToListAsync();

        return new CollectionEditModel
        {
            RealCollectionId = master.RealCollectionId,
            Title = master.Title,
            Amount = master.Amount,
            RealCollectionTime = master.RealCollectionTime,
            InstitutionId = master.InstitutionId,
            AccountId = master.AccountId,
            SerialNumber = master.SerialNumber,
            Description = master.Description,
            Details = details,
        };
    }

    public async Task<FinanceSaveResult> SaveAsync(
        CollectionEditModel model, PermissionService permissions, int userId)
    {
        var isNew = model.RealCollectionId == 0;
        if (isNew && !(permissions.CanCreate("004002001") || permissions.CanCreate("004002")))
            return new FinanceSaveResult(FinanceSaveStatus.Denied, "没有新增实收记录的权限。", 0);
        if (!isNew && !(permissions.CanModify("004002001") || permissions.CanModify("004002")))
            return new FinanceSaveResult(FinanceSaveStatus.Denied, "没有修改实收记录的权限。", 0);

        if (string.IsNullOrWhiteSpace(model.Title))
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError, "实收内容不能为空。", 0);
        if (model.Amount is null || model.Amount < 0)
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError, "金额不能为空或小于 0。", 0);

        var entries = model.Details
            .Select(d => new CollectionSplitEntry(d.HasReceivedId, d.ContractId, d.ProjectId,
                d.Amount, d.BeginTime, d.EndTime))
            .ToList();

        var entryError = CollectionSplitRules.ValidateEntries(entries, model.Amount.Value);
        if (entryError is not null)
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError, entryError, 0);

        var projectIds = entries.Where(e => e.ProjectId != null)
            .Select(e => e.ProjectId!.Value).Distinct().ToList();
        var projects = await _db.ProjBaseInfos.AsNoTracking()
            .Where(p => projectIds.Contains(p.ProjectId))
            .ToDictionaryAsync(p => p.ProjectId, p => new { p.Name, p.ServiceTypeId, p.ContractId });

        var periodError = CollectionSplitRules.ValidateFinancialPeriods(
            entries, projects.ToDictionary(p => p.Key, p => p.Value.ServiceTypeId));
        if (periodError is not null)
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError, periodError, 0);

        var ownsTransaction = _db.Database.CurrentTransaction is null;
        await using var tx = ownsTransaction
            ? await _db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable)
            : null;
        try
        {
            // 剩余额度必须在事务内以可串行化隔离级别复核，避免并发保存同时通过校验。
            var receivableError = await CollectionSplitRules.ValidateProjectReceivableAsync(
                _db, entries, model.RealCollectionId);
            if (receivableError is not null)
            {
                if (ownsTransaction) await tx!.RollbackAsync();
                return new FinanceSaveResult(FinanceSaveStatus.ValidationError, receivableError, 0);
            }

            if (model.Details.Any(d => d.HasReceivedId > 0))
            {
                var existingIds = model.RealCollectionId > 0
                    ? await _db.FinaHasReceiveds.AsNoTracking()
                        .Where(h => h.RealCollectionId == model.RealCollectionId)
                        .Select(h => h.HasReceivedId)
                        .ToListAsync()
                    : new List<int>();
                if (model.Details.Any(d => d.HasReceivedId > 0 && !existingIds.Contains(d.HasReceivedId)))
                {
                    if (ownsTransaction) await tx!.RollbackAsync();
                    return new FinanceSaveResult(FinanceSaveStatus.ValidationError,
                        "明细不存在或不属于当前实收单。", 0);
                }
            }

            FinaRealCollection master;
            if (isNew)
            {
                master = new FinaRealCollection
                {
                    Title = model.Title.Trim(),
                    Amount = model.Amount,
                    RealCollectionTime = model.RealCollectionTime ?? DateTime.Now,
                    InstitutionId = model.InstitutionId,
                    AccountId = model.AccountId,
                    SerialNumber = model.SerialNumber,
                    Description = model.Description,
                    CreateTime = DateTime.Now,
                    CreateUserId = userId,
                    RelationId = Guid.NewGuid().ToString(),
                };
                _db.FinaRealCollections.Add(master);
                await _db.SaveChangesAsync();
            }
            else
            {
                master = await _db.FinaRealCollections
                    .FirstOrDefaultAsync(c => c.RealCollectionId == model.RealCollectionId)
                    ?? throw new InvalidOperationException("实收记录不存在。");
                master.Title = model.Title.Trim();
                master.Amount = model.Amount;
                master.RealCollectionTime = model.RealCollectionTime;
                master.InstitutionId = model.InstitutionId;
                master.AccountId = model.AccountId;
                master.SerialNumber = model.SerialNumber;
                master.Description = model.Description;
                await _db.SaveChangesAsync();
            }

            var submittedIds = model.Details.Where(d => d.HasReceivedId > 0)
                .Select(d => d.HasReceivedId).ToList();
            var dbDetails = await _db.FinaHasReceiveds
                .Where(h => h.RealCollectionId == master.RealCollectionId)
                .ToListAsync();

            foreach (var removed in dbDetails.Where(d => !submittedIds.Contains(d.HasReceivedId)))
                _db.FinaHasReceiveds.Remove(removed);

            var receivedDate = model.RealCollectionTime ?? DateTime.Now;
            foreach (var detail in model.Details)
            {
                var project = detail.ProjectId is int projectId
                    ? projects.GetValueOrDefault(projectId)
                    : null;

                if (detail.HasReceivedId > 0)
                {
                    var entity = dbDetails.FirstOrDefault(d => d.HasReceivedId == detail.HasReceivedId);
                    if (entity is null) continue;
                    entity.ProjectId = detail.ProjectId;
                    entity.ContractId = detail.ContractId ?? project?.ContractId;
                    entity.Amount = detail.Amount;
                    entity.BalanceAmount = detail.Amount;
                    entity.BeginTime = detail.BeginTime;
                    entity.EndTime = detail.EndTime;
                    entity.Description = detail.Description;
                    entity.PaymentsReceivedDate ??= receivedDate;
                }
                else
                {
                    _db.FinaHasReceiveds.Add(new FinaHasReceived
                    {
                        RealCollectionId = master.RealCollectionId,
                        Title = project?.Name ?? master.Title,
                        ProjectId = detail.ProjectId,
                        ContractId = detail.ContractId ?? project?.ContractId,
                        Amount = detail.Amount,
                        BalanceAmount = detail.Amount,
                        BeginTime = detail.BeginTime,
                        EndTime = detail.EndTime,
                        Description = detail.Description,
                        PaymentsReceivedDate = receivedDate,
                        CreateTime = DateTime.Now,
                        CreateUserId = userId,
                        HasReceivedNumber = await FinanceNumberService.NextNumberAsync(
                            _db, FinanceRecordKind.HasReceived),
                    });
                }
            }

            await _db.SaveChangesAsync();
            if (ownsTransaction) await tx!.CommitAsync();

            await _audit.WriteAsync(userId, "收款管理", isNew ? "新增" : "修改",
                $"实收ID={master.RealCollectionId}，金额={model.Amount:F2}");

            return new FinanceSaveResult(FinanceSaveStatus.Ok, null, master.RealCollectionId);
        }
        catch (Exception ex)
        {
            if (ownsTransaction) await tx!.RollbackAsync();
            _logger?.LogError(ex, "保存实收失败：RealCollectionId={Id}", model.RealCollectionId);
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError,
                "保存失败，请稍后重试。", 0);
        }
    }

    public async Task<FinanceDeleteResult> DeleteAsync(
        int id, PermissionService permissions, int userId)
    {
        if (!(permissions.CanDelete("004002001") || permissions.CanDelete("004002")))
            return new FinanceDeleteResult(false, "没有删除实收记录的权限。");

        var master = await _db.FinaRealCollections.FirstOrDefaultAsync(c => c.RealCollectionId == id);
        if (master is null) return new FinanceDeleteResult(false, "实收记录不存在。");

        var ownsTransaction = _db.Database.CurrentTransaction is null;
        await using var tx = ownsTransaction ? await _db.Database.BeginTransactionAsync() : null;
        var details = await _db.FinaHasReceiveds
            .Where(h => h.RealCollectionId == id)
            .ToListAsync();
        _db.FinaHasReceiveds.RemoveRange(details);
        _db.FinaRealCollections.Remove(master);
        await _db.SaveChangesAsync();
        if (ownsTransaction) await tx!.CommitAsync();

        await _audit.WriteAsync(userId, "收款管理", "删除", $"实收ID={id}");
        return new FinanceDeleteResult(true, null);
    }

    public async Task<List<SplitProjectOption>> GetProjectOptionsAsync()
    {
        var contracts = await _db.ContractBaseInfos.AsNoTracking()
            .Select(c => new { c.ContractId, c.Name })
            .ToDictionaryAsync(c => c.ContractId, c => c.Name ?? "");

        var projects = await _db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ContractId > 0)
            .OrderBy(p => p.Name)
            .ToListAsync();

        return projects.Select(p => new SplitProjectOption(
            p.ProjectId, p.Name ?? "", p.ProjectNumber ?? "", p.ContractId,
            contracts.GetValueOrDefault(p.ContractId, ""),
            p.ServiceTypeId)).ToList();
    }

    public async Task<SplitProjectInfo> GetProjectInfoAsync(int projectId, int realCollectionId)
    {
        var receivable = await _db.ContractReceiveables.AsNoTracking()
            .Where(r => r.ProjectId == projectId)
            .SumAsync(r => r.Amount ?? 0);

        var received = await _db.FinaHasReceiveds.AsNoTracking()
            .Where(h => h.ProjectId == projectId
                        && (realCollectionId <= 0 || h.RealCollectionId != realCollectionId))
            .SumAsync(h => h.Amount ?? 0);

        return new SplitProjectInfo(receivable, received, receivable - received);
    }
}
