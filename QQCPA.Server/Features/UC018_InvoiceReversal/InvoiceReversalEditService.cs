using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Features.UC012_ProjectDetail;
using QQCPA.Server.Features.UC017_Invoice;
using QQCPA.Server.Services;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC018_InvoiceReversal;

public sealed class InvoiceReversalEditModel
{
    public int ReversalId { get; set; }
    public int? ProjectId { get; set; }
    public int? ContractId { get; set; }
    public int OriginalInvoiceId { get; set; }
    public decimal? Amount { get; set; }
    public string? Title { get; set; }
    public string? Reason { get; set; }
    public string? RedInvoiceNumber { get; set; }
    public DateTime? RedInvoiceDate { get; set; }
    public short Status { get; set; }
    public string? TransationGuid { get; set; }

    // 编辑回显：原发票信息（不落库）
    public string? OriginalInvoiceTitle { get; set; }
    public decimal? OriginalInvoiceAmount { get; set; }
    public string? OriginalInvoiceNumber { get; set; }
}

public sealed record ReversibleInvoiceOption(
    int InvoiceId, string Title, decimal Amount, string InvoiceNumber);

/// <summary>UC-018 冲销编辑：入口校验（251、无在途冲销）、草稿增改删。</summary>
public sealed class InvoiceReversalEditService
{
    private static readonly short[] InFlightStatuses =
    {
        InvoiceStatusService.Apply,
        InvoiceStatusService.Examination,
        InvoiceStatusService.Completed,
    };

    private readonly SageLightDbContext _db;
    private readonly AuditLogService _audit;

    public InvoiceReversalEditService(SageLightDbContext db, AuditLogService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<InvoiceReversalEditModel?> LoadAsync(int id)
    {
        var reversal = await _db.FinaInvoiceReversals.AsNoTracking()
            .FirstOrDefaultAsync(r => r.ReversalId == id);
        if (reversal is null) return null;

        var projectId = reversal.ContractId is int contractId
            ? await _db.ProjBaseInfos.AsNoTracking()
                .Where(p => p.ContractId == contractId)
                .Select(p => (int?)p.ProjectId)
                .FirstOrDefaultAsync()
            : null;

        var original = await _db.FinaInvoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.InvoiceId == reversal.OriginalInvoiceId);

        return new InvoiceReversalEditModel
        {
            OriginalInvoiceTitle = original?.Title,
            OriginalInvoiceAmount = original?.Amount,
            OriginalInvoiceNumber = original?.InvoiceNumber,
            ReversalId = reversal.ReversalId,
            ProjectId = projectId,
            ContractId = reversal.ContractId,
            OriginalInvoiceId = reversal.OriginalInvoiceId,
            Amount = reversal.Amount,
            Title = reversal.Title,
            Reason = reversal.Reason,
            RedInvoiceNumber = reversal.RedInvoiceNumber,
            RedInvoiceDate = reversal.RedInvoiceDate,
            Status = reversal.Status,
            TransationGuid = reversal.TransationGuid,
        };
    }

