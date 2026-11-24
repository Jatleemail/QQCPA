using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using QQCPA.Server.Features.UC007_ProjectEdit;
using QQCPA.Server.Features.UC008_ProjectDelete;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC008_ProjectDelete;

public class ProjectDeleteServiceTests
{
    private static PermissionService Permissions(params string[] flags) =>
        PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag)), "Test")));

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

    [Fact]
    public async Task Missing_delete_permission_is_forbidden()
    {
        await using var db = TestDb.Create();
        var result = await new ProjectDeleteService(db,
                new AuditLogService(db, NullLogger<AuditLogService>.Instance))
            .DeleteAsync(60057, Permissions("003002:L"), 211);

        Assert.Equal(DeleteProjectStatus.Forbidden, result);
    }

    [Fact]
    public async Task Started_project_cannot_be_deleted()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var id = await CreateProjectAsync(db);
        var project = await db.ProjBaseInfos.FirstAsync(p => p.ProjectId == id);
        project.Status = 92;
        await db.SaveChangesAsync();

        var result = await new ProjectDeleteService(db,
                new AuditLogService(db, NullLogger<AuditLogService>.Instance))
            .DeleteAsync(id, Permissions("003002:LD"), 211);

        Assert.Equal(DeleteProjectStatus.NotDeletable, result);
        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Not_started_project_and_orphan_contract_are_deleted()
    {
        // 不能用外层事务包裹：存储过程在新的连接上执行，会被未提交事务的行锁挡住。
        await using var db = TestDb.Create();

        var id = await CreateProjectAsync(db);
        var project = await db.ProjBaseInfos.AsNoTracking().FirstAsync(p => p.ProjectId == id);
        var contractId = project.ContractId;
        var projectName = project.Name!;

        try
        {
            var result = await new ProjectDeleteService(db,
                    new AuditLogService(db, NullLogger<AuditLogService>.Instance))
                .DeleteAsync(id, Permissions("003002:LD"), 211);

            Assert.Equal(DeleteProjectStatus.Ok, result);
            Assert.False(await db.ProjBaseInfos.AsNoTracking().AnyAsync(p => p.ProjectId == id));
            Assert.False(await db.ContractBaseInfos.AsNoTracking().AnyAsync(c => c.ContractId == contractId));
        }
        finally
        {
            await db.SysUserLogs
                .Where(l => l.WorkContent == $"项目 {projectName}")
                .ExecuteDeleteAsync();
        }
    }
}
