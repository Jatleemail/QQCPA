using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Features.UC012_ProjectDetail;
using QQCPA.Server.Services;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC017_Invoice;

public sealed class InvoiceEditModel
{
    public int InvoiceId { get; set; }
    public int? ProjectId { get; set; }
    public int? ContractId { get; set; }
    public string? Title { get; set; }
    public decimal? Amount { get; set; }
    public byte? InstitutionId { get; set; }
    public int? CustomerId { get; set; }
    public int? InvoicingUserId { get; set; }
    public short? Type { get; set; }
    public string? InvoiceNumber { get; set; }
    public string? InvoiceCode { get; set; }
    public DateTime? InvoiceDate { get; set; }
    public string? Description { get; set; }
    public string? CompanyName { get; set; }
    public string? PayTaxesNumber { get; set; }
    public string? Address { get; set; }
    public string? PhoneNumber { get; set; }
    public string? BankNumber { get; set; }
    public string? AccountNumber { get; set; }
    public string? OpenBank { get; set; }
    public short Status { get; set; }
    public string? TransationGuid { get; set; }
    public int? CreateUserId { get; set; }
}

public sealed record InvoiceProjectOption(
    int ProjectId, string Name, string ProjectNumber, int ContractId, string ContractName)
{
    public string DisplayName
        => string.IsNullOrWhiteSpace(ProjectNumber) ? Name : $"{Name}（{ProjectNumber}）";
}

/// <summary>
/// UC-017 发票编辑：新建写 249 + 流程 GUID；编辑仅 249/250 可改；
/// 删除前拦截冲销并清理流程历史/意见。
/// </summary>
public sealed class InvoiceEditService
{
    private readonly SageLightDbContext _db;
    private readonly AuditLogService _audit;

    public InvoiceEditService(SageLightDbContext db, AuditLogService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<InvoiceEditModel?> LoadAsync(int id)
    {
        var invoice = await _db.FinaInvoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.InvoiceId == id);
        if (invoice is null) return null;

        return new InvoiceEditModel
        {
            InvoiceId = invoice.InvoiceId,
            ContractId = invoice.ContractId,
            Title = invoice.Title,
            Amount = invoice.Amount,
            InstitutionId = invoice.InstitutionId,
            CustomerId = invoice.CustomerId,
            InvoicingUserId = invoice.InvoicingUser,
            Type = invoice.Type,
            InvoiceNumber = invoice.InvoiceNumber,
            InvoiceCode = invoice.InvoiceCode,
            InvoiceDate = invoice.InvoiceDate,
            Description = invoice.Description,
            CompanyName = invoice.CompanyName,
            PayTaxesNumber = invoice.PayTaxesNumber,
            Address = invoice.Address,
            PhoneNumber = invoice.PhoneNumber,
            BankNumber = invoice.BankNumber,
            AccountNumber = invoice.AccountNumber,
            OpenBank = invoice.OpenBank,
            Status = invoice.Status,
            TransationGuid = invoice.TransationGuid,
            CreateUserId = invoice.CreateUserId,
        };
    }

    public async Task<FinanceSaveResult> SaveAsync(
        InvoiceEditModel model, PermissionService permissions, int userId)
    {
        var isNew = model.InvoiceId == 0;
        if (isNew && !(permissions.CanCreate("004003001") || permissions.CanCreate("004003")))
            return new FinanceSaveResult(FinanceSaveStatus.Denied, "没有新增发票的权限。", 0);
        if (!isNew && !(permissions.CanModify("004003001") || permissions.CanModify("004003")))
            return new FinanceSaveResult(FinanceSaveStatus.Denied, "没有修改发票的权限。", 0);

        if (string.IsNullOrWhiteSpace(model.Title))
            return new FinanceSaveResult(FinanceSaveStatus.ValidationError, "发票项目不能为空。", 0);

        int? contractId = model.ContractId;
        if (model.ProjectId is int projectId)
        {
            var project = await _db.ProjBaseInfos.AsNoTracking()
                .FirstOrDefaultAsync(p => p.ProjectId == projectId);
            if (project is null)
                return new FinanceSaveResult(FinanceSaveStatus.ValidationError, "项目不存在。", 0);

            contractId = project.ContractId;
            var receivable = await _db.ContractReceiveables.AsNoTracking()
                .Where(r => r.ProjectId == projectId)
                .SumAsync(r => r.Amount ?? 0);

            if (receivable == 0)
                return new FinanceSaveResult(FinanceSaveStatus.ValidationError,
                    "该项目无应收金额，不能开票。", 0);
            if ((model.Amount ?? 0) > receivable)
                return new FinanceSaveResult(FinanceSaveStatus.ValidationError,
                    $"开票金额不能超过项目应收金额 {receivable:F2} 元。", 0);
        }

        FinaInvoice invoice;
        if (isNew)
        {
            invoice = new FinaInvoice
            {
                Status = InvoiceStatusService.Apply,
                TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant(),
                CreateTime = DateTime.Now,
                CreateUserId = userId,
            };
            Apply(model, invoice, contractId);
            _db.FinaInvoices.Add(invoice);
            await _db.SaveChangesAsync();
        }
        else
        {
            invoice = await _db.FinaInvoices.FirstOrDefaultAsync(i => i.InvoiceId == model.InvoiceId)
                ?? throw new InvalidOperationException("发票不存在。");

            if (invoice.Amount < 0
                && (invoice.Description ?? "").StartsWith("REVERSAL:", StringComparison.Ordinal))
                return new FinanceSaveResult(FinanceSaveStatus.Denied, "红字发票为系统留痕，不能修改。", 0);
            if (invoice.Status is not (InvoiceStatusService.Apply or InvoiceStatusService.Examination))
                return new FinanceSaveResult(FinanceSaveStatus.Denied,
                    "只有申请/审核中的发票可以修改。", 0);

            Apply(model, invoice, contractId);
            await _db.SaveChangesAsync();
        }

        await _audit.WriteAsync(userId, "发票管理", isNew ? "新增" : "修改",
            $"发票ID={invoice.InvoiceId}，金额={invoice.Amount:F2}");
        return new FinanceSaveResult(FinanceSaveStatus.Ok, null, invoice.InvoiceId);
    }

