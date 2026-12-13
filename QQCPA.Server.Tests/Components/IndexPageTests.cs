using System.Security.Claims;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using QQCPA.Server.Components.Pages;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Components;

public class IndexPageTests
{
    private static PermissionService Permissions(params string[] moduleIds)
    {
        var claims = moduleIds.Select(id => new Claim("perm", $"{id}:L")).ToArray();
        return PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")));
    }

    private static BunitContext ContextWith(PermissionService permissions)
    {
        var context = new BunitContext();
        context.Services.AddScoped(_ => permissions);
        return context;
    }

    [Fact]
    public void Finance_permissions_show_five_finance_cards()
    {
        using var context = ContextWith(Permissions(
            "004001001", "004002", "004004", "004003", "004005"));

        var cut = context.Render<QQCPA.Server.Components.Pages.Index>();

        Assert.Contains("财务总表", cut.Markup);
        Assert.Contains("收款管理", cut.Markup);
        Assert.Contains("付款管理", cut.Markup);
        Assert.Contains("发票管理", cut.Markup);
        Assert.Contains("发票冲销", cut.Markup);
        Assert.DoesNotContain("暂无任何模块权限", cut.Markup);
    }

    [Fact]
    public void Finance_cards_hide_without_finance_permissions()
    {
        using var context = ContextWith(Permissions("003002"));

        var cut = context.Render<QQCPA.Server.Components.Pages.Index>();

        Assert.Contains("项目信息", cut.Markup);
        Assert.DoesNotContain("财务总表", cut.Markup);
        Assert.DoesNotContain("收款管理", cut.Markup);
    }

    [Fact]
    public void No_permissions_shows_empty_message()
    {
        using var context = ContextWith(Permissions());

        var cut = context.Render<QQCPA.Server.Components.Pages.Index>();

        Assert.Contains("暂无任何模块权限", cut.Markup);
    }
}
