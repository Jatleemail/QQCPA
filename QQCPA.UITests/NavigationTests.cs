using System;
using System.Linq;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 导航模块用例：TC-NAV-01 / 02 / 03。
/// 依赖共享主窗口（已用 liujw 登录）。
/// </summary>
[Collection("QQCPA App")]
public class NavigationTests
{
    private readonly AppFixture _fx;
    private readonly ITestOutputHelper _out;

    public NavigationTests(AppFixture fx, ITestOutputHelper output)
    {
        _fx = fx;
        _out = output;
    }

    private void RequireLogin()
        => Assert.True(_fx.LoginSucceeded, $"前置登录失败：{_fx.LaunchError}");

    [Fact(DisplayName = "TC-NAV-01 导航到知识管理一级页")]
    public void TC_NAV_01_NavigateToKnowledge()
    {
        RequireLogin();
        var overview = TestNavigator.OpenKnowledgeOverview(_fx, _out);
        Assert.True(overview, "未能进入知识管理一级页");

        // 一级页应含三个入口按钮
        var btnFile = UiHelpers.FindById(_fx.MainWindow, "BtnFile");
        Assert.NotNull(btnFile);
        UiHelpers.Capture(_fx.MainWindow, "TC-NAV-01_overview");
    }

    [Fact(DisplayName = "TC-NAV-02 打开文件管理二级页")]
    public void TC_NAV_02_OpenFileManagement()
    {
        RequireLogin();
        var win = TestNavigator.OpenFileManagementWindow(_fx, _out);
        Assert.NotNull(win);
        Assert.Contains("文件管理", win!.Title);

        // 工具栏与树、表格都应存在
        var tree = UiHelpers.FindById(win, "FileTreeView");
        var grid = UiHelpers.FindById(win, "FileGridControl");
        Assert.NotNull(tree);
        Assert.NotNull(grid);
        UiHelpers.Capture(win, "TC-NAV-02_filemgmt");

        try { win.Close(); } catch { }
    }

    [Fact(DisplayName = "TC-NAV-03 打开文件搜索页")]
    public void TC_NAV_03_OpenFileSearch()
    {
        RequireLogin();
        var overview = TestNavigator.OpenKnowledgeOverview(_fx, _out);
        Assert.True(overview, "未能进入知识管理一级页");

        var btnSearch = UiHelpers.FindById(_fx.MainWindow, "BtnSearch");
        Assert.NotNull(btnSearch);
        btnSearch!.AsButton().Invoke();

        var win = UiHelpers.FindWindow(_fx.App, _fx.Automation, "文件搜索", TimeSpan.FromSeconds(15));
        Assert.NotNull(win);

        // 搜索条件输入框存在
        var fileName = UiHelpers.FindById(win!, "TxtFileName");
        Assert.NotNull(fileName);
        UiHelpers.Capture(win!, "TC-NAV-03_search");

        try { win!.Close(); } catch { }
    }
}
