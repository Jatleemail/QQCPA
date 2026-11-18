using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace QQCPA.Services;

public class AuthService
{
    private readonly SageLightDbContext _db;

    public AuthService(SageLightDbContext db)
    {
        _db = db;
    }

    public SysUser? Login(string loginName, string password)
    {
        // 生产库 EncryptPassword 存的是明文（老系统 AuthenticationService.ValidateUser 直接明文比较），
        // 兼容：先按明文匹配，再回退 MD5（兼容本应用早期用 MD5 写入的用户）。
        var pwdHash = MD5Helper.ComputeHash(password);
        var user = _db.SysUsers
            .Include(u => u.SysUserRoles)
                .ThenInclude(ur => ur.Role)
                    .ThenInclude(r => r.SysRoleModules)
                        .ThenInclude(rm => rm.Module)
            .FirstOrDefault(u => u.LoginName == loginName &&
                (u.EncryptPassword == password || u.EncryptPassword == pwdHash));

        if (user == null) return null;

        Session.CurrentUser = user;
        // Only include modules where CanLook == true (matching old system's GetModuleDictionary)
        Session.ModulePermissions = user.SysUserRoles
            .SelectMany(ur => ur.Role.SysRoleModules)
            .Where(rm => rm.CanLook == true)
            .Select(rm => rm.Module)
            .ToList();

        // Aggregate granular permissions across all roles (OR logic per module)
        Session.RolePermissions = user.SysUserRoles
            .SelectMany(ur => ur.Role.SysRoleModules)
            .GroupBy(rm => rm.ModuleId)
            .ToDictionary(
                g => g.Key,
                g => new ModuleAccess(
                    CanLook:   g.Any(rm => rm.CanLook   == true),
                    CanCreate: g.Any(rm => rm.CanCreate == true),
                    CanModify: g.Any(rm => rm.CanModify == true),
                    CanDelete: g.Any(rm => rm.CanDelete == true),
                    CanManage: g.Any(rm => rm.CanManage == true)));

        LogOperation("登录", $"用户 {user.Name}（{loginName}）登录系统");
        return user;
    }

    public void Logout()
    {
        // Session.Clear() 之后拿不到当前用户，先记日志再清空。
        var user = Session.CurrentUser;
        LogOperation("退出", $"用户 {user?.Name}（{user?.LoginName}）退出系统");
        Session.Clear();
    }

    private void LogOperation(string operation, string detail)
    {
        if (!UserAuditLogService.Enabled || Session.CurrentUser == null) return;

        var log = new SysUserLog
        {
            UserId = Session.CurrentUser.UserId,
            ModuleName = "系统登录",
            WorkType = operation,
            WorkContent = detail,
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser.UserId
        };
        try
        {
            _db.SysUserLogs.Add(log);
            _db.SaveChanges();
        }
        catch (Exception ex)
        {
            // 登录/退出日志失败不得阻断登录流程；避免脏跟踪影响后续保存
            Trace.TraceError($"登录/退出审计日志写入失败：{ex.GetType().Name}: {ex.Message}");
            _db.Entry(log).State = EntityState.Detached;
        }
    }
}
