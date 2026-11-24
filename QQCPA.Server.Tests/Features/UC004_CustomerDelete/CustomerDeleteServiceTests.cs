using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using QQCPA.Server.Features.UC004_CustomerDelete;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC004_CustomerDelete;

public class CustomerDeleteServiceTests
{
    private static PermissionService Permissions(params string[] flags) =>
        PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag)), "Test")));

    private static CustomerDeleteService Service(QQCPA.Server.Data.SageLightDbContext db) =>
        new(db, new AuditLogService(db, NullLogger<AuditLogService>.Instance));

    [Fact]
    public async Task Missing_delete_permission_is_forbidden()
    {
        await using var db = TestDb.Create();
        var result = await Service(db).DeleteAsync(4786, Permissions("002001:L"), userId: 211);

        Assert.Equal(DeleteCustomerStatus.Forbidden, result);
    }

    [Fact]
    public async Task Missing_customer_is_not_found()
    {
        await using var db = TestDb.Create();
        var result = await Service(db).DeleteAsync(int.MaxValue, Permissions("002001:LD"), userId: 211);

        Assert.Equal(DeleteCustomerStatus.NotFound, result);
    }

    [Fact]
    public async Task Customer_referenced_by_project_is_rejected()
    {
        await using var db = TestDb.Create();

        var customerId = await db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.CustomerIds != null && p.CustomerIds != "")
            .Select(p => p.CustomerIds)
            .FirstAsync();

        var firstId = int.Parse(customerId!.Split(',', StringSplitOptions.RemoveEmptyEntries)[0].Trim());

        var result = await Service(db).DeleteAsync(firstId, Permissions("002001:LD"), userId: 211);

        Assert.Equal(DeleteCustomerStatus.Referenced, result);
    }

    [Fact]
    public async Task Unreferenced_customer_and_contacts_are_deleted()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var customer = new QQCPA.Server.Data.Entities.CustOrganization
        {
            Name = $"E2E-DEL-{suffix}",
            Status = 44,
            CreateTime = DateTime.Now,
            CreateUserId = 211,
        };
        customer.CustConnectionPeople.Add(new QQCPA.Server.Data.Entities.CustConnectionPerson
        {
            Name = "待删联系人",
            CreateTime = DateTime.Now,
        });
        db.CustOrganizations.Add(customer);
        await db.SaveChangesAsync();

        var result = await Service(db).DeleteAsync(customer.CustId, Permissions("002001:LD"), userId: 211);

        Assert.Equal(DeleteCustomerStatus.Ok, result);
        Assert.False(await db.CustOrganizations.AsNoTracking().AnyAsync(c => c.CustId == customer.CustId));
        Assert.False(await db.CustConnectionPeople.AsNoTracking().AnyAsync(p => p.CustId == customer.CustId));

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Csv_member_match_is_exact()
    {
        // "12" 不应命中 "123"：用一个不存在的客户 ID 12 的变体验证匹配逻辑。
        Assert.True(CustomerDeleteService.CsvContains("1,12,123", 12));
        Assert.False(CustomerDeleteService.CsvContains("112,123", 12));
        Assert.False(CustomerDeleteService.CsvContains(null, 12));
    }
}
