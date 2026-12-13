using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using QQCPA.Server.Data;
using QQCPA.Server.Features.UC012_ProjectDetail;
using QQCPA.Server.Features.UC016_Payable;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC016_Payable;

public class PayableEditServiceTests
{
    private const int ProjectA = 48876; // 应付 25,000
    private const int ProjectB = 47851; // 应付 1,500
    private const int ContractA = 47585;
    private const int ContractB = 46560;

    private static PermissionService Permissions(params string[] flags)
        => PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag)), "Test")));

    private static PayableEditService Service(SageLightDbContext db)
        => new(db, new AuditLogService(db, NullLogger<AuditLogService>.Instance));

    private static PayableEditModel Model(
        decimal total, params (int ProjectId, int ContractId, decimal Amount)[] rows)
        => new()
        {
            Title = "ZZTEST-PAY",
            Amount = total,
            PayableTime = new DateTime(2026, 12, 13),
            Description = "测试",
            Details = rows.Select(r => new PayableSplitModel(
                0, r.ProjectId, r.ContractId, "测试明细", r.Amount, 233, "测试")).ToList(),
        };

    [Fact]
    public async Task Create_master_and_two_splits_links_details_and_numbers()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var result = await Service(db).SaveAsync(
            Model(150m, (ProjectA, ContractA, 100m), (ProjectB, ContractB, 50m)),
            Permissions("004004002:LCUD"), 211);

        Assert.Equal(FinanceSaveStatus.Ok, result.Status);

        var details = await db.FinaHasPayables.AsNoTracking()
            .Where(h => h.RealPayableId == result.Id)
            .OrderBy(h => h.HasPayableId)
            .ToListAsync();
        Assert.Equal(2, details.Count);
        Assert.All(details, d => Assert.Matches(@"^FK\d+$", d.HasPayableNumber));
        Assert.All(details, d => Assert.Equal(d.Amount, d.BalanceAmount));
        Assert.All(details, d => Assert.Equal(new DateTime(2026, 12, 13), d.HasPayableDate));

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Create_rejects_sum_mismatch()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var result = await Service(db).SaveAsync(
            Model(150m, (ProjectA, ContractA, 100m)),
            Permissions("004004002:LCUD"), 211);

        Assert.Equal(FinanceSaveStatus.ValidationError, result.Status);
        Assert.Contains("100.00", result.Error);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Create_rejects_over_allocation()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var result = await Service(db).SaveAsync(
            Model(25001m, (ProjectA, ContractA, 25001m)),
            Permissions("004004002:LCUD"), 211);

        Assert.Equal(FinanceSaveStatus.ValidationError, result.Status);
        Assert.Contains("超过项目应付余额", result.Error);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Edit_keeps_existing_number_and_replaces_details()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var service = Service(db);
        var created = await service.SaveAsync(
            Model(150m, (ProjectA, ContractA, 100m), (ProjectB, ContractB, 50m)),
            Permissions("004004002:LCUD"), 211);
        Assert.Equal(FinanceSaveStatus.Ok, created.Status);

        var loaded = await service.LoadAsync(created.Id);
        Assert.NotNull(loaded);
        var first = loaded!.Details.First();
        var firstNumber = (await db.FinaHasPayables.AsNoTracking()
            .FirstAsync(h => h.HasPayableId == first.HasPayableId)).HasPayableNumber;

        loaded.Amount = 120m;
        loaded.Details = new List<PayableSplitModel>
        {
            first with { Amount = 70m },
            new(0, ProjectA, ContractA, "新增", 50m, 233, "新增"),
        };

        var edited = await service.SaveAsync(loaded, Permissions("004004002:LCUD"), 211);
        Assert.Equal(FinanceSaveStatus.Ok, edited.Status);

        var details = await db.FinaHasPayables.AsNoTracking()
            .Where(h => h.RealPayableId == created.Id)
            .OrderBy(h => h.HasPayableId)
            .ToListAsync();
        Assert.Equal(2, details.Count);
        Assert.Equal(firstNumber, details.First(d => d.HasPayableId == first.HasPayableId).HasPayableNumber);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Delete_removes_details_then_master()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var service = Service(db);
        var created = await service.SaveAsync(
            Model(100m, (ProjectA, ContractA, 100m)),
            Permissions("004004002:LCUD"), 211);

        var deleted = await service.DeleteAsync(created.Id, Permissions("004004002:LCUD"), 211);
        Assert.True(deleted.Success, deleted.Error);

        Assert.Null(await db.FinaRealPayables.AsNoTracking()
            .FirstOrDefaultAsync(p => p.RealPayableId == created.Id));
        Assert.False(await db.FinaHasPayables.AsNoTracking()
            .AnyAsync(h => h.RealPayableId == created.Id));

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Permission_is_required_for_create_and_delete()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var service = Service(db);

        var deniedCreate = await service.SaveAsync(
            Model(100m, (ProjectA, ContractA, 100m)),
            Permissions("004004002:L"), 211);
        Assert.Equal(FinanceSaveStatus.Denied, deniedCreate.Status);

        var created = await service.SaveAsync(
            Model(100m, (ProjectA, ContractA, 100m)),
            Permissions("004004002:LCUD"), 211);
        Assert.Equal(FinanceSaveStatus.Ok, created.Status);

        var deniedDelete = await service.DeleteAsync(created.Id, Permissions("004004002:L"), 211);
        Assert.False(deniedDelete.Success);

        await tx.RollbackAsync();
    }
}
