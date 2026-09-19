using Microsoft.EntityFrameworkCore;
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19B §6.5 / TC-PFP-*：文件面板写权限规则唯一一份。
///
/// 全程**只读**，不写库、不清理：用「库里已有的超级角色成员 UserId」与「必然无角色的 UserId(-1)」
/// 构造 Session.CurrentUser（内存对象，不落库）。SysUserRole 的 UserId 外键指向 Sys_User，
/// 所以造探针角色行就得连带造探针用户行——直接借真实行读出来当 UserId 更省事且无副作用。</summary>
[Collection("QQCPA Backend")]
public class ProjectFilePermissionTests
{
    private const string ModuleCode = "003001";

    /// <summary>一个「非未启动、非完成/结束/终止」的状态值，用于触发状态锁定分支。
    /// 规则只做相等比较，故取 short.MinValue 必然落入该分支；若哪天它真成了一个配置状态，
    /// 下面 CheckPreconditions 里的断言会先失败。</summary>
    private const short InProgressStatus = short.MinValue;

    public ProjectFilePermissionTests() => TestConfigBootstrap.Ensure();

    /// <summary>库里某个超级角色成员的用户 ID；库里没有则让用例明确失败，而不是静默通过。</summary>
    private static int ExistingSuperUserId(SageLightDbContext db)
    {
        var superRoleIds = DataConfigModel.Instance.SupperRole.Values.ToArray();
        Assert.NotEmpty(superRoleIds);
        var uid = db.SysUserRoles.AsNoTracking()
            .Where(ur => superRoleIds.Contains(ur.RoleId))
            .Select(ur => ur.UserId)
            .FirstOrDefault();
        Assert.True(uid != 0, "库里没有任何 SupperRole 成员，本用例前置不成立");
        return uid;
    }

    /// <summary>借来的前置自检：InProgressStatus 不得撞上任何已配置状态。</summary>
    private static void CheckPreconditions()
    {
        var ps = DataConfigModel.Instance.ProjectStatus;
        foreach (var key in new[] { "NotStart", "Complete", "Finish", "Abort" })
        {
            var v = ps.GetValueOrDefault(key)?.DatabaseValue;
            Assert.NotEqual(InProgressStatus, v);
        }
    }

    /// <summary>包住 Session 的静态状态，退出时逐项还原（Session 是全局单例，漏还原会污染同集合的其它用例）。</summary>
    private static T WithSession<T>(SysUser? user, Dictionary<string, ModuleAccess> perms, Func<T> body)
    {
        var oldUser = Session.CurrentUser;
        var oldPerms = Session.RolePermissions;
        var oldModules = Session.ModulePermissions;
        var oldModuleId = Session.CurrentModuleId;
        try
        {
            Session.CurrentUser = user;
            Session.RolePermissions = perms;
            Session.ModulePermissions = new List<SysModule>();
            Session.CurrentModuleId = "003";
            return body();
        }
        finally
        {
            Session.CurrentUser = oldUser;
            Session.RolePermissions = oldPerms;
            Session.ModulePermissions = oldModules;
            Session.CurrentModuleId = oldModuleId;
        }
    }

    private static Dictionary<string, ModuleAccess> WithModify(bool canModify) => new()
    {
        [ModuleCode] = new ModuleAccess(
            CanLook: true, CanCreate: false, CanModify: canModify, CanDelete: false, CanManage: false)
    };

    /// <summary>FlowStatus.DatabaseValue 是 int，而 CanManage 的状态参数是 short?（项目 Status 列即 smallint），
    /// 故这里显式收窄。</summary>
    private static short? StatusOf(string key) =>
        (short?)DataConfigModel.Instance.ProjectStatus.GetValueOrDefault(key)?.DatabaseValue;

    [Fact(DisplayName = "TC-PFP-01 未登录（调试/离线）→ 允许，且不受项目状态影响")]
    public void NotLoggedIn_Allowed()
    {
        var result = WithSession(null, new Dictionary<string, ModuleAccess>(), () =>
        {
            using var db = new SageLightDbContext();
            return (
                complete: ProjectFilePermission.CanManage(db, StatusOf("Complete"), ModuleCode),
                abort: ProjectFilePermission.CanManage(db, StatusOf("Abort"), ModuleCode),
                noStatus: ProjectFilePermission.CanManage(db, null, ModuleCode));
        });

        Assert.True(result.complete);
        Assert.True(result.abort);
        Assert.True(result.noStatus);
    }

