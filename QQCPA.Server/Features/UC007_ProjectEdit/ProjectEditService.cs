using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Services;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC007_ProjectEdit;

public sealed class ProjectEditModel
{
    public int ProjectId { get; set; }
    public string? Name { get; set; }
    public string? ProjectNumber { get; set; }
    public string? TransationGuid { get; set; }
    public short Status { get; set; }
    public int? ReferenceId { get; set; }
    public int? InstitutionId { get; set; }
    public int? ServiceTypeId { get; set; }
    public int? SubServiceTypeId { get; set; }
    public string? Annual { get; set; }
    public string? OrganizationId { get; set; }
    public int? ChannelId { get; set; }
    public int? SalesUserId { get; set; }
    public string? CustomerIds { get; set; }
    public string? ServiceTargetIds { get; set; }
    public int? PmUserId { get; set; }
    public string? AssistantUserIds { get; set; }
    public int? WorkMethod { get; set; }
}

public sealed record ProjectEditLookups(
    IReadOnlyList<LookupItem> References,
    IReadOnlyList<LookupItem> Institutions,
    IReadOnlyList<LookupItem> ServiceTypes,
    IReadOnlyList<LookupItem> Users,
    IReadOnlyList<LookupItem> WorkMethods,
    IReadOnlyList<LookupItem> Customers,
    IReadOnlyList<LookupTextItem> Organizations);

public enum SaveProjectStatus
{
    Ok,
    Forbidden,
    CustomersRequired,
    AnnualRequired,
    ServiceTypeRequired,
    Duplicate,
    OwnershipDenied,
    ProjectNotFound,
}

public sealed record SaveProjectResult(
    SaveProjectStatus Status,
    int ProjectId = 0,
    string? DuplicateName = null,
    IReadOnlyList<string>? ForeignCustomers = null);

/// <summary>
/// UC-007 项目新建/编辑：自动命名、首客户兜底渠道/业务员、查重、业务员客户归属、
/// 自动合同同步、报告名称刷新；新建状态 90 并写创建人；不生成项目编号。
/// 非未启动项目对无项目变更角色的用户锁定主档字段（仅客户/服务对象可改）。
/// </summary>
public sealed class ProjectEditService
{
    private readonly SageLightDbContext _db;
    private readonly AuditLogService _audit;

    public ProjectEditService(SageLightDbContext db, AuditLogService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<ProjectEditLookups> GetLookupsAsync()
    {
        var references = await _db.SysReferenceNumbers.AsNoTracking()
            .OrderBy(r => r.Name).Select(r => new LookupItem(r.ReferenceId, r.Name)).ToListAsync();

        var institutions = await _db.SysInstitutions.AsNoTracking()
            .OrderBy(i => i.Sort).ThenBy(i => i.Name)
            .Select(i => new LookupItem(i.InstitutionId, i.Name)).ToListAsync();

        var serviceTypes = await _db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileType == "ServiceSystem" && d.Level == 2)
            .OrderBy(d => d.Sort).ThenBy(d => d.Name)
            .Select(d => new LookupItem(d.FileDictionaryId, d.Name)).ToListAsync();

        var users = await _db.SysUsers.AsNoTracking()
            .Where(u => u.Status != 29).OrderBy(u => u.Name)
            .Select(u => new LookupItem(u.UserId, u.Name)).ToListAsync();

        var workMethods = await _db.SysProjectDictionaries.AsNoTracking()
            .Where(d => d.Service != null).OrderBy(d => d.Sort)
            .Select(d => new LookupItem(d.ProjectDictionaryId, d.Name!)).ToListAsync();

        var customers = await _db.CustOrganizations.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new LookupItem(c.CustId, c.Name!)).ToListAsync();

        var organizations = await _db.SysOrganizations.AsNoTracking()
            .OrderBy(o => o.Name)
            .Select(o => new LookupTextItem(o.OrganizationId, o.Name!)).ToListAsync();