    public async Task<FinanceDeleteResult> DeleteAsync(
        int id, PermissionService permissions, int userId)
    {
        if (!(permissions.CanDelete("004003001") || permissions.CanDelete("004003")))
            return new FinanceDeleteResult(false, "没有删除发票的权限。");

        var invoice = await _db.FinaInvoices.FirstOrDefaultAsync(i => i.InvoiceId == id);
        if (invoice is null) return new FinanceDeleteResult(false, "发票不存在。");
        if (invoice.Amount < 0
            && (invoice.Description ?? "").StartsWith("REVERSAL:", StringComparison.Ordinal))
            return new FinanceDeleteResult(false, "红字发票为系统留痕，不能删除。");
        if (await _db.FinaInvoiceReversals.AsNoTracking()
                .AnyAsync(r => r.OriginalInvoiceId == id))
            return new FinanceDeleteResult(false, "该发票已有冲销记录，不能删除。");

        var ownsTransaction = _db.Database.CurrentTransaction is null;
        await using var tx = ownsTransaction ? await _db.Database.BeginTransactionAsync() : null;

        if (!string.IsNullOrWhiteSpace(invoice.TransationGuid))
        {
            var transIds = await _db.FlowDealTransations
                .Where(t => t.TransationGuid == invoice.TransationGuid)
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

        _db.FinaInvoices.Remove(invoice);
        await _db.SaveChangesAsync();
        if (ownsTransaction) await tx!.CommitAsync();

        await _audit.WriteAsync(userId, "发票管理", "删除", $"发票ID={id}");
        return new FinanceDeleteResult(true, null);
    }

    public async Task<List<LookupItem>> GetInvoicingUsersAsync()
        => await _db.SysUsers.AsNoTracking()
            .Where(u => u.Name != null && u.Name != "")
            .OrderBy(u => u.Name)
            .Select(u => new LookupItem(u.UserId, u.Name)).ToListAsync();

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

    public async Task<List<LookupItem>> GetTypesAsync()
        => await _db.SysDictionaries.AsNoTracking()
            .Where(d => d.TableName == "Fina_Invoice" && d.Type == "InvoiceType")
            .OrderBy(d => d.Sort)
            .Select(d => new LookupItem(d.DictionaryId, d.Name)).ToListAsync();

    public async Task<List<LookupItem>> GetCustomersAsync()
        => await _db.CustOrganizations.AsNoTracking()
            .Where(c => c.Name != null)
            .OrderBy(c => c.Name)
            .Select(c => new LookupItem(c.CustId, c.Name)).ToListAsync();

    public async Task<List<LookupItem>> GetInstitutionsAsync()
        => await _db.SysInstitutions.AsNoTracking()
            .OrderBy(i => i.Sort).ThenBy(i => i.Name)
            .Select(i => new LookupItem(i.InstitutionId, i.Name)).ToListAsync();

    private static void Apply(InvoiceEditModel model, FinaInvoice invoice, int? contractId)
    {
        invoice.Title = model.Title!.Trim();
        invoice.Amount = model.Amount ?? 0;
        invoice.Type = model.Type;
        invoice.CustomerId = model.CustomerId ?? 0;
        invoice.InstitutionId = model.InstitutionId;
        invoice.InvoicingUser = model.InvoicingUserId;
        invoice.ContractId = contractId;
        invoice.InvoiceCode = model.InvoiceCode;
        invoice.InvoiceNumber = model.InvoiceNumber;
        invoice.InvoiceDate = model.InvoiceDate;
        invoice.Description = model.Description;
        invoice.CompanyName = model.CompanyName;
        invoice.PayTaxesNumber = model.PayTaxesNumber;
        invoice.Address = model.Address;
        invoice.PhoneNumber = model.PhoneNumber;
        invoice.BankNumber = model.BankNumber;
        invoice.AccountNumber = model.AccountNumber;
        invoice.OpenBank = model.OpenBank;
    }
}
