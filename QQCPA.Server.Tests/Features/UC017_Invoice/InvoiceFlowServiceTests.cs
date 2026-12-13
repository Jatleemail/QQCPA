using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Features.Shared;
using QQCPA.Server.Features.UC017_Invoice;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC017_Invoice;

public class InvoiceFlowServiceTests
{
    private const int InvoiceFlowId = 14;
    private const int UserId = 211;

    /// <summary>流程各节点处理人不同；主流程测试用超级用户（liujw 的角色 5）。</summary>
    private static InvoiceFlowService Service(SageLightDbContext db)
        => new(db, new FlowEngine(db), PermissionService.FromClaims(
            new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("role", "5") }, "Test"))));

    private static async Task<int> CreateInvoiceAsync(SageLightDbContext db)
    {
        var invoice = new FinaInvoice
        {
            Title = "ZZTEST-FLOW-INV",
            CustomerId = 0,
            Status = InvoiceStatusService.Apply,
            TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant(),
            CreateTime = DateTime.Now,
            CreateUserId = UserId,
        };
        db.FinaInvoices.Add(invoice);
        await db.SaveChangesAsync();
        return invoice.InvoiceId;
    }

    [Fact]
    public async Task Start_sets_status_249_and_current_node()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var invoiceId = await CreateInvoiceAsync(db);
        var service = Service(db);

        var candidates = await service.GetStartCandidatesAsync(invoiceId);
        Assert.Contains(candidates, c => c.FlowId == InvoiceFlowId);

        var result = await service.StartAsync(invoiceId, UserId, InvoiceFlowId, "发起");
        Assert.True(result.Success, result.Error);

        var current = await service.GetCurrentInfoAsync(invoiceId);
        Assert.Equal("发票新建", current!.NodeName);

        var invoice = await db.FinaInvoices.AsNoTracking().FirstAsync(i => i.InvoiceId == invoiceId);
        Assert.Equal(InvoiceStatusService.Apply, invoice.Status);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Goto_to_completed_node_sets_status_251()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var invoiceId = await CreateInvoiceAsync(db);
        var service = Service(db);
        Assert.True((await service.StartAsync(invoiceId, UserId, InvoiceFlowId, null)).Success);

        var current = await service.GetCurrentInfoAsync(invoiceId);
        var issueNode = Assert.Single(current!.NextNodes, n => n.NodeName == "发票开具");
        Assert.True((await service.GotoAsync(invoiceId, UserId, issueNode.NodeId, null)).Success);

        current = await service.GetCurrentInfoAsync(invoiceId);
        var completeNode = Assert.Single(current!.NextNodes, n => n.NodeName == "开票完成");
        Assert.True((await service.GotoAsync(invoiceId, UserId, completeNode.NodeId, null)).Success);

        var invoice = await db.FinaInvoices.AsNoTracking().FirstAsync(i => i.InvoiceId == invoiceId);
        Assert.Equal(InvoiceStatusService.Completed, invoice.Status);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Goto_to_abolish_node_sets_status_263()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var invoiceId = await CreateInvoiceAsync(db);
        var service = Service(db);
        Assert.True((await service.StartAsync(invoiceId, UserId, InvoiceFlowId, null)).Success);

        var current = await service.GetCurrentInfoAsync(invoiceId);
        var issueNode = Assert.Single(current!.NextNodes, n => n.NodeName == "发票开具");
        Assert.True((await service.GotoAsync(invoiceId, UserId, issueNode.NodeId, null)).Success);

        current = await service.GetCurrentInfoAsync(invoiceId);
        var abolishNode = Assert.Single(current!.NextNodes, n => n.NodeName == "发票作废");
        Assert.True((await service.GotoAsync(invoiceId, UserId, abolishNode.NodeId, null)).Success);

        var invoice = await db.FinaInvoices.AsNoTracking().FirstAsync(i => i.InvoiceId == invoiceId);
        Assert.Equal(InvoiceStatusService.Abolished, invoice.Status);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Goto_rejects_user_who_is_not_current_handler()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var invoiceId = await CreateInvoiceAsync(db);
        var service = new InvoiceFlowService(db);
        Assert.True((await service.StartAsync(invoiceId, UserId, InvoiceFlowId, null)).Success);

        var current = await service.GetCurrentInfoAsync(invoiceId);
        var next = Assert.Single(current!.NextNodes);

        var denied = await service.GotoAsync(invoiceId, 999, next.NodeId, null);

        Assert.False(denied.Success);
        Assert.Contains("没有权限", denied.Error);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task IsCurrentHandler_returns_true_for_todo_user()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var invoiceId = await CreateInvoiceAsync(db);
        var service = Service(db);
        Assert.True((await service.StartAsync(invoiceId, UserId, InvoiceFlowId, null)).Success);

        var current = await db.FlowDealTransations.AsNoTracking()
            .FirstAsync(t => t.TransationGuid ==
                db.FinaInvoices.AsNoTracking().First(i => i.InvoiceId == invoiceId).TransationGuid
                && t.IsCurrentDeal);
        var handlerId = int.Parse(current.ToDoUser!.Split(',', StringSplitOptions.RemoveEmptyEntries)[0]);

        Assert.True(await service.IsCurrentHandlerAsync(invoiceId, handlerId));

        await tx.RollbackAsync();
    }
}
