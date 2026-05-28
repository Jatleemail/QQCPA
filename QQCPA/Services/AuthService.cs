using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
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
        var pwdHash = MD5Helper.ComputeHash(password);
        var user = _db.SysUsers
            .Include(u => u.SysUserRoles)
                .ThenInclude(ur => ur.Role)
                    .ThenInclude(r => r.SysRoleModules)
                        .ThenInclude(rm => rm.Module)
            .FirstOrDefault(u => u.LoginName == loginName && u.EncryptPassword == pwdHash);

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

        LogOperation("Login", $"User {loginName} logged in");
        return user;
    }

    public void Logout()
    {
        LogOperation("Logout", $"User {Session.CurrentUser?.LoginName} logged out");
        Session.Clear();
    }

    private void LogOperation(string module, string detail)
    {
        if (Session.CurrentUser == null) return;

        _db.SysUserLogs.Add(new SysUserLog
        {
            UserId = Session.CurrentUser.UserId,
            WorkType = module,
            WorkContent = detail,
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser.UserId
        });
        _db.SaveChanges();
    }
}
