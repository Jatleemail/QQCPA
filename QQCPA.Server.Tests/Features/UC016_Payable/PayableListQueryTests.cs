using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Features.UC016_Payable;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC016_Payable;

public class PayableListQueryTests
{
    private static PermissionService Permissions(params string[] flags)
        => PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag)), "Test")));

    private static PayableListRequest Request(
        string? keyword = null,
        string? serial = null,
        string? projectKeyword = null,
        int take = 20)
        => new(keyword, serial, null, null, null, null, projectKeyword, Skip: 0, Take: take);

    [Fact]
    public async Task Master_paging_and_keyword()
    {
        await using var db = TestDb.Create();
        var query = new PayableListQuery(db);

        var result = await query.ExecuteMasterAsync(Request(keyword: "付款-旺众顺通"), Permissions("004004:L"));

        Assert.NotEmpty(result.Items);
        Assert.All(result.Items, r => Assert.Contains("付款-旺众顺通", r.Title));
        Assert.True(result.Items.Count <= 20);
    }

    [Fact]
    public async Task Master_serial_filter()
    {
        await using var db = TestDb.Create();
        var serial = await db.FinaRealPayables.AsNoTracking()
            .Where(p => p.SerialNumber != null && p.SerialNumber != "")
            .Select(p => p.SerialNumber)
            .FirstAsync();
        var query = new PayableListQuery(db);

        var result = await query.ExecuteMasterAsync(Request(serial: serial), Permissions("004004:L"));

        Assert.All(result.Items, r => Assert.Contains(serial, r.SerialNumber));
    }

    [Fact]
    public async Task Details_join_master_and_project_keyword()
    {
        await using var db = TestDb.Create();
        var query = new PayableListQuery(db);

        var result = await query.ExecuteDetailsAsync(
            Request(projectKeyword: "旺众顺通"), Permissions("004004:L"));

        Assert.NotEmpty(result.Items);
        Assert.Contains(result.Items, r => r.ProjectName.Contains("旺众顺通"));
        Assert.All(result.Items, r => Assert.True(r.RealPayableId > 0));
    }

    [Fact]
    public async Task Sum_master_matches_filtered_rows()
    {
        await using var db = TestDb.Create();
        var query = new PayableListQuery(db);

        var sum = await query.SumMasterAsync(Request(keyword: "付款-旺众顺通"), Permissions("004004:L"));
        var expected = await db.FinaRealPayables.AsNoTracking()
            .Where(p => p.Title!.Contains("付款-旺众顺通"))
            .Select(p => p.Amount ?? 0)
            .SumAsync();

        Assert.Equal(expected, sum);
    }

    [Fact]
    public async Task Requires_look_permission()
    {
        await using var db = TestDb.Create();
        var query = new PayableListQuery(db);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => query.ExecuteMasterAsync(Request(), Permissions()));
    }
}
