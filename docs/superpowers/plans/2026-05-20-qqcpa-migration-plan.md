# QQCPA SageLight Migration Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Migrate all SageLight Silverlight ERP functionality (85+ pages, 7 modules) to QQCPA DevExpress WPF + EF Core + SQL Server, excluding BBS and USB Key.

**Architecture:** Code-behind pattern (no MVVM). Direct DbContext access from pages. Static Session class for auth state. DevExpress WPF controls with Office2019Colorful theme. FTP-based file storage.

**Tech Stack:** .NET 9.0 WPF, DevExpress 25.2.5, EF Core (Database First), SQL Server (sagelightdb), FubarDev.FtpServer

---

## Phase 1: Infrastructure Setup

### Task 1.1: Add EF Core packages to QQCPA.csproj

**Files:**
- Modify: `C:/Work/Project/QQCPA/QQCPA/QQCPA.csproj`

- [ ] **Step 1: Add NuGet packages**

```bash
cd C:/Work/Project/QQCPA/QQCPA
dotnet add package Microsoft.EntityFrameworkCore.SqlServer --version 9.0.*
dotnet add package Microsoft.EntityFrameworkCore.Design --version 9.0.*
dotnet add package Microsoft.EntityFrameworkCore.Tools --version 9.0.*
```

- [ ] **Step 2: Verify packages added**

Run: `dotnet list package`
Expected: See EF Core packages listed alongside DevExpress packages

- [ ] **Step 3: Commit (if git repo)**

