using System;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 财务管理模块的 UI 导航用例（FlaUI.UIA3）。
///
/// 路径：已登录主窗口（liujw）→ 选中「财务管理」根节点(Module_004) → 一级页 OverviewPage
/// → 点击入口按钮（发票管理/实收管理/已收记录/实付管理/已付记录 …）→ 弹出对应列表页窗口，
/// 验证其数据网格(DevExpress GridControl → UIA DataGrid/Table)正确渲染。
///
/// 各列表页的「新增/修改/删除」为 DevExpress BarButtonItem（ItemClick 无法被 UIA 触发，
/// 见记忆 devexpress-barbuttonitem-uia-limitation），故功能与权限验证由后端直测承担
/// （FinanceCrudTests）。本文件聚焦 UI 可达性与渲染。
///
/// 入口按钮均为标准 WPF Button 但未设 x:Name，故以 Content 文本（UIA Name）定位 / Invoke。
/// OverviewPage 用 ShowDialog 弹出模态窗口，故每个用例打开后立即关闭，避免阻塞后续用例。
/// 2026-11-24 更正：本机探针实测 BarButtonItem 的 UIA Invoke 可触发 ItemClick（见 2026-11-24
/// 计划「探针结果」节）；本文件仍聚焦导航/渲染，CRUD/权限由既有后端直测承担，暂不改为 UI 点击。
/// </summary>
[Collection("QQCPA App")]
public class FinanceManagementNavTests
{
    private readonly AppFixture _fx;
    private readonly ITestOutputHelper _out;

    public FinanceManagementNavTests(AppFixture fx, ITestOutputHelper output)
    {
        _fx = fx;
        _out = output;
    }

    private void RequireLogin()
        => Assert.True(_fx.LoginSucceeded, $"前置登录失败：{_fx.LaunchError}");

    [Fact(DisplayName = "TC-FINNAV-01 选中财务管理根节点显示一级页入口")]
    public void TC_FINNAV_01_Overview()
    {
        RequireLogin();
        Assert.True(TestNavigator.OpenFinanceOverview(_fx, _out), "未能进入财务管理一级页");

        // 一级页应渲染三组入口按钮（发票/收款/付款），逐一以文本断言其存在
        // 入口按钮文案以 OverviewPage.xaml 为准（收款管理/付款管理）；
        // 弹窗标题仍是「实收管理/实付管理」，见 OverviewPage.BtnRealCollection_Click 等。
        foreach (var label in new[] { "发票管理", "合同财务总表", "项目财务总表",
                                      "收款管理", "已收记录", "付款管理", "已付记录" })
        {
            var btn = UiHelpers.FindByName(_fx.MainWindow, label, TimeSpan.FromSeconds(5));
            Assert.True(btn != null, $"财务一级页缺少入口按钮「{label}」");
        }
        _out.WriteLine("财务管理一级页 7 个入口按钮均已渲染 ✓");
        UiHelpers.Capture(_fx.MainWindow, "TC-FINNAV-01_overview");
    }

    [Theory(DisplayName = "TC-FINNAV-02 点击入口按钮打开列表页并渲染数据网格")]
    [InlineData("发票管理", "发票管理")]
    [InlineData("收款管理", "实收管理")]
    [InlineData("付款管理", "实付管理")]
    [InlineData("已收记录", "已收记录")]
    [InlineData("已付记录", "已付记录")]
    public void TC_FINNAV_02_OpenListPage(string buttonText, string windowTitle)
    {
        RequireLogin();
        var win = TestNavigator.OpenFinanceSubPage(_fx, buttonText, windowTitle, _out);
        Assert.True(win != null, $"未能打开「{windowTitle}」窗口");

        var grid = UiHelpers.Poll(() =>
            win!.FindFirstDescendant(cf => cf.ByControlType(ControlType.DataGrid))
            ?? win!.FindFirstDescendant(cf => cf.ByControlType(ControlType.Table)),
            TimeSpan.FromSeconds(20));
        Assert.True(grid != null, $"「{windowTitle}」窗口数据网格未渲染");

        _out.WriteLine($"「{windowTitle}」列表页打开并渲染数据网格 ✓");
        UiHelpers.Capture(win!, $"TC-FINNAV-02_{windowTitle}");
        try { win!.Close(); } catch { }
        UiHelpers.Sleep(400);
    }

