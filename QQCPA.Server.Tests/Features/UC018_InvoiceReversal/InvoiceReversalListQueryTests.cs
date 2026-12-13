using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Features.UC018_InvoiceReversal;
using QQCPA.Server.Features.UC017_Invoice;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC018_InvoiceReversal;

public class InvoiceReversalListQueryTests
{
    private static PermissionService Permissions(params string[] flags)
        => PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag)), "Test")));

    private static async Task<(int ReversalId, string Title)> CreateAsync(SageLightDbContext db)
    {
        var invoice = await db.FinaInvoices.AsNoTracking().FirstAsync();
        var title = $"ZZTEST-REV-{Guid.NewGuid():N}";
        var row = new FinaInvoiceReversal
        {
            Title = title,
            OriginalInvoiceId = invoice.InvoiceId,
            ContractId = invoice.ContractId,
            Amount = 1m,
            Reason = "ZZTEST 原因",
            RedInvoiceNumber = "ZZTEST-RED",
            Status = InvoiceStatusService.Apply,
            CreateUserId = 211,
            CreateTime = DateTime.Now,
        };
        db.FinaInvoiceReversals.Add(row);
        await db.SaveChangesAsync();
        return (row.ReversalId, title);
    }

    private static async Task CleanupAsync(SageLightDbContext db, string title)
        => await db.FinaInvoiceReversals.Where(r => r.Title == title).ExecuteDeleteAsync();

    [Fact]
    public async Task Keyword_and_status_filter()
    {
        await using var db = TestDb.Create();
        var (_, title) = await CreateAsync(db);
        try
        {
            var query = new InvoiceReversalListQuery(db);

            var result = await query.ExecuteAsync(
                new InvoiceReversalListRequest(title, null, InvoiceStatusService.Apply, null, null, null, 0, 20),
                Permissions("004005:L"));

            var row = Assert.Single(result.Items, r => r.Title == title);
            Assert.Equal(InvoiceStatusService.Apply, row.Status);
        }
        finally
        {
            await CleanupAsync(db, title);
        }
    }

    [Fact]
    public async Task Contract_and_date_filter()
    {
        await using var db = TestDb.Create();
        var (_, title) = await CreateAsync(db);
        try
        {
            var contractId = await db.FinaInvoiceReversals.AsNoTracking()
                .Where(r => r.Title == title).Select(r => r.ContractId).FirstAsync();
            var query = new InvoiceReversalListQuery(db);

            var result = await query.ExecuteAsync(
                new InvoiceReversalListRequest(null, contractId, null, null,
                    DateTime.Today.AddDays(-1), DateTime.Today.AddDays(1), 0, 20),
                Permissions("004005:L"));

            Assert.Contains(result.Items, r => r.Title == title);
        }
        finally
        {
            await CleanupAsync(db, title);
        }
    }

    [Fact]
    public async Task Lookups_are_not_empty()
    {
        await using var db = TestDb.Create();
        var query = new InvoiceReversalListQuery(db);

        var lookups = await query.GetLookupsAsync();

        Assert.NotEmpty(lookups.Statuses);
        Assert.NotEmpty(lookups.Contracts);
        Assert.NotEmpty(lookups.Users);
    }

    [Fact]
    public async Task Requires_look_permission()
    {
        await using var db = TestDb.Create();
        var query = new InvoiceReversalListQuery(db);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => query.ExecuteAsync(
                new InvoiceReversalListRequest(null, null, null, null, null, null, 0, 20),
                Permissions()));
    }
}
