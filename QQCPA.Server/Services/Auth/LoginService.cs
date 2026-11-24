using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;

namespace QQCPA.Server.Services.Auth;

public enum LoginError
{
    None,
    NotMapped,
    AccountDisabled,
    SystemError,
}

public sealed record LoginResult(LoginError Error, SysUser? User);

/// <summary>
/// 钉钉登录：映射表 → 系统用户 → 登录态 Claims。
/// 账号状态口径与通讯录匹配一致：<c>Status ∈ (0,29)</c>（离职/终止）拒绝，其余允许。
/// </summary>
public sealed class LoginService
{
    private static readonly HashSet<short> SuperRoleIds = new() { 4, 5 };

    private readonly SageLightDbContext _db;

    public LoginService(SageLightDbContext db) => _db = db ?? throw new ArgumentNullException(nameof(db));

    public static bool IsLoginAllowed(short status) => status is not (0 or 29);

    public static LoginError Evaluate(SysUserDingTalk? map, SysUser? user)
    {
        if (map is null || user is null) return LoginError.NotMapped;
        return IsLoginAllowed(user.Status) ? LoginError.None : LoginError.AccountDisabled;
    }

    public async Task<LoginResult> LoginByDingTalkAsync(string dingTalkUserid)
    {
        var map = await _db.SysUserDingTalks.AsNoTracking()
            .FirstOrDefaultAsync(m => m.DingTalkUserId == dingTalkUserid)
            .ConfigureAwait(false);

        var user = map is null
            ? null
            : await _db.SysUsers.AsNoTracking()
                .FirstOrDefaultAsync(u => u.UserId == map.UserId)
                .ConfigureAwait(false);

        var error = Evaluate(map, user);
        return new LoginResult(error, error == LoginError.None ? user : null);
    }

    public ClaimsPrincipal BuildPrincipal(SysUser user)
    {
        var roleIds = _db.SysUserRoles.AsNoTracking()
            .Where(ur => ur.UserId == user.UserId)
            .Select(ur => ur.RoleId)
            .ToList();

        var modules = (from ur in _db.SysUserRoles.AsNoTracking()
                       join rm in _db.SysRoleModules.AsNoTracking() on ur.RoleId equals rm.RoleId
                       where ur.UserId == user.UserId
                       select rm)
            .Distinct()
            .ToList();

        return BuildPrincipalCore(user, roleIds, modules);
    }

    /// <summary>
    /// 纯函数：把多角色的模块权限位按并集聚合成 <c>perm</c> Claims，并写入角色与超级角色标记。
    /// 与 WPF <c>AuthService.Login</c> 的 OR 聚合规则一致。
    /// </summary>
    public static ClaimsPrincipal BuildPrincipalCore(
        SysUser user,
        IReadOnlyCollection<short> roleIds,
        IReadOnlyCollection<SysRoleModule> modules)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
            new(ClaimTypes.Name, user.LoginName ?? string.Empty),
            new("display_name", user.Name ?? string.Empty),
        };

        claims.AddRange(roleIds.Distinct().Select(id => new Claim("role", id.ToString())));

        if (roleIds.Any(SuperRoleIds.Contains))
            claims.Add(new Claim("super", "1"));

        foreach (var group in modules.GroupBy(m => m.ModuleId, StringComparer.Ordinal))
        {
            var flags = new string(new[]
            {
                group.Any(m => m.CanLook == true) ? 'L' : '\0',
                group.Any(m => m.CanCreate == true) ? 'C' : '\0',
                group.Any(m => m.CanModify == true) ? 'U' : '\0',
                group.Any(m => m.CanDelete == true) ? 'D' : '\0',
                group.Any(m => m.CanManage == true) ? 'M' : '\0',
            }.Where(c => c != '\0').ToArray());

            if (flags.Length > 0)
                claims.Add(new Claim("perm", $"{group.Key}:{flags}"));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Cookie"));
    }
}
