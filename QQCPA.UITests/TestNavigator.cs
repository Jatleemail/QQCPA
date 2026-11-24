using System;
using System.Linq;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 导航辅助：在已登录主窗口中展开菜单进入「知识管理」一级页，并打开文件管理二级窗口。
/// </summary>
public static class TestNavigator
{
    /// <summary>
    /// 选中菜单树中的「知识管理」节点，使 ContentArea 显示 OverviewPage。
    /// 返回一级页是否成功显示（以 BtnFile 入口按钮出现为准）。
    /// </summary>
    public static bool OpenKnowledgeOverview(AppFixture fx, ITestOutputHelper? log = null)
    {
        var main = fx.MainWindow;

        // 已经在一级页则直接返回
        if (UiHelpers.FindById(main, "BtnFile", TimeSpan.FromSeconds(2)) != null)
            return true;

        // 在菜单树中找到「知识管理」节点：优先 AutomationId(Module_006)，回退按名称含「知识」
        var node = UiHelpers.Poll(() =>
        {
            var byId = main.FindFirstDescendant(cf => cf.ByAutomationId("Module_006"));
            if (byId != null) return byId;

            var items = main.FindAllDescendants(cf => cf.ByControlType(ControlType.TreeItem));
            return items.FirstOrDefault(i =>
            {
                try { return i.Name?.Contains("知识") == true; }
                catch { return false; }
            });
        }, TimeSpan.FromSeconds(20));

        if (node == null)
        {
            log?.WriteLine("未找到「知识管理」菜单节点");
            return false;
        }

        try
        {
            var treeItem = node.AsTreeItem();
            treeItem.Select();
            UiHelpers.Sleep(300);
            // 选中即触发导航；若有子节点也展开以便观察
            try { if (treeItem.Patterns.ExpandCollapse.IsSupported) treeItem.Expand(); } catch { }
        }
        catch (Exception ex)
        {
            log?.WriteLine($"选择知识管理节点异常: {ex.Message}");
        }

        // 等待一级页入口按钮出现
        return UiHelpers.FindById(main, "BtnFile", TimeSpan.FromSeconds(15)) != null;
    }

    /// <summary>进入一级页后点击「文件管理」，返回弹出的文件管理窗口。</summary>
    public static FlaUI.Core.AutomationElements.Window? OpenFileManagementWindow(AppFixture fx, ITestOutputHelper? log = null)
    {
        if (!OpenKnowledgeOverview(fx, log))
            return null;

        var btnFile = UiHelpers.FindById(fx.MainWindow, "BtnFile", TimeSpan.FromSeconds(10));
        if (btnFile == null)
        {
            log?.WriteLine("未找到「文件管理」入口按钮");
            return null;
        }

        btnFile.AsButton().Invoke();
        return UiHelpers.FindWindow(fx.App, fx.Automation, "文件管理", TimeSpan.FromSeconds(15));
    }

    /// <summary>
    /// 进入「客户管理」一级页（选中根节点 Module_002 → ContentArea 显示 OverviewPage）。
    /// 根节点始终可见，无需展开子树，规避 DevExpress 树子节点虚拟化/状态不可靠问题。
    /// 返回一级页是否就绪（以三个入口按钮之一出现为准）。
    /// </summary>
    public static bool OpenCustomerOverview(AppFixture fx, ITestOutputHelper? log = null)
    {
        var main = fx.MainWindow;
        if (UiHelpers.FindById(main, "BtnCustomer", TimeSpan.FromSeconds(2)) != null)
            return true;

        var root = UiHelpers.FindById(main, "Module_002", TimeSpan.FromSeconds(15));
        if (root == null)
        {
            log?.WriteLine("未找到「客户管理」根节点 Module_002");
            return false;
        }
        try { root.AsTreeItem().Select(); UiHelpers.Sleep(500); }
        catch (Exception ex) { log?.WriteLine($"选中客户管理根节点异常: {ex.Message}"); }

        return UiHelpers.FindById(main, "BtnCustomer", TimeSpan.FromSeconds(15)) != null;
    }

