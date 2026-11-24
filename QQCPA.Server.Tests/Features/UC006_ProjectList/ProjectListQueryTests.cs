using System.Security.Claims;
using QQCPA.Server.Features.UC006_ProjectList;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC006_ProjectList;

public class ProjectListQueryTests
{
    private static PermissionService Permissions(params string[] flags) =>
        PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag)), "Test")));

    [Fact]
    public async Task Page_is_small_and_total_is_large()
    {
        await using var db = TestDb.Create();
        var page = await new ProjectListQuery(db).ExecuteAsync(
            new ProjectListRequest(null, null, null, null, null, null, null, null, null, null, 0, 5),
            Permissions("003002:L"));

        Assert.True(page.Items.Count <= 5);
        Assert.True(page.TotalCount > 1000);
    }

    [Fact]
    public async Task Not_started_filter_matches_legacy_zero_and_90()
    {
        await using var db = TestDb.Create();
        var page = await new ProjectListQuery(db).ExecuteAsync(
            new ProjectListRequest(null, null, null, null, null, 90, null, null, null, null, 0, 100),
            Permissions("003002:L"));

        Assert.All(page.Items, row => Assert.Equal("未启动", row.StatusText));
    }

    [Fact]
    public async Task Missing_look_permission_throws()
    {
        await using var db = TestDb.Create();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            new ProjectListQuery(db).ExecuteAsync(
                new ProjectListRequest(null, null, null, null, null, null, null, null, null, null, 0, 5),
                Permissions()));
    }
}
