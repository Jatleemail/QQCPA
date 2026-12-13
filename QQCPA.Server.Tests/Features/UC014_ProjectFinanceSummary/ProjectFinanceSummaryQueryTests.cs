using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using QQCPA.Server.Features.UC014_ProjectFinanceSummary;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC014_ProjectFinanceSummary;

public class ProjectFinanceSummaryQueryTests
{
    private static PermissionService Permissions(params string[] flags)
        => PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag)), "Test")));

    private static ProjectFinanceSummaryRequest Request(
        string? keyword = null,
        IReadOnlyList<string>? annuals = null,
        int? hasCollection = null,
        int take = 20)
        => new(keyword, null, null, annuals ?? Array.Empty<string>(), null, null, null, null,
            null, null, hasCollection, null, Skip: 0, Take: take);

    [Fact]
    public async Task Totals_match_direct_sums()
    {
        await using var db = TestDb.Create();
        var query = new ProjectFinanceSummaryQuery(db);

        var totals = await query.SumAsync(Request(), Permissions("004001001:L"));

        var rec = await (from r in db.ContractReceiveables.AsNoTracking()
                         join p in db.ProjBaseInfos.AsNoTracking() on r.ProjectId equals p.ProjectId
                         select r.Amount ?? 0).SumAsync();
        var has = await (from h in db.FinaHasReceiveds.AsNoTracking()
                         join p in db.ProjBaseInfos.AsNoTracking() on h.ProjectId equals p.ProjectId
                         where h.RealCollectionId != null || (h.BalanceAmount ?? 0) > 0
                         select h.Amount ?? 0).SumAsync();
        var recBalance = await (from h in db.FinaHasReceiveds.AsNoTracking()
                                join p in db.ProjBaseInfos.AsNoTracking() on h.ProjectId equals p.ProjectId
                                where h.RealCollectionId != null || (h.BalanceAmount ?? 0) > 0
                                select h.BalanceAmount ?? 0).SumAsync();
        var payable = await (from r in db.ContractPayables.AsNoTracking()
                             join p in db.ProjBaseInfos.AsNoTracking() on r.ProjectId equals p.ProjectId
                             select r.Amount ?? 0).SumAsync();
        var hasPayable = await (from h in db.FinaHasPayables.AsNoTracking()
                                join p in db.ProjBaseInfos.AsNoTracking() on h.ProjectId equals p.ProjectId
                                where h.RealPayableId != null
                                select h.Amount ?? 0).SumAsync();
        var payBalance = await (from h in db.FinaHasPayables.AsNoTracking()
                                join p in db.ProjBaseInfos.AsNoTracking() on h.ProjectId equals p.ProjectId
                                where h.RealPayableId != null
                                select h.BalanceAmount ?? 0).SumAsync();

        Assert.Equal(rec, totals.AccountReceiveable);
        Assert.Equal(has, totals.HasAmount);
        Assert.Equal(recBalance, totals.RecivedBalanceAmount);
        Assert.Equal(payable, totals.Payable);
        Assert.Equal(hasPayable, totals.HasPayable);
        Assert.Equal(payBalance, totals.PayableBalanceAmount);
    }

    [Fact]
    public async Task Paging_returns_requested_page_and_total()
    {
        await using var db = TestDb.Create();
        var query = new ProjectFinanceSummaryQuery(db);

        var result = await query.ExecuteAsync(Request(), Permissions("004001001:L"));

        Assert.Equal(20, result.Items.Count);
        Assert.True(result.TotalCount >= 20000);
    }

    [Fact]
    public async Task Keyword_filters_by_number_or_name()
    {
        await using var db = TestDb.Create();
        var query = new ProjectFinanceSummaryQuery(db);

        var result = await query.ExecuteAsync(Request("佩尔优节能科技"), Permissions("004001001:L"));

        Assert.Contains(result.Items, r => r.ProjectId == 27339);
        Assert.All(result.Items, r =>
            Assert.Contains("佩尔优节能科技", r.Name));
    }

    [Fact]
    public async Task Annual_list_filters_multiple_years()
    {
        await using var db = TestDb.Create();
        var query = new ProjectFinanceSummaryQuery(db);

        var result = await query.ExecuteAsync(Request(annuals: new[] { "2026" }), Permissions("004001001:L"));

        Assert.NotEmpty(result.Items);
        Assert.All(result.Items, r => Assert.Equal("2026", r.Annual));
    }

    [Fact]
    public async Task Has_collection_filter_splits_rows()
    {
        await using var db = TestDb.Create();
        var query = new ProjectFinanceSummaryQuery(db);

        var with = await query.ExecuteAsync(Request(hasCollection: 1), Permissions("004001001:L"));
        var without = await query.ExecuteAsync(Request(hasCollection: 2), Permissions("004001001:L"));

        Assert.All(with.Items, r => Assert.True(r.HasAmount > 0));
        Assert.All(without.Items, r => Assert.Equal(0m, r.HasAmount));
    }

    [Fact]
    public async Task Settlement_columns_use_balance_amount()
    {
        await using var db = TestDb.Create();
        var query = new ProjectFinanceSummaryQuery(db);

        // 现网 BalanceAmount 全为 0；用“已收金额 > 0 但 BalanceAmount = 0”的项目证明
        // 收款结算列取的是 BalanceAmount，而不是 Amount。
        var projectId = await db.FinaHasReceiveds.AsNoTracking()
            .Where(h => (h.Amount ?? 0) > 0 && h.BalanceAmount == 0 && h.ProjectId != null)
            .Select(h => h.ProjectId!.Value)
            .FirstAsync();
        var name = await db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ProjectId == projectId).Select(p => p.Name).FirstAsync();

        var result = await query.ExecuteAsync(Request(name), Permissions("004001001:L"));

        var row = Assert.Single(result.Items, r => r.ProjectId == projectId);
        Assert.True(row.HasAmount > 0);
        Assert.Equal(0m, row.RecivedBalanceAmount);
    }

    [Fact]
    public async Task Set_performance_requires_modify_permission_and_writes_audit()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var audit = new AuditLogService(db, NullLogger<AuditLogService>.Instance);
        var service = new ProjectFinanceSummaryService(db, audit);

        var denied = await service.SetPerformanceAsync(53009, true, Permissions("004001001:L"), 211);
        Assert.Equal(QQCPA.Server.Features.UC012_ProjectDetail.FinanceSaveStatus.Denied, denied.Status);

        var ok = await service.SetPerformanceAsync(53009, true, Permissions("004001001:LU"), 211);
        Assert.Equal(QQCPA.Server.Features.UC012_ProjectDetail.FinanceSaveStatus.Ok, ok.Status);

        var project = await db.ProjBaseInfos.AsNoTracking().FirstAsync(p => p.ProjectId == 53009);
        Assert.True(project.IsPerformance);

        var logCount = await db.SysUserLogs.AsNoTracking()
            .CountAsync(l => l.ModuleName == "财务总表" && l.WorkType == "修改");
        Assert.True(logCount >= 1);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Query_requires_summary_permission()
    {
        await using var db = TestDb.Create();
        var query = new ProjectFinanceSummaryQuery(db);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => query.ExecuteAsync(Request(), Permissions()));
    }
}
