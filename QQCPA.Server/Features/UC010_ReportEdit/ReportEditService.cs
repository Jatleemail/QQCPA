using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Services;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC010_ReportEdit;

public sealed class ReportEditModel
{
    public int ReportId { get; set; }
    public int ProjectId { get; set; }
    public string? ProjectName { get; set; }
    public short Status { get; set; }
    public string? ReportName { get; set; }
    public string? ReportNumber { get; set; }
    public string? SunReportNumber { get; set; }
    public int? SunServiceTypeId { get; set; }
    public int? ServiceCampanyId { get; set; }
    public int? ReportNum { get; set; }
    public int? ReportType { get; set; }
    public string? PreventMark { get; set; }
    public string? AccountantLeader { get; set; }
    public string? TakenPerson { get; set; }
    public int? TakenType { get; set; }
    public DateTime? BeginTime { get; set; }
    public DateTime? EndTime { get; set; }
    public DateTime? ReportTime { get; set; }
}

public sealed record ReportLookups(
    IReadOnlyList<LookupItem> Users,
    IReadOnlyList<LookupItem> ReportTypes,
    IReadOnlyList<LookupItem> TakenTypes,
    IReadOnlyList<LookupItem> ServiceCompanies);

public sealed record ProjectBrief(int ProjectId, string Name, short Status, int? SubServiceTypeId, int ServiceTypeId);

public enum SaveReportStatus
{
    Ok,
    Forbidden,
    ProjectRequired,
    ProjectNotFound,
    ReportNotFound,
    StatusDenied,
}

public sealed record SaveReportResult(SaveReportStatus Status, int ReportId = 0);

/// <summary>
/// UC-010 报告新建/编辑：自动名称、全局唯一编号（前缀 + 四位序号，生成后不可变）、
/// 状态门（90/92/93/94；92/93 需当前项目处理人或项目变更角色）、
/// 已完成态仅领取人/领取方式/防伪编号可改；不创建文件夹、不发通知。
/// </summary>
public sealed class ReportEditService
{
    private readonly SageLightDbContext _db;
    private readonly AuditLogService _audit;

    public ReportEditService(SageLightDbContext db, AuditLogService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<ReportLookups> GetLookupsAsync()
    {
        var users = await _db.SysUsers.AsNoTracking()
            .Where(u => u.Status != 29).OrderBy(u => u.Name)
            .Select(u => new LookupItem(u.UserId, u.Name)).ToListAsync();

        var dictionaries = await _db.SysProjectDictionaries.AsNoTracking()
            .Where(d => d.ProjectDictionary == "ReportType" || d.ProjectDictionary == "TakenType")
            .OrderBy(d => d.Sort).ToListAsync();

        IReadOnlyList<LookupItem> For(string type) => dictionaries
            .Where(d => d.ProjectDictionary == type)
            .Select(d => new LookupItem(d.ProjectDictionaryId, d.Name ?? string.Empty))
            .ToList();

        var companies = await _db.CustOrganizations.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new LookupItem(c.CustId, c.Name!)).ToListAsync();

        return new ReportLookups(users, For("ReportType"), For("TakenType"), companies);
    }

