using System.Security.Claims;

namespace QQCPA.Server.Services.Auth;

/// <summary>用户在某个模块上的聚合权限（跨所有角色取并集）。</summary>
public sealed record ModuleAccess(
    bool CanLook,
    bool CanCreate,
    bool CanModify,
    bool CanDelete,
    bool CanManage);

/// <summary>
/// 从登录 Cookie 的 Claims 读取权限快照。约定：
/// <c>perm</c> = "模块号:标志位子串"（L/C/U/D/M，U=修改），每个模块可有多条；
/// <c>role</c> = 角色 ID（每角色一条）；<c>super</c> = "1" 表示超级角色。
/// 没有任何权限记录即拒绝（修正 WPF「无记录则保持按钮可用」的缺陷）。
/// 超级角色（4/5）与 WPF 的 admin 行为一致：跳过模块权限位。
/// </summary>
public sealed class PermissionService
{
    private static readonly HashSet<string> SuperRoles = new(StringComparer.Ordinal) { "4", "5" };
    private static readonly HashSet<string> ProjectChangeRoles = new(StringComparer.Ordinal) { "5", "7", "10" };

    private readonly Dictionary<string, ModuleAccess> _access;

    private PermissionService(Dictionary<string, ModuleAccess> access, bool isSuperUser, bool isProjectChangeUser)
    {
        _access = access;
        IsSuperUser = isSuperUser;
        IsProjectChangeUser = isProjectChangeUser;
    }

    public bool IsSuperUser { get; }

    public bool IsProjectChangeUser { get; }

    public static PermissionService FromClaims(ClaimsPrincipal principal)
    {
        var roles = principal.FindAll("role")
            .Select(c => c.Value)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .ToHashSet(StringComparer.Ordinal);

        var isSuperUser = roles.Overlaps(SuperRoles)
            || principal.FindFirst("super")?.Value == "1";
        var isProjectChangeUser = isSuperUser || roles.Overlaps(ProjectChangeRoles);

        var access = new Dictionary<string, ModuleAccess>(StringComparer.Ordinal);

        foreach (var claim in principal.FindAll("perm"))
        {
            var value = claim.Value ?? string.Empty;
            var separator = value.IndexOf(':');
            if (separator <= 0) continue;

            var moduleId = value[..separator];
            var flags = value[(separator + 1)..];

            var current = access.TryGetValue(moduleId, out var existing)
                ? existing
                : new ModuleAccess(false, false, false, false, false);

            access[moduleId] = new ModuleAccess(
                current.CanLook || flags.Contains('L'),
                current.CanCreate || flags.Contains('C'),
                current.CanModify || flags.Contains('U'),
                current.CanDelete || flags.Contains('D'),
                current.CanManage || flags.Contains('M'));
        }

        return new PermissionService(access, isSuperUser, isProjectChangeUser);
    }

    public bool CanLook(string moduleId) => Resolve(moduleId).CanLook;

    public bool CanCreate(string moduleId) => Resolve(moduleId).CanCreate;

    public bool CanModify(string moduleId) => Resolve(moduleId).CanModify;

    public bool CanDelete(string moduleId) => Resolve(moduleId).CanDelete;

    public bool CanManage(string moduleId) => Resolve(moduleId).CanManage;

    private ModuleAccess Resolve(string moduleId)
    {
        if (IsSuperUser)
            return new ModuleAccess(true, true, true, true, true);

        return _access.TryGetValue(moduleId, out var access)
            ? access
            : new ModuleAccess(false, false, false, false, false);
    }
}
