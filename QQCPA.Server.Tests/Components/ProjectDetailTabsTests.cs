using Bunit;
using QQCPA.Server.Components.Pages.Projects.Detail;
using Xunit;

namespace QQCPA.Server.Tests.Components;

public class ProjectDetailTabsTests
{
    private static readonly string[] AllFinanceTabs =
        { "receiveable", "payable", "hasReceived", "hasPayable", "invoice" };

    [Fact]
    public void Renders_tabs_in_required_order()
    {
        using var context = new BunitContext();

        var cut = context.Render<ProjectDetailTabs>(ps => ps
            .Add(p => p.FinanceTabs, AllFinanceTabs)
            .Add(p => p.ChatAllowed, true));

        var labels = cut.FindAll("button[data-tab]")
            .Select(b => b.TextContent.Trim())
            .ToArray();

        Assert.Equal(
            new[] { "基本信息", "群聊", "应收信息", "应付信息", "已收信息", "已付信息", "已开发票", "报告信息" },
            labels);
    }

    [Fact]
    public void Hides_chat_when_not_allowed()
    {
        using var context = new BunitContext();

        var cut = context.Render<ProjectDetailTabs>(ps => ps
            .Add(p => p.FinanceTabs, AllFinanceTabs)
            .Add(p => p.ChatAllowed, false));

        Assert.Empty(cut.FindAll("button[data-tab='chat']"));
    }

    [Fact]
    public void Click_invokes_callback_with_key()
    {
        using var context = new BunitContext();
        string? selected = null;

        var cut = context.Render<ProjectDetailTabs>(ps => ps
            .Add(p => p.FinanceTabs, AllFinanceTabs)
            .Add(p => p.ChatAllowed, true)
            .Add(p => p.ActiveTabChanged, key => selected = key));

        cut.Find("button[data-tab='chat']").Click();

        Assert.Equal("chat", selected);
    }
}
