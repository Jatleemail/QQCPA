using DevExpress.Xpf.Core;
using Microsoft.EntityFrameworkCore;
using QQCPA.Controls;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.Home;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QQCPA;

public partial class MainWindow : ThemedWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly AuthService _auth;
    private readonly string _menuIconPath = "Assets/Icons/MenuIcon/";

    /// <summary>切页等待界面（机制与时机见 <see cref="PageLoadIndicator"/>）。
    /// 收在宿主这一处：停顿分散在 30+ 个页面的三种装载路径里，逐页加不现实。</summary>
    private readonly PageLoadIndicator _pageLoading;

    /// <summary>
    /// 二级菜单图标映射：模块编码 → DevExpress 内置 SVG 图标路径。
    /// 使用 DevExpress.Images 自带图标库（dx:DXImage 同源），避免外部资源依赖。
    /// 未覆盖的模块（含根节点）沿用数据库 IconUri 的 PNG 图标。
    /// </summary>
    private static readonly Dictionary<string, string> ModuleDevExpressIcons = new()
    {
        // 客户管理
        ["002001"] = "svgimages/business objects/bo_customer.svg",      // 客户信息
        ["002002"] = "svgimages/business objects/bo_contract.svg",      // 合同信息
        ["002004"] = "svgimages/business objects/bo_sale.svg",          // 销售渠道
        // 项目管理
        ["003002"] = "svgimages/business objects/bo_project.svg",       // 项目信息
        ["003007"] = "svgimages/business objects/bo_report.svg",        // 项目报告
        // 财务管理
        ["004001"] = "svgimages/icon builder/business_money.svg",       // 财务总表
        ["004002"] = "svgimages/outlook inspired/paymentpaid.svg",      // 收款管理
        ["004003"] = "svgimages/business objects/bo_invoice.svg",       // 发票管理
        ["004004"] = "svgimages/outlook inspired/payment.svg",          // 付款管理
        ["004005"] = "svgimages/icon builder/actions_remove.svg",       // 发票冲销
        // 人事管理
        ["005001"] = "svgimages/business objects/bo_employee.svg",      // 人员管理
        ["005004"] = "svgimages/business objects/bo_notifications.svg", // 通知通告
        // 知识管理
        ["006001"] = "svgimages/business objects/bo_folder.svg",        // 文件管理
        // 个人管理
        ["007002"] = "svgimages/business objects/bo_project.svg",       // 我的项目
        ["007005"] = "svgimages/business objects/bo_notifications.svg", // 我的消息
        ["007006"] = "svgimages/business objects/bo_user.svg",          // 个人资料
        ["007007"] = "svgimages/icon builder/business_money.svg",       // 个人合同财务总表
        // 系统管理
        ["008001"] = "svgimages/business objects/bo_department.svg",    // 机构管理
        ["008002"] = "svgimages/business objects/bo_organization.svg",  // 组织管理
        ["008003"] = "svgimages/business objects/bo_user.svg",          // 用户管理
        ["008004"] = "svgimages/business objects/bo_role.svg",          // 角色管理
        ["008005"] = "svgimages/icon builder/security_lock.svg",        // 权限管理
        ["008006"] = "svgimages/business objects/bo_workflowdefinition.svg", // 工作流管理
        ["008012"] = "svgimages/business objects/bo_order.svg",         // 项目编号
        ["008013"] = "svgimages/icon builder/actions_list.svg",         // 服务类型管理
    };

    public MainWindow()
    {
        InitializeComponent();
        _auth = new AuthService(_db);
        _pageLoading = new PageLoadIndicator(PageLoadingOverlay);

        if (!Session.IsLoggedIn)
        {
            new LoginWindow().Show();
            Close();
            return;
        }

        Loaded += MainWindow_Loaded;
        BtnLogout.Click += BtnLogout_Click;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        StatusUser.Text = $"用户: {Session.CurrentUser?.Name}";
        var roles = string.Join(", ", Session.CurrentUser?.SysUserRoles
            ?.Select(ur => ur.Role?.Name) ?? new List<string?>());
        StatusModule.Text = $"角色: {roles}";

        BuildMenuTree();

        // 文件夹任务完成后的钉钉提醒（面板实例各自持有聊天提醒器；进程级 Manager 在这里注入一次）
        ChatUploadManager.Instance.DingTalkNotifier = DingTalkNotifyService.Create();

        // 登录后全局扫描：续传上次进程被杀时留下的上传任务（跨应用重启的断点续传）
        _ = ChatUploadManager.Instance.ScanAndResumeAsync();
    }

    /// <summary>代码级隐藏的菜单模块（暂时不用的功能；要恢复删条目即可，不动数据库/权限数据）。
    /// 对 admin 同样生效（需求是全员隐藏）。设计 2026-12-16 §1。</summary>
    public static readonly HashSet<string> HiddenMenuModuleIds = new() { "005001" }; // 人员管理

    /// <summary>直测用只读视图（必须 public：本仓没有 InternalsVisibleTo，同 ProjectListPage 惯例）。</summary>
    public System.Windows.Controls.TreeView MenuTreeForTest => MenuTree;

    /// <summary>构建左侧菜单树（Loaded 与直测共用；直测可不 Show 窗直接调用，避开启动扫描副作用）。</summary>
    public void BuildMenuTree()
    {
        MenuTree.Items.Clear();

        // Load ONLY modules marked for menu display (isListMenu == true)
        // This matches the old system's GetSystemMenu query:
        //   Sys_Module.Where(c => c.isListMenu == true).OrderBy(e => e.Sort)
        // The database has exactly two levels marked: roots & their immediate children.
        // HiddenMenuModuleIds 过滤在内存侧做（HashSet.Contains 不可翻译为 SQL）。
        var allModules = _db.SysModules
            .Where(m => m.IsListMenu == true)
            .OrderBy(m => m.Sort)
            .AsEnumerable()
            .Where(m => !HiddenMenuModuleIds.Contains(m.ModuleId))
            .ToList();

        var permittedIds = Session.ModulePermissions
            .Select(m => m.ModuleId)
            .ToHashSet();
        var isAdmin = Session.CurrentUser?.LoginName == "admin";

        // Root nodes: only modules with ParentModuleId IS NULL (matching old system)
        var rootModules = allModules
            .Where(m => string.IsNullOrEmpty(m.ParentModuleId))
            .OrderBy(m => m.Sort)
            .ToList();

        foreach (var root in rootModules)
        {
            var node = BuildTreeNode(root, allModules, permittedIds, isAdmin);
            if (node != null)
                MenuTree.Items.Add(node);
        }

        // Select first node and navigate
        if (MenuTree.Items.Count > 0)
        {
            var firstItem = MenuTree.Items[0] as TreeViewItem;
            if (firstItem != null)
            {
                firstItem.IsSelected = true;
                var tag = firstItem.Tag as ModuleTag;
                NavigateByTag(tag);
            }
        }
    }

    private TreeViewItem BuildTreeNode(SysModule module, List<SysModule> allModules,
        HashSet<string> permittedIds, bool isAdmin)
    {
        // Check children first
        var children = allModules
            .Where(m => m.ParentModuleId == module.ModuleId)
            .OrderBy(m => m.Sort)
            .ToList();

        var visibleChildren = new List<TreeViewItem>();
        foreach (var child in children)
        {
            var childNode = BuildTreeNode(child, allModules, permittedIds, isAdmin);
            if (childNode != null)
                visibleChildren.Add(childNode);
        }

        // Determine if this node should be visible
        bool hasPermission = isAdmin
            || permittedIds.Contains(module.ModuleId)
            || module.IsPublic == true;

        // A parent is visible if it has visible children, even if not directly permitted
        if (!hasPermission && visibleChildren.Count == 0)
            return null;

        // Use database IconUri first (matching old system), fallback to derived name
        var iconFile = !string.IsNullOrEmpty(module.IconUri)
            ? module.IconUri
            : "Normal.png";

        var item = CreateTreeViewItem(
            module.ModuleName,
            module.ModuleId,
            iconFile,
            module.NavigateUri);

        foreach (var child in visibleChildren)
            item.Items.Add(child);

        return item;
    }

    /// <summary>
    /// 构建菜单项图标：优先使用二级菜单的 DevExpress 内置 SVG 图标，
    /// 未命中映射时回退到数据库 IconUri 指定的 PNG（与老系统一致）。
    /// </summary>
    private UIElement CreateMenuIcon(string moduleCode, string iconFile)
    {
        if (moduleCode != null && ModuleDevExpressIcons.TryGetValue(moduleCode, out var dxIcon))
        {
            try
            {
                var source = new DXImageExtension(dxIcon).ProvideValue(null) as ImageSource;
                if (source != null)
                    return new Image
                    {
                        Source = source,
                        Width = 20,
                        Height = 20,
                        Margin = new Thickness(0, 0, 6, 0)
                    };
            }
            catch { }
            return null;
        }

        // PNG fallback: 20x20, matching old system HierarchicalDataTemplate
        try
        {
            var iconPath = _menuIconPath + iconFile;
            return new Image
            {
                Source = new BitmapImage(new Uri(iconPath, UriKind.Relative)),
                Width = 20,
                Height = 20,
                Margin = new Thickness(0, 0, 6, 0)
            };
        }
        catch { }
        return null;
    }

    private TreeViewItem CreateTreeViewItem(string header, string moduleCode,
        string iconFile, string navigateUri = null)
    {
        var stack = new StackPanel { Orientation = Orientation.Horizontal };

        var icon = CreateMenuIcon(moduleCode, iconFile);
        if (icon != null)
            stack.Children.Add(icon);

        // Text: FontSize=16 matching old system TextBlock FontSize="16"
        var text = new TextBlock
        {
            Text = header,
            FontSize = 16,
            VerticalAlignment = VerticalAlignment.Center
        };
        stack.Children.Add(text);

        var item = new TreeViewItem
        {
            Header = stack,
            Tag = new ModuleTag
            {
                ModuleCode = moduleCode,
                NavigateUri = navigateUri
            }
        };

        // 可测性：UIA 自动化标识（菜单项 Header 为 StackPanel，默认 Name 为空，
        // 显式设置 Name=模块名、AutomationId=模块编码，便于 FlaUI 定位）
        System.Windows.Automation.AutomationProperties.SetName(item, header ?? string.Empty);
        if (!string.IsNullOrEmpty(moduleCode))
            System.Windows.Automation.AutomationProperties.SetAutomationId(item, "Module_" + moduleCode);

        return item;
    }

    private void MenuTree_SelectedItemChanged(object sender,
        RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is TreeViewItem item && item.Tag is ModuleTag tag)
        {
            NavigateByTag(tag);
        }
    }

    private void NavigateByTag(ModuleTag tag)
    {
        if (tag == null) return;

        Session.CurrentModuleId = tag.ModuleCode;

        // 等待界面盖住「ResolvePage 的同步构造 + 内容区首次渲染/Loaded」这一段停顿
        // （各页构造器与 Loaded 处理器里的同步查库）。收尾排在 Background 优先级，
        // 故必然晚于上面那两轮；详见 PageLoadIndicator。
        var stamp = _pageLoading.Begin();
        try
        {
            // If this node has a NavigateUri, use it to determine the page
            if (!string.IsNullOrEmpty(tag.NavigateUri))
            {
                UserControl page = ResolvePage(tag.NavigateUri);
                if (page != null)
                {
                    ContentArea.Content = page;
                    return;
                }
            }

            // Fall back to showing HomePage
            ContentArea.Content = new HomePage();
        }
        finally
        {
            // 构造页面时抛异常也要收尾：否则遮罩会一直挂在内容区上，用户既看不到页面也点不动。
            _pageLoading.EndWhenRendered(stamp);
        }
    }

    private UserControl ResolvePage(string navigateUri)
    {
        if (string.IsNullOrEmpty(navigateUri)) return null;

        // navigateUri format: "CustomerManagement/OverviewPage.xaml" or "CustomerManagement/CustomerListPage.xaml"
        var uri = navigateUri.Replace(".xaml", "");
        var parts = uri.Split('/');
        if (parts.Length < 2) return null;

        var folder = parts[0];
        var pageName = parts[1];

        // Use combined key for disambiguation: folder + "/" + pageName
        return (folder + "/" + pageName) switch
        {
            // Customer Management
            "CustomerManagement/OverviewPage" => new QQCPA.Views.CustomerManagement.OverviewPage(),
            "CustomerManagement/CustomerListPage" => new QQCPA.Views.CustomerManagement.CustomerListPage(),
            "CustomerManagement/ContractListPage" => new QQCPA.Views.CustomerManagement.ContractListPage(),
            "CustomerManagement/SalesChannelListPage" => new QQCPA.Views.CustomerManagement.SalesChannelListPage(),

            // Project Management
            "ProjectManagement/OverviewPage" => new QQCPA.Views.ProjectManagement.OverviewPage(),
            "ProjectManagement/ProjectListPage" => new QQCPA.Views.ProjectManagement.ProjectListPage(),
            "ProjectManagement/MonitorListPage" => new QQCPA.Views.ProjectManagement.MonitorListPage(),
            "ProjectManagement/StaffSchedulePage" => new QQCPA.Views.ProjectManagement.StaffSchedulePage(),
            "ProjectManagement/ServiceProjectListPage" => new QQCPA.Views.ProjectManagement.ServiceProjectListPage(),
            "ProjectManagement/ProjectReportListPage" =>
                new QQCPA.Views.ProjectManagement.ProjectReportListPage(),

            // Finance Management
            "FinanceManagement/OverviewPage" => new QQCPA.Views.FinanceManagement.OverviewPage(),
            "FinanceManagement/FinanceSummaryPage" => new QQCPA.Views.FinanceManagement.FinanceSummaryPage(),
            "FinanceManagement/RealCollectionListPage" => new QQCPA.Views.FinanceManagement.RealCollectionListPage(),
            "FinanceManagement/InvoiceListPage" => new QQCPA.Views.FinanceManagement.InvoiceListPage(),
            "FinanceManagement/InvoiceReversalListPage" =>
                new QQCPA.Views.FinanceManagement.InvoiceReversalListPage(),
            "FinanceManagement/PayableListPage" => new QQCPA.Views.FinanceManagement.PayableListPage(),
            "FinanceManagement/HasPayablePage" => new QQCPA.Views.FinanceManagement.HasPayablePage(),
            "FinanceManagement/HasReceivedPage" => new QQCPA.Views.FinanceManagement.HasReceivedPage(),
            "FinanceManagement/ContractFinanceDataSummaryPage" => new QQCPA.Views.FinanceManagement.ContractFinanceDataSummaryPage(),
            "FinanceManagement/ProFinanceDataSummaryPage" => new QQCPA.Views.FinanceManagement.ProFinanceDataSummaryPage(),

            // Personnel Management
            "PersonnelManagement/OverviewPage" => new QQCPA.Views.PersonnelManagement.OverviewPage(),
            "PersonnelManagement/PersonnelListPage" => new QQCPA.Views.PersonnelManagement.PersonnelListPage(),
            "PersonnelManagement/PerformanceListPage" => new QQCPA.Views.PersonnelManagement.PerformanceListPage(),
            "PersonnelManagement/ReportListPage" => new QQCPA.Views.PersonnelManagement.ReportListPage(),
            "PersonnelManagement/InformationListPage" => new QQCPA.Views.PersonnelManagement.InfoListPage(),

            // Knowledge Management
            "KnowledgeManagement/OverviewPage" => new QQCPA.Views.KnowledgeManagement.OverviewPage(),
            "KnowledgeManagement/FileSearchPage" => new QQCPA.Views.KnowledgeManagement.FileSearchPage(),
            "KnowledgeManagement/FileManagementPage" => new QQCPA.Views.KnowledgeManagement.FileManagementPage(),
            "KnowledgeManagement/InfoPage" => new QQCPA.Views.KnowledgeManagement.InfoPage(),

            // Personal Management
            "PersonalManagement/OverviewPage" => new QQCPA.Views.PersonalManagement.OverviewPage(),
            "PersonalManagement/ProjectListPage" => new QQCPA.Views.PersonalManagement.MyProjectListPage(),
            "PersonalManagement/MessagePage" => new QQCPA.Views.PersonalManagement.MessagePage(),
            "PersonalManagement/UserEditPage" => new QQCPA.Views.PersonalManagement.UserEditPage(),
            "PersonalManagement/MyFinanceSummaryPage" => new QQCPA.Views.PersonalManagement.MyFinanceSummaryPage(),
            "PersonalManagement/MyFilePage" => new QQCPA.Views.PersonalManagement.MyFilePage(),
            "PersonalManagement/MyReportListPage" => new QQCPA.Views.PersonalManagement.MyReportListPage(),
            "PersonalManagement/MySchedulePage" => new QQCPA.Views.PersonalManagement.MySchedulePage(),
            "PersonalManagement/ProfilePage" => new QQCPA.Views.PersonalManagement.ProfilePage(),

            // System Management
            "SystemManagement/OverviewPage" => new QQCPA.Views.SystemManagement.OverviewPage(),
            "SystemManagement/InstitutionPage" => new QQCPA.Views.SystemManagement.InstitutionPage(),
            "SystemManagement/OrganizationPage" => new QQCPA.Views.SystemManagement.OrganizationPage(),
            "SystemManagement/UserPage" => new QQCPA.Views.SystemManagement.UserPage(),
            "SystemManagement/RolePage" => new QQCPA.Views.SystemManagement.RolePage(),
            "SystemManagement/AuthorityPage" => new QQCPA.Views.SystemManagement.AuthorityPage(),
            "SystemManagement/WorkflowPage" => new QQCPA.Views.SystemManagement.WorkflowPage(),
            "SystemManagement/ProjectNumberPage" => new QQCPA.Views.SystemManagement.ProjectNumberPage(),
            "SystemManagement/ServiceTypePage" => new QQCPA.Views.SystemManagement.ServiceTypePage(),
            "SystemManagement/LogPage" => new QQCPA.Views.SystemManagement.LogPage(),
            "SystemManagement/DictionaryPage" => new QQCPA.Views.SystemManagement.DictionaryPage(),
            "SystemManagement/OtherPage" => new QQCPA.Views.SystemManagement.OtherPage(),

            _ => new HomePage()
        };
    }

    private void BtnLogout_Click(object sender, RoutedEventArgs e)
    {
        _auth.Logout();
        new LoginWindow().Show();
        Close();
    }

    private class ModuleTag
    {
        public string ModuleCode { get; set; }
        public string NavigateUri { get; set; }
    }
}
