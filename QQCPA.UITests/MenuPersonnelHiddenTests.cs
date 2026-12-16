using System;
using FlaUI.Core.AutomationElements;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 「人员管理」菜单隐藏（设计 2026-12-16 §1）：MainWindow.HiddenMenuModuleIds 代码级过滤 005001。
///
/// 判别力前提：登录账号 liujw 在库里有 005001 菜单权限（Sys_RoleModule 有记录），
/// 改动前菜单树会出现 Module_005001 节点；改动后必须消失。
/// 「人事管理」根节点 005 因 005004 仍可见而保留 —— 一并断言，防误删整棵子树。
/// </summary>
[Collection("QQCPA App")]
public class MenuPersonnelHiddenTests
{
    private readonly AppFixture _fx;
    private readonly ITestOutputHelper _out;

    public MenuPersonnelHiddenTests(AppFixture fx, ITestOutputHelper output)
    {
        _fx = fx;
        _out = output;
    }

    private void RequireLogin()
        => Assert.True(_fx.LoginSucceeded, $"前置登录失败：{_fx.LaunchError}");

    [Fact(DisplayName = "TC-MENU-01 人员管理菜单隐藏：主窗无 Module_005001，通知通告仍在")]
    public void TC_MENU_01_PersonnelMenuHidden()
    {
        RequireLogin();
        var main = _fx.MainWindow;
        Assert.NotNull(main);

        // 根节点始终可见（同 TestNavigator 各 Open*Overview 的模式）；
        // 子节点在折叠子树里是 UIA 空壳，必须先 Expand 再找。
        var root = UiHelpers.FindById(main, "Module_005", TimeSpan.FromSeconds(15));
        Assert.NotNull(root);

        var treeItem = root.AsTreeItem();
        try { if (treeItem.Patterns.ExpandCollapse.IsSupported) treeItem.Expand(); }
        catch (Exception ex) { _out.WriteLine($"展开人事管理节点异常: {ex.Message}"); }
        UiHelpers.Sleep(500);

        var personnelItems = main.FindAllDescendants(
            cf => cf.ByAutomationId("Module_005001"));
        Assert.Empty(personnelItems);

        var noticeItems = main.FindAllDescendants(
            cf => cf.ByAutomationId("Module_005004"));
        var notice = Assert.Single(noticeItems);

        UiHelpers.Capture(main, "TC-MENU-01_menu");
        _out.WriteLine($"通知通告菜单项存在：{notice.Name}");
    }
}