### Task 1.2: Scaffold EF Core models from existing database

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Data/SageLightDbContext.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Models/*.cs` (all entities, auto-generated)

- [ ] **Step 1: Install EF Core tools if needed**

```bash
dotnet tool install --global dotnet-ef --version 9.0.* 2>/dev/null || echo "Already installed"
```

- [ ] **Step 2: Scaffold DbContext and entities from sagelightdb**

```bash
cd C:/Work/Project/QQCPA/QQCPA
dotnet ef dbcontext scaffold "Server=localhost;Database=sagelightdb;User Id=sa;Password=1qaz!QAZ;TrustServerCertificate=True" Microsoft.EntityFrameworkCore.SqlServer -o Models -c SageLightDbContext -f --data-annotations
```

Expected: All 58 entity classes created in `Models/`, `SageLightDbContext.cs` created in root

- [ ] **Step 3: Move DbContext to Data folder**

```bash
mv C:/Work/Project/QQCPA/QQCPA/SageLightDbContext.cs C:/Work/Project/QQCPA/QQCPA/Data/SageLightDbContext.cs
```

- [ ] **Step 4: Fix namespace in SageLightDbContext.cs**

Update namespace from `QQCPA` to `QQCPA.Data` if needed.

- [ ] **Step 5: Verify build**

```bash
cd C:/Work/Project/QQCPA/QQCPA && dotnet build
```

Expected: Build succeeds (may have warnings about connection string)

### Task 1.3: Configure connection string in App.config

**Files:**
- Modify: `C:/Work/Project/QQCPA/QQCPA/App.config`

- [ ] **Step 1: Add connection string to App.config**

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <connectionStrings>
    <add name="SageLightDb"
         connectionString="Server=localhost;Database=sagelightdb;User Id=sa;Password=1qaz!QAZ;TrustServerCertificate=True"
         providerName="Microsoft.EntityFrameworkCore.SqlServer" />
  </connectionStrings>
</configuration>
```

- [ ] **Step 2: Update DbContext OnConfiguring to prefer App.config**

Edit `Data/SageLightDbContext.cs`:
```csharp
protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
{
    if (!optionsBuilder.IsConfigured)
    {
        var connStr = System.Configuration.ConfigurationManager
            .ConnectionStrings["SageLightDb"]?.ConnectionString
            ?? "Server=localhost;Database=sagelightdb;User Id=sa;Password=1qaz!QAZ;TrustServerCertificate=True";
        optionsBuilder.UseSqlServer(connStr);
    }
}
```

- [ ] **Step 3: Add System.Configuration reference**

```bash
cd C:/Work/Project/QQCPA/QQCPA && dotnet add package System.Configuration.ConfigurationManager --version 9.0.*
```

- [ ] **Step 4: Verify build**

```bash
dotnet build
```

Expected: Build succeeds

### Task 1.4: Create MD5 helper

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Helpers/MD5Helper.cs`

- [ ] **Step 1: Write MD5Helper.cs**

```csharp
using System.Security.Cryptography;
using System.Text;

namespace QQCPA.Helpers;

public static class MD5Helper
{
    public static string ComputeHash(string input)
    {
        var bytes = MD5.HashData(Encoding.UTF8.GetBytes(input));
        var sb = new StringBuilder();
        foreach (var b in bytes)
            sb.Append(b.ToString("x2"));
        return sb.ToString();
    }
}
```

- [ ] **Step 2: Verify build**

```bash
dotnet build
```

### Task 1.5: Create Session helper

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Helpers/Session.cs`

- [ ] **Step 1: Write Session.cs**

```csharp
using QQCPA.Models;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Helpers;

public static class Session
{
    public static SysUser? CurrentUser { get; set; }
    public static List<SysModule> ModulePermissions { get; set; } = new();

    public static bool HasPermission(string moduleCode) =>
        ModulePermissions.Any(m => m.ModuleCode == moduleCode);

    public static bool IsLoggedIn => CurrentUser != null;

    public static void Clear()
    {
        CurrentUser = null;
        ModulePermissions = new();
    }
}
```

- [ ] **Step 2: Verify build**

### Task 1.6: Create AuthService

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Services/AuthService.cs`

- [ ] **Step 1: Write AuthService.cs**

```csharp
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Linq;

namespace QQCPA.Services;

public class AuthService
{
    private readonly SageLightDbContext _db;

    public AuthService(SageLightDbContext db)
    {
        _db = db;
    }

    public SysUser? Login(string loginName, string password)
    {
        var pwdHash = MD5Helper.ComputeHash(password);
        var user = _db.SysUsers
            .Include(u => u.SysUserRoles)
                .ThenInclude(ur => ur.Role)
                    .ThenInclude(r => r.SysRoleModules)
                        .ThenInclude(rm => rm.Module)
            .FirstOrDefault(u => u.LoginName == loginName && u.Password == pwdHash);

        if (user == null) return null;

        Session.CurrentUser = user;
        Session.ModulePermissions = user.SysUserRoles
            .SelectMany(ur => ur.Role.SysRoleModules)
            .Select(rm => rm.Module)
            .ToList();

        LogOperation("Login", $"User {loginName} logged in");
        return user;
    }

    public void Logout()
    {
        LogOperation("Logout", $"User {Session.CurrentUser?.LoginName} logged out");
        Session.Clear();
    }

    private void LogOperation(string module, string detail)
    {
        _db.SysUserLogs.Add(new SysUserLog
        {
            UserId = Session.CurrentUser?.UserId,
            Module = module,
            Action = module,
            Detail = detail,
            OperateTime = DateTime.Now,
            Ip = Environment.MachineName
        });
        _db.SaveChanges();
    }
}
```

- [ ] **Step 2: Verify build**

### Task 1.7: Create LoginWindow

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/LoginWindow.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/LoginWindow.xaml.cs`

- [ ] **Step 1: Write LoginWindow.xaml**

```xml
<dx:ThemedWindow x:Class="QQCPA.LoginWindow"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:dx="http://schemas.devexpress.com/winfx/2008/xaml/core"
    Title="QQCPA - 登录" Height="320" Width="420"
    ResizeMode="NoResize" WindowStartupLocation="CenterScreen"
    WindowStyle="None" AllowsTransparency="True">

    <Border Background="White" CornerRadius="8" BorderBrush="#E0E0E0" BorderThickness="1">
        <Grid Margin="30">
            <Grid.RowDefinitions>
                <RowDefinition Height="60"/>
                <RowDefinition Height="Auto"/>
                <RowDefinition Height="Auto"/>
                <RowDefinition Height="Auto"/>
                <RowDefinition Height="Auto"/>
                <RowDefinition Height="Auto"/>
                <RowDefinition Height="*"/>
            </Grid.RowDefinitions>

            <TextBlock Grid.Row="0" Text="QQCPA 项目管理" FontSize="22" FontWeight="Bold"
                       HorizontalAlignment="Center" VerticalAlignment="Center"
                       Foreground="#4A90D9"/>

            <dx:TextEdit Grid.Row="1" x:Name="TxtLoginName" Margin="0,10,0,0"
                         NullText="用户名" Height="36"/>

            <dx:PasswordBoxEdit Grid.Row="2" x:Name="TxtPassword" Margin="0,10,0,0"
                                NullText="密码" Height="36"/>

            <TextBlock Grid.Row="3" x:Name="TxtError" Foreground="Red" FontSize="12"
                       Visibility="Collapsed" Margin="0,8,0,0"/>

            <dx:SimpleButton Grid.Row="4" x:Name="BtnLogin" Content="登 录"
                             Margin="0,15,0,0" Height="40" FontSize="15"
                             Click="BtnLogin_Click"/>

            <dx:SimpleButton Grid.Row="5" x:Name="BtnCancel" Content="退 出"
                             Margin="0,8,0,0" Height="36"
                             Click="BtnCancel_Click"/>

            <TextBlock Grid.Row="6" Text="北京全企会计师事务所" FontSize="11"
                       Foreground="#999" HorizontalAlignment="Center"
                       VerticalAlignment="Bottom" Margin="0,0,0,10"/>
        </Grid>
    </Border>
</dx:ThemedWindow>
```

- [ ] **Step 2: Write LoginWindow.xaml.cs**

```csharp
using DevExpress.Xpf.Core;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Services;
using System.Windows;
using System.Windows.Input;

namespace QQCPA;

public partial class LoginWindow : ThemedWindow
{
    public LoginWindow()
    {
        InitializeComponent();
        TxtPassword.KeyDown += (s, e) => { if (e.Key == Key.Enter) BtnLogin_Click(s, e); };
    }

    private void BtnLogin_Click(object sender, RoutedEventArgs e)
    {
        var db = new SageLightDbContext();
        var auth = new AuthService(db);

        var user = auth.Login(TxtLoginName.Text, TxtPassword.Text);
        if (user != null)
        {
            MainWindow main = new MainWindow();
            main.Show();
            this.Close();
        }
        else
        {
            TxtError.Text = "用户名或密码错误";
            TxtError.Visibility = Visibility.Visible;
        }
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        Application.Current.Shutdown();
    }
}
```

- [ ] **Step 3: Verify build**

### Task 1.8: Update App.xaml to set theme and startup

**Files:**
- Modify: `C:/Work/Project/QQCPA/QQCPA/App.xaml`
- Modify: `C:/Work/Project/QQCPA/QQCPA/App.xaml.cs`

- [ ] **Step 1: Update App.xaml.cs**

```csharp
using DevExpress.Xpf.Core;
using System.Windows;

namespace QQCPA;

public partial class App : Application
{
    static App()
    {
        CompatibilitySettings.UseLightweightThemes = true;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ApplicationThemeHelper.ApplicationThemeName = Theme.Office2019ColorfulName;
        
        LoginWindow login = new LoginWindow();
        login.Show();
    }
}
```

- [ ] **Step 2: Update App.xaml to remove StartupUri**

Change `StartupUri="MainWindow.xaml"` to just no StartupUri:
```xml
<Application x:Class="QQCPA.App"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
    <Application.Resources>
    </Application.Resources>
</Application>
```

- [ ] **Step 3: Verify build and test**

```bash
dotnet build
dotnet run  # Manual test: login window appears
```

---

## Phase 2: Navigation Shell

### Task 2.1: Build MainWindow navigation shell

**Files:**
- Modify: `C:/Work/Project/QQCPA/QQCPA/MainWindow.xaml`
- Modify: `C:/Work/Project/QQCPA/QQCPA/MainWindow.xaml.cs`

- [ ] **Step 1: Write MainWindow.xaml**

```xml
<dx:ThemedWindow x:Class="QQCPA.MainWindow"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:dx="http://schemas.devexpress.com/winfx/2008/xaml/core"
    xmlns:dxb="http://schemas.devexpress.com/winfx/2008/xaml/bars"
    Title="QQCPA 项目管理" Height="768" Width="1280"
    WindowStartupLocation="CenterScreen" WindowState="Maximized">

    <Grid>
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
        </Grid.RowDefinitions>

        <!-- Top Navigation Bar -->
        <dxb:ToolBarControl Grid.Row="0" x:Name="MainToolbar" 
                            Padding="0" ToolbarKind="Top">
            <dxb:BarButtonItem x:Name="BtnHome" Content="首页" 
                               BarItemDisplayMode="ContentAndGlyph" BarItemName="Home"/>
            <dxb:BarButtonItem x:Name="BtnCustomer" Content="客户管理" 
                               BarItemDisplayMode="ContentAndGlyph" BarItemName="Customer"/>
            <dxb:BarButtonItem x:Name="BtnProject" Content="项目管理" 
                               BarItemDisplayMode="ContentAndGlyph" BarItemName="Project"/>
            <dxb:BarButtonItem x:Name="BtnFinance" Content="财务管理" 
                               BarItemDisplayMode="ContentAndGlyph" BarItemName="Finance"/>
            <dxb:BarButtonItem x:Name="BtnPersonnel" Content="人事管理" 
                               BarItemDisplayMode="ContentAndGlyph" BarItemName="Personnel"/>
            <dxb:BarButtonItem x:Name="BtnKnowledge" Content="知识管理"
                               BarItemDisplayMode="ContentAndGlyph" BarItemName="Knowledge"/>
            <dxb:BarButtonItem x:Name="BtnPersonal" Content="个人工作台"
                               BarItemDisplayMode="ContentAndGlyph" BarItemName="Personal"/>
            <dxb:BarButtonItem x:Name="BtnSystem" Content="系统管理"
                               BarItemDisplayMode="ContentAndGlyph" BarItemName="System"/>
            <dxb:BarButtonItem x:Name="BtnLogout" Content="退出" 
                               BarItemDisplayMode="ContentAndGlyph" Alignment="Far"
                               BarItemName="Logout"/>
        </dxb:ToolBarControl>

        <!-- Content Area -->
        <ContentControl Grid.Row="1" x:Name="ContentArea" Margin="5"/>

        <!-- Status Bar -->
        <dxb:BarContainerControl Grid.Row="2" Height="28">
            <dxb:BarButtonItem x:Name="StatusUser" Content="用户: --"
                               BarItemDisplayMode="Content" IsEnabled="False"/>
        </dxb:BarContainerControl>
    </Grid>
</dx:ThemedWindow>
```

- [ ] **Step 2: Write MainWindow.xaml.cs**

```csharp
using DevExpress.Xpf.Core;
using QQCPA.Helpers;
using QQCPA.Services;
using QQCPA.Views.Home;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;

namespace QQCPA;

public partial class MainWindow : ThemedWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly AuthService _auth;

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
        SetupNavigation();
        ShowPage("Home");
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        StatusUser.Content = $"用户: {Session.CurrentUser?.UserName}";
        ApplyPermissions();
    }

    private void ApplyPermissions()
    {
        BtnCustomer.Visibility = Session.HasPermission("Customer") ? Visibility.Visible : Visibility.Collapsed;
        BtnProject.Visibility = Session.HasPermission("Project") ? Visibility.Visible : Visibility.Collapsed;
        BtnFinance.Visibility = Session.HasPermission("Finance") ? Visibility.Visible : Visibility.Collapsed;
        BtnPersonnel.Visibility = Session.HasPermission("Personnel") ? Visibility.Visible : Visibility.Collapsed;
        BtnKnowledge.Visibility = Session.HasPermission("Knowledge") ? Visibility.Visible : Visibility.Collapsed;
        BtnPersonal.Visibility = Session.HasPermission("Personal") ? Visibility.Visible : Visibility.Collapsed;
        BtnSystem.Visibility = Session.HasPermission("System") ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetupNavigation()
    {
        BtnHome.ItemClick += (s, e) => ShowPage("Home");
        BtnCustomer.ItemClick += (s, e) => ShowPage("Customer");
        BtnProject.ItemClick += (s, e) => ShowPage("Project");
        BtnFinance.ItemClick += (s, e) => ShowPage("Finance");
        BtnPersonnel.ItemClick += (s, e) => ShowPage("Personnel");
        BtnKnowledge.ItemClick += (s, e) => ShowPage("Knowledge");
        BtnPersonal.ItemClick += (s, e) => ShowPage("Personal");
        BtnSystem.ItemClick += (s, e) => ShowPage("System");
        BtnLogout.ItemClick += BtnLogout_Click;
    }

    private void ShowPage(string module)
    {
        UserControl? page = module switch
        {
            "Home" => new HomePage(),
            // Other modules added as pages are implemented
            _ => null
        };

        if (page != null)
            ContentArea.Content = page;
    }

    private void BtnLogout_Click(object sender, RoutedEventArgs e)
    {
        _auth.Logout();
        new LoginWindow().Show();
        Close();
    }
}
```

- [ ] **Step 3: Create HomePage placeholder**

Create `C:/Work/Project/QQCPA/QQCPA/Views/Home/HomePage.xaml`:
```xml
<UserControl x:Class="QQCPA.Views.Home.HomePage"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:dx="http://schemas.devexpress.com/winfx/2008/xaml/core">
    <Grid>
        <TextBlock Text="QQCPA 项目管理" FontSize="32" FontWeight="Bold"
                   HorizontalAlignment="Center" VerticalAlignment="Center"
                   Foreground="#4A90D9"/>
    </Grid>
</UserControl>
```

Create `HomePage.xaml.cs`:
```csharp
using System.Windows.Controls;

namespace QQCPA.Views.Home;

public partial class HomePage : UserControl
{
    public HomePage()
    {
        InitializeComponent();
    }
}
```

- [ ] **Step 4: Verify build and test**

```bash
dotnet build
```

---

## Phase 3: System Management

### Task 3.1: System Management Overview page

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/OverviewPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/OverviewPage.xaml.cs`

- [ ] **Step 1: Write OverviewPage with navigation cards**

Create XAML with cards linking to User, Role, Authority, Organization, Dictionary, Workflow, Log sub-pages.

- [ ] **Step 2: Write code-behind with card click handlers**

Each card opens the corresponding sub-page in a new DXWindow or within a nested content area.

- [ ] **Step 3: Register in MainWindow navigation**

Add `"System" => new OverviewPage()` in ShowPage switch.

### Task 3.2: User Management (UserPage)

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/UserPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/UserPage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/UserEditPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/UserEditPage.xaml.cs`

- [ ] **Step 1: Write UserPage.xaml**

GridControl bound to `Sys_User` table with columns: LoginName, UserName, Email, IsActive, Role names. Toolbar: Add, Edit, Delete, Refresh buttons. AutoFilterRow enabled.

- [ ] **Step 2: Write UserPage.xaml.cs code-behind**

```csharp
public partial class UserPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public UserPage()
    {
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        GridControl.ItemsSource = _db.SysUsers
            .Include(u => u.SysUserRoles).ThenInclude(ur => ur.Role)
            .ToList();
    }

    private void BtnAdd_Click(object sender, RoutedEventArgs e)
    {
        var window = new UserEditWindow();
        if (window.ShowDialog() == true) LoadData();
    }
    // ... Edit, Delete handlers
}
```

- [ ] **Step 3: Write UserEditPage as DXWindow with form fields**

Fields: LoginName, UserName, Password (MD5 hashed), Email, IsActive, Role selection (checked list from Sys_Role).

### Task 3.3: Role Management (RolePage)

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/RolePage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/RolePage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/RoleEditWindow.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/RoleEditWindow.xaml.cs`

- [ ] **Step 1: Role list GridControl with module permission assignment**

Role list showing RoleName, Description. Module permission tree (TreeListControl with checkboxes for Sys_Module entries) in the edit window.

### Task 3.4: Authority Management (AuthorityPage)

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/AuthorityPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/AuthorityPage.xaml.cs`

- [ ] **Step 1: Role-Module matrix view**

GridControl listing all roles and their module permissions. Read-only overview.

### Task 3.5: Organization Management (OrganizationPage)

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/OrganizationPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/OrganizationPage.xaml.cs`

- [ ] **Step 1: TreeListControl for Sys_Organization hierarchy**

TreeListControl showing parent-child organization structure. CRUD operations.

### Task 3.6: Institution Management (InstitutionPage)

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/InstitutionPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/InstitutionPage.xaml.cs`

- [ ] **Step 1: GridControl for Sys_Institution**

Simple CRUD GridControl for institution records.

### Task 3.7: Dictionary Management (DictionaryPage)

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/DictionaryPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/DictionaryPage.xaml.cs`

- [ ] **Step 1: TreeListControl for Sys_Dictionary**

Hierarchical dictionary entries organized by category. CRUD operations.

### Task 3.8: Workflow Configuration (WorkflowPage)

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/WorkflowPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/WorkflowPage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/WorkFlowFormTypeWindow.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/WorkFlowFormTypeWindow.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/WorkFlowNodePage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/WorkFlowNodePage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/WorkFlowNodeEditWindow.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/WorkFlowNodeEditWindow.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Services/WorkflowService.cs`

- [ ] **Step 1: Write WorkflowService.cs**

Full implementation with template CRUD, node CRUD, flow operations, approval/rejection logic. (Design section 8 details)

- [ ] **Step 2: Write WorkflowPage.xaml**

GridControl listing `Flow_FormType` records. Buttons: Add/Edit/Delete template, Configure Nodes.

- [ ] **Step 3: Write WorkFlowFormTypeWindow.xaml**

Popup DXWindow editing Flow_FormType: FormTypeName, FormTypeCode, Description, IsActive.

- [ ] **Step 4: Write WorkFlowNodePage.xaml**

GridControl for `Flow_Node` ordered by NodeOrder. Visual flow preview (horizontal chain of colored node blocks). Buttons: Add/Edit/Delete/MoveUp/MoveDown.

- [ ] **Step 5: Write WorkFlowNodeEditWindow.xaml**

Popup DXWindow editing Flow_Node: NodeName, NodeOrder, DealRoleID (combobox from Sys_Role), DealUserID (combobox from Sys_User), IsStartNode, IsEndNode, CanReject, TimeoutHours, NextNodeID (combobox from same template nodes).

### Task 3.9: System Log (LogPage)

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/LogPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/LogPage.xaml.cs`

- [ ] **Step 1: GridControl for Sys_UserLog**

Read-only GridControl with DateEdit filter range, search by user/module/action.

### Task 3.10: Project Number Rules

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/ProjectNumberPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/ProjectNumberPage.xaml.cs`

- [ ] **Step 1: GridControl for Proj_NumberRule**

CRUD for project numbering rules (prefix, date format, sequence).

### Task 3.11: Other Settings page

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/OtherPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/SystemManagement/OtherPage.xaml.cs`

- [ ] **Step 1: Miscellaneous system settings**

Reference number management, general config.

---

## Phase 4: Customer Management (CRM)

### Task 4.1: Customer Organization List & Edit

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/CustomerListPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/CustomerListPage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/CustomerWindow.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/CustomerWindow.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/CustomerPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/CustomerPage.xaml.cs`

- [ ] **Step 1: CustomerListPage - GridControl with AutoFilterRow**

Columns: OrgName, OrgCode, OrgType, ContactPerson, Phone, Email, Channel. Use GridControl search panel instead of old SearchToolbar.

- [ ] **Step 2: CustomerWindow - DXWindow popup for add/edit**

Form fields mapped to Cust_Organization columns.

- [ ] **Step 3: CustomerPage - Detail view**

Full detail view of customer with contact person sub-grid.

### Task 4.2: Connection Person Control

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/ConnectionPersonPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/ConnectionPersonPage.xaml.cs`

- [ ] **Step 1: Contact person management within customer context**

GridControl for Cust_ConnectionPerson, filtered by selected organization.

### Task 4.3: Contract Management

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/ContractListPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/ContractListPage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/ContractWindow.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/ContractWindow.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/ContractPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/ContractPage.xaml.cs`

- [ ] **Step 1: ContractListPage - GridControl**

Columns: ContractNo, OrgName, ContractType, SignDate, Amount, Status. Customer combobox filter.

- [ ] **Step 2: ContractWindow - DXWindow for add/edit**

Form with customer selection (LookUpEdit), contract details, payable/receivable sub-tabs.

- [ ] **Step 3: ContractPage - Detail view with payable/receivable grids**

### Task 4.4: Sales Channel Management

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/SalesChannelListPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/SalesChannelListPage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/SalesChannelWindow.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/SalesChannelWindow.xaml.cs`

- [ ] **Step 1: Simple CRUD GridControl for Cust_Channel**

### Task 4.5: Customer Overview Dashboard

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/OverviewPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/CustomerManagement/OverviewPage.xaml.cs`

- [ ] **Step 1: Summary cards + small charts**

Customer count by type, contract summary, recent customers.

---

## Phase 5: Project Management

### Task 5.1: Project List Page

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ProjectListPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ProjectListPage.xaml.cs`

- [ ] **Step 1: GridControl with AutoFilterRow and SearchPanel**

Columns: ProjNo, ProjName, CustOrgName, ProjType, ProjStatus, Manager, StartDate, EndDate. Use GridControl's built-in filtering (no old SearchToolbar).

### Task 5.2: Project Info (add/edit)

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ProjectInfoWindow.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ProjectInfoWindow.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ProjectInfoPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ProjectInfoPage.xaml.cs`

- [ ] **Step 1: ProjectInfoWindow - DXWindow with multi-tab form**

Tabs: BasicInfo (Proj_BaseInfo fields), ReportInfo, Tasks, Files. LookUpEdit for customer selection. LookUpEdit for project type (from Sys_Dictionary).

- [ ] **Step 2: BasicInfoControl - Project basic info form fields**

Project number (auto-generated), name, customer, type, manager, dates, status.

### Task 5.3: Project Detail Page

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ProjectDetailPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ProjectDetailPage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ProjectInformation.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ProjectInformation.xaml.cs`

- [ ] **Step 1: Full project view with all tabs**

Tabs: BasicInfo, Reports, Tasks, Workflow, Finance, Files, History. GridControl for each sub-list.

### Task 5.4: Project Workflow Control

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ProjectFlowControl.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ProjectFlowControl.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ProjectFlowItem.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ProjectFlowItem.xaml.cs`

- [ ] **Step 1: Visual flow stage display**

Horizontal chain of colored node blocks showing current flow state. Green=completed, Blue=current, Gray=pending, Red=rejected.

- [ ] **Step 2: Flow management controls**

Buttons: Submit (to next node), Reject (back to previous), View History. Flow approval opinion input (RichEditControl).

### Task 5.5: Report Info Management

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ReportInfoControl.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ReportInfoControl.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ReportHistoryControl.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ReportHistoryControl.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ReportHistoryWindow.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ReportHistoryWindow.xaml.cs`

- [ ] **Step 1: Report CRUD within project context**

GridControl for Proj_ReportInfo. Sign-report workflow trigger. Report history viewing.

### Task 5.6: Project Task Management

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/StaffSchedulePage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/StaffSchedulePage.xaml.cs`

- [ ] **Step 1: Task assignment GridControl**

Proj_TaskInfo with Proj_TaskRecord sub-table. Staff assignment via LookUpEdit (Sys_User). Task type from Proj_TaskType dictionary.

### Task 5.7: Service Project Management

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ServiceProjectControl.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ServiceProjectControl.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ServiceProjectListPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/ServiceProjectListPage.xaml.cs`

- [ ] **Step 1: Service project sub-list within project**

Service project entries linked to Proj_BaseInfo. CRUD GridControl.

### Task 5.8: Project Monitor

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/MonitorListPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/MonitorListPage.xaml.cs`

- [ ] **Step 1: Project monitoring overview**

All projects with status, progress indicators, overdue highlighting. Filter by status and date range.

### Task 5.9: Project Management Overview

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/OverviewPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/ProjectManagement/OverviewPage.xaml.cs`

- [ ] **Step 1: Dashboard with project statistics**

Cards: Total/Active/Completed projects, overdue alerts, recent projects grid.

---

## Phase 6: Finance Management

### Task 6.1: Finance Overview

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/OverviewPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/OverviewPage.xaml.cs`

- [ ] **Step 1: Financial dashboard**

Summary cards: Total invoice amount, total collection, total payable, outstanding. Charts using DevExpress ChartControl.

### Task 6.2: Invoice Management

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/InvoiceListPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/InvoiceListPage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/InvoiceInfoPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/InvoiceInfoPage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/InvoiceInfoWindow.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/InvoiceInfoWindow.xaml.cs`

- [ ] **Step 1: Invoice list GridControl**

Columns: InvoiceNo, Customer, Project, InvoiceDate, Amount, TaxAmount, TotalAmount, Status.

- [ ] **Step 2: Invoice edit window with detail lines**

Main form (Fina_Invoice) + detail GridControl (Fina_InvoiceDetail).

### Task 6.3: Collection Management (Accounts Receivable)

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/CollectionListPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/CollectionListPage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/CollectionInfoPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/CollectionInfoPage.xaml.cs`

- [ ] **Step 1: Contract receivable list and detail**

Contract_Receiveable records linked to contracts. Payment schedule tracking.

### Task 6.4: Payable Management (Accounts Payable)

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/PayableListPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/PayableListPage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/PayableInfoPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/PayableInfoPage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/PayableInfoWindow.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/PayableInfoWindow.xaml.cs`

- [ ] **Step 1: Contract payable list and edit**

Contract_Payable records. Status tracking (pending, partial, paid).

### Task 6.5: Real Collection (Actual Receipts)

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/RealCollectionListPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/RealCollectionListPage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/RealCollectionInfoWindow.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/RealCollectionInfoWindow.xaml.cs`

- [ ] **Step 1: Actual received payments GridControl**

Fina_RealCollection records. Linked to invoice/contract. Date, amount, payment method.

### Task 6.6: Real Payable (Actual Payments)

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/RealPayableControl.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/RealPayableControl.xaml.cs`

- [ ] **Step 1: Actual payment records**

Fina_RealPayable records. Linked to contract payable.

### Task 6.7: Has Payable / Has Received

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/HasPayableControl.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/HasPayableControl.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/HasPayableWindow.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/HasPayableWindow.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/HasReceivedControl.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/HasReceivedControl.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/HasReceivedWindow.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/HasReceivedWindow.xaml.cs`

- [ ] **Step 1: Accrual tracking**

Fina_HasPayable (accrued payables) and Fina_HasReceived (accrued receivables) CRUD.

### Task 6.8: Finance Summary Pages

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/FinanceSummaryPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/FinanceSummaryPage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/ContractFinanceDataSummaryPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/ContractFinanceDataSummaryPage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/ProFinanceDataSummaryPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/FinanceManagement/ProFinanceDataSummaryPage.xaml.cs`

- [ ] **Step 1: Aggregated financial views**

By contract: Sum of invoices, collections, payables, balance. By project: Same rollups.

---

## Phase 7: Personnel Management (HR)

### Task 7.1: Personnel List & Detail

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonnelManagement/PersonnelListPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonnelManagement/PersonnelListPage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonnelManagement/PersonnelPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonnelManagement/PersonnelPage.xaml.cs`

- [ ] **Step 1: Employee list GridControl**

Columns: EmployeeNo, Name, Position, Department, EntryDate, Phone, Status. Merged view of Pers_EmployInfo + Sys_User.

- [ ] **Step 2: Employee detail/edit page**

Form: basic info, position, contact details, avatar.

### Task 7.2: Internal Information/Announcements

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonnelManagement/InformationListPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonnelManagement/InformationListPage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonnelManagement/InformationInfoPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonnelManagement/InformationInfoPage.xaml.cs`

- [ ] **Step 1: Sys_Information list and detail**

Announcements/info board. RichEditControl for content editing. Publish date, expiry, target audience.

### Task 7.3: Performance & Daily Reports

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonnelManagement/PerformanceListPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonnelManagement/PerformanceListPage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonnelManagement/ReportListPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonnelManagement/ReportListPage.xaml.cs`

- [ ] **Step 1: Performance records from Pers_DailyReport**

GridControl with employee filter, date range filter.

### Task 7.4: Personnel Overview

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonnelManagement/OverviewPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonnelManagement/OverviewPage.xaml.cs`

- [ ] **Step 1: HR dashboard**

Employee count, department distribution, new hires, position changes.

---

## Phase 8: Knowledge Management

### Task 8.1: File Management

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/KnowledgeManagement/FileManagement.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/KnowledgeManagement/FileManagement.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/KnowledgeManagement/FileSearchPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/KnowledgeManagement/FileSearchPage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/KnowledgeManagement/FileInformationWindow.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/KnowledgeManagement/FileInformationWindow.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Services/FileService.cs`

- [ ] **Step 1: Write FileService.cs**

FTP upload/download using FtpWebRequest. File metadata CRUD in File_Management table. (Design section 7 details)

- [ ] **Step 2: FileManagement page**

GridControl with columns: FileName, FileSize, UploadUser, UploadTime, ModuleName. Toolbar: Upload, Download, Delete, Open buttons. File upload triggers FTP upload via FileService.

- [ ] **Step 3: FileSearch page**

GridControl with AutoFilterRow for searching files. Search by name, module, date range.

- [ ] **Step 4: FileInformationWindow**

Popup showing file details and download button.

### Task 8.2: Information Page (Announcements/Knowledge)

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/KnowledgeManagement/InformationPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/KnowledgeManagement/InformationPage.xaml.cs`

- [ ] **Step 1: Knowledge base articles**

GridControl for Sys_Information (knowledge category). RichEditControl for content.

### Task 8.3: Knowledge Overview

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/KnowledgeManagement/OverviewPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/KnowledgeManagement/OverviewPage.xaml.cs`

- [ ] **Step 1: Knowledge dashboard**

File count by module, recent files, recent information posts.

---

## Phase 9: Personal Workspace

### Task 9.1: Personal Overview

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/OverviewPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/OverviewPage.xaml.cs`

- [ ] **Step 1: Personal dashboard**

Cards: My projects (count), My pending tasks, My reports, My messages (unread count). Navigation cards to sub-pages.

### Task 9.2: My Profile / Edit

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/ProfilePage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/ProfilePage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/UserEditPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/UserEditPage.xaml.cs`

- [ ] **Step 1: Current user profile view and edit**

Display: LoginName, UserName, Email, Role, Department. Edit: password change, email update.

### Task 9.3: My Messages

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/MessagePage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/MessagePage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/MessageInfoPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/MessageInfoPage.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Services/MessageService.cs`

- [ ] **Step 1: Write MessageService.cs**

Internal message CRUD on Sys_Message table. Send/Receive/Read status.

- [ ] **Step 2: Message inbox page**

GridControl showing received messages. Columns: From, Subject, SendTime, IsRead. Open/send/delete.

- [ ] **Step 3: Message detail/compose**

RichEditControl for message body. Recipient selection via Sys_User LookUpEdit.

### Task 9.4: My Projects

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/ProjectListPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/ProjectListPage.xaml.cs`

- [ ] **Step 1: GridControl filtered to current user's projects**

Where manager or task assignee is current user. Click to open project detail.

### Task 9.5: My Reports

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/ReportListPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/ReportListPage.xaml.cs`

- [ ] **Step 1: GridControl filtered to current user's reports**

Daily reports and signed reports. Date filter.

### Task 9.6: My Schedule

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/ScheduleListPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/ScheduleListPage.xaml.cs`

- [ ] **Step 1: Task schedule for current user**

Tasks from Proj_TaskInfo where assigned to current user. DevExpress SchedulerControl view.

### Task 9.7: My Files

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/FileManagement.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/FileManagement.xaml.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/FileInformationWindow.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/FileInformationWindow.xaml.cs`

- [ ] **Step 1: Personal file management**

Files uploaded by current user. Same FileService, filtered by upload user.

### Task 9.8: My Finance Summary

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/MyFinanceSummaryPage.xaml`
- Create: `C:/Work/Project/QQCPA/QQCPA/Views/PersonalManagement/MyFinanceSummaryPage.xaml.cs`

- [ ] **Step 1: Personal finance view**

Projects managed by current user with invoice/collection/payable summaries.

---

## Phase 10: FTP Server & File Infrastructure

### Task 10.1: Create QQCPA.FileServer project

**Files:**
- Create: `C:/Work/Project/QQCPA/QQCPA.FileServer/QQCPA.FileServer.csproj`
- Create: `C:/Work/Project/QQCPA/QQCPA.FileServer/Program.cs`
- Create: `C:/Work/Project/QQCPA/QQCPA.FileServer/appsettings.json`

- [ ] **Step 1: Create project**

```bash
cd C:/Work/Project/QQCPA
dotnet new console -n QQCPA.FileServer
cd QQCPA.FileServer
dotnet add package FubarDev.FtpServer
dotnet add package FubarDev.FtpServer.FileSystem.DotNet
dotnet add package Microsoft.Extensions.Hosting
```

- [ ] **Step 2: Write Program.cs with FTP server setup**

```csharp
using FubarDev.FtpServer;
using FubarDev.FtpServer.FileSystem.DotNet;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var host = Host.CreateDefaultBuilder(args)
    .ConfigureServices((ctx, services) =>
    {
        services.AddFtpServer(builder => builder
            .UseDotNetFileSystem()
            .EnableAnonymousAuthentication());
        services.Configure<FtpServerOptions>(ctx.Configuration.GetSection("FtpServer"));
    })
    .Build();

await host.RunAsync();
```

- [ ] **Step 3: Write appsettings.json**

```json
{
  "FtpServer": {
    "Port": 21,
    "RootPath": "D:\\QQCPA_Files"
  }
}
```

### Task 10.2: Wire up FTP in WPF FileService

**Files:**
- Modify: `C:/Work/Project/QQCPA/QQCPA/Services/FileService.cs`

- [ ] **Step 1: Implement FTP upload/download methods**

```csharp
public class FileService
{
    private const string FtpBaseUrl = "ftp://localhost:21";
    private readonly SageLightDbContext _db = new();

    public async Task<FileManagement> UploadFileAsync(string localPath, string module, int refId)
    {
        var fileId = Guid.NewGuid().ToString();
        var ext = Path.GetExtension(localPath);
        var ftpPath = $"/{module}/{refId}/{fileId}{ext}";

        var request = (FtpWebRequest)WebRequest.Create($"{FtpBaseUrl}{ftpPath}");
        request.Method = WebRequestMethods.Ftp.UploadFile;
        request.UsePassive = true;

        var fileBytes = await File.ReadAllBytesAsync(localPath);
        await using var stream = await request.GetRequestStreamAsync();
        await stream.WriteAsync(fileBytes);

        var record = new FileManagement
        {
            FileName = Path.GetFileName(localPath),
            FilePath = ftpPath,
            FileSize = (int)new FileInfo(localPath).Length,
            ModuleName = module,
            ReferenceId = refId,
            UploadUser = Session.CurrentUser?.UserName,
            UploadTime = DateTime.Now,
            IsDeleted = false
        };
        _db.FileManagements.Add(record);
        await _db.SaveChangesAsync();

        return record;
    }

    public async Task DownloadFileAsync(int fileId, string savePath)
    {
        var file = await _db.FileManagements.FindAsync(fileId);
        if (file == null) throw new Exception("File not found");

        var request = (FtpWebRequest)WebRequest.Create($"{FtpBaseUrl}{file.FilePath}");
        request.Method = WebRequestMethods.Ftp.DownloadFile;
        request.UsePassive = true;

        using var response = (FtpWebResponse)await request.GetResponseAsync();
        await using var stream = response.GetResponseStream();
        await using var fs = File.Create(savePath);
        await stream.CopyToAsync(fs);
    }

    public async Task OpenFileAsync(int fileId)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "QQCPA");
        Directory.CreateDirectory(tempDir);
        var file = await _db.FileManagements.FindAsync(fileId);
        var tempPath = Path.Combine(tempDir, file.FileName);
        await DownloadFileAsync(fileId, tempPath);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = tempPath,
            UseShellExecute = true
        });
    }
}
```

### Task 10.3: Copy icons from old system

**Files:**
- Copy: `C:/Work/Project/QQCPA/SageLightApplicationSourceCode/SageLightApplication/Assets/Resources/Icons/` → `C:/Work/Project/QQCPA/QQCPA/Assets/Icons/`

- [ ] **Step 1: Copy icon directories**

```bash
cp -r "C:/Work/Project/QQCPA/SageLightApplicationSourceCode/SageLightApplication/Assets/Resources/Icons/"* "C:/Work/Project/QQCPA/QQCPA/Assets/Icons/"
```

---

## Phase 11: Integration & Polish

### Task 11.1: Wire all modules into MainWindow navigation

**Files:**
- Modify: `C:/Work/Project/QQCPA/QQCPA/MainWindow.xaml.cs`

- [ ] **Step 1: Update ShowPage switch to include all overview pages**

```csharp
private void ShowPage(string module)
{
    UserControl? page = module switch
    {
        "Home" => new HomePage(),
        "Customer" => new Views.CustomerManagement.OverviewPage(),
        "Project" => new Views.ProjectManagement.OverviewPage(),
        "Finance" => new Views.FinanceManagement.OverviewPage(),
        "Personnel" => new Views.PersonnelManagement.OverviewPage(),
        "Knowledge" => new Views.KnowledgeManagement.OverviewPage(),
        "Personal" => new Views.PersonalManagement.OverviewPage(),
        "System" => new Views.SystemManagement.OverviewPage(),
        _ => null
    };
    if (page != null) ContentArea.Content = page;
}
```

### Task 11.2: Final build verification

- [ ] **Step 1: Full solution build**

```bash
cd C:/Work/Project/QQCPA/QQCPA && dotnet build
```

- [ ] **Step 2: Fix all build errors**

Resolve any namespace, missing reference, or type mismatch issues.

### Task 11.3: Manual smoke test

- [ ] **Step 1: Launch application**

```bash
dotnet run
```

- [ ] **Step 2: Test login flow**

Login with test user credentials from Sys_User table.

- [ ] **Step 3: Navigate through all modules**

Click each top navigation button, verify overview page loads.

- [ ] **Step 4: Test basic CRUD in each module**

Add/edit/delete operations on at least Customer, Project, Finance modules.

### Task 11.4: Bug fixing & iterative improvement

- [ ] **Step 1: Fix bugs found during smoke testing**

- [ ] **Step 2: Adjust GridControl column configurations**

Match old system column widths, formats, and visibility.

- [ ] **Step 3: Polish UI details**

Align with old system layout patterns. Verify icon usage.