    /// <summary>
    /// 进入客户管理一级页后，点击入口按钮打开对应列表页弹窗。
    /// OverviewPage 的入口按钮为标准 WPF Button（可被 UIA Invoke，区别于列表页内 BarButtonItem），
    /// 点击后以 ShowDialog 弹出列表页窗口（标题：客户组织 / 合同管理 / 销售渠道）。
    /// </summary>
    /// <param name="entryButtonId">BtnCustomer / BtnContract / BtnChannel</param>
    /// <param name="windowTitle">客户组织 / 合同管理 / 销售渠道</param>
    public static FlaUI.Core.AutomationElements.Window? OpenCustomerSubPage(
        AppFixture fx, string entryButtonId, string windowTitle, ITestOutputHelper? log = null)
    {
        if (!OpenCustomerOverview(fx, log))
            return null;

        var btn = UiHelpers.FindById(fx.MainWindow, entryButtonId, TimeSpan.FromSeconds(10));
        if (btn == null)
        {
            log?.WriteLine($"未找到入口按钮 {entryButtonId}");
            return null;
        }

        btn.AsButton().Invoke();
        return UiHelpers.FindWindowAnywhere(fx.App, fx.Automation, windowTitle, TimeSpan.FromSeconds(15));
    }

    /// <summary>
    /// 进入「项目管理」一级页（选中根节点 Module_003 → ContentArea 显示 OverviewPage）。
    /// 与客户管理同理，走根节点而非展开子树，规避 DevExpress 树子节点不可靠问题。
    /// 返回一级页是否就绪（以「项目列表」入口按钮 BtnProjectList 出现为准）。
    /// </summary>
    public static bool OpenProjectOverview(AppFixture fx, ITestOutputHelper? log = null)
    {
        var main = fx.MainWindow;
        if (UiHelpers.FindById(main, "BtnProjectList", TimeSpan.FromSeconds(2)) != null)
            return true;

        var root = UiHelpers.FindById(main, "Module_003", TimeSpan.FromSeconds(15));
        if (root == null)
        {
            log?.WriteLine("未找到「项目管理」根节点 Module_003");
            return false;
        }
        try { root.AsTreeItem().Select(); UiHelpers.Sleep(500); }
        catch (Exception ex) { log?.WriteLine($"选中项目管理根节点异常: {ex.Message}"); }

        return UiHelpers.FindById(main, "BtnProjectList", TimeSpan.FromSeconds(15)) != null;
    }

    /// <summary>
    /// 进入项目管理一级页后，点击「项目列表」入口按钮打开项目信息列表页弹窗（标题「项目列表」）。
    /// 入口按钮为标准 WPF Button（可被 UIA Invoke）。
    /// </summary>
    public static FlaUI.Core.AutomationElements.Window? OpenProjectListPage(
        AppFixture fx, ITestOutputHelper? log = null)
    {
        if (!OpenProjectOverview(fx, log))
            return null;

        var btn = UiHelpers.FindById(fx.MainWindow, "BtnProjectList", TimeSpan.FromSeconds(10));
        if (btn == null)
        {
            log?.WriteLine("未找到「项目列表」入口按钮 BtnProjectList");
            return null;
        }

        btn.AsButton().Invoke();
        return UiHelpers.FindWindowAnywhere(fx.App, fx.Automation, "项目列表", TimeSpan.FromSeconds(15));
    }

    /// <summary>
    /// 进入「财务管理」一级页（选中根节点 Module_004 → ContentArea 显示 OverviewPage）。
    /// 与客户/项目管理同理，走根节点而非展开子树，规避 DevExpress 树子节点不可靠问题。
    /// 财务 OverviewPage 的入口按钮为标准 WPF Button 但未设 x:Name，故以按钮文本（Content）
    /// 作为就绪判据（如「发票管理」）。
    /// </summary>
    public static bool OpenFinanceOverview(AppFixture fx, ITestOutputHelper? log = null)
    {
        var main = fx.MainWindow;
        if (UiHelpers.FindByNameAndType(main, "发票管理", ControlType.Button, TimeSpan.FromSeconds(2)) != null)
            return true;

        var root = UiHelpers.FindById(main, "Module_004", TimeSpan.FromSeconds(15));
        if (root == null)
        {
            log?.WriteLine("未找到「财务管理」根节点 Module_004");
            return false;
        }
        try { root.AsTreeItem().Select(); UiHelpers.Sleep(500); }
        catch (Exception ex) { log?.WriteLine($"选中财务管理根节点异常: {ex.Message}"); }

        // 注意：OverviewPage 中「发票管理/收款管理/付款管理」既是分组标题 TextBlock 又是按钮文本，
        // 故就绪判据须限定 Button 控件类型，避免命中不可点击的标题 TextBlock。
        return UiHelpers.FindByNameAndType(main, "发票管理", ControlType.Button, TimeSpan.FromSeconds(15)) != null;
    }

