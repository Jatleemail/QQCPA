using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;

namespace QQCPA.Services;

/// <summary>
/// 发票冲销的入口校验、可冲销发票查询与流程完成动作。
/// 流程结束（FlowWindow）调用 <see cref="CompleteReversal"/>：
/// 原发票置为已冲销（276），并按原票生成一张负数红字发票留痕。
/// 写操作在传入的 <see cref="SageLightDbContext"/> 上一次性提交，保证原子性。
/// </summary>
public static class InvoiceReversalService
{
    /// <summary>冲销流程在途状态：申请 / 审核 / 完成。</summary>
    private static readonly short[] InFlightStatuses =
    {
        InvoiceStatusService.Apply,
        InvoiceStatusService.Examination,
        InvoiceStatusService.Completed
    };

    /// <summary>负数红字发票标题前缀。</summary>
    private const string RedInvoiceTitlePrefix = "【冲销】";

    /// <summary>Fina_Invoice.Title 的列长度，红字发票标题超过时截断。</summary>
    private const int TitleMaxLength = 50;

    /// <summary>
    /// 冲销入口校验：返回 null 表示可冲销，否则返回不可冲销的原因。
    /// <paramref name="excludeReversalId"/> 用于窗口编辑当前冲销单时排除其自身。
    /// </summary>
    public static string? ValidateReversal(SageLightDbContext db, int invoiceId, int? excludeReversalId)
    {
        var invoice = db.FinaInvoices.AsNoTracking()
            .FirstOrDefault(i => i.InvoiceId == invoiceId);
        if (invoice == null) return "发票不存在";
        if (invoice.Status != InvoiceStatusService.Completed)
            return "只有已开具完成的发票可以冲销";

        var reversals = db.FinaInvoiceReversals.AsNoTracking()
            .Where(r => r.OriginalInvoiceId == invoiceId);
        if (excludeReversalId is int excludedId)
            reversals = reversals.Where(r => r.ReversalId != excludedId);
        if (reversals.Any(r => InFlightStatuses.Contains(r.Status)))
            return "该发票已有冲销流程在途，不能重复冲销";

        return null;
    }

    /// <summary>
    /// 合同下可冲销的发票：已开具完成（251）、金额为正数，且没有在途冲销
    /// （申请 249 / 审核 250 / 完成 251）。
    /// </summary>
    public static List<FinaInvoice> ListReversibleInvoices(SageLightDbContext db, int contractId)
    {
        var inFlightInvoiceIds = db.FinaInvoiceReversals.AsNoTracking()
            .Where(r => InFlightStatuses.Contains(r.Status))
            .Select(r => r.OriginalInvoiceId);

        return db.FinaInvoices.AsNoTracking()
            .Where(i => i.ContractId == contractId
                        && i.Status == InvoiceStatusService.Completed
                        && i.Amount > 0
                        && !inFlightInvoiceIds.Contains(i.InvoiceId))
            .OrderByDescending(i => i.InvoiceDate)
            .ThenByDescending(i => i.InvoiceId)
            .ToList();
    }

    /// <summary>
    /// 冲销流程完成动作（幂等）：按流程号取冲销单，原发票置为已冲销，
    /// 并生成一张负数红字发票。返回 true 表示本次真正执行了完成动作。
    /// 幂等判据是红字发票 Description 中的 <c>REVERSAL:{ReversalId}</c> 查重键。
    /// </summary>
    public static bool CompleteReversal(SageLightDbContext db, string transationGuid)
    {
        if (string.IsNullOrWhiteSpace(transationGuid)) return false;

        var reversal = db.FinaInvoiceReversals
            .FirstOrDefault(r => r.TransationGuid == transationGuid);
        if (reversal == null || reversal.Status != InvoiceStatusService.Completed)
            return false;

        var marker = $"REVERSAL:{reversal.ReversalId}";
        if (db.FinaInvoices.Any(i => i.Description == marker))
            return false;

        var original = db.FinaInvoices
            .FirstOrDefault(i => i.InvoiceId == reversal.OriginalInvoiceId);
        if (original == null) return false;

        original.Status = InvoiceStatusService.Reversed;

        var redTitle = RedInvoiceTitlePrefix + original.Title;
        if (redTitle.Length > TitleMaxLength)
            redTitle = redTitle.Substring(0, TitleMaxLength);

        var redInvoice = new FinaInvoice
        {
            Title = redTitle,
            Amount = -reversal.Amount,
            Type = original.Type,
            CustomerId = original.CustomerId,
            InstitutionId = original.InstitutionId,
            ContractId = original.ContractId,
            Status = InvoiceStatusService.Completed,
            Description = marker,
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser?.UserId,
            CompanyName = original.CompanyName,
            PayTaxesNumber = original.PayTaxesNumber,
            Address = original.Address,
            PhoneNumber = original.PhoneNumber,
            BankNumber = original.BankNumber,
            AccountNumber = original.AccountNumber,
            OpenBank = original.OpenBank,
            InvoiceDate = original.InvoiceDate
        };
        // 红字发票不参与流程：TransationGuid 保持 null（模型哨兵已保证 NULL 真正落库）。
        db.FinaInvoices.Add(redInvoice);

        db.SaveChanges();
        return true;
    }
}
