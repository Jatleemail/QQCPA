using System;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 项目信息模块的 UI 导航用例（FlaUI.UIA3）。
///
/// 路径：已登录主窗口（liujw）→ 选中「项目管理」根节点(Module_003) → 一级页 OverviewPage
/// → 点击「项目列表」入口按钮(BtnProjectList) → 弹出项目列表页窗口(标题「项目列表」)，
/// 验证其数据网格(ProjectGrid)正确渲染。
///
/// 项目列表页的「新增/修改/删除」为标准 WPF Button（Click 事件，可被 UIA Invoke），
/// 但其增删改查对真实库有写副作用、且依赖 ProjectWindow 多 Tab 复杂表单交互，
/// 故功能与权限验证由后端直测承担（ProjectCrudTests）。本文件聚焦 UI 可达性与渲染。
/// </summary>
[Collection("QQCPA App")]
public class ProjectManagementNavTests
{
    private readonly AppFixture _fx;
    private readonly ITestOutputHelper _out;

    public ProjectManagementNavTests(AppFixture fx, ITestOutputHelper output)
    {
        _fx = fx;
        _out = output;
    }

    private void RequireLogin()
        => Assert.True(_fx.LoginSucceeded, $"前置登录失败：{_fx.LaunchError}");

    [Fact(DisplayName = "TC-PROJNAV-01 打开项目信息列表页并渲染数据网格")]
    public void TC_PROJNAV_01_ProjectList()
    {
        RequireLogin();
        var win = TestNavigator.OpenProjectListPage(_fx, _out);
        Assert.NotNull(win);

        // 等待数据网格渲染（DevExpress GridControl → UIA DataGrid/Table）
        var grid = UiHelpers.Poll(() =>
            win!.FindFirstDescendant(cf => cf.ByControlType(ControlType.DataGrid))
            ?? win!.FindFirstDescendant(cf => cf.ByControlType(ControlType.Table)),
            TimeSpan.FromSeconds(20));
        Assert.NotNull(grid);

        UiHelpers.Capture(win!, "TC-PROJNAV-01_project");
        try { win!.Close(); } catch { }
    }

    [Fact(DisplayName = "TC-PROJNAV-02 项目列表页工具栏新增/修改/删除按钮渲染")]
    public void TC_PROJNAV_02_ToolbarButtons()
    {
        RequireLogin();
        var win = TestNavigator.OpenProjectListPage(_fx, _out);
        Assert.NotNull(win);

        // 工具栏按钮为标准 WPF Button，x:Name 暴露为 AutomationId
        var createBtn = UiHelpers.FindById(win!, "CreateButton", TimeSpan.FromSeconds(10));
        var modifyBtn = win!.FindFirstDescendant(cf => cf.ByAutomationId("ModifyButton"));
        var deleteBtn = win!.FindFirstDescendant(cf => cf.ByAutomationId("DeleteButton"));

        Assert.NotNull(createBtn);
        Assert.NotNull(modifyBtn);
        Assert.NotNull(deleteBtn);
        _out.WriteLine("项目列表页新增/修改/删除按钮均已渲染 ✓");

        UiHelpers.Capture(win!, "TC-PROJNAV-02_toolbar");
        try { win!.Close(); } catch { }
    }
}
