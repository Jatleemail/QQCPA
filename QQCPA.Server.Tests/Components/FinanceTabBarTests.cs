using Bunit;
using QQCPA.Server.Components.Shared;
using Xunit;

namespace QQCPA.Server.Tests.Components;

public class FinanceTabBarTests
{
    private static readonly (string Key, string Text)[] Tabs =
    {
        ("master", "实收列表"),
        ("details", "已收信息"),
    };

    [Fact]
    public void Renders_tabs_and_marks_active()
    {
        using var context = new BunitContext();

        var cut = context.Render<FinanceTabBar>(ps => ps
            .Add(p => p.Tabs, Tabs)
            .Add(p => p.ActiveKey, "details"));

        var buttons = cut.FindAll("button[data-tab]");
        Assert.Equal(new[] { "实收列表", "已收信息" }, buttons.Select(b => b.TextContent.Trim()));
        Assert.Contains("active", cut.Find("button[data-tab='details']").ClassList);
        Assert.DoesNotContain("active", cut.Find("button[data-tab='master']").ClassList);
    }

    [Fact]
    public void Click_invokes_callback_with_key()
    {
        using var context = new BunitContext();
        string? selected = null;

        var cut = context.Render<FinanceTabBar>(ps => ps
            .Add(p => p.Tabs, Tabs)
            .Add(p => p.ActiveKeyChanged, key => selected = key));

        cut.Find("button[data-tab='details']").Click();

        Assert.Equal("details", selected);
    }
}