    [Fact(DisplayName = "TC-PFP-02 已登录但无该模块权限记录 → 禁止")]
    public void LoggedIn_NoModuleRecord_Denied()
    {
        var allowed = WithSession(new SysUser { UserId = -1 }, new Dictionary<string, ModuleAccess>(), () =>
        {
            using var db = new SageLightDbContext();
            return ProjectFilePermission.CanManage(db, StatusOf("NotStart"), ModuleCode);
        });

        Assert.False(allowed);
    }

    [Theory(DisplayName = "TC-PFP-03 完成/结束/终止 → 禁止（连特权用户也拦，因为这一条在特权绕过之前）")]
    [InlineData("Complete")]
    [InlineData("Finish")]
    [InlineData("Abort")]
    public void TerminalStatus_Denied(string statusKey)
    {
        CheckPreconditions();
        var allowed = WithSession(new SysUser { UserId = -1 }, WithModify(canModify: true), () =>
        {
            using var db = new SageLightDbContext();
            return ProjectFilePermission.CanManage(db, StatusOf(statusKey), ModuleCode);
        });

        Assert.False(allowed);
    }

    [Fact(DisplayName = "TC-PFP-04 未启动 → 看模块 CanModify（真则允许、假则禁止）")]
    public void NotStart_FollowsCanModify()
    {
        var canModify = WithSession(new SysUser { UserId = -1 }, WithModify(canModify: true), () =>
        {
            using var db = new SageLightDbContext();
            return ProjectFilePermission.CanManage(db, StatusOf("NotStart"), ModuleCode);
        });
        var cannotModify = WithSession(new SysUser { UserId = -1 }, WithModify(canModify: false), () =>
        {
            using var db = new SageLightDbContext();
            return ProjectFilePermission.CanManage(db, StatusOf("NotStart"), ModuleCode);
        });

        Assert.True(canModify);
        Assert.False(cannotModify);
    }

    [Fact(DisplayName = "TC-PFP-05 已启动 + 无项目修改特权 → 状态锁定禁止")]
    public void InProgress_NoPrivilege_Denied()
    {
        CheckPreconditions();
        var result = WithSession(new SysUser { UserId = -1 }, WithModify(canModify: true), () =>
        {
            using var db = new SageLightDbContext();
            return (
                isSuper: ProjectFilePermission.IsSuperUser(db),
                isChange: ProjectFilePermission.IsProjectChangeUser(db),
                canManage: ProjectFilePermission.CanManage(db, InProgressStatus, ModuleCode));
        });

        // 前置：UserId = -1 在 Sys_UserRole 里必然没有行
        Assert.False(result.isSuper);
        Assert.False(result.isChange);
        // 真正的断言：即便 CanModify 为真，状态锁定也把它拦下
        Assert.False(result.canManage);
    }

    [Fact(DisplayName = "TC-PFP-06 已启动 + 有项目修改特权 → 绕过状态锁定，回到 CanModify")]
    public void InProgress_WithPrivilege_BypassesLock()
    {
        using var probe = new SageLightDbContext();
        var superUserId = ExistingSuperUserId(probe);

        var result = WithSession(new SysUser { UserId = superUserId }, WithModify(canModify: true), () =>
        {
            using var db = new SageLightDbContext();
            return (
                isSuper: ProjectFilePermission.IsSuperUser(db),
                isChange: ProjectFilePermission.IsProjectChangeUser(db),
                canManage: ProjectFilePermission.CanManage(db, InProgressStatus, ModuleCode));
        });

        Assert.True(result.isSuper);
        Assert.True(result.isChange);
        Assert.True(result.canManage);   // 锁定被绕过
    }

    [Fact(DisplayName = "TC-PFP-07 无项目上下文（status = null）→ 直接看 CanModify")]
    public void NoProjectContext_FollowsCanModify()
    {
        var allowed = WithSession(new SysUser { UserId = -1 }, WithModify(canModify: true), () =>
        {
            using var db = new SageLightDbContext();
            return ProjectFilePermission.CanManage(db, null, ModuleCode);
        });

        Assert.True(allowed);
    }
}