    public async Task<FinanceSaveResult> SaveAsync(
        InvoiceReversalEditModel model, PermissionService permissions, int userId)
    {
        var isNew = model.ReversalId == 0;
        if (isNew && !permissions.CanCreate("004005"))
            return new FinanceSaveResult(FinanceSaveStatus.Denied, "没有新增冲销的权限。", 0);
        if (!isNew && !permissions.CanModify("004005"))
            return new FinanceSaveResult(FinanceSaveStatus.Denied, "没有修改冲销的权限。", 0);

        if (model.ProjectId is not int projectId)
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError, "项目不能为空。", 0);
        if (model.OriginalInvoiceId <= 0)
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError, "发票不能为空。", 0);
        if (string.IsNullOrWhiteSpace(model.Title))
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError, "冲销事由不能为空。", 0);
        if (string.IsNullOrWhiteSpace(model.Reason))
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError, "冲销原因不能为空。", 0);
        if (model.Amount is null || model.Amount <= 0)
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError, "冲销金额必须大于 0。", 0);

        var project = await _db.ProjBaseInfos.AsNoTracking()
            .FirstOrDefaultAsync(p => p.ProjectId == projectId);
        if (project is null)
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError, "项目不存在。", 0);

        var original = await _db.FinaInvoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.InvoiceId == model.OriginalInvoiceId);
        if (original is null)
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError, "发票不存在。", 0);
        if ((original.Amount ?? 0) <= 0)
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError,
                "红字发票不能再次冲销。", 0);
        if (original.ContractId != project.ContractId)
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError,
                "所选发票不属于该项目。", 0);

        var validation = await ValidateAsync(model.OriginalInvoiceId, isNew ? null : model.ReversalId);
        if (validation is not null)
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError, validation, 0);

        FinaInvoiceReversal reversal;
        if (isNew)
        {
            reversal = new FinaInvoiceReversal
            {
                Status = InvoiceStatusService.Apply,
                TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant(),
                CreateTime = DateTime.Now,
                CreateUserId = userId,
            };
            Apply(model, reversal, project.ContractId);
            _db.FinaInvoiceReversals.Add(reversal);
            await _db.SaveChangesAsync();
        }
        else
        {
            reversal = await _db.FinaInvoiceReversals.FirstOrDefaultAsync(r => r.ReversalId == model.ReversalId)
                ?? throw new InvalidOperationException("冲销记录不存在。");
            if (reversal.Status is not (InvoiceStatusService.Apply or InvoiceStatusService.Examination))
                return new FinanceSaveResult(FinanceSaveStatus.Denied, "只有申请/审核中的冲销可以修改。", 0);

            Apply(model, reversal, project.ContractId);
            await _db.SaveChangesAsync();
        }

        await _audit.WriteAsync(userId, "发票冲销", isNew ? "新增" : "修改",
            $"冲销ID={reversal.ReversalId}，金额={reversal.Amount:F2}");
        return new FinanceSaveResult(FinanceSaveStatus.Ok, null, reversal.ReversalId);
    }

    public async Task<FinanceDeleteResult> DeleteAsync(
        int id, PermissionService permissions, int userId)
    {
        if (!permissions.CanDelete("004005"))
            return new FinanceDeleteResult(false, "没有删除冲销的权限。");

        var reversal = await _db.FinaInvoiceReversals.FirstOrDefaultAsync(r => r.ReversalId == id);
        if (reversal is null) return new FinanceDeleteResult(false, "冲销记录不存在。");
        if (reversal.Status is not (InvoiceStatusService.Apply or InvoiceStatusService.Examination))
            return new FinanceDeleteResult(false, "已完成的冲销不能删除。");

        var ownsTransaction = _db.Database.CurrentTransaction is null;
        await using var tx = ownsTransaction ? await _db.Database.BeginTransactionAsync() : null;

        if (!string.IsNullOrWhiteSpace(reversal.TransationGuid))
        {
            var transIds = await _db.FlowDealTransations
                .Where(t => t.TransationGuid == reversal.TransationGuid)
                .Select(t => t.TransationId)
                .ToListAsync();
            if (transIds.Count > 0)
            {
                var opinions = await _db.FlowOpinions
                    .Where(o => transIds.Contains(o.TransationId ?? 0))
                    .ToListAsync();
                _db.FlowOpinions.RemoveRange(opinions);
                await _db.SaveChangesAsync();

                var trans = await _db.FlowDealTransations
                    .Where(t => transIds.Contains(t.TransationId))
                    .ToListAsync();
                _db.FlowDealTransations.RemoveRange(trans);
            }
        }

        _db.FinaInvoiceReversals.Remove(reversal);
        await _db.SaveChangesAsync();
        if (ownsTransaction) await tx!.CommitAsync();

        await _audit.WriteAsync(userId, "发票冲销", "删除", $"冲销ID={id}");
        return new FinanceDeleteResult(true, null);
    }

    public async Task<string?> ValidateAsync(int invoiceId, int? excludeReversalId)
    {
        var invoice = await _db.FinaInvoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.InvoiceId == invoiceId);
        if (invoice is null) return "发票不存在";
        if ((invoice.Amount ?? 0) <= 0) return "红字发票不能再次冲销";
        if (invoice.Status != InvoiceStatusService.Completed)
            return "只有已开具完成的发票可以冲销";

        var reversals = _db.FinaInvoiceReversals.AsNoTracking()
            .Where(r => r.OriginalInvoiceId == invoiceId);
        if (excludeReversalId is int excluded)
            reversals = reversals.Where(r => r.ReversalId != excluded);
        if (await reversals.AnyAsync(r => InFlightStatuses.Contains(r.Status)))
            return "该发票已有冲销流程在途，不能重复冲销";

        return null;
    }

    public async Task<List<InvoiceProjectOption>> GetProjectsAsync()
    {
        var contracts = await _db.ContractBaseInfos.AsNoTracking()
            .Select(c => new { c.ContractId, c.Name })
            .ToDictionaryAsync(c => c.ContractId, c => c.Name ?? "");

        var projects = await _db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ContractId > 0)
            .OrderBy(p => p.Name)
            .ToListAsync();

        return projects.Select(p => new InvoiceProjectOption(
            p.ProjectId, p.Name ?? "", p.ProjectNumber ?? "", p.ContractId,
            contracts.GetValueOrDefault(p.ContractId, ""))).ToList();
    }

    public async Task<List<ReversibleInvoiceOption>> GetReversibleInvoicesAsync(int contractId)
    {
        var inFlightInvoiceIds = _db.FinaInvoiceReversals.AsNoTracking()
            .Where(r => InFlightStatuses.Contains(r.Status))
            .Select(r => r.OriginalInvoiceId);

        return await _db.FinaInvoices.AsNoTracking()
            .Where(i => i.ContractId == contractId
                        && i.Status == InvoiceStatusService.Completed
                        && i.Amount > 0
                        && !inFlightInvoiceIds.Contains(i.InvoiceId))
            .OrderByDescending(i => i.InvoiceDate)
            .ThenByDescending(i => i.InvoiceId)
            .Select(i => new ReversibleInvoiceOption(
                i.InvoiceId, i.Title ?? "", i.Amount ?? 0, i.InvoiceNumber ?? ""))
            .ToListAsync();
    }

    private static void Apply(
        InvoiceReversalEditModel model, FinaInvoiceReversal reversal, int? contractId)
    {
        reversal.Title = model.Title!.Trim();
        reversal.Reason = model.Reason!.Trim();
        reversal.OriginalInvoiceId = model.OriginalInvoiceId;
        reversal.ContractId = contractId;
        reversal.Amount = model.Amount ?? 0;
        reversal.RedInvoiceNumber = model.RedInvoiceNumber;
        reversal.RedInvoiceDate = model.RedInvoiceDate;
    }
}
