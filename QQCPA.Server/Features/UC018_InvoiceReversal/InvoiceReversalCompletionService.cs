using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Features.UC017_Invoice;

namespace QQCPA.Server.Features.UC018_InvoiceReversal;

/// <summary>
/// 冲销完成动作（幂等）：流程结束时原发票置 276，并按原票生成负数红字发票。
/// 幂等键写在红字发票 Description：REVERSAL:{ReversalId}。
/// </summary>
public sealed class InvoiceReversalCompletionService
{
    private const string RedInvoiceTitlePrefix = "【冲销】";
    private const int TitleMaxLength = 50;

    private readonly SageLightDbContext _db;

    public InvoiceReversalCompletionService(SageLightDbContext db) => _db = db;

    public async Task<bool> CompleteAsync(string transationGuid, int userId)
    {
        if (string.IsNullOrWhiteSpace(transationGuid)) return false;

        var reversal = await _db.FinaInvoiceReversals
            .FirstOrDefaultAsync(r => r.TransationGuid == transationGuid);
        if (reversal is null || reversal.Status != InvoiceStatusService.Completed)
            return false;

        var marker = $"REVERSAL:{reversal.ReversalId}";
        if (await _db.FinaInvoices.AnyAsync(i => i.Description == marker))
            return false;

        var original = await _db.FinaInvoices
            .FirstOrDefaultAsync(i => i.InvoiceId == reversal.OriginalInvoiceId);
        if (original is null) return false;

        original.Status = InvoiceStatusService.Reversed;

        var title = RedInvoiceTitlePrefix + (original.Title ?? "");
        if (title.Length > TitleMaxLength) title = title[..TitleMaxLength];

        _db.FinaInvoices.Add(new FinaInvoice
        {
            Title = title,
            Amount = -reversal.Amount,
            Type = original.Type,
            CustomerId = original.CustomerId,
            InstitutionId = original.InstitutionId,
            ContractId = original.ContractId,
            Status = InvoiceStatusService.Completed,
            Description = marker,
            CreateTime = DateTime.Now,
            CreateUserId = userId,
            TransationGuid = null,
            InvoiceCode = null,
            InvoiceNumber = null,
            CompanyName = original.CompanyName,
            PayTaxesNumber = original.PayTaxesNumber,
            Address = original.Address,
            PhoneNumber = original.PhoneNumber,
            BankNumber = original.BankNumber,
            AccountNumber = original.AccountNumber,
            OpenBank = original.OpenBank,
            InvoiceDate = original.InvoiceDate,
        });

        await _db.SaveChangesAsync();
        return true;
    }
}
