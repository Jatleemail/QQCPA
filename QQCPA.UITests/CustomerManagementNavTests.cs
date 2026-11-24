using System;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 客户管理三模块的 UI 导航用例（FlaUI.UIA3）：客户信息 / 合同信息 / 销售渠道。
///
/// 路径：已登录主窗口（liujw）→ 选中「客户管理」根节点(Module_002) → 一级页 OverviewPage
/// → 点击入口按钮(BtnCustomer/BtnContract/BtnChannel) → 弹出对应列表页窗口，验证其
/// 数据网格(GridControl)正确渲染。
///
/// 入口按钮为标准 WPF Button（可被 UIA Invoke）；列表页内「新增/编辑/删除」为 DevExpress
/// BarButtonItem，无法被 UIA 触发（见记忆 devexpress-barbuttonitem-uia-limitation），
/// 其增删改查与权限的功能验证由后端直测承担（Customer/Contract/SalesChannelCrudTests）。
/// 本文件聚焦 UI 可达性与渲染。
/// 2026-11-24 更正：本机探针实测 BarButtonItem 的 UIA Invoke 可触发 ItemClick（见 2026-11-24
/// 计划「探针结果」节）；本文件仍聚焦导航/渲染，CRUD 由既有后端直测承担，暂不改为 UI 点击。
/// </summary>
[Collection("QQCPA App")]
public class CustomerManagementNavTests
{
    private readonly AppFixture _fx;
    private readonly ITestOutputHelper _out;

    public CustomerManagementNavTests(AppFixture fx, ITestOutputHelper output)
    {
        _fx = fx;
        _out = output;
    }

    private void RequireLogin()
        => Assert.True(_fx.LoginSucceeded, $"前置登录失败：{_fx.LaunchError}");

    /// <summary>在弹出的列表页窗口中等待数据网格渲染。</summary>
    private AutomationElement? FindGridIn(Window win)
        => UiHelpers.Poll(() =>
            win.FindFirstDescendant(cf => cf.ByControlType(ControlType.DataGrid))
            ?? win.FindFirstDescendant(cf => cf.ByControlType(ControlType.Table)),
            TimeSpan.FromSeconds(15));

    [Fact(DisplayName = "TC-CUSTNAV-01 打开客户信息列表页并渲染数据网格")]
    public void TC_CUSTNAV_01_CustomerList()
    {
        RequireLogin();
        var win = TestNavigator.OpenCustomerSubPage(_fx, "BtnCustomer", "客户组织", _out);
        Assert.NotNull(win);
        var grid = FindGridIn(win!);
        Assert.NotNull(grid);
        UiHelpers.Capture(win!, "TC-CUSTNAV-01_customer");
        try { win!.Close(); } catch { }
    }

    [Fact(DisplayName = "TC-CUSTNAV-02 打开合同信息列表页并渲染数据网格")]
    public void TC_CUSTNAV_02_ContractList()
    {
        RequireLogin();
        var win = TestNavigator.OpenCustomerSubPage(_fx, "BtnContract", "合同管理", _out);
        Assert.NotNull(win);
        var grid = FindGridIn(win!);
        Assert.NotNull(grid);
        UiHelpers.Capture(win!, "TC-CUSTNAV-02_contract");
        try { win!.Close(); } catch { }
    }

    [Fact(DisplayName = "TC-CUSTNAV-03 打开销售渠道列表页并渲染数据网格")]
    public void TC_CUSTNAV_03_SalesChannelList()
    {
        RequireLogin();
        var win = TestNavigator.OpenCustomerSubPage(_fx, "BtnChannel", "销售渠道", _out);
        Assert.NotNull(win);
        var grid = FindGridIn(win!);
        Assert.NotNull(grid);

        // 销售渠道页的搜索面板默认隐藏（2026-09 起可由「搜索面板」按钮切换显隐），
        // UIA 里找不到 TxtKeyword 是预期行为；这里只做信息性探测，不作断言
        var keyword = win!.FindFirstDescendant(cf => cf.ByAutomationId("TxtKeyword"));
        if (keyword != null)
            _out.WriteLine("销售渠道页关键字搜索框已渲染 ✓");

        UiHelpers.Capture(win!, "TC-CUSTNAV-03_channel");
        try { win!.Close(); } catch { }
    }
}
