using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Features.UC012_ProjectDetail;
using QQCPA.Server.Features.UC017_Invoice;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC017_Invoice;

public class InvoiceEditServiceTests
{
    private const int ProjectWithReceivable = 53009;
    private const int ProjectWithoutReceivable = 53004;

    private static PermissionService Permissions(params string[] flags)
        => PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag)), "Test")));

    private static InvoiceEditService Service(SageLightDbContext db)
        => new(db, new AuditLogService(db, NullLogger<AuditLogService>.Instance));

    private static InvoiceEditModel Model(int? projectId, decimal amount, string title = "ZZTEST-INV")
        => new()
        {
            ProjectId = projectId,
            Title = title,
            Amount = amount,
            CustomerId = 0,
            InvoiceDate = new DateTime(2026, 12, 13),
        };

    [Fact]
    public async Task Create_sets_apply_status_and_guid()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var result = await Service(db).SaveAsync(
            Model(ProjectWithReceivable, 100m), Permissions("004003001:LCUD"), 211);

        Assert.Equal(FinanceSaveStatus.Ok, result.Status);
        var invoice = await db.FinaInvoices.AsNoTracking().FirstAsync(i => i.InvoiceId == result.Id);
        Assert.Equal(InvoiceStatusService.Apply, invoice.Status);
        Assert.False(string.IsNullOrWhiteSpace(invoice.TransationGuid));
        Assert.Equal(211, invoice.CreateUserId);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Create_rejects_amount_over_receivable()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var result = await Service(db).SaveAsync(
            Model(ProjectWithReceivable, 12001m), Permissions("004003001:LCUD"), 211);

        Assert.Equal(FinanceSaveStatus.ValidationError, result.Status);
        Assert.Contains("应收", result.Error);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Create_rejects_project_without_receivable()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var result = await Service(db).SaveAsync(
            Model(ProjectWithoutReceivable, 100m), Permissions("004003001:LCUD"), 211);

        Assert.Equal(FinanceSaveStatus.ValidationError, result.Status);
        Assert.Contains("无应收金额", result.Error);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Create_allows_zero_amount_and_null_project()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var result = await Service(db).SaveAsync(
            Model(null, 0m), Permissions("004003001:LCUD"), 211);

        Assert.Equal(FinanceSaveStatus.Ok, result.Status);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Edit_rejects_completed_invoice()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var service = Service(db);
        var created = await service.SaveAsync(
            Model(ProjectWithReceivable, 100m), Permissions("004003001:LCUD"), 211);
        Assert.Equal(FinanceSaveStatus.Ok, created.Status);

        await db.FinaInvoices.Where(i => i.InvoiceId == created.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.Status, InvoiceStatusService.Completed));

        // ExecuteUpdate 不会更新已跟踪实体；清掉跟踪，让服务重新从库里读到 251。
        db.ChangeTracker.Clear();

        var loaded = await service.LoadAsync(created.Id);
        loaded!.Title = "ZZTEST-INV-EDIT";
        var result = await service.SaveAsync(loaded, Permissions("004003001:LCUD"), 211);

        Assert.Equal(FinanceSaveStatus.Denied, result.Status);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Delete_rejects_invoice_with_reversal()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var service = Service(db);
        var created = await service.SaveAsync(
            Model(ProjectWithReceivable, 100m), Permissions("004003001:LCUD"), 211);

        db.FinaInvoiceReversals.Add(new FinaInvoiceReversal
        {
            Title = "ZZTEST-REV",
            OriginalInvoiceId = created.Id,
            Amount = 100m,
            Reason = "测试",
            Status = InvoiceStatusService.Apply,
        });
        await db.SaveChangesAsync();

        var deleted = await service.DeleteAsync(created.Id, Permissions("004003001:LCUD"), 211);

        Assert.False(deleted.Success);
        Assert.Contains("冲销", deleted.Error);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Delete_cleans_flow_history()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var service = Service(db);
        var created = await service.SaveAsync(
            Model(ProjectWithReceivable, 100m), Permissions("004003001:LCUD"), 211);
        var invoice = await db.FinaInvoices.AsNoTracking().FirstAsync(i => i.InvoiceId == created.Id);

        var trans = new FlowDealTransation
        {
            TransationGuid = invoice.TransationGuid,
            FlowId = 14,
            NodeId = 1268,
            IsCurrentDeal = true,
            CreateTime = DateTime.Now,
        };
        db.FlowDealTransations.Add(trans);
        await db.SaveChangesAsync();
        db.FlowOpinions.Add(new FlowOpinion
        {
            TransationId = trans.TransationId,
            Opinion = "ZZTEST",
            UserId = 211,
            CreateTime = DateTime.Now,
        });
        await db.SaveChangesAsync();

        var deleted = await service.DeleteAsync(created.Id, Permissions("004003001:LCUD"), 211);
        Assert.True(deleted.Success, deleted.Error);

        Assert.False(await db.FlowDealTransations.AsNoTracking()
            .AnyAsync(t => t.TransationGuid == invoice.TransationGuid));
        Assert.False(await db.FlowOpinions.AsNoTracking()
            .AnyAsync(o => o.TransationId == trans.TransationId));

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Permission_accepts_parent_or_child_module()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var service = Service(db);

        var parent = await service.SaveAsync(
            Model(ProjectWithReceivable, 10m), Permissions("004003:LCUD"), 211);
        Assert.Equal(FinanceSaveStatus.Ok, parent.Status);

        var none = await service.SaveAsync(
            Model(ProjectWithReceivable, 10m), Permissions(), 211);
        Assert.Equal(FinanceSaveStatus.Denied, none.Status);

        await tx.RollbackAsync();
    }
}
