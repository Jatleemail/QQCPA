using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Features.UC015_Collection;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC015_Collection;

public class CollectionListQueryTests
{
    private static PermissionService Permissions(params string[] flags)
        => PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag)), "Test")));

    private static CollectionListRequest Request(
        string? keyword = null,
        string? serial = null,
        string? projectKeyword = null,
        int take = 20)
        => new(keyword, serial, null, null, null, null, projectKeyword, Skip: 0, Take: take);

    [Fact]
    public async Task Master_paging_and_keyword()
    {
        await using var db = TestDb.Create();
        var query = new CollectionListQuery(db);

        var result = await query.ExecuteMasterAsync(Request(keyword: "云中瑞翔"), Permissions("004002:L"));

        Assert.NotEmpty(result.Items);
        Assert.All(result.Items, r => Assert.Contains("云中瑞翔", r.Title));
        Assert.True(result.Items.Count <= 20);
    }

    [Fact]
    public async Task Master_serial_filter()
    {
        await using var db = TestDb.Create();
        var serial = await db.FinaRealCollections.AsNoTracking()
            .Where(c => c.SerialNumber != null && c.SerialNumber != "")
            .Select(c => c.SerialNumber)
            .FirstAsync();
        var query = new CollectionListQuery(db);

        var result = await query.ExecuteMasterAsync(Request(serial: serial), Permissions("004002:L"));

        Assert.All(result.Items, r => Assert.Contains(serial, r.SerialNumber));
    }

    [Fact]
    public async Task Details_join_master_and_project_keyword()
    {
        await using var db = TestDb.Create();
        var query = new CollectionListQuery(db);

        var result = await query.ExecuteDetailsAsync(
            Request(projectKeyword: "金乌宇航"), Permissions("004002:L"));

        Assert.NotEmpty(result.Items);
        Assert.Contains(result.Items, r => r.ProjectName.Contains("金乌宇航"));
        Assert.All(result.Items, r => Assert.True(r.RealCollectionId > 0));
    }

    [Fact]
    public async Task Sum_master_matches_filtered_rows()
    {
        await using var db = TestDb.Create();
        var query = new CollectionListQuery(db);

        var sum = await query.SumMasterAsync(Request(keyword: "云中瑞翔"), Permissions("004002:L"));
        var expected = await db.FinaRealCollections.AsNoTracking()
            .Where(c => c.Title!.Contains("云中瑞翔"))
            .Select(c => c.Amount ?? 0)
            .SumAsync();

        Assert.Equal(expected, sum);
    }

    [Fact]
    public async Task Requires_look_permission()
    {
        await using var db = TestDb.Create();
        var query = new CollectionListQuery(db);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => query.ExecuteMasterAsync(Request(), Permissions()));
    }
}
