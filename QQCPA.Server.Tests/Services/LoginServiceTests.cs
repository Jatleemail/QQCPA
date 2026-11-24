using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Services;

public class LoginServiceTests
{
    private static SysUser User(short status = 28) => new()
    {
        UserId = 211,
        LoginName = "liujw",
        Name = "刘建伟",
        Status = status,
        UserGuid = "guid",
        Sex = "男",
        EncryptPassword = "pwd",
    };

    private static SysUserDingTalk Map(int userId = 211, string dingTalkId = "dt-1") =>
        new() { UserId = userId, DingTalkUserId = dingTalkId, MatchType = "auto", SyncTime = DateTime.Now, CreateTime = DateTime.Now };

    [Fact]
    public void Mapped_active_user_logs_in()
    {
        Assert.Equal(LoginError.None, LoginService.Evaluate(Map(), User()));
    }

    [Theory]
    [InlineData((short)29)]
    [InlineData((short)0)]
    public void Terminated_or_left_user_is_disabled(short status)
    {
        Assert.Equal(LoginError.AccountDisabled, LoginService.Evaluate(Map(), User(status)));
    }

    [Fact]
    public void Unmapped_dingtalk_user_is_not_mapped()
    {
        Assert.Equal(LoginError.NotMapped, LoginService.Evaluate(null, null));
    }

    [Fact]
    public void Build_principal_merges_roles_and_module_flags()
    {
        var modules = new List<SysRoleModule>
        {
            new() { RoleId = 45, ModuleId = "002001", CanLook = true, CanCreate = true },
            new() { RoleId = 46, ModuleId = "002001", CanModify = true, CanDelete = true },
            new() { RoleId = 45, ModuleId = "003002", CanLook = true },
        };

        var principal = LoginService.BuildPrincipalCore(User(), new short[] { 45, 46 }, modules);

        Assert.Equal("211", principal.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        Assert.Equal("liujw", principal.FindFirst(ClaimTypes.Name)!.Value);
        Assert.Equal("刘建伟", principal.FindFirst("display_name")!.Value);
        Assert.Contains(principal.FindAll("role"), c => c.Value == "45");
        Assert.False(principal.HasClaim("super", "1"));

        var permissions = PermissionService.FromClaims(principal);
        Assert.True(permissions.CanLook("002001"));
        Assert.True(permissions.CanCreate("002001"));
        Assert.True(permissions.CanModify("002001"));
        Assert.True(permissions.CanDelete("002001"));
        Assert.False(permissions.CanManage("002001"));
        Assert.True(permissions.CanLook("003002"));
        Assert.False(permissions.CanModify("003002"));
    }

    [Fact]
    public void Super_role_sets_super_claim()
    {
        var principal = LoginService.BuildPrincipalCore(
            User(), new short[] { 4 }, Array.Empty<SysRoleModule>());

        Assert.True(principal.HasClaim("super", "1"));
    }

    [Fact]
    public async Task Mapped_user_is_found_in_live_database()
    {
        await using var db = TestDb.Create();
        var map = await db.SysUserDingTalks.AsNoTracking()
            .Join(db.SysUsers.AsNoTracking().Where(u => u.Status != 0 && u.Status != 29),
                m => m.UserId, u => u.UserId, (m, u) => new { m.DingTalkUserId })
            .FirstAsync();

        var service = new LoginService(db);
        var result = await service.LoginByDingTalkAsync(map.DingTalkUserId);

        Assert.Equal(LoginError.None, result.Error);
        Assert.NotNull(result.User);
    }
}
