using System.Security.Claims;
using QQCPA.Server.Features.UC017_Invoice;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC017_Invoice;

public class InvoiceListQueryTests
{
    private static PermissionService Permissions(params string[] flags)
        => PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag)), "Test")));

    private static InvoiceListRequest Request(
        string? keyword = null,
        short? status = null,
        DateTime? dateFrom = null,
        int take = 20)
        => new(keyword, null, null, null, status, null, dateFrom, null, Skip: 0, Take: take);

    [Fact]
    public async Task Status_dictionary_has_expected_values()
    {
        await using var db = TestDb.Create();

        var statuses = InvoiceStatusService.Load(db);

        Assert.Contains(statuses, s => s.DictionaryId == InvoiceStatusService.Apply);
        Assert.Contains(statuses, s => s.DictionaryId == InvoiceStatusService.Completed);
        Assert.Contains(statuses, s => s.DictionaryId == InvoiceStatusService.Reversed);
    }

    [Fact]
    public async Task Keyword_filters_by_invoice_title()
    {
        await using var db = TestDb.Create();
        var query = new InvoiceListQuery(db);

        var result = await query.ExecuteAsync(Request(keyword: "审计费"), Permissions("004003:L"));

        Assert.NotEmpty(result.Items);
        Assert.All(result.Items, r => Assert.Contains("审计费", r.Title));
    }

    [Fact]
    public async Task Status_filter_and_date_filter()
    {
        await using var db = TestDb.Create();
        var query = new InvoiceListQuery(db);

        var result = await query.ExecuteAsync(
            Request(status: InvoiceStatusService.Completed,
                dateFrom: new DateTime(2026, 12, 1)),
            Permissions("004003:L"));

        Assert.NotEmpty(result.Items);
        Assert.All(result.Items, r => Assert.Equal(InvoiceStatusService.Completed, r.Status));
        Assert.All(result.Items, r => Assert.True(r.InvoiceDate >= new DateTime(2026, 12, 1) || r.InvoiceDate is null));
    }

    [Fact]
    public async Task Paging_returns_20()
    {
        await using var db = TestDb.Create();
        var query = new InvoiceListQuery(db);

        var result = await query.ExecuteAsync(Request(), Permissions("004003:L"));

        Assert.Equal(20, result.Items.Count);
        Assert.True(result.TotalCount > 100);
    }

    [Fact]
    public async Task Lookups_are_not_empty()
    {
        await using var db = TestDb.Create();
        var query = new InvoiceListQuery(db);

        var lookups = await query.GetLookupsAsync();

        Assert.NotEmpty(lookups.Statuses);
        Assert.NotEmpty(lookups.Contracts);
        Assert.NotEmpty(lookups.Customers);
    }

    [Fact]
    public async Task Requires_look_permission()
    {
        await using var db = TestDb.Create();
        var query = new InvoiceListQuery(db);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => query.ExecuteAsync(Request(), Permissions()));
    }
}
