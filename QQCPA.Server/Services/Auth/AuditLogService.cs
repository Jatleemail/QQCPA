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
        var log = new SysUserLog
        {
            UserId = userId,
            ModuleName = moduleName,
            WorkType = workType,
            WorkContent = content,
            CreateTime = DateTime.Now,
            CreateUserId = userId,
        };

        try
        {
            _db.SysUserLogs.Add(log);
            await _db.SaveChangesAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // 失败的行必须脱离跟踪，否则会被后续 SaveChanges 反复重试；
            // 上下文本身不可用时脱离也会失败，但绝不能再抛给调用方。
            try
            {
                _db.Entry(log).State = EntityState.Detached;
            }
            catch (Exception)
            {
                // ignored
            }

            _logger.LogError(ex, "审计日志写入失败：{Module}/{WorkType}", moduleName, workType);
        }
    }
}
