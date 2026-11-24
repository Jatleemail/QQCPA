using System.Security.Claims;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using QQCPA.Server.Components.Layout;
using QQCPA.Server.Components.Pages;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Components;

public class NavMenuTests
{
    private static PermissionService Permissions(params string[] moduleIds)
    {
        var claims = moduleIds
            .Select(id => new Claim("perm", $"{id}:L"))
            .ToArray();
        return PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")));
    }

    private static BunitContext ContextWith(PermissionService permissions)
    {
        var context = new BunitContext();
        context.Services.AddScoped(_ => permissions);
        return context;
    }

    [Fact]
    public void No_module_permission_shows_only_home()
    {
        using var context = ContextWith(Permissions());

        var cut = context.Render<NavMenu>();

        Assert.Contains("首页", cut.Markup);
        Assert.DoesNotContain("客户信息", cut.Markup);
        Assert.DoesNotContain("销售渠道", cut.Markup);
        Assert.DoesNotContain("项目信息", cut.Markup);
        Assert.DoesNotContain("项目报告", cut.Markup);
    }

    [Fact]
    public void Customer_permission_shows_only_customer_module()
    {
        using var context = ContextWith(Permissions("002001"));

        var cut = context.Render<NavMenu>();

        Assert.Contains("客户信息", cut.Markup);
        Assert.DoesNotContain("销售渠道", cut.Markup);
        Assert.DoesNotContain("项目信息", cut.Markup);
        Assert.DoesNotContain("项目报告", cut.Markup);
    }

    [Fact]
    public void Bind_form_requires_account_and_password()
    {
        using var context = new BunitContext();

        var cut = context.Render<Bind>();

        Assert.True(cut.Find("#bind-login-name").HasAttribute("required"));
        Assert.True(cut.Find("#bind-password").HasAttribute("required"));
        Assert.Equal("/auth/bind", cut.Find("form").GetAttribute("action"));
    }
}
