using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using QQCPA.Server.Features.UC012_ProjectDetail;
using QQCPA.Server.Data;
using QQCPA.Server.Features.UC015_Collection;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC015_Collection;

public class CollectionEditServiceTests
{
    private const int ProjectA = 53009;   // 应收 12,000
    private const int ProjectB = 53006;   // 应收 3,000
    private const int ContractA = 51717;
    private const int ContractB = 51714;
    private const int FinancialProject = 48940; // 财务服务，剩余 16,500
    private const int FinancialContract = 51717; // 仅用于占位；测试按项目解析

    private static PermissionService Permissions(params string[] flags)
        => PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag)), "Test")));

    private static CollectionEditService Service(SageLightDbContext db)
        => new(db, new AuditLogService(db, NullLogger<AuditLogService>.Instance));

    private static CollectionEditModel Model(
        decimal total, params (int ProjectId, int ContractId, decimal Amount)[] rows)
        => new()
        {
            Title = "ZZTEST-COL",
            Amount = total,
            RealCollectionTime = new DateTime(2026, 12, 13),
            Description = "测试",
            Details = rows.Select(r => new CollectionSplitModel(
                0, r.ProjectId, r.ContractId, r.Amount, null, null, "测试明细")).ToList(),
        };

    [Fact]
    public async Task Create_master_and_two_splits_links_details_and_numbers()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var result = await Service(db).SaveAsync(
            Model(100m, (ProjectA, ContractA, 60m), (ProjectB, ContractB, 40m)),
            Permissions("004002001:LCUD"), 211);

        Assert.Equal(FinanceSaveStatus.Ok, result.Status);

        var master = await db.FinaRealCollections.AsNoTracking()
            .FirstAsync(c => c.RealCollectionId == result.Id);
        Assert.Equal(100m, master.Amount);

        var details = await db.FinaHasReceiveds.AsNoTracking()
            .Where(h => h.RealCollectionId == result.Id)
            .OrderBy(h => h.HasReceivedId)
            .ToListAsync();
        Assert.Equal(2, details.Count);
        Assert.All(details, d => Assert.Matches(@"^SK\d+$", d.HasReceivedNumber));
        Assert.All(details, d => Assert.Equal(d.Amount, d.BalanceAmount));
        Assert.All(details, d => Assert.Equal(new DateTime(2026, 12, 13), d.PaymentsReceivedDate));

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Create_rejects_sum_mismatch()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var result = await Service(db).SaveAsync(
            Model(100m, (ProjectA, ContractA, 90m)),
            Permissions("004002001:LCUD"), 211);

        Assert.Equal(FinanceSaveStatus.ValidationError, result.Status);
        Assert.Contains("90.00", result.Error);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Create_rejects_over_allocation()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var result = await Service(db).SaveAsync(
            Model(12001m, (ProjectA, ContractA, 12001m)),
            Permissions("004002001:LCUD"), 211);

        Assert.Equal(FinanceSaveStatus.ValidationError, result.Status);
        Assert.Contains("超过项目应收余额", result.Error);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Create_rejects_missing_financial_period()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var contractId = await db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ProjectId == FinancialProject).Select(p => p.ContractId).FirstAsync();

        var result = await Service(db).SaveAsync(
            Model(100m, (FinancialProject, contractId, 100m)),
            Permissions("004002001:LCUD"), 211);

        Assert.Equal(FinanceSaveStatus.ValidationError, result.Status);
        Assert.Contains("开始时间和结束时间", result.Error);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Edit_keeps_existing_number_and_replaces_details()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var service = Service(db);
        var created = await service.SaveAsync(
            Model(100m, (ProjectA, ContractA, 60m), (ProjectB, ContractB, 40m)),
            Permissions("004002001:LCUD"), 211);
        Assert.Equal(FinanceSaveStatus.Ok, created.Status);

        var loaded = await service.LoadAsync(created.Id);
        Assert.NotNull(loaded);
        var first = loaded!.Details.First();
        var firstNumber = (await db.FinaHasReceiveds.AsNoTracking()
            .FirstAsync(h => h.HasReceivedId == first.HasReceivedId)).HasReceivedNumber;

        loaded.Amount = 90m;
        loaded.Details = new List<CollectionSplitModel>
        {
            first with { Amount = 50m },
            new(0, ProjectA, ContractA, 40m, null, null, "新增"),
        };

        var edited = await service.SaveAsync(loaded, Permissions("004002001:LCUD"), 211);
        Assert.Equal(FinanceSaveStatus.Ok, edited.Status);

        var details = await db.FinaHasReceiveds.AsNoTracking()
            .Where(h => h.RealCollectionId == created.Id)
            .OrderBy(h => h.HasReceivedId)
            .ToListAsync();
        Assert.Equal(2, details.Count);
        Assert.Equal(firstNumber, details.First(d => d.HasReceivedId == first.HasReceivedId).HasReceivedNumber);
        Assert.All(details, d => Assert.Equal(50m + 40m, details.Sum(x => x.Amount)));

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
            Permissions("004002001:LCUD"), 211);

        var deleted = await service.DeleteAsync(created.Id, Permissions("004002001:LCUD"), 211);
        Assert.True(deleted.Success, deleted.Error);

        Assert.Null(await db.FinaRealCollections.AsNoTracking()
            .FirstOrDefaultAsync(c => c.RealCollectionId == created.Id));
        Assert.False(await db.FinaHasReceiveds.AsNoTracking()
            .AnyAsync(h => h.RealCollectionId == created.Id));

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Edit_rejects_foreign_detail_id()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var service = Service(db);
        var masterA = await service.SaveAsync(
            Model(100m, (ProjectA, ContractA, 100m)), Permissions("004002001:LCUD"), 211);
        var masterB = await service.SaveAsync(
            Model(100m, (ProjectB, ContractB, 100m)), Permissions("004002001:LCUD"), 211);

        var foreignId = await db.FinaHasReceiveds.AsNoTracking()
            .Where(h => h.RealCollectionId == masterB.Id)
            .Select(h => h.HasReceivedId)
            .FirstAsync();

        var loaded = await service.LoadAsync(masterA.Id);
        loaded!.Details = new List<CollectionSplitModel>
        {
            new(foreignId, ProjectB, ContractB, 100m, null, null, "伪造"),
        };

        var result = await service.SaveAsync(loaded, Permissions("004002001:LCUD"), 211);

        Assert.Equal(FinanceSaveStatus.ValidationError, result.Status);
        Assert.Contains("不属于当前实收单", result.Error);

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
            Permissions("004002001:L"), 211);
        Assert.Equal(FinanceSaveStatus.Denied, deniedCreate.Status);

        var created = await service.SaveAsync(
            Model(100m, (ProjectA, ContractA, 100m)),
            Permissions("004002001:LCUD"), 211);
        Assert.Equal(FinanceSaveStatus.Ok, created.Status);

        var deniedDelete = await service.DeleteAsync(created.Id, Permissions("004002001:L"), 211);
        Assert.False(deniedDelete.Success);

        await tx.RollbackAsync();
    }
}
