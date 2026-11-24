using System.Security.Claims;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Services;

public class PermissionServiceTests
{
    private static ClaimsPrincipal Principal(params Claim[] claims) =>
        new(new ClaimsIdentity(claims, "Test"));

    [Fact]
    public void Multiple_roles_union_flags_per_module()
    {
        var principal = Principal(
            new Claim("perm", "002001:LCD"),
            new Claim("perm", "002001:UM"));

        var permissions = PermissionService.FromClaims(principal);

        Assert.True(permissions.CanLook("002001"));
        Assert.True(permissions.CanCreate("002001"));
        Assert.True(permissions.CanModify("002001"));
        Assert.True(permissions.CanDelete("002001"));
        Assert.True(permissions.CanManage("002001"));
    }

    [Fact]
    public void No_perm_claim_denies_all()
    {
        var permissions = PermissionService.FromClaims(Principal(new Claim("role", "45")));

        Assert.False(permissions.CanLook("002001"));
        Assert.False(permissions.CanCreate("002001"));
        Assert.False(permissions.CanModify("002001"));
        Assert.False(permissions.CanDelete("002001"));
        Assert.False(permissions.CanManage("002001"));
    }

    [Fact]
    public void Super_claim_bypasses_module_bits()
    {
        var permissions = PermissionService.FromClaims(Principal(new Claim("super", "1")));

        Assert.True(permissions.IsSuperUser);
        Assert.True(permissions.IsProjectChangeUser);
        Assert.True(permissions.CanLook("002001"));
        Assert.True(permissions.CanCreate("003002"));
    }

    [Theory]
    [InlineData("4", true)]
    [InlineData("5", true)]
    [InlineData("7", true)]
    [InlineData("10", true)]
    [InlineData("45", false)]
    [InlineData("46", false)]
    public void Project_change_user_is_super_or_roles_5_7_10(string roleId, bool expected)
    {
        var permissions = PermissionService.FromClaims(Principal(new Claim("role", roleId)));

        Assert.Equal(expected, permissions.IsProjectChangeUser);
    }

    [Fact]
    public void Empty_principal_denies_everything()
    {
        var permissions = PermissionService.FromClaims(new ClaimsPrincipal());

        Assert.False(permissions.IsSuperUser);
        Assert.False(permissions.IsProjectChangeUser);
        Assert.False(permissions.CanLook("003002"));
    }
}