    [Fact(DisplayName = "TC-FINNAV-04 项目财务总表端到端打开耗时 < 3 秒")]
    public void TC_FINNAV_04_ProjectSummary_LoadTime()
    {
        RequireLogin();
        Assert.True(TestNavigator.OpenFinanceOverview(_fx, _out), "未能进入财务管理一级页");

        var btn = UiHelpers.FindByNameAndType(_fx.MainWindow, "项目财务总表",
            ControlType.Button, TimeSpan.FromSeconds(10));
        Assert.True(btn != null, "未找到入口按钮「项目财务总表」");

        var sw = System.Diagnostics.Stopwatch.StartNew();
        btn!.AsButton().Invoke();
        var win = UiHelpers.FindWindowAnywhere(_fx.App, _fx.Automation, "项目财务汇总",
            TimeSpan.FromSeconds(60));
        var windowMs = sw.ElapsedMilliseconds;
        Assert.True(win != null, "未能打开「项目财务汇总」窗口");

        var grid = UiHelpers.Poll(() =>
            win!.FindFirstDescendant(cf => cf.ByControlType(ControlType.DataGrid))
            ?? win!.FindFirstDescendant(cf => cf.ByControlType(ControlType.Table)),
            TimeSpan.FromSeconds(60));
        sw.Stop();
        _out.WriteLine($"项目财务汇总：窗口出现={windowMs}ms；网格渲染累计={sw.ElapsedMilliseconds}ms");

        try { win!.Close(); } catch { }
        Assert.True(grid != null, "数据网格未渲染");
        Assert.True(sw.ElapsedMilliseconds < 3000,
            $"项目财务总表端到端打开 {sw.ElapsedMilliseconds}ms，超过 3 秒目标");
    }

    [Theory(DisplayName = "TC-FINNAV-03 财务汇总/项目财务汇总页可打开")]
    [InlineData("合同财务总表", "财务汇总")]
    [InlineData("项目财务总表", "项目财务汇总")]
    public void TC_FINNAV_03_OpenSummaryPage(string buttonText, string windowTitle)
    {
        RequireLogin();
        var win = TestNavigator.OpenFinanceSubPage(_fx, buttonText, windowTitle, _out);
        Assert.True(win != null, $"未能打开「{windowTitle}」窗口");

        _out.WriteLine($"「{windowTitle}」汇总页打开 ✓");
        UiHelpers.Capture(win!, $"TC-FINNAV-03_{windowTitle}");
        try { win!.Close(); } catch { }
        UiHelpers.Sleep(400);
    }

    [Fact(DisplayName = "TC-FINNAV-05 菜单模块 004005 解析到发票冲销列表页并渲染数据网格")]
    public void TC_FINNAV_05_InvoiceReversalListPage()
    {
        RequireLogin();

        // 前面的用例打开/关闭了模态列表窗口，主窗口可能不在前台；切菜单前先把它提到前台。
        try { _fx.MainWindow.SetForeground(); } catch { }
        try
        {
            var handle = _fx.MainWindow.Properties.NativeWindowHandle.Value;
            UiHelpers.ForceForeground((IntPtr)handle);
        }
        catch { }
        UiHelpers.Sleep(500);

        // DevExpress 树在其它用例（尤其模态窗口关闭后）进入虚拟化状态，根节点子项
        // 不会出现在 UIA 树中（ExpandCollapse 只改状态、不实体化子项），无法直接 Select。
        // 故走树内键盘导航：选中财务根节点 → 右箭头展开 → 向下逐项经过
        // 004001/004002/004003/004004/004005（选中即导航），每步等待页面切换完成。
        var root = UiHelpers.FindById(_fx.MainWindow, "Module_004", TimeSpan.FromSeconds(15));
        Assert.True(root != null, "未找到财务管理菜单节点 Module_004");

        var tree = UiHelpers.FindByType(_fx.MainWindow, ControlType.Tree, TimeSpan.FromSeconds(5));
        try { tree?.Focus(); } catch { }
        try { root.AsTreeItem().Select(); } catch { }
        UiHelpers.Sleep(400);
        try { root.Focus(); } catch { }
        try { root.Click(); } catch { }
        UiHelpers.Sleep(300);

        Keyboard.Press(VirtualKeyShort.RIGHT);   // 展开财务子菜单
        UiHelpers.Sleep(1000);

        // 子项不暴露到 UIA，无法直接 Select；用向下键依次经过
        // 004001→004002→004003→004004→004005（选中即导航），逐步检查页面标识。
        AutomationElement? page = null;
        for (var i = 0; i < 6 && page == null; i++)
        {
            Keyboard.Press(VirtualKeyShort.DOWN);
            UiHelpers.Sleep(900);
            page = UiHelpers.FindById(_fx.MainWindow, "InvoiceReversalListPage",
                TimeSpan.FromSeconds(2));
        }

        // ContentArea 应解析为 QQCPA.Views.FinanceManagement.InvoiceReversalListPage。
        // 页面根元素以 AutomationProperties.AutomationId 暴露同名标识，作为 UIA 侧的类型落点。
        Assert.True(page != null, "模块 004005 未解析到 InvoiceReversalListPage 页面");

        var grid = UiHelpers.Poll(() =>
            _fx.MainWindow.FindFirstDescendant(cf => cf.ByControlType(ControlType.DataGrid))
            ?? _fx.MainWindow.FindFirstDescendant(cf => cf.ByControlType(ControlType.Table)),
            TimeSpan.FromSeconds(20));
        Assert.True(grid != null, "发票冲销列表页数据网格未渲染");

        _out.WriteLine("模块 004005 已解析到 InvoiceReversalListPage 并渲染数据网格 ✓");
        UiHelpers.Capture(_fx.MainWindow, "TC-FINNAV-05_invoice_reversal");
    }
}
