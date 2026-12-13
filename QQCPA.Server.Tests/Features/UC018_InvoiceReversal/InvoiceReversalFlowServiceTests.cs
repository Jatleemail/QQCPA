using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Features.Shared;
using QQCPA.Server.Features.UC017_Invoice;
using QQCPA.Server.Features.UC018_InvoiceReversal;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC018_InvoiceReversal;

public class InvoiceReversalFlowServiceTests
{
    private const int ReversalFlowId = 3266;
    private const int UserId = 211;

    private static InvoiceReversalFlowService Service(SageLightDbContext db)
        => new(db, new FlowEngine(db), new InvoiceReversalCompletionService(db),
            PermissionService.FromClaims(new ClaimsPrincipal(
                new ClaimsIdentity(new[] { new Claim("role", "5") }, "Test"))));

    private static async Task<(int ReversalId, string Guid, int InvoiceId)> CreateAsync(SageLightDbContext db)
    {
        var invoice = new FinaInvoice
        {
            Title = "ZZTEST-ORIG-FLOW",
            Amount = 100m,
            CustomerId = 0,
            ContractId = 51717,
            Status = InvoiceStatusService.Completed,
            CreateTime = DateTime.Now,
            CreateUserId = UserId,
        };
        db.FinaInvoices.Add(invoice);
        await db.SaveChangesAsync();

        var guid = Guid.NewGuid().ToString().ToUpperInvariant();
        var reversal = new FinaInvoiceReversal
        {
            Title = "ZZTEST 冲销流程",
            OriginalInvoiceId = invoice.InvoiceId,
            ContractId = 51717,
            Amount = 100m,
            Reason = "测试",
            Status = InvoiceStatusService.Apply,
            TransationGuid = guid,
            CreateTime = DateTime.Now,
            CreateUserId = UserId,
        };
        db.FinaInvoiceReversals.Add(reversal);
        await db.SaveChangesAsync();

        return (reversal.ReversalId, guid, invoice.InvoiceId);
    }

    [Fact]
    public async Task Flow_end_forces_251_and_completes_reversal()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var (reversalId, _, invoiceId) = await CreateAsync(db);
        var service = Service(db);

        var candidates = await service.GetStartCandidatesAsync(reversalId);
        Assert.Contains(candidates, c => c.FlowId == ReversalFlowId);

        Assert.True((await service.StartAsync(reversalId, UserId, ReversalFlowId, null)).Success);
        var current = await service.GetCurrentInfoAsync(reversalId);
        Assert.Equal("发起冲销申请", current!.NodeName);

        var auditNode = Assert.Single(current.NextNodes);
        Assert.True((await service.GotoAsync(reversalId, UserId, auditNode.NodeId, null)).Success);

        var reversalAfterAudit = await db.FinaInvoiceReversals.AsNoTracking()
            .FirstAsync(r => r.ReversalId == reversalId);
        Assert.Equal(InvoiceStatusService.Apply, reversalAfterAudit.Status);

        var financeNode = Assert.Single((await service.GetCurrentInfoAsync(reversalId))!.NextNodes);
        Assert.True((await service.GotoAsync(reversalId, UserId, financeNode.NodeId, null)).Success);

        Assert.True((await service.GotoAsync(reversalId, UserId, null, "完成")).Success);

        var reversal = await db.FinaInvoiceReversals.AsNoTracking()
            .FirstAsync(r => r.ReversalId == reversalId);
        Assert.Equal(InvoiceStatusService.Completed, reversal.Status);

        var original = await db.FinaInvoices.AsNoTracking()
            .FirstAsync(i => i.InvoiceId == invoiceId);
        Assert.Equal(InvoiceStatusService.Reversed, original.Status);

        var red = await db.FinaInvoices.AsNoTracking()
            .FirstAsync(i => i.Description == $"REVERSAL:{reversalId}");
        Assert.Equal(-100m, red.Amount);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Flow_end_rolls_back_when_reversal_completion_fails()
    {
        await using var db = TestDb.Create();

        var invoice = new FinaInvoice
        {
            Title = $"ZZTEST-ROLLBACK-{Guid.NewGuid():N}",
            Amount = 100m,
            CustomerId = 0,
            ContractId = 51717,
            Status = InvoiceStatusService.Completed,
            CreateTime = DateTime.Now,
            CreateUserId = UserId,
        };
        db.FinaInvoices.Add(invoice);
        await db.SaveChangesAsync();

        var guid = Guid.NewGuid().ToString().ToUpperInvariant();
        var reversal = new FinaInvoiceReversal
        {
            Title = $"ZZTEST-ROLLBACK-REV-{Guid.NewGuid():N}",
            OriginalInvoiceId = 999999, // 故意制造“原发票不存在”
            Amount = 100m,
            Reason = "测试",
            Status = InvoiceStatusService.Apply,
            TransationGuid = guid,
            CreateTime = DateTime.Now,
            CreateUserId = UserId,
        };
        db.FinaInvoiceReversals.Add(reversal);
        await db.SaveChangesAsync();

        try
        {
            var service = Service(db);
            Assert.True((await service.StartAsync(reversal.ReversalId, UserId, ReversalFlowId, null)).Success);
            Assert.True((await service.GotoAsync(reversal.ReversalId, UserId,
                (await service.GetCurrentInfoAsync(reversal.ReversalId))!.NextNodes.Single().NodeId, null)).Success);
            Assert.True((await service.GotoAsync(reversal.ReversalId, UserId,
                (await service.GetCurrentInfoAsync(reversal.ReversalId))!.NextNodes.Single().NodeId, null)).Success);

            var ended = await service.GotoAsync(reversal.ReversalId, UserId, null, null);

            Assert.False(ended.Success);
            Assert.Contains("原发票不存在", ended.Error);

            var after = await db.FinaInvoiceReversals.AsNoTracking()
                .FirstAsync(r => r.ReversalId == reversal.ReversalId);
            Assert.Equal(InvoiceStatusService.Apply, after.Status);
            Assert.True(await db.FlowDealTransations.AsNoTracking()
                .AnyAsync(t => t.TransationGuid == guid && t.IsCurrentDeal));
        }
        finally
        {
            var transIds = await db.FlowDealTransations.AsNoTracking()
                .Where(t => t.TransationGuid == guid)
                .Select(t => t.TransationId)
                .ToListAsync();
            await db.FlowOpinions.Where(o => transIds.Contains(o.TransationId ?? 0))
                .ExecuteDeleteAsync();
            await db.FlowDealTransations.Where(t => t.TransationGuid == guid)
                .ExecuteDeleteAsync();
            await db.FinaInvoiceReversals.Where(r => r.ReversalId == reversal.ReversalId)
                .ExecuteDeleteAsync();
            await db.FinaInvoices.Where(i => i.InvoiceId == invoice.InvoiceId)
                .ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task Goto_rejects_user_who_is_not_current_handler()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var (reversalId, _, _) = await CreateAsync(db);
        Assert.True((await Service(db).StartAsync(reversalId, UserId, ReversalFlowId, null)).Success);

        // 非超级用户、且不是当前处理人（999）→ 拒绝
        var service = new InvoiceReversalFlowService(db);
        var current = await service.GetCurrentInfoAsync(reversalId);
        var next = Assert.Single(current!.NextNodes);

        var denied = await service.GotoAsync(reversalId, 999, next.NodeId, null);

        Assert.False(denied.Success);
        Assert.Contains("没有权限", denied.Error);

        await tx.RollbackAsync();
    }
}
