using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 财务总览「发票待办」：当前处理人是我、且发票仍处于进行中状态（249 申请 / 250 审核）。
/// 旧实现沿用了老 SP 的项目状态区间 92~95，发票状态实际是 249~263，列表恒空。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class InvoiceTodoServiceTests
{
    public InvoiceTodoServiceTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-INVTODO-01 只返回当前处理人且处于申请/审核中的发票")]
    public void Load_ReturnsInProgressInvoicesAssignedToMe()
    {
        BackendSession.LoginAsTestUser();
        var userId = Session.CurrentUser!.UserId;

        int otherUserId;
        using (var db = new SageLightDbContext())
            otherUserId = db.SysUsers.AsNoTracking()
                .Where(u => u.UserId != userId).Select(u => u.UserId).First();

        var applyMine = CreateInvoice(userId, InvoiceStatusService.Apply, userId.ToString(), true);
        var reviewMine = CreateInvoice(userId, InvoiceStatusService.Examination, userId.ToString(), true);
        var completedMine = CreateInvoice(userId, (short)251, userId.ToString(), true);
        var applyOther = CreateInvoice(otherUserId, InvoiceStatusService.Apply, otherUserId.ToString(), true);
        var applyDone = CreateInvoice(userId, InvoiceStatusService.Apply, userId.ToString(), false);

        try
        {
            using var db = new SageLightDbContext();
            var allIds = InvoiceTodoService.Load(db, userId)
                .Select(i => i.InvoiceId)
                .ToArray();

            var testIds = new[] { applyMine, reviewMine, completedMine, applyOther, applyDone };
            var matched = allIds.Where(testIds.Contains).OrderBy(id => id).ToArray();

            Assert.Equal(
                new[] { applyMine, reviewMine }.OrderBy(id => id).ToArray(),
                matched);

            Assert.DoesNotContain(completedMine, allIds);
            Assert.DoesNotContain(applyOther, allIds);
            Assert.DoesNotContain(applyDone, allIds);
        }
        finally
        {
            DeleteInvoices(applyMine, reviewMine, completedMine, applyOther, applyDone);
        }
    }

    private static int CreateInvoice(
        int createUserId, short status, string toDoUser, bool isCurrentDeal)
    {
        using var db = new SageLightDbContext();
        var guid = Guid.NewGuid().ToString().ToUpperInvariant();
        var invoice = new FinaInvoice
        {
            Title = "[TEST-TODO]" + guid[..8],
            CreateTime = DateTime.Now,
            CreateUserId = createUserId,
            TransationGuid = guid,
            Status = status
        };
        db.FinaInvoices.Add(invoice);
        db.SaveChanges();

        db.FlowDealTransations.Add(new FlowDealTransation
        {
            TransationGuid = guid,
            IsCurrentDeal = isCurrentDeal,
            DealFlag = 0,
            DealUser = "",
            ToDoUser = toDoUser,
            CreateTime = DateTime.Now,
            CreateUserId = createUserId
        });
        db.SaveChanges();

        return invoice.InvoiceId;
    }

    private static void DeleteInvoices(params int[] invoiceIds)
    {
        using var db = new SageLightDbContext();
        var invoices = db.FinaInvoices.Where(i => invoiceIds.Contains(i.InvoiceId)).ToList();
        var guids = invoices.Select(i => i.TransationGuid).ToList();
        db.FlowDealTransations.RemoveRange(
            db.FlowDealTransations.Where(t => guids.Contains(t.TransationGuid)));
        db.FinaInvoices.RemoveRange(invoices);
        db.SaveChanges();
    }
}
