using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using QQCPA.Server.Features.UC005_Channel;
using QQCPA.Server.Services;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC005_Channel;

public class ChannelServiceTests
{
    private static PermissionService Permissions(params string[] flags) =>
        PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag)), "Test")));

    private static ChannelService Service(QQCPA.Server.Data.SageLightDbContext db) =>
        new(db, new AuditLogService(db, NullLogger<AuditLogService>.Instance));

    [Fact]
    public async Task List_returns_paged_rows()
    {
        await using var db = TestDb.Create();
        var page = await Service(db).GetListAsync(
            new ChannelListRequest(null, null, null, null, 0, 20), Permissions("002004:L"));

        Assert.True(page.Items.Count <= 20);
        Assert.True(page.TotalCount > 0);
    }

    [Fact]
    public async Task Duplicate_name_is_rejected()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var name = $"E2E-CH-{suffix}";

        var first = await Service(db).SaveAsync(
            new ChannelEditModel { Name = name }, Permissions("002004:LC"), 211);
        Assert.Equal(SaveChannelStatus.Ok, first.Status);

        var second = await Service(db).SaveAsync(
            new ChannelEditModel { Name = name }, Permissions("002004:LC"), 211);
        Assert.Equal(SaveChannelStatus.DuplicateName, second.Status);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Delete_is_rejected_when_referenced_by_customer_or_project_or_contract()
    {
        await using var db = TestDb.Create();

        var customerChannel = await db.CustOrganizations.AsNoTracking()
            .Where(c => c.Channel != null)
            .Select(c => c.Channel!.Value)
            .FirstAsync();
        Assert.Equal(DeleteChannelStatus.Referenced,
            await Service(db).DeleteAsync(customerChannel, Permissions("002004:LD"), 211));

        var projectChannel = await db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ChannelId != null)
            .Select(p => p.ChannelId!.Value)
            .FirstAsync();
        Assert.Equal(DeleteChannelStatus.Referenced,
            await Service(db).DeleteAsync(projectChannel, Permissions("002004:LD"), 211));

        var contractChannel = await db.ContractBaseInfos.AsNoTracking()
            .Where(c => c.ChannelId != null)
            .Select(c => c.ChannelId!.Value)
            .FirstAsync();
        Assert.Equal(DeleteChannelStatus.Referenced,
            await Service(db).DeleteAsync(contractChannel, Permissions("002004:LD"), 211));
    }

    [Fact]
    public async Task Unreferenced_channel_is_deleted()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var created = await Service(db).SaveAsync(
            new ChannelEditModel { Name = $"E2E-CHDEL-{suffix}" }, Permissions("002004:LC"), 211);
        Assert.Equal(SaveChannelStatus.Ok, created.Status);

        Assert.Equal(DeleteChannelStatus.Ok,
            await Service(db).DeleteAsync(created.ChannelId, Permissions("002004:LD"), 211));
        Assert.False(await db.CustChannels.AsNoTracking().AnyAsync(c => c.ChannelId == created.ChannelId));

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Name_over_50_characters_is_rejected()
    {
        await using var db = TestDb.Create();
        var result = await Service(db).SaveAsync(
            new ChannelEditModel { Name = new string('渠', 51) },
            Permissions("002004:LC"), 211);

        Assert.Equal(SaveChannelStatus.NameTooLong, result.Status);
    }

    [Fact]
    public async Task Missing_create_permission_is_forbidden()
    {
        await using var db = TestDb.Create();
        var result = await Service(db).SaveAsync(
            new ChannelEditModel { Name = "E2E-PERM" }, Permissions("002004:L"), 211);

        Assert.Equal(SaveChannelStatus.Forbidden, result.Status);
    }
}
