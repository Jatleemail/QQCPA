using DevExpress.Xpf.Core;
using Microsoft.EntityFrameworkCore;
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
using System.Windows.Media.Imaging;

namespace QQCPA;

public partial class MainWindow : ThemedWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly AuthService _auth;
    private readonly string _menuIconPath = "Assets/Icons/MenuIcon/";

    public MainWindow()
    {
        InitializeComponent();
        _auth = new AuthService(_db);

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
    }

    private void BuildMenuTree()
    {
        MenuTree.Items.Clear();

        // Load ONLY modules marked for menu display (isListMenu == true)
        // This matches the old system's GetSystemMenu query:
        //   Sys_Module.Where(c => c.isListMenu == true).OrderBy(e => e.Sort)
        // The database has exactly two levels marked: roots & their immediate children.
        var allModules = _db.SysModules
            .Where(m => m.IsListMenu == true)
            .OrderBy(m => m.Sort)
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

    private TreeViewItem CreateTreeViewItem(string header, string moduleCode,
        string iconFile, string navigateUri = null)
    {
        var stack = new StackPanel { Orientation = Orientation.Horizontal };

        // Icon: 20x20, matching old system HierarchicalDataTemplate
        try
        {
            var iconPath = _menuIconPath + iconFile;
            var image = new Image
            {
                Source = new BitmapImage(new Uri(iconPath, UriKind.Relative)),
                Width = 20,
                Height = 20,
                Margin = new Thickness(0, 0, 6, 0)
            };
            stack.Children.Add(image);
        }
        catch { }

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

            // Finance Management
            "FinanceManagement/OverviewPage" => new QQCPA.Views.FinanceManagement.OverviewPage(),
            "FinanceManagement/FinanceSummaryPage" => new QQCPA.Views.FinanceManagement.FinanceSummaryPage(),
            "FinanceManagement/RealCollectionListPage" => new QQCPA.Views.FinanceManagement.RealCollectionListPage(),
            "FinanceManagement/InvoiceListPage" => new QQCPA.Views.FinanceManagement.InvoiceListPage(),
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
