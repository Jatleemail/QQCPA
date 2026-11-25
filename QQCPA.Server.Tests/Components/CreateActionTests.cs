using System.Security.Claims;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using QQCPA.Server.Components.Shared;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Components;

public class CreateActionTests
{
    private static PermissionService Permissions(params string[] flags) =>
        PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            flags.Select(flag => new Claim("perm", flag)), "Test")));

    [Fact]
    public void Renders_create_link_with_create_permission()
    {
        using var context = new BunitContext();
        context.Services.AddScoped(_ => Permissions("002001:LC"));

        var cut = context.Render<CreateAction>(p => p
            .Add(x => x.ModuleId, "002001")
            .Add(x => x.Href, "/customers/new")
            .Add(x => x.Text, "新建客户"));

        var link = cut.Find("a.create-button");
        Assert.Equal("/customers/new", link.GetAttribute("href"));
        Assert.Contains("新建客户", link.TextContent);
    }

    [Fact]
    public void Hides_create_link_without_create_permission()
    {
        using var context = new BunitContext();
        context.Services.AddScoped(_ => Permissions("002001:L"));

        var cut = context.Render<CreateAction>(p => p
            .Add(x => x.ModuleId, "002001")
            .Add(x => x.Href, "/customers/new"));

        Assert.Empty(cut.FindAll("a.create-button"));
    }
}