        return new ProjectEditLookups(references, institutions, serviceTypes, users, workMethods, customers, organizations);
    }

    public async Task<IReadOnlyList<LookupItem>> GetSubServiceTypesAsync(int? parentId)
    {
        if (parentId is null) return Array.Empty<LookupItem>();

        return await _db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.ParentId == parentId)
            .OrderBy(d => d.Sort).ThenBy(d => d.Name)
            .Select(d => new LookupItem(d.FileDictionaryId, d.Name))
            .ToListAsync();
    }

    public async Task<ProjectEditModel?> LoadAsync(int projectId)
    {
        var p = await _db.ProjBaseInfos.AsNoTracking()
            .FirstOrDefaultAsync(x => x.ProjectId == projectId);
        if (p is null) return null;

        return new ProjectEditModel
        {
            ProjectId = p.ProjectId,
            Name = p.Name,
            ProjectNumber = p.ProjectNumber,
            TransationGuid = p.TransationGuid,
            Status = p.Status,
            ReferenceId = p.ReferenceId,
            InstitutionId = p.InstitutionId,
            ServiceTypeId = p.ServiceTypeId,
            SubServiceTypeId = p.SubServiceTypeId,
            Annual = p.Annual,
            OrganizationId = p.OrganizationId,
            ChannelId = p.ChannelId,
            SalesUserId = p.SalesUserId,
            CustomerIds = p.CustomerIds,
            ServiceTargetIds = p.ServiceTargetIds,
            PmUserId = p.PmuserId,
            AssistantUserIds = p.AssistantUserIds,
            WorkMethod = p.WorkMethod,
        };
    }

    public async Task<SaveProjectResult> SaveAsync(
        ProjectEditModel model, PermissionService permissions, int userId)
    {
        var isNew = model.ProjectId == 0;
        var allowed = isNew ? permissions.CanCreate("003002") : permissions.CanModify("003002");
        if (!allowed) return new SaveProjectResult(SaveProjectStatus.Forbidden);

        var customerIds = NormalizeCsv(model.CustomerIds);
        if (customerIds.Count == 0)
            return new SaveProjectResult(SaveProjectStatus.CustomersRequired);

        var annual = (model.Annual ?? string.Empty).Trim();
        if (annual.Length == 0)
            return new SaveProjectResult(SaveProjectStatus.AnnualRequired);

        if (model.ServiceTypeId is null or 0)
            return new SaveProjectResult(SaveProjectStatus.ServiceTypeRequired);

        var firstCustomer = await _db.CustOrganizations.AsNoTracking()
            .FirstOrDefaultAsync(c => c.CustId == customerIds[0]);
        var serviceTypeName = await _db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileDictionaryId == model.ServiceTypeId)
            .Select(d => d.Name).FirstOrDefaultAsync() ?? string.Empty;

        var name = string.IsNullOrWhiteSpace(model.Name)
            ? BuildProjectName(firstCustomer?.Name, annual, serviceTypeName)
            : model.Name!.Trim();

        if (name.Length > 100) name = name[..100];

        var duplicateName = await FindDuplicateAsync(
            model.ProjectId, annual, model.ServiceTypeId.Value, model.SubServiceTypeId, customerIds);
        if (duplicateName is not null)
            return new SaveProjectResult(SaveProjectStatus.Duplicate, DuplicateName: duplicateName);

        if (isNew && await HasRoleAsync(userId, 45))
        {
            var foreign = await FindForeignCustomersAsync(customerIds, userId);
            if (foreign.Count > 0)
                return new SaveProjectResult(SaveProjectStatus.OwnershipDenied, ForeignCustomers: foreign);
        }

        var ownsTransaction = _db.Database.CurrentTransaction is null;
        await using var transaction = ownsTransaction
            ? await _db.Database.BeginTransactionAsync()
            : null;

        try
        {
            var now = DateTime.Now;
            ProjBaseInfo entity;

            if (isNew)
            {
                entity = new ProjBaseInfo
                {
                    Name = name,
                    Status = 90,
                    CreateTime = now,
                    BeginTime = now,
                    CreateUserId = userId,
                    TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant(),
                };
                _db.ProjBaseInfos.Add(entity);
            }
            else
            {
                var existing = await _db.ProjBaseInfos
                    .FirstOrDefaultAsync(p => p.ProjectId == model.ProjectId);
                if (existing is null) return new SaveProjectResult(SaveProjectStatus.ProjectNotFound);
                entity = existing;

                if (string.IsNullOrWhiteSpace(entity.Name))
                    entity.Name = name;
            }

            var canEditMaster = isNew || entity.Status == 90 || permissions.IsProjectChangeUser;
            if (canEditMaster)
            {
                entity.ReferenceId = (short)(model.ReferenceId ?? 0);
                entity.InstitutionId = (byte)(model.InstitutionId ?? 0);
                entity.ServiceTypeId = model.ServiceTypeId.Value;
                entity.SubServiceTypeId = model.SubServiceTypeId;
                entity.Annual = annual;
                entity.OrganizationId = model.OrganizationId;
                entity.PmuserId = model.PmUserId;
                entity.WorkMethod = (short?)model.WorkMethod;
                entity.AssistantUserIds = NormalizeCsvString(model.AssistantUserIds);
            }

            entity.CustomerIds = string.Join(",", customerIds);
            entity.ServiceTargetIds = NormalizeCsvString(model.ServiceTargetIds);

            if (isNew)
            {
                // 首客户兜底渠道与业务人员（等价 WPF ApplyCustomerDefaults）。
                entity.ChannelId = model.ChannelId ?? firstCustomer?.Channel;
                entity.SalesUserId = model.SalesUserId ?? ParseFirstInt(firstCustomer?.Sales);
            }

            await _db.SaveChangesAsync();

            var contract = await EnsureContractAsync(entity, userId);
            await RefreshReportNamesAsync(entity);

            await _db.SaveChangesAsync();

            if (ownsTransaction)
                await transaction!.CommitAsync();

            _db.ChangeTracker.Clear();

            await _audit.WriteAsync(userId, "项目信息", isNew ? "新建" : "修改",
                $"项目 {entity.Name}" + (contract is null ? "" : "（含自动合同）"));

            return new SaveProjectResult(SaveProjectStatus.Ok, entity.ProjectId);
        }
        catch
        {
            if (ownsTransaction)
                await transaction!.RollbackAsync();
            throw;
        }
    }

    public static string BuildProjectName(string? customerName, string? annual, string? serviceTypeName)
    {
        var name = $"{customerName}{annual}{serviceTypeName}";
        return string.IsNullOrWhiteSpace(name) ? "未命名项目" : name;
    }

    private async Task<string?> FindDuplicateAsync(
        int selfId, string annual, int serviceTypeId, int? subServiceTypeId, IReadOnlyList<int> customerIds)
    {
        var customers = string.Join(",", customerIds);
        var rows = await _db.Database.SqlQuery<string>($"""
            SELECT TOP 1 ISNULL(p.Name, '') AS Value
            FROM Proj_BaseInfo p
            WHERE p.Annual = {annual}
              AND p.ServiceTypeID = {serviceTypeId}
              AND ISNULL(p.SubServiceTypeID, 0) = ISNULL({subServiceTypeId}, 0)
              AND p.ProjectID <> {selfId}
              AND EXISTS (
                  SELECT 1
                  FROM STRING_SPLIT(ISNULL(p.CustomerIDs, ''), ',') ps
                  JOIN STRING_SPLIT({customers}, ',') ns
                    ON TRY_CAST(ps.value AS int) = TRY_CAST(ns.value AS int))
            """).ToListAsync();

        return rows.FirstOrDefault(r => !string.IsNullOrWhiteSpace(r));
    }

    private async Task<bool> HasRoleAsync(int userId, short roleId) =>
        await _db.SysUserRoles.AsNoTracking()
            .AnyAsync(ur => ur.UserId == userId && ur.RoleId == roleId);

    private async Task<IReadOnlyList<string>> FindForeignCustomersAsync(
        IReadOnlyList<int> customerIds, int userId)
    {
        var customers = await _db.CustOrganizations.AsNoTracking()
            .Where(c => customerIds.Contains(c.CustId))
            .Select(c => new { c.CustId, c.Name, c.CreateUserId, c.Sales })
            .ToListAsync();

        var marker = "," + userId + ",";
        return customers
            .Where(c => c.CreateUserId != userId
                        && !("," + (c.Sales ?? string.Empty) + ",").Contains(marker))
            .Select(c => c.Name ?? string.Empty)
            .ToList();
    }

    private async Task<ContractBaseInfo?> EnsureContractAsync(ProjBaseInfo project, int userId)
    {
        ContractBaseInfo? contract = null;

        if (project.ContractId > 0)
        {
            contract = await _db.ContractBaseInfos
                .FirstOrDefaultAsync(c => c.ContractId == project.ContractId);
        }

        var now = DateTime.Now;

        if (contract is null)
        {
            contract = new ContractBaseInfo
            {
                Name = project.Name,
                Annual = project.Annual,
                InstitutionId = project.InstitutionId.ToString(),
                Customers = project.CustomerIds,
                ServiceOrganization = project.ServiceTargetIds,
                ChannelId = project.ChannelId,
                SalesUserId = project.SalesUserId?.ToString(),
                BeginDate = project.BeginTime,
                EndDate = project.FinishTime ?? project.CompleteTime,
                Description = project.Description,
                Status = 206,
                IsAutoCreated = true,
                CreateTime = now,
                CreateUserId = userId > 0 ? userId : null,
            };
            _db.ContractBaseInfos.Add(contract);
            await _db.SaveChangesAsync();
            project.ContractId = contract.ContractId;
            return contract;
        }

        if (contract.IsAutoCreated)
        {
            contract.Name = project.Name;
            contract.Annual = project.Annual;
            contract.InstitutionId = project.InstitutionId.ToString();
            contract.Customers = project.CustomerIds;
            contract.ServiceOrganization = project.ServiceTargetIds;
            contract.ChannelId = project.ChannelId;
            contract.SalesUserId = project.SalesUserId?.ToString();
            contract.BeginDate = project.BeginTime;
            contract.EndDate = project.FinishTime ?? project.CompleteTime;
            contract.Description = project.Description;
        }

        return contract;
    }

    private async Task RefreshReportNamesAsync(ProjBaseInfo project)
    {
        var reports = await _db.ProjReportInfos
            .Where(r => r.ProjectId == project.ProjectId)
            .ToListAsync();
        if (reports.Count == 0) return;

        // 每份报告用自己的子服务类，缺失时才回退到项目子服务类（与 WPF ReportNameService 一致）。
        var subIds = reports
            .Select(r => r.SunServiceTypeId ?? project.SubServiceTypeId)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        var names = subIds.Count == 0
            ? new Dictionary<int, string>()
            : await _db.SysFileDictionaries.AsNoTracking()
                .Where(d => subIds.Contains(d.FileDictionaryId))
                .ToDictionaryAsync(d => d.FileDictionaryId, d => d.Name);

        foreach (var report in reports)
        {
            var subId = report.SunServiceTypeId ?? project.SubServiceTypeId;
            var subName = subId is not null && names.TryGetValue(subId.Value, out var name)
                ? name
                : string.Empty;

            report.ReportName = ReportNaming.Build(project.Name, subName);
        }
    }

    private static List<int> NormalizeCsv(string? csv) =>
        string.IsNullOrWhiteSpace(csv)
            ? new List<int>()
            : csv.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => int.TryParse(s.Trim(), out var id) ? id : 0)
                .Where(id => id > 0)
                .Distinct()
                .ToList();

    private static string? NormalizeCsvString(string? csv)
    {
        var ids = NormalizeCsv(csv);
        return ids.Count == 0 ? null : string.Join(",", ids);
    }

    private static int? ParseFirstInt(string? csv) =>
        string.IsNullOrWhiteSpace(csv)
            ? null
            : int.TryParse(csv.Split(',', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim(), out var id)
                ? id
                : null;
}