    public async Task<IReadOnlyList<LookupItem>> GetSubServiceTypesAsync(int? projectServiceTypeId)
    {
        if (projectServiceTypeId is null) return Array.Empty<LookupItem>();

        return await _db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.ParentId == projectServiceTypeId)
            .OrderBy(d => d.Sort).ThenBy(d => d.Name)
            .Select(d => new LookupItem(d.FileDictionaryId, d.Name))
            .ToListAsync();
    }

    public async Task<IReadOnlyList<ProjectBrief>> SearchProjectsAsync(string? keyword, int take = 20)
    {
        var query = _db.ProjBaseInfos.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim();
            query = query.Where(p => (p.Name != null && p.Name.Contains(kw))
                                     || (p.ProjectNumber != null && p.ProjectNumber.Contains(kw)));
        }

        return await query
            .OrderByDescending(p => p.ProjectId)
            .Take(Math.Clamp(take, 1, 50))
            .Select(p => new ProjectBrief(p.ProjectId, p.Name!, p.Status, p.SubServiceTypeId, p.ServiceTypeId))
            .ToListAsync();
    }

    public async Task<ProjectBrief?> GetProjectAsync(int projectId)
    {
        var p = await _db.ProjBaseInfos.AsNoTracking()
            .FirstOrDefaultAsync(x => x.ProjectId == projectId);
        return p is null
            ? null
            : new ProjectBrief(p.ProjectId, p.Name!, p.Status, p.SubServiceTypeId, p.ServiceTypeId);
    }

    public async Task<ReportEditModel?> LoadAsync(int reportId)
    {
        var r = await _db.ProjReportInfos.AsNoTracking()
            .FirstOrDefaultAsync(x => x.ReportId == reportId);
        if (r is null) return null;

        var project = await _db.ProjBaseInfos.AsNoTracking()
            .FirstOrDefaultAsync(p => p.ProjectId == r.ProjectId);

        return new ReportEditModel
        {
            ReportId = r.ReportId,
            ProjectId = r.ProjectId,
            ProjectName = project?.Name,
            Status = r.Status ?? 90,
            ReportName = r.ReportName,
            ReportNumber = r.ReportNumber,
            SunReportNumber = r.SunReportNumber,
            SunServiceTypeId = r.SunServiceTypeId,
            ServiceCampanyId = r.ServiceCampanyId,
            ReportNum = r.ReportNum,
            ReportType = r.ReportType,
            PreventMark = r.PreventMark,
            AccountantLeader = r.AccountantLeader,
            TakenPerson = r.TakenPerson,
            TakenType = r.TakenType,
            BeginTime = r.BeginTime,
            EndTime = r.EndTime,
            ReportTime = r.ReportTime,
        };
    }

    public async Task<SaveReportResult> SaveAsync(
        ReportEditModel model, PermissionService permissions, int userId)
    {
        var isNew = model.ReportId == 0;
        var allowed = isNew
            ? permissions.CanCreate("003002002")
            : permissions.CanModify("003002002");
        if (!allowed) return new SaveReportResult(SaveReportStatus.Forbidden);

        if (model.ProjectId <= 0)
            return new SaveReportResult(SaveReportStatus.ProjectRequired);

        var project = await _db.ProjBaseInfos.AsNoTracking()
            .FirstOrDefaultAsync(p => p.ProjectId == model.ProjectId);
        if (project is null) return new SaveReportResult(SaveReportStatus.ProjectNotFound);

        var status = project.Status;
        var statusAllows = status is 90 or 92 or 93 or 94;
        var handlerOrChange = status is 90 or 94
            || permissions.IsProjectChangeUser
            || await IsCurrentProjectHandlerAsync(project.TransationGuid, userId);

        if (!statusAllows || !handlerOrChange)
            return new SaveReportResult(SaveReportStatus.StatusDenied);

        var receiptOnly = status == 94 && !permissions.IsProjectChangeUser;

        var ownsTransaction = _db.Database.CurrentTransaction is null;
        await using var transaction = ownsTransaction
            ? await _db.Database.BeginTransactionAsync()
            : null;

        try
        {
            var now = DateTime.Now;
            ProjReportInfo entity;

            if (isNew)
            {
                entity = new ProjReportInfo
                {
                    ProjectId = project.ProjectId,
                    Status = 90,
                    TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant(),
                    CreateTime = now,
                    CreateUserId = userId,
                };
                _db.ProjReportInfos.Add(entity);
                await _db.SaveChangesAsync();
            }
            else
            {
                entity = await _db.ProjReportInfos
                    .FirstOrDefaultAsync(r => r.ReportId == model.ReportId);
                if (entity is null) return new SaveReportResult(SaveReportStatus.ReportNotFound);
            }

            ApplyFields(entity, model, receiptOnly);

            var subServiceName = await ResolveSubServiceNameAsync(entity, project);
            entity.ReportName = BuildReportName(project.Name, subServiceName);

            if (string.IsNullOrWhiteSpace(entity.ReportNumber))
                entity.ReportNumber = await GenerateNextNumberAsync(project.Name, subServiceName);

            await SaveWithNumberRetryAsync(entity, project.Name, subServiceName, isNew);

            if (ownsTransaction)
                await transaction!.CommitAsync();

            await _audit.WriteAsync(userId, "项目报告", isNew ? "新建" : "修改",
                $"报告 {entity.ReportName}");

            return new SaveReportResult(SaveReportStatus.Ok, entity.ReportId);
        }
        catch
        {
            if (ownsTransaction)
                await transaction!.RollbackAsync();
            throw;
        }
    }

    private static void ApplyFields(ProjReportInfo entity, ReportEditModel model, bool receiptOnly)
    {
        if (receiptOnly)
        {
            entity.TakenPerson = model.TakenPerson;
            entity.TakenType = (short?)model.TakenType;
            entity.PreventMark = model.PreventMark;
            return;
        }

        entity.SunReportNumber = model.SunReportNumber;
        entity.SunServiceTypeId = model.SunServiceTypeId;
        entity.ServiceCampanyId = model.ServiceCampanyId;
        entity.ReportNum = model.ReportNum;
        entity.ReportType = (short?)model.ReportType;
        entity.PreventMark = model.PreventMark;
        entity.AccountantLeader = model.AccountantLeader;
        entity.TakenPerson = model.TakenPerson;
        entity.TakenType = (short?)model.TakenType;
        entity.BeginTime = model.BeginTime;
        entity.EndTime = model.EndTime;
        entity.ReportTime = model.ReportTime;
    }

    private async Task SaveWithNumberRetryAsync(
        ProjReportInfo entity, string projectName, string subServiceName, bool isNew)
    {
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (isNew && IsUniqueViolation(ex))
        {
            // 编号并发冲突：按下一序号重试一次。
            entity.ReportNumber = await GenerateNextNumberAsync(projectName, subServiceName);
            await _db.SaveChangesAsync();
        }
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException sql && sql.Number is 2601 or 2627;

    private async Task<string> ResolveSubServiceNameAsync(ProjReportInfo entity, ProjBaseInfo project)
    {
        var subId = entity.SunServiceTypeId ?? project.SubServiceTypeId;
        if (subId is null) return string.Empty;

        return await _db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileDictionaryId == subId)
            .Select(d => d.Name).FirstOrDefaultAsync() ?? string.Empty;
    }

    public static string BuildReportName(string? projectName, string? subServiceName)
    {
        var name = $"{projectName}-{subServiceName}".Trim('-');
        if (name.Length == 0) name = "未命名报告";
        return name.Length > 200 ? name[..200] : name;
    }

    private async Task<string> GenerateNextNumberAsync(string projectName, string subServiceName)
    {
        var prefix = $"{projectName}{subServiceName}";

        var max = await _db.Database.SqlQuery<int>($"""
            SELECT ISNULL(MAX(TRY_CAST(SUBSTRING(ReportNumber, LEN({prefix}) + 1, 4) AS int)), 0) AS Value
            FROM Proj_ReportInfo
            WHERE LEFT(ReportNumber, LEN({prefix})) = {prefix}
              AND LEN(ReportNumber) = LEN({prefix}) + 4
            """).SingleAsync();

        var sequence = max + 1;
        return prefix + sequence.ToString("0000");
    }

    private async Task<bool> IsCurrentProjectHandlerAsync(string? transationGuid, int userId)
    {
        if (string.IsNullOrWhiteSpace(transationGuid)) return false;

        var todo = await _db.FlowDealTransations.AsNoTracking()
            .Where(t => t.TransationGuid == transationGuid && t.IsCurrentDeal)
            .OrderByDescending(t => t.CreateTime).ThenByDescending(t => t.TransationId)
            .Select(t => t.ToDoUser)
            .FirstOrDefaultAsync();

        if (string.IsNullOrWhiteSpace(todo)) return false;

        return todo.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Any(x => int.TryParse(x.Trim(), out var id) && id == userId);
    }
}
