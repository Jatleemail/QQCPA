using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using QQCPA.Server.Features.UC007_ProjectEdit;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC007_ProjectEdit;

public class ProjectEditServiceTests
{
    private static PermissionService Permissions(params string[] flags) =>
        PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag)), "Test")));

    private static ProjectEditService Service(QQCPA.Server.Data.SageLightDbContext db) =>
        new(db, new AuditLogService(db, NullLogger<AuditLogService>.Instance));

    private static async Task<(int CustomerId, int ServiceTypeId, short ReferenceId, byte InstitutionId)>
        PickLookupsAsync(QQCPA.Server.Data.SageLightDbContext db)
    {
        var customerId = await db.CustOrganizations.AsNoTracking().Select(c => c.CustId).FirstAsync();
        var serviceTypeId = await db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileType == "ServiceSystem" && d.Level == 2)
            .Select(d => d.FileDictionaryId).FirstAsync();
        var referenceId = await db.SysReferenceNumbers.AsNoTracking().Select(r => r.ReferenceId).FirstAsync();
        var institutionId = await db.SysInstitutions.AsNoTracking().Select(i => i.InstitutionId).FirstAsync();
        return (customerId, serviceTypeId, referenceId, institutionId);
    }

    private static ProjectEditModel NewModel(int customerId, int serviceTypeId, short referenceId, byte institutionId) => new()
    {
        CustomerIds = customerId.ToString(),
        ServiceTypeId = serviceTypeId,
        ReferenceId = referenceId,
        InstitutionId = institutionId,
        Annual = "2099",
        PmUserId = null,
        WorkMethod = null,
    };

    [Fact]
    public async Task New_project_requires_create_permission()
    {
        await using var db = TestDb.Create();
        var (customerId, serviceTypeId, referenceId, institutionId) = await PickLookupsAsync(db);

        var result = await Service(db).SaveAsync(
            NewModel(customerId, serviceTypeId, referenceId, institutionId),
            Permissions("003002:L"), 211);

        Assert.Equal(SaveProjectStatus.Forbidden, result.Status);
    }

    [Fact]
    public async Task Customers_and_annual_are_required()
    {
        await using var db = TestDb.Create();
        var (_, serviceTypeId, referenceId, institutionId) = await PickLookupsAsync(db);

        var noCustomer = NewModel(0, serviceTypeId, referenceId, institutionId);
        Assert.Equal(SaveProjectStatus.CustomersRequired,
            (await Service(db).SaveAsync(noCustomer, Permissions("003002:LC"), 211)).Status);

        var noAnnual = NewModel(1, serviceTypeId, referenceId, institutionId);
        noAnnual.Annual = " ";
        Assert.Equal(SaveProjectStatus.AnnualRequired,
            (await Service(db).SaveAsync(noAnnual, Permissions("003002:LC"), 211)).Status);
    }

    [Fact]
    public async Task New_project_is_not_started_with_creator_auto_contract_and_name()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var (customerId, serviceTypeId, referenceId, institutionId) = await PickLookupsAsync(db);
        var result = await Service(db).SaveAsync(
            NewModel(customerId, serviceTypeId, referenceId, institutionId),
            Permissions("003002:LC"), 211);

        Assert.Equal(SaveProjectStatus.Ok, result.Status);

        var project = await db.ProjBaseInfos.AsNoTracking().FirstAsync(p => p.ProjectId == result.ProjectId);
        Assert.Equal((short)90, project.Status);
        Assert.Equal(211, project.CreateUserId);
        Assert.NotNull(project.BeginTime);
        Assert.False(string.IsNullOrWhiteSpace(project.TransationGuid));
        Assert.Null(project.ProjectNumber);
        Assert.False(string.IsNullOrWhiteSpace(project.Name));

        var contract = await db.ContractBaseInfos.AsNoTracking()
            .FirstOrDefaultAsync(c => c.ContractId == project.ContractId);
        Assert.NotNull(contract);
        Assert.True(contract!.IsAutoCreated);
        Assert.Equal((short)206, contract.Status);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Duplicate_project_is_rejected()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var (customerId, serviceTypeId, referenceId, institutionId) = await PickLookupsAsync(db);
        var model = NewModel(customerId, serviceTypeId, referenceId, institutionId);

        var first = await Service(db).SaveAsync(model, Permissions("003002:LC"), 211);
        Assert.Equal(SaveProjectStatus.Ok, first.Status);

        var second = await Service(db).SaveAsync(model, Permissions("003002:LC"), 211);
        Assert.Equal(SaveProjectStatus.Duplicate, second.Status);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Business_role_cannot_use_foreign_customer()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        // 找一个业务人员角色用户与一个不属于他的客户。
        var businessUserId = await db.SysUserRoles.AsNoTracking()
            .Where(ur => ur.RoleId == 45).Select(ur => ur.UserId).FirstAsync();

        var foreignCustomer = await db.CustOrganizations.AsNoTracking()
            .Where(c => c.CreateUserId != businessUserId)
            .Where(c => c.Sales == null || !("," + c.Sales + ",").Contains("," + businessUserId + ","))
            .FirstAsync();

        var (_, serviceTypeId, referenceId, institutionId) = await PickLookupsAsync(db);
        var model = NewModel(foreignCustomer.CustId, serviceTypeId, referenceId, institutionId);

        var result = await Service(db).SaveAsync(model, Permissions("003002:LC"), businessUserId);
        Assert.Equal(SaveProjectStatus.OwnershipDenied, result.Status);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Editing_project_keeps_each_reports_own_sub_service_name()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var (customerId, serviceTypeId, referenceId, institutionId) = await PickLookupsAsync(db);
        var created = await Service(db).SaveAsync(
            NewModel(customerId, serviceTypeId, referenceId, institutionId),
            Permissions("003002:LC"), 211);
        Assert.Equal(SaveProjectStatus.Ok, created.Status);

        var child = await db.SysFileDictionaries.AsNoTracking()
            .FirstOrDefaultAsync(d => d.ParentId == serviceTypeId);
        Assert.NotNull(child);

        var auth = new QQCPA.Server.Services.Auth.AuditLogService(
            db, NullLogger<QQCPA.Server.Services.Auth.AuditLogService>.Instance);
        var reportService = new QQCPA.Server.Features.UC010_ReportEdit.ReportEditService(db, auth);

        var reportResult = await reportService.SaveAsync(new QQCPA.Server.Features.UC010_ReportEdit.ReportEditModel
        {
            ProjectId = created.ProjectId,
            SunServiceTypeId = child!.FileDictionaryId,
            ReportNum = 1,
        }, Permissions("003002002:LC"), 211);
        Assert.Equal(QQCPA.Server.Features.UC010_ReportEdit.SaveReportStatus.Ok, reportResult.Status);

        var before = await db.ProjReportInfos.AsNoTracking()
            .FirstAsync(r => r.ReportId == reportResult.ReportId);

        var model = await Service(db).LoadAsync(created.ProjectId);
        Assert.NotNull(model);
        var saved = await Service(db).SaveAsync(model!, Permissions("003002:LCU"), 211);
        Assert.Equal(SaveProjectStatus.Ok, saved.Status);

        var after = await db.ProjReportInfos.AsNoTracking()
            .FirstAsync(r => r.ReportId == reportResult.ReportId);

        Assert.Equal(before.ReportName, after.ReportName);
        Assert.Contains(child.Name!, after.ReportName);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Edit_locks_master_fields_for_non_change_user_when_started()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var (customerId, serviceTypeId, referenceId, institutionId) = await PickLookupsAsync(db);
        var created = await Service(db).SaveAsync(
            NewModel(customerId, serviceTypeId, referenceId, institutionId),
            Permissions("003002:LC"), 211);
        Assert.Equal(SaveProjectStatus.Ok, created.Status);

        var project = await db.ProjBaseInfos.FirstAsync(p => p.ProjectId == created.ProjectId);
        project.Status = 92;
        await db.SaveChangesAsync();

        var model = await Service(db).LoadAsync(created.ProjectId);
        Assert.NotNull(model);
        model!.Annual = "2098";
        model.InstitutionId = institutionId;

        var result = await Service(db).SaveAsync(model, Permissions("003002:LCU"), 211);
        Assert.Equal(SaveProjectStatus.Ok, result.Status);

        var reloaded = await db.ProjBaseInfos.AsNoTracking().FirstAsync(p => p.ProjectId == created.ProjectId);
        Assert.Equal("2099", reloaded.Annual);
        Assert.Equal(211, reloaded.CreateUserId);

        await tx.RollbackAsync();
    }
}