    /// <summary>
    /// 进入财务管理一级页后，点击指定文本的入口按钮打开对应列表页弹窗。
    /// OverviewPage 入口按钮为标准 WPF Button（Content 文本即 UIA Name，可被 Invoke），
    /// 点击后以 ShowDialog 弹出列表页窗口（标题见 <paramref name="windowTitle"/>）。
    /// 注意：列表页内的「新增/修改/删除」工具栏为 DevExpress BarButtonItem，无法被 UIA 触发，
    /// 故仅用于打开窗口验证渲染；CRUD/权限由后端直测承担。
    /// 2026-11-24 更正：本机探针实测 BarButtonItem 的 UIA Invoke 可触发 ItemClick（见 2026-11-24
    /// 计划「探针结果」节）；本方法仍仅用于打开窗口验证渲染，CRUD/权限继续由后端直测承担。
    /// </summary>
    /// <param name="buttonText">入口按钮文本：发票管理 / 实收管理 / 已收记录 / 实付管理 / 已付记录 等</param>
    /// <param name="windowTitle">弹窗标题：发票管理 / 实收管理 / 已收记录 / 实付管理 / 已付记录 / 财务汇总 / 项目财务汇总</param>
    public static FlaUI.Core.AutomationElements.Window? OpenFinanceSubPage(
        AppFixture fx, string buttonText, string windowTitle, ITestOutputHelper? log = null)
    {
        if (!OpenFinanceOverview(fx, log))
            return null;

        var btn = UiHelpers.FindByNameAndType(fx.MainWindow, buttonText, ControlType.Button, TimeSpan.FromSeconds(10));
        if (btn == null)
        {
            log?.WriteLine($"未找到入口按钮「{buttonText}」");
            return null;
        }

        btn.AsButton().Invoke();
        return UiHelpers.FindWindowAnywhere(fx.App, fx.Automation, windowTitle, TimeSpan.FromSeconds(15));
    }

    /// <summary>
    /// 进入「系统管理」一级页（选中根节点 Module_008 → ContentArea 显示 OverviewPage）。
    /// 与客户/项目/财务管理同理，走根节点而非展开子树，规避 DevExpress 树子节点不可靠问题。
    /// 系统管理 OverviewPage 的入口为带 x:Name 的标准 WPF 卡片 Button，故以 AutomationId
    /// (BtnUser) 出现为就绪判据。
    /// </summary>
    public static bool OpenSystemOverview(AppFixture fx, ITestOutputHelper? log = null)
    {
        var main = fx.MainWindow;
        if (UiHelpers.FindById(main, "BtnUser", TimeSpan.FromSeconds(2)) != null)
            return true;

        var root = UiHelpers.FindById(main, "Module_008", TimeSpan.FromSeconds(15));
        if (root == null)
        {
            log?.WriteLine("未找到「系统管理」根节点 Module_008");
            return false;
        }
        try { root.AsTreeItem().Select(); UiHelpers.Sleep(500); }
        catch (Exception ex) { log?.WriteLine($"选中系统管理根节点异常: {ex.Message}"); }

        return UiHelpers.FindById(main, "BtnUser", TimeSpan.FromSeconds(15)) != null;
    }

    /// <summary>
    /// 进入系统管理一级页后，点击指定 AutomationId 的卡片入口按钮打开对应页面窗口。
    /// OverviewPage 卡片为标准 WPF Button（可被 UIA Invoke），点击后以 ShowDialog 弹出
    /// ThemedWindow（标题见 <paramref name="windowTitle"/>）。
    /// 注意：页面内的「新增/修改/删除」交互在 DevExpress 模态体系下无法被 UIA 稳定触发，
    /// 故本方法仅用于打开窗口验证渲染；CRUD/权限由后端直测承担。
    /// 2026-11-24 更正：本机探针实测 BarButtonItem 的 UIA Invoke 可触发 ItemClick（见 2026-11-24
    /// 计划「探针结果」节）；页面内模态编辑交互仍可能难驱动，故保留谨慎口径，CRUD/权限继续由后端直测承担。
    /// </summary>
    /// <param name="entryButtonId">卡片按钮 x:Name：BtnUser/BtnRole/BtnAuthority/BtnOrg/BtnInstitution/BtnDict/BtnWorkflow/BtnLog/BtnProjNum/BtnOther</param>
    /// <param name="windowTitle">弹窗标题：用户管理/角色管理/权限查看/部门管理/机构管理/字典管理/流程配置/用户日志/项目编号规则/其他设置</param>
    public static FlaUI.Core.AutomationElements.Window? OpenSystemSubPage(
        AppFixture fx, string entryButtonId, string windowTitle, ITestOutputHelper? log = null)
    {
        if (!OpenSystemOverview(fx, log))
            return null;

        var btn = UiHelpers.FindById(fx.MainWindow, entryButtonId, TimeSpan.FromSeconds(10));
        if (btn == null)
        {
            log?.WriteLine($"未找到入口按钮 {entryButtonId}");
            return null;
        }

        btn.AsButton().Invoke();
        return UiHelpers.FindWindowAnywhere(fx.App, fx.Automation, windowTitle, TimeSpan.FromSeconds(15));
    }

