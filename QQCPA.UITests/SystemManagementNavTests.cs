using System;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 系统管理模块的 UI 导航用例（FlaUI.UIA3）。
///
/// 路径：已登录主窗口（liujw）→ 选中「系统管理」根节点(Module_008) → 一级页 OverviewPage
/// → 点击卡片入口按钮（用户/角色/权限查看/部门/机构/字典/流程设置/用户日志/项目编号规则/其他设置）
/// → 弹出对应页面窗口，验证窗口标题与内容渲染。
///
/// 各页面的「新增/修改/删除」交互在 DevExpress 模态体系下无法被 UIA 稳定触发
/// （见记忆 devexpress-barbuttonitem-uia-limitation），故功能与权限验证由后端直测承担
/// （SystemMgmtCrudTests / WorkflowCrudTests）。本文件聚焦 UI 可达性与渲染。
///
/// 入口卡片为带 x:Name 的标准 WPF Button，故以 AutomationId 定位 / Invoke。
/// OverviewPage 用 ShowDialog 弹出模态窗口，故每个用例打开后立即关闭，避免阻塞后续用例。
/// </summary>
[Collection("QQCPA App")]
public class SystemManagementNavTests
{
    private readonly AppFixture _fx;
    private readonly ITestOutputHelper _out;

    public SystemManagementNavTests(AppFixture fx, ITestOutputHelper output)
    {
        _fx = fx;
        _out = output;
    }

    private void RequireLogin()
        => Assert.True(_fx.LoginSucceeded, $"前置登录失败：{_fx.LaunchError}");

    [Fact(DisplayName = "TC-SYSNAV-01 选中系统管理根节点显示一级页 9 个卡片入口（用户日志按权限隐藏）")]
    public void TC_SYSNAV_01_Overview()
    {
        RequireLogin();
        Assert.True(TestNavigator.OpenSystemOverview(_fx, _out), "未能进入系统管理一级页");

        // 一级页应渲染 9 个卡片入口（按 AutomationId 断言其存在）。
        // BtnLog（用户日志）由 UserLogAccess.CanView 控制：仅 admin 或拥有 008014 权限的用户可见。
        // 测试账号 liujw 非 admin 且无 008014 授权，故该卡片隐藏；此处不为其单独授予 008014。
        // 用户日志的可访问性由 UserAuditLogTests.TC_AUDIT_ACCESS_* 后端直测以及管理员账号人工检查覆盖。
        foreach (var id in new[] { "BtnUser", "BtnRole", "BtnAuthority", "BtnOrg", "BtnInstitution",
                                   "BtnDict", "BtnWorkflow", "BtnProjNum", "BtnOther" })
        {
            var btn = UiHelpers.FindById(_fx.MainWindow, id, TimeSpan.FromSeconds(5));
            Assert.True(btn != null, $"系统管理一级页缺少卡片入口「{id}」");
        }
        Assert.Null(UiHelpers.FindById(_fx.MainWindow, "BtnLog", TimeSpan.FromSeconds(1)));
        _out.WriteLine("系统管理一级页 9 个卡片入口均已渲染，用户日志卡片已隐藏 ✓");
        UiHelpers.Capture(_fx.MainWindow, "TC-SYSNAV-01_overview");
    }

    [Theory(DisplayName = "TC-SYSNAV-02~10 点击卡片入口打开对应页面窗口并渲染")]
    [InlineData("BtnUser", "用户管理")]
    [InlineData("BtnRole", "角色管理")]
    [InlineData("BtnAuthority", "权限查看")]
    [InlineData("BtnOrg", "部门管理")]
    [InlineData("BtnInstitution", "机构管理")]
    [InlineData("BtnDict", "字典管理")]
    [InlineData("BtnWorkflow", "流程配置")]
    // BtnLog（用户日志）对 liujw 隐藏：该卡片仅 admin 或 008014 权限用户可见，
    // 权限与页面访问由 UserAuditLogTests.TC_AUDIT_ACCESS_* 及管理员人工检查覆盖，
    // 不为此测试给 liujw/角色授予 008014。
    [InlineData("BtnProjNum", "项目编号规则")]
    [InlineData("BtnOther", "其他设置")]
    public void TC_SYSNAV_OpenSubPage(string entryButtonId, string windowTitle)
    {
        RequireLogin();
        var win = TestNavigator.OpenSystemSubPage(_fx, entryButtonId, windowTitle, _out);
        Assert.True(win != null, $"未能打开「{windowTitle}」窗口");

        // 页面应至少渲染一个可交互内容控件（数据网格 / 树列表 / 列表 / 编辑框 / 按钮），
        // 不同页面控件形态不一，故取并集判定渲染就绪。
        var content = UiHelpers.Poll(() =>
            win!.FindFirstDescendant(cf => cf.ByControlType(ControlType.DataGrid))
            ?? win!.FindFirstDescendant(cf => cf.ByControlType(ControlType.Table))
            ?? win!.FindFirstDescendant(cf => cf.ByControlType(ControlType.Tree))
            ?? win!.FindFirstDescendant(cf => cf.ByControlType(ControlType.List))
            ?? win!.FindFirstDescendant(cf => cf.ByControlType(ControlType.Button)),
            TimeSpan.FromSeconds(20));
        Assert.True(content != null, $"「{windowTitle}」窗口内容未渲染");

        _out.WriteLine($"「{windowTitle}」页面打开并渲染内容控件 ✓");
        UiHelpers.Capture(win!, $"TC-SYSNAV_{windowTitle}");
        try { win!.Close(); } catch { }
        UiHelpers.Sleep(400);
    }
}
