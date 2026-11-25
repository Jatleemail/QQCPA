using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC011_ReportDelete;

public enum DeleteReportStatus
{
    Ok,
    Forbidden,
    NotFound,
    StatusDenied,
    HasSignRecords,
}

/// <summary>
/// UC-011 报告删除：状态门与 UC-010 同口径；存在任何签字/修改记录则拒绝；物理删除。
/// 本期不创建文件夹，因此没有文件夹清理副作用。
/// </summary>
public sealed class ReportDeleteService
{
    private readonly SageLightDbContext _db;
    private readonly AuditLogService _audit;

    public ReportDeleteService(SageLightDbContext db, AuditLogService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<DeleteReportStatus> DeleteAsync(
        int reportId, PermissionService permissions, int userId)
    {
        if (!permissions.CanDelete("003002002"))
            return DeleteReportStatus.Forbidden;

        var report = await _db.ProjReportInfos
            .FirstOrDefaultAsync(r => r.ReportId == reportId);
        if (report is null) return DeleteReportStatus.NotFound;

        var project = await _db.ProjBaseInfos.AsNoTracking()
            .FirstOrDefaultAsync(p => p.ProjectId == report.ProjectId);
        if (project is null) return DeleteReportStatus.StatusDenied;

        var ownsTransaction = _db.Database.CurrentTransaction is null;
        await using var transaction = ownsTransaction
            ? await _db.Database.BeginTransactionAsync()
            : null;

        try
        {
            var statusAllows = project.Status is 90 or 92 or 93 or 94;
            var handlerOrChange = project.Status is 90 or 94
                || permissions.IsProjectChangeUser
                || await IsCurrentProjectHandlerAsync(project.TransationGuid, userId);

            if (!statusAllows || !handlerOrChange)
            {
                if (ownsTransaction) await transaction!.RollbackAsync();
                return DeleteReportStatus.StatusDenied;
            }

            var hasSignRecords = await _db.ProjSignReports.AsNoTracking()
                .AnyAsync(s => s.ReportId == reportId);
            if (hasSignRecords)
            {
                if (ownsTransaction) await transaction!.RollbackAsync();
                return DeleteReportStatus.HasSignRecords;
            }

            var name = report.ReportName;
            _db.ProjReportInfos.Remove(report);
            await _db.SaveChangesAsync();

            if (ownsTransaction)
                await transaction!.CommitAsync();

            await _audit.WriteAsync(userId, "项目报告", "删除", $"报告 {name}");
            return DeleteReportStatus.Ok;
        }
        catch
        {
            if (ownsTransaction) await transaction!.RollbackAsync();
            throw;
        }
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