    /// <summary>
    /// 菜单项已在 MainWindow.CreateTreeViewItem 显式设置 AutomationId="Module_{编码}"。
    /// 父节点会被先展开，再选中目标子节点。
    /// 返回是否成功选中目标节点。
    /// </summary>
    public static bool SelectModule(AppFixture fx, string moduleId, string? parentModuleId = null,
        ITestOutputHelper? log = null)
    {
        var main = fx.MainWindow;

        // 子节点在父节点折叠时不在可视/虚拟化树中。先确保父节点展开并稳定，
        // 再查找目标子节点；展开后做有限次重试，吸收 UI 虚拟化的实现延迟。
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (!string.IsNullOrEmpty(parentModuleId))
            {
                var parent = UiHelpers.FindById(main, "Module_" + parentModuleId, TimeSpan.FromSeconds(15));
                if (parent != null && UiHelpers.FindById(main, "Module_" + moduleId, TimeSpan.FromSeconds(1)) == null)
                {
                    try
                    {
                        var pti = parent.AsTreeItem();
                        try { pti.Select(); UiHelpers.Sleep(150); } catch { }

                        // DevExpress 树节点 UIA 状态可能不可靠（参见 BarButtonItem 假象），
                        // 故无条件尝试展开：ExpandCollapsePattern → TreeItem.Expand → 双击切换。
                        bool expanded = false;
                        if (pti.Patterns.ExpandCollapse.IsSupported)
                        {
                            try { pti.Patterns.ExpandCollapse.Pattern.Expand(); UiHelpers.Sleep(300); } catch { }
                            expanded = UiHelpers.FindById(main, "Module_" + moduleId, TimeSpan.FromSeconds(1)) != null;
                        }
                        if (!expanded)
                        {
                            try { pti.Expand(); UiHelpers.Sleep(300); } catch { }
                            expanded = UiHelpers.FindById(main, "Module_" + moduleId, TimeSpan.FromSeconds(1)) != null;
                        }
                        if (!expanded)
                        {
                            // 双击节点切换展开（WPF TreeViewItem 双击展开/折叠）
                            try { parent.DoubleClick(); UiHelpers.Sleep(400); } catch { }
                        }
                    }
                    catch (Exception ex) { log?.WriteLine($"展开父节点 {parentModuleId} 异常: {ex.Message}"); }
                }
            }

            var node = UiHelpers.FindById(main, "Module_" + moduleId, TimeSpan.FromSeconds(5));
            if (node != null)
            {
                try
                {
                    node.AsTreeItem().Select();
                    UiHelpers.Sleep(500); // 等待 ContentArea 切换页面与 Grid 初始化
                    return true;
                }
                catch (Exception ex)
                {
                    log?.WriteLine($"选中模块 {moduleId} 异常: {ex.Message}");
                    return false;
                }
            }
            log?.WriteLine($"第 {attempt + 1} 次未找到 Module_{moduleId}，重试展开父节点…");
        }

        log?.WriteLine($"未找到模块节点 Module_{moduleId}");
        // 诊断：列出当前可见的所有 TreeItem，便于定位（虚拟化/展开问题）
        try
        {
            var items = main.FindAllDescendants(cf => cf.ByControlType(ControlType.TreeItem));
            log?.WriteLine($"当前可见 TreeItem 数={items.Length}:");
            foreach (var it in items)
            {
                try { log?.WriteLine($"  id={it.AutomationId}, name={it.Name}"); } catch { }
            }
        }
        catch { }
        return false;
    }
}
