using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using QQCPA.Server.Features.UC003_CustomerEdit;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC003_CustomerEdit;

public class CustomerEditServiceTests
{
    private static PermissionService Permissions(params string[] moduleFlags) =>
        PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            moduleFlags.Select(flag => new Claim("perm", flag)), "Test")));

    private static CustomerEditService Service(QQCPA.Server.Data.SageLightDbContext db) =>
        new(db, new AuditLogService(db, NullLogger<AuditLogService>.Instance));

    private static CustomerEditModel NewCustomer(string name) => new()
    {
        Name = name,
        CustomerType = null,
        Contacts = new List<ContactEditModel>
        {
            new() { Name = "联系人A", Cellphone = "13800000000" },
        },
    };

    [Fact]
    public async Task New_customer_requires_create_permission()
    {
        await using var db = TestDb.Create();
        var result = await Service(db).SaveAsync(
            NewCustomer("E2E-PERM"), Permissions("002001:L"), userId: 211);

        Assert.Equal(SaveCustomerStatus.Forbidden, result.Status);
    }

    [Fact]
    public async Task Blank_name_is_rejected()
    {
        await using var db = TestDb.Create();
        var result = await Service(db).SaveAsync(
            NewCustomer("   "), Permissions("002001:LC"), userId: 211);

        Assert.Equal(SaveCustomerStatus.NameRequired, result.Status);
    }

    [Fact]
    public async Task Name_over_100_characters_is_rejected()
    {
        await using var db = TestDb.Create();
        var result = await Service(db).SaveAsync(
            NewCustomer(new string('名', 101)), Permissions("002001:LC"), 211);

        Assert.Equal(SaveCustomerStatus.NameTooLong, result.Status);
    }

    [Fact]
    public async Task Blank_contact_name_is_rejected()
    {
        await using var db = TestDb.Create();
        var model = NewCustomer("E2E-CONTACT");
        model.Contacts[0].Name = " ";

        var result = await Service(db).SaveAsync(model, Permissions("002001:LC"), userId: 211);

        Assert.Equal(SaveCustomerStatus.ContactNameRequired, result.Status);
    }

    [Fact]
    public async Task Duplicate_name_is_rejected()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var name = $"E2E-DUP-{suffix}";

        var first = await Service(db).SaveAsync(
            NewCustomer(name), Permissions("002001:LC"), userId: 211);
        Assert.Equal(SaveCustomerStatus.Ok, first.Status);

        var second = await Service(db).SaveAsync(
            NewCustomer(name), Permissions("002001:LC"), userId: 211);
        Assert.Equal(SaveCustomerStatus.DuplicateName, second.Status);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task New_customer_is_active_with_contacts()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var name = $"E2E-NEW-{suffix}";

        var result = await Service(db).SaveAsync(
            NewCustomer(name), Permissions("002001:LC"), userId: 211);

        Assert.Equal(SaveCustomerStatus.Ok, result.Status);

        var saved = await db.CustOrganizations.AsNoTracking().FirstAsync(c => c.CustId == result.CustId);
        Assert.Equal((short)44, saved.Status);
        Assert.Equal(211, saved.CreateUserId);

        var contacts = await db.CustConnectionPeople.AsNoTracking()
            .Where(p => p.CustId == result.CustId).ToListAsync();
        Assert.Single(contacts);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Edit_updates_fields_and_syncs_contacts()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var created = await Service(db).SaveAsync(
            NewCustomer($"E2E-EDIT-{suffix}"), Permissions("002001:LC"), userId: 211);
        Assert.Equal(SaveCustomerStatus.Ok, created.Status);

        var loaded = await Service(db).LoadAsync(created.CustId);
        Assert.NotNull(loaded);

        loaded!.Name = $"E2E-EDIT-{suffix}-改";
        loaded.Address = "新地址";
        loaded.Contacts[0].Cellphone = "13900000000";
        loaded.Contacts.Add(new ContactEditModel { Name = "联系人B" });

        var saved = await Service(db).SaveAsync(loaded, Permissions("002001:LU"), userId: 211);
        Assert.Equal(SaveCustomerStatus.Ok, saved.Status);

        var customer = await db.CustOrganizations.AsNoTracking().FirstAsync(c => c.CustId == created.CustId);
        Assert.Equal($"E2E-EDIT-{suffix}-改", customer.Name);
        Assert.Equal("新地址", customer.Address);

        var contacts = await db.CustConnectionPeople.AsNoTracking()
            .Where(p => p.CustId == created.CustId).ToListAsync();
        Assert.Equal(2, contacts.Count);
        Assert.Contains(contacts, c => c.Cellphone == "13900000000");

        await tx.RollbackAsync();
    }
}
