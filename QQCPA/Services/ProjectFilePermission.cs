using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Helpers;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

/// <summary>文件管理面板的写权限规则：唯一一份（spec 2026-09-19B §6.5）。
///
/// 逐字外提自 ProjectWindow 的三个私有属性，行为不变：
/// 未登录（调试/离线）→ 允许；无模块权限记录 → 禁止；
/// 项目状态 Complete/Finish/Abort → 禁止（此条在特权绕过**之前**，故特权用户也拦不住它）；
/// 非「未启动」且非项目修改特权用户 → 禁止；否则看该模块的 CanModify。</summary>
public static class ProjectFilePermission
{
    /// <summary>超级管理员（匹配老系统 WebContext.Current.User.isSupperUser）。</summary>
    public static bool IsSuperUser(SageLightDbContext db)
    {
        if (!Session.IsLoggedIn || Session.CurrentUser?.UserId == null) return false;
        var userRoles = db.SysUserRoles
            .Where(ur => ur.UserId == Session.CurrentUser.UserId)
            .Select(ur => ur.RoleId)
            .ToList();
        var superRoleIds = DataConfigModel.Instance.SupperRole.Values;
        return userRoles.Any(r => superRoleIds.Contains(r));
    }

    /// <summary>项目修改特权（匹配老系统 isProjectChangeUser）：超管，或拥有 ProjectChangeRoles 中任一角色。</summary>
    public static bool IsProjectChangeUser(SageLightDbContext db)
    {
        if (!Session.IsLoggedIn || Session.CurrentUser?.UserId == null) return false;
        if (IsSuperUser(db)) return true;
        var userRoles = db.SysUserRoles
            .Where(ur => ur.UserId == Session.CurrentUser.UserId)
            .Select(ur => ur.RoleId)
            .ToList();
        var changeRoleIds = DataConfigModel.Instance.ProjectChangeRoles.Values;
        return userRoles.Any(r => changeRoleIds.Contains(r));
    }

    /// <summary>能否管理该项目的文件。projectStatus 传 null 表示「没有项目上下文」
    /// （对应原实现的 _project == null）。moduleCode 由调用方拼（子模块号随宿主不同）。</summary>
    public static bool CanManage(SageLightDbContext db, short? projectStatus, string moduleCode)
    {
        if (!Session.IsLoggedIn) return true;
        if (!Session.RolePermissions.ContainsKey(moduleCode)) return false;

        if (projectStatus != null)
        {
            var ps = DataConfigModel.Instance.ProjectStatus;
            var status = projectStatus.Value;

            // Complete / Finish / Abort → 禁止（不受特权影响）
            if (status == ps.GetValueOrDefault("Complete")?.DatabaseValue
                || status == ps.GetValueOrDefault("Finish")?.DatabaseValue
                || status == ps.GetValueOrDefault("Abort")?.DatabaseValue)
                return false;

            // 非未启动 且 无项目修改特权 → 禁止
            var notStartValue = ps.GetValueOrDefault("NotStart")?.DatabaseValue;
            if (notStartValue != null && status != notStartValue.Value && !IsProjectChangeUser(db))
                return false;
        }

        return Session.CanModify(moduleCode);
    }
}
