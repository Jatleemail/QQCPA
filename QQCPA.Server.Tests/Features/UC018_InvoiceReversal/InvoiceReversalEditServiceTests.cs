using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Features.UC012_ProjectDetail;
using QQCPA.Server.Features.UC017_Invoice;
using QQCPA.Server.Features.UC018_InvoiceReversal;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC018_InvoiceReversal;

public class InvoiceReversalEditServiceTests
{
    private const int ProjectId = 53009;
    private const int ContractId = 51717;

    private static PermissionService Permissions(params string[] flags)
        => PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag)), "Test")));

    private static InvoiceReversalEditService Service(SageLightDbContext db)
        => new(db, new AuditLogService(db, NullLogger<AuditLogService>.Instance));

    private static async Task<FinaInvoice> CreateInvoiceAsync(
        SageLightDbContext db, short status = InvoiceStatusService.Completed)
    {
        var invoice = new FinaInvoice
        {
            Title = "ZZTEST-ORIG",
            Amount = 100m,
            Type = 1,
            CustomerId = 0,
            InstitutionId = 1,
            ContractId = ContractId,
            Status = status,
            InvoiceDate = new DateTime(2026, 12, 1),
            CompanyName = "ZZTEST 公司",
            PayTaxesNumber = "TAX",
            Address = "ADDR",
            PhoneNumber = "TEL",
            BankNumber = "BANK",
            AccountNumber = "ACC",
            OpenBank = "OPEN",
            CreateTime = DateTime.Now,
            CreateUserId = 211,
        };
        db.FinaInvoices.Add(invoice);
        await db.SaveChangesAsync();
        return invoice;
    }

    private static InvoiceReversalEditModel Model(int invoiceId, decimal amount = 100m)
        => new()
        {
            ProjectId = ProjectId,
            ContractId = ContractId,
            OriginalInvoiceId = invoiceId,
            Amount = amount,
            Title = "ZZTEST 冲销事由",
            Reason = "ZZTEST 冲销原因",
            RedInvoiceNumber = "RED-1",
            RedInvoiceDate = new DateTime(2026, 12, 13),
        };

    [Fact]
    public async Task Validate_rejects_non_completed_and_allows_completed()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var service = Service(db);
        var pending = await CreateInvoiceAsync(db, InvoiceStatusService.Apply);
        Assert.NotNull(await service.ValidateAsync(pending.InvoiceId, null));

        var completed = await CreateInvoiceAsync(db);
        Assert.Null(await service.ValidateAsync(completed.InvoiceId, null));

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Validate_rejects_in_flight_reversal()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var invoice = await CreateInvoiceAsync(db);
        db.FinaInvoiceReversals.Add(new FinaInvoiceReversal
        {
            Title = "ZZTEST 在途",
            OriginalInvoiceId = invoice.InvoiceId,
            Amount = 100m,
            Reason = "在途",
            Status = InvoiceStatusService.Apply,
            CreateUserId = 211,
            CreateTime = DateTime.Now,
        });
        await db.SaveChangesAsync();

        var service = Service(db);
        Assert.NotNull(await service.ValidateAsync(invoice.InvoiceId, null));

        var reversal = await db.FinaInvoiceReversals.FirstAsync(r => r.OriginalInvoiceId == invoice.InvoiceId);
        reversal.Status = InvoiceStatusService.Terminated;
        await db.SaveChangesAsync();
        Assert.Null(await service.ValidateAsync(invoice.InvoiceId, null));

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Create_sets_apply_status_and_guid()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var invoice = await CreateInvoiceAsync(db);
        var result = await Service(db).SaveAsync(Model(invoice.InvoiceId), Permissions("004005:LCUD"), 211);

        Assert.Equal(FinanceSaveStatus.Ok, result.Status);
        var reversal = await db.FinaInvoiceReversals.AsNoTracking()
            .FirstAsync(r => r.ReversalId == result.Id);
        Assert.Equal(InvoiceStatusService.Apply, reversal.Status);
        Assert.False(string.IsNullOrWhiteSpace(reversal.TransationGuid));

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Edit_rejects_completed_reversal()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var invoice = await CreateInvoiceAsync(db);
        var created = await Service(db).SaveAsync(Model(invoice.InvoiceId), Permissions("004005:LCUD"), 211);
        await db.FinaInvoiceReversals.Where(r => r.ReversalId == created.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, InvoiceStatusService.Completed));
        db.ChangeTracker.Clear();

        var loaded = await Service(db).LoadAsync(created.Id);
        loaded!.Title = "ZZTEST 改";
        var result = await Service(db).SaveAsync(loaded, Permissions("004005:LCUD"), 211);

        Assert.Equal(FinanceSaveStatus.Denied, result.Status);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Delete_rejects_completed_and_cleans_draft_flow()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var invoice = await CreateInvoiceAsync(db);
        var service = Service(db);
        var created = await service.SaveAsync(Model(invoice.InvoiceId), Permissions("004005:LCUD"), 211);
        var reversal = await db.FinaInvoiceReversals.AsNoTracking()
            .FirstAsync(r => r.ReversalId == created.Id);

        var trans = new FlowDealTransation
        {
            TransationGuid = reversal.TransationGuid,
            FlowId = 3266,
            NodeId = 5840,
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

        var deleted = await service.DeleteAsync(created.Id, Permissions("004005:LCUD"), 211);
        Assert.True(deleted.Success, deleted.Error);
        Assert.False(await db.FlowDealTransations.AsNoTracking()
            .AnyAsync(t => t.TransationGuid == reversal.TransationGuid));

        // 已完成的冲销不可删除
        var second = await service.SaveAsync(Model(invoice.InvoiceId), Permissions("004005:LCUD"), 211);
        await db.FinaInvoiceReversals.Where(r => r.ReversalId == second.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, InvoiceStatusService.Completed));
        db.ChangeTracker.Clear();
        var denied = await service.DeleteAsync(second.Id, Permissions("004005:LCUD"), 211);
        Assert.False(denied.Success);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Validate_rejects_red_invoice()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var invoice = await CreateInvoiceAsync(db);
        await db.FinaInvoices.Where(i => i.InvoiceId == invoice.InvoiceId)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.Amount, -100m));
        db.ChangeTracker.Clear();

        var error = await Service(db).ValidateAsync(invoice.InvoiceId, null);

        Assert.NotNull(error);
        Assert.Contains("红字发票", error);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Save_rejects_invoice_from_other_project_contract()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var invoice = await CreateInvoiceAsync(db);
        var model = Model(invoice.InvoiceId);

        // 项目 53006 的合同是 51714，而测试发票属于 51717。
        model.ProjectId = 53006;

        var result = await Service(db).SaveAsync(model, Permissions("004005:LCUD"), 211);

        Assert.Equal(FinanceSaveStatus.ValidationError, result.Status);
        Assert.Contains("不属于该项目", result.Error);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Complete_sets_original_276_and_creates_red_invoice()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var invoice = await CreateInvoiceAsync(db);
        var reversal = new FinaInvoiceReversal
        {
            Title = "ZZTEST 完成",
            OriginalInvoiceId = invoice.InvoiceId,
            ContractId = ContractId,
            Amount = 100m,
            Reason = "原因",
            Status = InvoiceStatusService.Completed,
            TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant(),
            CreateUserId = 211,
            CreateTime = DateTime.Now,
        };
        db.FinaInvoiceReversals.Add(reversal);
        await db.SaveChangesAsync();

        var completion = new InvoiceReversalCompletionService(db);
        Assert.True(await completion.CompleteAsync(reversal.TransationGuid!, 211));

        var original = await db.FinaInvoices.AsNoTracking().FirstAsync(i => i.InvoiceId == invoice.InvoiceId);
        Assert.Equal(InvoiceStatusService.Reversed, original.Status);

        var red = await db.FinaInvoices.AsNoTracking()
            .FirstAsync(i => i.Description == $"REVERSAL:{reversal.ReversalId}");
        Assert.Equal(-100m, red.Amount);
        Assert.Equal(InvoiceStatusService.Completed, red.Status);
        Assert.Null(red.TransationGuid);
        Assert.StartsWith("【冲销】", red.Title);
        Assert.Equal(invoice.InvoiceDate, red.InvoiceDate);
        Assert.Equal(invoice.CompanyName, red.CompanyName);
        Assert.Equal(invoice.PayTaxesNumber, red.PayTaxesNumber);

        Assert.False(await completion.CompleteAsync(reversal.TransationGuid!, 211));

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Complete_requires_status_251()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var invoice = await CreateInvoiceAsync(db);
        var reversal = new FinaInvoiceReversal
        {
            Title = "ZZTEST 未完成",
            OriginalInvoiceId = invoice.InvoiceId,
            Amount = 100m,
            Reason = "原因",
            Status = InvoiceStatusService.Apply,
            TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant(),
        };
        db.FinaInvoiceReversals.Add(reversal);
        await db.SaveChangesAsync();

        var completion = new InvoiceReversalCompletionService(db);
        Assert.False(await completion.CompleteAsync(reversal.TransationGuid!, 211));

        await tx.RollbackAsync();
    }
}
