using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;

namespace QQCPA.Server.Services.Auth;

/// <summary>
/// 业务写操作审计：每次登录/登出或业务写操作写一条汇总 Sys_UserLog。
/// 写日志失败只记错误，不阻断主流程。
/// </summary>
public sealed class AuditLogService
{
    private readonly SageLightDbContext _db;
    private readonly ILogger<AuditLogService> _logger;

    public AuditLogService(SageLightDbContext db, ILogger<AuditLogService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task WriteAsync(int userId, string moduleName, string workType, string content)
    {
        try
        {
            _db.SysUserLogs.Add(new SysUserLog
            {
                UserId = userId,
                ModuleName = moduleName,
                WorkType = workType,
                WorkContent = content,
                CreateTime = DateTime.Now,
                CreateUserId = userId,
            });
            await _db.SaveChangesAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "审计日志写入失败：{Module}/{WorkType}", moduleName, workType);
        }
    }
}
