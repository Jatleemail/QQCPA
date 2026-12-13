using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Features.UC012_ProjectDetail;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC014_ProjectFinanceSummary;

/// <summary>项目财务总表的绩效勾选写入（单行/批量），并写审计日志。</summary>
public sealed class ProjectFinanceSummaryService
{
    private readonly SageLightDbContext _db;
    private readonly AuditLogService _audit;

    public ProjectFinanceSummaryService(SageLightDbContext db, AuditLogService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<FinanceSaveResult> SetPerformanceAsync(
        int projectId, bool value, PermissionService permissions, int userId)
    {
        if (!CanModify(permissions))
            return new FinanceSaveResult(FinanceSaveStatus.Denied, "没有修改项目绩效的权限。", 0);

        var project = await _db.ProjBaseInfos.FirstOrDefaultAsync(p => p.ProjectId == projectId);
        if (project is null)
            return new FinanceSaveResult(FinanceSaveStatus.NotFound, "项目不存在。", 0);

        project.IsPerformance = value;
        await _db.SaveChangesAsync();
        await _audit.WriteAsync(userId, "财务总表", "修改",
            $"项目ID={projectId}，绩效={(value ? "是" : "否")}");

        return new FinanceSaveResult(FinanceSaveStatus.Ok, null, projectId);
    }

    public async Task<FinanceSaveResult> SetPerformanceAsync(
        IReadOnlyList<int> projectIds, bool value, PermissionService permissions, int userId)
    {
        if (!CanModify(permissions))
            return new FinanceSaveResult(FinanceSaveStatus.Denied, "没有修改项目绩效的权限。", 0);
        if (projectIds.Count == 0)
            return new FinanceSaveResult(FinanceSaveStatus.Ok, null, 0);

        var ids = projectIds.Distinct().ToList();
        var affected = await _db.ProjBaseInfos
            .Where(p => ids.Contains(p.ProjectId))
            .ExecuteUpdateAsync(setters => setters.SetProperty(p => p.IsPerformance, value));

        await _audit.WriteAsync(userId, "财务总表", "修改",
            $"{affected} 个项目，绩效={(value ? "是" : "否")}");

        return new FinanceSaveResult(FinanceSaveStatus.Ok, null, affected);
    }

    private static bool CanModify(PermissionService permissions)
        => permissions.CanModify("004001001") || permissions.CanModify("004001");
}
