using System.Security.Claims;
using QQCPA.Server.Features.UC002_CustomerList;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC002_CustomerList;

public class CustomerListQueryTests
{
    private static PermissionService Permissions(params string[] moduleIds) =>
        PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            moduleIds.Select(id => new Claim("perm", $"{id}:L")), "Test")));

    [Fact]
    public async Task Page_size_is_honored_and_total_count_is_real()
    {
        await using var db = TestDb.Create();
        var query = new CustomerListQuery(db);

        var page = await query.ExecuteAsync(
            new CustomerListRequest(null, null, null, Skip: 0, Take: 5),
            Permissions("002001"));

        Assert.True(page.Items.Count <= 5);
        Assert.True(page.TotalCount > 5);
    }

    [Fact]
    public async Task Keyword_filters_by_name()
    {
        await using var db = TestDb.Create();
        var query = new CustomerListQuery(db);

        var all = await query.ExecuteAsync(
            new CustomerListRequest(null, null, null, 0, 1), Permissions("002001"));
        var name = all.Items[0].Name.Trim();
        var keyword = name[..Math.Min(2, name.Length)];

        var filtered = await query.ExecuteAsync(
            new CustomerListRequest(keyword, null, null, 0, 20), Permissions("002001"));

        Assert.NotEmpty(filtered.Items);
        Assert.All(filtered.Items, row => Assert.Contains(keyword, row.Name));
    }

    [Fact]
    public async Task Missing_look_permission_throws()
    {
        await using var db = TestDb.Create();
        var query = new CustomerListQuery(db);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            query.ExecuteAsync(new CustomerListRequest(null, null, null, 0, 20), Permissions()));
    }

}
