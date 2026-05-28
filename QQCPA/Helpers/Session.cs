using QQCPA.Models;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Helpers;

/// <summary>
/// 用户在某个模块上的聚合权限（跨所有角色取并集）
/// </summary>
public sealed record ModuleAccess(
    bool CanLook,
    bool CanCreate,
    bool CanModify,
    bool CanDelete,
    bool CanManage);

public static class Session
{
    public static SysUser? CurrentUser { get; set; }
    public static List<SysModule> ModulePermissions { get; set; } = new();
    public static string CurrentModuleId { get; set; } = "";

    /// <summary>
    /// 按模块 ID 存储的细粒度权限（CanLook / CanCreate / CanModify / CanDelete / CanManage）
    /// </summary>
    public static Dictionary<string, ModuleAccess> RolePermissions { get; set; } = new();

    public static bool HasPermission(string moduleCode) =>
        ModulePermissions.Any(m => m.ModuleId == moduleCode);

    public static bool CanModify(string moduleCode) =>
        RolePermissions.TryGetValue(moduleCode, out var access) && access.CanModify;

    public static bool CanCreate(string moduleCode) =>
        RolePermissions.TryGetValue(moduleCode, out var access) && access.CanCreate;

    public static bool CanDelete(string moduleCode) =>
        RolePermissions.TryGetValue(moduleCode, out var access) && access.CanDelete;

    public static bool IsLoggedIn => CurrentUser != null;

    public static void Clear()
    {
        CurrentUser = null;
        ModulePermissions = new();
        RolePermissions = new();
        CurrentModuleId = "";
    }
}
