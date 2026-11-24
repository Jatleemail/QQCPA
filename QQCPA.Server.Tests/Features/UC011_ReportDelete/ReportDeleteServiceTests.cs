using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using QQCPA.Server.Features.UC010_ReportEdit;
using QQCPA.Server.Features.UC011_ReportDelete;
using QQCPA.Server.Features.UC007_ProjectEdit;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC011_ReportDelete;

public class ReportDeleteServiceTests
{
    private static PermissionService Permissions(params string[] flags) =>
        PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag)), "Test")));

    private static async Task<int> CreateReportAsync(QQCPA.Server.Data.SageLightDbContext db)
    {
        var customerId = await db.CustOrganizations.AsNoTracking().Select(c => c.CustId).FirstAsync();
        var serviceTypeId = await db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileType == "ServiceSystem" && d.Level == 2)
            .Select(d => d.FileDictionaryId).FirstAsync();
        var referenceId = await db.SysReferenceNumbers.AsNoTracking().Select(r => r.ReferenceId).FirstAsync();
        var institutionId = await db.SysInstitutions.AsNoTracking().Select(i => i.InstitutionId).FirstAsync();

        var project = await new ProjectEditService(db, new AuditLogService(db, NullLogger<AuditLogService>.Instance))
            .SaveAsync(new ProjectEditModel
            {
                CustomerIds = customerId.ToString(),
                ServiceTypeId = serviceTypeId,
                ReferenceId = referenceId,
                InstitutionId = institutionId,
                Annual = "2099",
            }, Permissions("003002:LC"), 211);

        var report = await new ReportEditService(db, new AuditLogService(db, NullLogger<AuditLogService>.Instance))
            .SaveAsync(new ReportEditModel
            {
                ProjectId = project.ProjectId,
                ReportNum = 1,
            }, Permissions("003002002:LC"), 211);

        return report.ReportId;
    }

    [Fact]
    public async Task Missing_delete_permission_is_forbidden()
    {
        await using var db = TestDb.Create();
        var result = await new ReportDeleteService(db,
                new AuditLogService(db, NullLogger<AuditLogService>.Instance))
            .DeleteAsync(58155, Permissions("003002002:L"), 211);

        Assert.Equal(DeleteReportStatus.Forbidden, result);
    }

    [Fact]
    public async Task Report_with_sign_record_cannot_be_deleted()
    {
        await using var db = TestDb.Create();

        var reportId = await (from s in db.ProjSignReports.AsNoTracking()
                              join r in db.ProjReportInfos.AsNoTracking() on s.ReportId equals r.ReportId
                              join p in db.ProjBaseInfos.AsNoTracking() on r.ProjectId equals p.ProjectId
                              where p.Status == 90 || p.Status == 94
                              select s.ReportId).FirstAsync();

        var result = await new ReportDeleteService(db,
                new AuditLogService(db, NullLogger<AuditLogService>.Instance))
            .DeleteAsync(reportId, Permissions("003002002:LD"), 211);

        Assert.Equal(DeleteReportStatus.HasSignRecords, result);
    }

    [Fact]
    public async Task New_report_without_sign_records_is_deleted()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var reportId = await CreateReportAsync(db);

        var result = await new ReportDeleteService(db,
                new AuditLogService(db, NullLogger<AuditLogService>.Instance))
            .DeleteAsync(reportId, Permissions("003002002:LD"), 211);

        Assert.Equal(DeleteReportStatus.Ok, result);
        Assert.False(await db.ProjReportInfos.AsNoTracking().AnyAsync(r => r.ReportId == reportId));

        await tx.RollbackAsync();
    }
}
