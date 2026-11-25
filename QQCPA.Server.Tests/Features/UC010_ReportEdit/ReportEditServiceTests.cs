using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using QQCPA.Server.Features.UC007_ProjectEdit;
using QQCPA.Server.Features.UC010_ReportEdit;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC010_ReportEdit;

public class ReportEditServiceTests
{
    private static PermissionService Permissions(params string[] flags) =>
        PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag)), "Test")));

    private static PermissionService ChangeRolePermissions(params string[] flags) =>
        PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag))
                .Append(new Claim("role", "5")), "Test")));

    private static ReportEditService Service(QQCPA.Server.Data.SageLightDbContext db) =>
        new(db, new AuditLogService(db, NullLogger<AuditLogService>.Instance));

    private static async Task<int> CreateProjectAsync(QQCPA.Server.Data.SageLightDbContext db)
    {
        var customerId = await db.CustOrganizations.AsNoTracking().Select(c => c.CustId).FirstAsync();
        var serviceTypeId = await db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileType == "ServiceSystem" && d.Level == 2)
            .Select(d => d.FileDictionaryId).FirstAsync();
        var referenceId = await db.SysReferenceNumbers.AsNoTracking().Select(r => r.ReferenceId).FirstAsync();
        var institutionId = await db.SysInstitutions.AsNoTracking().Select(i => i.InstitutionId).FirstAsync();

        var edit = new ProjectEditService(db, new AuditLogService(db, NullLogger<AuditLogService>.Instance));
        var result = await edit.SaveAsync(new ProjectEditModel
        {
            CustomerIds = customerId.ToString(),
            ServiceTypeId = serviceTypeId,
            ReferenceId = referenceId,
            InstitutionId = institutionId,
            Annual = "2099",
        }, Permissions("003002:LC"), 211);

        Assert.Equal(SaveProjectStatus.Ok, result.Status);
        return result.ProjectId;
    }

    private static ReportEditModel NewReport(int projectId) => new()
    {
        ProjectId = projectId,
        ReportNum = 1,
        SunReportNumber = "E2E-子编号",
    };

    [Fact]
    public async Task New_report_requires_create_permission()
    {
        await using var db = TestDb.Create();
        var result = await Service(db).SaveAsync(
            NewReport(60057), Permissions("003002002:L"), 211);

        Assert.Equal(SaveReportStatus.Forbidden, result.Status);
    }

    [Fact]
    public async Task New_report_is_not_started_named_and_numbered()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var projectId = await CreateProjectAsync(db);
        var result = await Service(db).SaveAsync(
            NewReport(projectId), Permissions("003002002:LC"), 211);
        Assert.Equal(SaveReportStatus.Ok, result.Status);

        var report = await db.ProjReportInfos.AsNoTracking().FirstAsync(r => r.ReportId == result.ReportId);
        Assert.Equal((short)90, report.Status);
        Assert.False(string.IsNullOrWhiteSpace(report.ReportName));
        Assert.NotNull(report.ReportNumber);
        Assert.EndsWith("0001", report.ReportNumber);
        Assert.NotNull(report.TransationGuid);

        var second = await Service(db).SaveAsync(
            NewReport(projectId), Permissions("003002002:LC"), 211);
        var secondReport = await db.ProjReportInfos.AsNoTracking().FirstAsync(r => r.ReportId == second.ReportId);
        Assert.EndsWith("0002", secondReport.ReportNumber);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Padded_project_name_still_gets_sequential_numbers()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var serviceTypeId = await db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileType == "ServiceSystem" && d.Level == 2)
            .Select(d => d.FileDictionaryId).FirstAsync();
        var referenceId = await db.SysReferenceNumbers.AsNoTracking()
            .Select(r => r.ReferenceId).FirstAsync();
        var institutionId = await db.SysInstitutions.AsNoTracking()
            .Select(i => i.InstitutionId).FirstAsync();

        var project = new QQCPA.Server.Data.Entities.ProjBaseInfo
        {
            Name = $"E2E-PAD-{suffix} ",
            Status = 90,
            Annual = "2099",
            ServiceTypeId = serviceTypeId,
            ReferenceId = referenceId,
            InstitutionId = institutionId,
            TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant(),
            CreateTime = DateTime.Now,
            BeginTime = DateTime.Now,
        };
        db.ProjBaseInfos.Add(project);
        await db.SaveChangesAsync();

        var first = await Service(db).SaveAsync(
            new ReportEditModel { ProjectId = project.ProjectId, ReportNum = 1 },
            Permissions("003002002:LC"), 211);
        var second = await Service(db).SaveAsync(
            new ReportEditModel { ProjectId = project.ProjectId, ReportNum = 1 },
            Permissions("003002002:LC"), 211);

        Assert.Equal(SaveReportStatus.Ok, first.Status);
        Assert.Equal(SaveReportStatus.Ok, second.Status);

        var numbers = await db.ProjReportInfos.AsNoTracking()
            .Where(r => r.ProjectId == project.ProjectId)
            .Select(r => r.ReportNumber)
            .ToListAsync();

        Assert.Contains(numbers, n => n!.EndsWith("0001"));
        Assert.Contains(numbers, n => n!.EndsWith("0002"));

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Negative_report_count_is_rejected()
    {
        await using var db = TestDb.Create();
        var model = NewReport(60057);
        model.ReportNum = -1;

        var result = await Service(db).SaveAsync(model, Permissions("003002002:LC"), 211);

        Assert.Equal(SaveReportStatus.InvalidInput, result.Status);
    }

    [Fact]
    public async Task Finished_project_denies_report_crud()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var projectId = await CreateProjectAsync(db);
        var project = await db.ProjBaseInfos.FirstAsync(p => p.ProjectId == projectId);
        project.Status = 95;
        await db.SaveChangesAsync();

        var result = await Service(db).SaveAsync(
            NewReport(projectId), Permissions("003002002:LC"), 211);

        Assert.Equal(SaveReportStatus.StatusDenied, result.Status);
        await tx.RollbackAsync();
    }

    [Fact]
    public async Task In_progress_project_requires_handler_or_change_role()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var projectId = await CreateProjectAsync(db);
        var project = await db.ProjBaseInfos.FirstAsync(p => p.ProjectId == projectId);
        project.Status = 92;
        await db.SaveChangesAsync();

        var denied = await Service(db).SaveAsync(
            NewReport(projectId), Permissions("003002002:LC"), 211);
        Assert.Equal(SaveReportStatus.StatusDenied, denied.Status);

        var allowed = await Service(db).SaveAsync(
            NewReport(projectId), ChangeRolePermissions("003002002:LC"), 211);
        Assert.Equal(SaveReportStatus.Ok, allowed.Status);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Complete_project_locks_all_but_receipt_fields()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var projectId = await CreateProjectAsync(db);
        var created = await Service(db).SaveAsync(
            NewReport(projectId), Permissions("003002002:LC"), 211);
        Assert.Equal(SaveReportStatus.Ok, created.Status);

        var project = await db.ProjBaseInfos.FirstAsync(p => p.ProjectId == projectId);
        project.Status = 94;
        await db.SaveChangesAsync();

        var model = await Service(db).LoadAsync(created.ReportId);
        Assert.NotNull(model);
        model!.TakenPerson = "领取人甲";
        model.ReportNum = 99;

        var result = await Service(db).SaveAsync(model, Permissions("003002002:LU"), 211);
        Assert.Equal(SaveReportStatus.Ok, result.Status);

        var report = await db.ProjReportInfos.AsNoTracking().FirstAsync(r => r.ReportId == created.ReportId);
        Assert.Equal("领取人甲", report.TakenPerson);
        Assert.NotEqual(99, report.ReportNum);

        await tx.RollbackAsync();
    }
}
