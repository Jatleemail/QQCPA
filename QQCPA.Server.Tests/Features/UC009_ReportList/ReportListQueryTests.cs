using System.Security.Claims;
using QQCPA.Server.Features.UC009_ReportList;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC009_ReportList;

public class ReportListQueryTests
{
    private static PermissionService Permissions(params string[] flags) =>
        PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag)), "Test")));

    [Fact]
    public async Task Page_is_bounded_and_total_is_large()
    {
        await using var db = TestDb.Create();
        var page = await new ReportListQuery(db).ExecuteAsync(
            new ReportListRequest(null, 0, 5), Permissions("003007:L"));

        Assert.True(page.Items.Count <= 5);
        Assert.True(page.TotalCount > 1000);
        Assert.All(page.Items, row => Assert.False(string.IsNullOrWhiteSpace(row.ReportName)));
    }

    [Fact]
    public async Task Keyword_filters_report_name()
    {
        await using var db = TestDb.Create();
        var all = await new ReportListQuery(db).ExecuteAsync(
            new ReportListRequest(null, 0, 1), Permissions("003007:L"));
        var name = all.Items[0].ReportName.Trim();
        var keyword = name[..Math.Min(2, name.Length)];

        var filtered = await new ReportListQuery(db).ExecuteAsync(
            new ReportListRequest(keyword, 0, 20), Permissions("003007:L"));

        Assert.NotEmpty(filtered.Items);
        Assert.All(filtered.Items, row =>
            Assert.True(row.ReportName.Contains(keyword)
                        || row.ProjectName.Contains(keyword)
                        || row.SunReportNumber.Contains(keyword)
                        || row.PreventMark.Contains(keyword)
                        || row.ProjectNumber.Contains(keyword)));
    }

    [Fact]
    public async Task Missing_look_permission_throws()
    {
        await using var db = TestDb.Create();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            new ReportListQuery(db).ExecuteAsync(new ReportListRequest(null, 0, 5), Permissions()));
    }
}
