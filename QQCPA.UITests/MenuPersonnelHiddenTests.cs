using QQCPA.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Controls;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 「人员管理」菜单隐藏（设计 2026-12-16 §1）：MainWindow.HiddenMenuModuleIds 代码级过滤 005001。
///
/// 判别力前提：登录账号 liujw 在库里有 005001 菜单权限（Sys_RoleModule 有记录），
/// 改动前菜单树会出现 Module_005001 节点；改动后必须消失。
/// 「人事管理」根节点 005 因 005004 仍可见而保留 —— 一并断言，防误删整棵子树。
///
/// in-proc STA 直测：构造真实 MainWindow（已登录），调用真实 BuildMenuTree 后遍历 MenuTree.Items
/// 的 AutomationId。不用 FlaUI 共享 AppFixture：同集合其它导航测试跑过之后，UIA 对展开的子树
/// 不暴露子节点（实测 Expanded 但 0 子节点），整批并跑时会假失败。
/// </summary>
[Collection("QQCPA Backend")]
public class MenuPersonnelHiddenTests
{
    private readonly ITestOutputHelper _out;

    public MenuPersonnelHiddenTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-MENU-01 人员管理菜单隐藏：菜单树无 Module_005001，通知通告仍在")]
    public void TC_MENU_01_PersonnelMenuHidden()
    {
        BackendSession.LoginAsTestUser();

        var (allIds, root005Children) = RunOnSta(() =>
        {
            var window = new MainWindow();
            window.BuildMenuTree();

            var all = new List<string>();
            void Walk(TreeViewItem item)
            {
                all.Add(AutomationProperties.GetAutomationId(item));
                foreach (var child in item.Items.OfType<TreeViewItem>())
                    Walk(child);
            }

            var roots = window.MenuTreeForTest.Items.OfType<TreeViewItem>().ToList();
            foreach (var root in roots)
                Walk(root);

            var children005 = roots
                .Where(r => AutomationProperties.GetAutomationId(r) == "Module_005")
                .SelectMany(r => r.Items.OfType<TreeViewItem>())
                .Select(c => AutomationProperties.GetAutomationId(c))
                .ToList();

            return (all, children005);
        });

        _out.WriteLine("菜单项: " + string.Join(",", allIds));
        _out.WriteLine("人事管理子项: " + string.Join(",", root005Children));

        Assert.DoesNotContain("Module_005001", allIds);
        Assert.Contains("Module_005", allIds);
        Assert.Contains("Module_005004", allIds);
        Assert.DoesNotContain("Module_005001", root005Children);
        Assert.Contains("Module_005004", root005Children);
    }

    private static T RunOnSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { result = action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(60)))
            throw new TimeoutException("STA 线程未在 60 秒内完成");
        if (error != null)
            throw new InvalidOperationException("STA 线程执行失败：" + error.Message, error);
        return result;
    }
}
