# 客户编辑窗对齐 (S2) 实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:executing-plans. Steps use checkbox (`- [ ]`) syntax.

**Goal:** 将新系统 `CustomerWindow` 对齐老系统：补回业务人员多选（老 `ModifySalesButton` + `MultiSelectWindow`，存储为逗号分隔 ID）、补回 FileBox 附件面板（老 `my:FileBox`，右侧 265px + GridSplitter）。ProjectTab 仅老 `CustomerPage`（页面版）有，老 `CustomerWindow`（弹窗版，新系统对应物）无，YAGNI 不补。

**Architecture:** 业务人员改用 `SelectionWindow` 多选模式（新系统已有），存 `Cust_Organization.Sales` 为逗号分隔 ID 字符串（与老系统一致），`SalesName` 存对应姓名逗号串。FileBox 做成可复用 `Controls/FilePanel.xaml`（后续 Contract/SalesChannel 复用），绑定 `FileManagement` via `FileService`，文件夹按 `CustID` 隔离。

**Tech Stack:** WPF + DevExpress；EF Core 9；xUnit 后端直测；FTP via `FileService`。

## Global Constraints
- 后端逻辑标准 = 反编译版 `CustomerDomainService`；前端标准 = 源码版 `CustomerWindow.xaml(.cs)`
- `Cust_Organization.Sales` 字段为 `string`，存逗号分隔 UserID（老系统格式，`Sales.Split(',')`）
- 不为 DevExpress 控件写 UI 自动化，多选/附件逻辑走后端直测
- 复用 `SelectionWindow`（已支持 multiSelect）与 `FileService`

## File Structure

| 文件 | 职责 | 动作 |
|---|---|---|
| `QQCPA/Controls/FilePanel.xaml(.cs)` | 可复用附件面板：上传/下载/删除列表，绑定实体 ID + 文件夹根 | 新建 |
| `QQCPA/Views/CustomerManagement/CustomerWindow.xaml` | 业务人员改 TextBox+按钮；右侧加 FilePanel + GridSplitter | 修改 |
| `QQCPA/Views/CustomerManagement/CustomerWindow.xaml.cs` | Sales 多选存取；FilePanel 绑定 CustID | 修改 |
| `QQCPA.UITests/CustomerWindowSalesTests.cs` | Sales 多选存取后端直测 | 新建 |

---

## Task 1: 业务人员多选 — 存储格式对齐老系统

老系统 `Cust_Organization.Sales` = "1,2,3" 逗号分隔 UserID；`SalesName` = "张三,李四"。新系统现存单 int。改为逗号串。

**Files:**
- Modify: `QQCPA/Views/CustomerManagement/CustomerWindow.xaml`（业务人员：LookUpEdit → TextBox + [+]按钮）
- Modify: `QQCPA/Views/CustomerManagement/CustomerWindow.xaml.cs`（加载/保存 Sales 多选）
- Test: `QQCPA.UITests/CustomerWindowSalesTests.cs`

- [ ] **Step 1: 写失败测试 — 多选 Sales 存逗号串**

```csharp
// QQCPA.UITests/CustomerWindowSalesTests.cs
using System;
using System.Linq;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

[Collection("QQCPA App")]
public sealed class CustomerWindowSalesTests : IDisposable
{
    private const string Prefix = "UITEST_SALES_";
    private readonly ITestOutputHelper _out;
    private readonly int _custId;

    public CustomerWindowSalesTests(ITestOutputHelper output)
    {
        _out = output;
        BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.CustomerModuleId;
        var name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        using var db = new SageLightDbContext();
        var cust = new CustOrganization { Name = name, CreateTime = DateTime.Now, CreateUserId = Session.CurrentUser!.UserId };
        db.CustOrganizations.Add(cust);
        db.SaveChanges();
        _custId = cust.CustId;
    }

    [Fact(DisplayName = "TC-CUSTSALES-01 多选业务人员存逗号分隔ID与姓名")]
    public void TC_CUSTSALES_01_MultiSelect_PersistCommaSeparated()
    {
        // 取两个真实用户
        using (var db = new SageLightDbContext())
        {
            var users = db.SysUsers.Where(u => u.Status != 29).Take(2).ToList();
            Assert.True(users.Count >= 2, "测试库应至少有 2 个有效用户");
            var idStr = string.Join(",", users.Select(u => u.UserId));
            var nameStr = string.Join(",", users.Select(u => u.Name));

            var cust = db.CustOrganizations.Find(_custId)!;
            cust.Sales = idStr;
            cust.SalesName = nameStr;
            db.SaveChanges();
        }

        // 重新读出验证格式
        using (var db = new SageLightDbContext())
        {
            var cust = db.CustOrganizations.Find(_custId)!;
            Assert.Contains(",", cust.Sales);
            Assert.Contains(",", cust.SalesName);
            // 解析回数组应能还原
            var ids = cust.Sales.Split(',', StringSplitOptions.RemoveEmptyEntries);
            Assert.True(ids.Length >= 2);
        }
    }

    public void Dispose()
    {
        using var db = new SageLightDbContext();
        var cust = db.CustOrganizations.Find(_custId);
        if (cust != null) { db.CustOrganizations.Remove(cust); db.SaveChanges(); }
    }
}
```

注：需确认 `SysUsers` DbSet 名与 `SysUser.Status` 字段。若 `Status` 字段名/类型不同，按实际修正。

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~CustomerWindowSalesTests" -v q`
Expected: FAIL（编译错或断言失败——当前 Sales 存单 int 不含逗号）。

- [ ] **Step 3: XAML — 业务人员改 TextBox + [+] 按钮**

在 `CustomerWindow.xaml` 中，把业务人员 `LookUpEdit`（约 Grid.Row=5）替换为：
```xml
                    <!-- 6. *业务人员 (TextBox + [+]多选弹窗，匹配老系统 ModifySalesButton) -->
                    <TextBlock Grid.Row="5" Grid.Column="0" Text="*业务人员" VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
                    <Grid Grid.Row="5" Grid.Column="1" Margin="4,4">
                        <dxe:TextEdit x:Name="TxtSalesName" Height="26" IsEnabled="False"/>
                        <dx:SimpleButton x:Name="BtnSelectSales" Width="22" Height="22" HorizontalAlignment="Right"
                                         Content="+" FontWeight="Bold" FontSize="14" Click="BtnSelectSales_Click"/>
                    </Grid>
```

- [ ] **Step 4: 代码隐藏 — 加载/保存多选 Sales**

在 `CustomerWindow.xaml.cs`：
- 加载时（约 line 278）：把 `item.Sales` 逗号串解析为 ID 列表，查 `_salesUsers` 得 Name 列表，拼到 `TxtSalesName.Text`。
- 保存时（约 line 516）：`TxtSalesName` 旁的 `BtnSelectSales_Click` 把所选 ID/Name 存到 `c.Sales`/`c.SalesName`。
- 移除/保留 `CmbSales` 引用：若 XAML 已删 `CmbSales`，需同步删除代码中所有 `CmbSales` 引用，改用 `TxtSalesName` + `_selectedSalesIds` 字段。

新增字段与方法（替换原 `CmbSales` 相关逻辑）：
```csharp
    private List<int> _selectedSalesIds = new();

    private void LoadSales(string salesIdsCsv)
    {
        _selectedSalesIds.Clear();
        if (string.IsNullOrEmpty(salesIdsCsv)) { TxtSalesName.Text = string.Empty; return; }
        var names = new List<string>();
        foreach (var idStr in salesIdsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(idStr, out int id))
            {
                _selectedSalesIds.Add(id);
                var u = _salesUsers.FirstOrDefault(x => x.UserId == id);
                if (u != null) names.Add(u.Name);
            }
        }
        TxtSalesName.Text = string.Join(",", names);
    }

    private void BtnSelectSales_Click(object sender, RoutedEventArgs e)
    {
        var items = _salesUsers.Select(u => new SelectionItem(u.UserId.ToString(), u.Name)).ToList();
        var preselected = _selectedSalesIds.Select(i => i.ToString());
        using var win = new SelectionWindow("选择业务人员", items, true, preselected);
        if (win.ShowDialog() == true)
        {
            _selectedSalesIds = win.SelectedItems
                .Select(s => int.Parse(s.Id))
                .ToList();
            TxtSalesName.Text = string.Join(",", win.SelectedItems.Select(s => s.Name));
        }
    }
```

保存处（原 `if (CmbSales.EditValue is int salesId)` 分支）替换为：
```csharp
        c.Sales = string.Join(",", _selectedSalesIds);
        c.SalesName = TxtSalesName.Text;
```
加载处（原 `if (!string.IsNullOrEmpty(item.Sales) && int.TryParse(...))` 分支）替换为 `LoadSales(item.Sales);`。`SetFieldsEnabled` 中 `CmbSales.IsEnabled = enabled;` 改为 `BtnSelectSales.IsEnabled = enabled;`。新增/取消重置处 `CmbSales.EditValue = null;` 改为 `{ _selectedSalesIds.Clear(); TxtSalesName.Text = string.Empty; }`。

- [ ] **Step 5: 运行确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~CustomerWindowSalesTests" -v q`
Expected: PASS。
Run: `dotnet build QQCPA/QQCPA.csproj -v q`
Expected: 成功（无 `CmbSales` 残留引用）。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Views/CustomerManagement/CustomerWindow.xaml QQCPA/Views/CustomerManagement/CustomerWindow.xaml.cs QQCPA.UITests/CustomerWindowSalesTests.cs
git commit -m "feat(customer): 业务人员改多选(逗号分隔ID/姓名)对齐老系统"
```

---

## Task 2: 可复用 FilePanel 附件面板

老系统 `my:FileBox`（`Controls/FileBox.xaml`）：标题 + 上传/下载/删除/新建文件夹按钮 + 文件列表，绑定实体文件夹。

**Files:**
- Create: `QQCPA/Controls/FilePanel.xaml` + `Controls/FilePanel.xaml.cs`
- Test: `QQCPA.UITests/FilePanelTests.cs`

**Interfaces:**
- Produces: `public partial class FilePanel : UserControl { public void Bind(int ownerId, string folderRoot); }` — `folderRoot` 形如 `/Customer/Cust`，实际路径 = `folderRoot + ownerId`。内部用 `FileService` 上传/下载/删除，列 `FileManagement`。

- [ ] **Step 1: 写失败测试 — Bind 后列出该文件夹文件**

```csharp
// QQCPA.UITests/FilePanelTests.cs
using System.Linq;
using QQCPA.Controls;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

public class FilePanelTests
{
    [Fact(DisplayName = "TC-FILEPANEL-01 Bind 后 ListFiles 返回该文件夹记录")]
    public void TC_FILEPANEL_01_Bind_ListsFiles()
    {
        // FilePanel.Bind 不做网络，仅设置上下文；ListFiles 查 DB FileManagement by Path prefix
        var panel = new FilePanel();
        panel.Bind(12345, "/Customer/Cust");
        var files = panel.ListFiles();
        Assert.NotNull(files);
        // 不断言数量（测试库可能无记录），只断言查询不抛异常且过滤正确
        Assert.All(files, f => Assert.StartsWith("/Customer/Cust12345", f.Path ?? ""));
    }
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~FilePanelTests" -v q`
Expected: FAIL — `FilePanel` 未定义。

- [ ] **Step 3: 实现 FilePanel**

```xml
<!-- QQCPA/Controls/FilePanel.xaml -->
<UserControl x:Class="QQCPA.Controls.FilePanel"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:dx="http://schemas.devexpress.com/winfx/2008/xaml/core"
    xmlns:dxb="http://schemas.devexpress.com/winfx/2008/xaml/bars"
    xmlns:dxg="http://schemas.devexpress.com/winfx/2008/xaml/grid">
    <Grid>
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
        </Grid.RowDefinitions>
        <StackPanel Orientation="Horizontal" Margin="0,0,0,4">
            <TextBlock x:Name="LblTitle" Text="附件" Foreground="#FF1285C3" FontSize="14" VerticalAlignment="Center"/>
            <dx:SimpleButton x:Name="BtnUpload" Content="上传" Width="60" Height="24" Margin="8,0,0,0" Click="BtnUpload_Click"/>
            <dx:SimpleButton x:Name="BtnDownload" Content="下载" Width="60" Height="24" Margin="4,0,0,0" Click="BtnDownload_Click"/>
            <dx:SimpleButton x:Name="BtnDelete" Content="删除" Width="60" Height="24" Margin="4,0,0,0" Click="BtnDelete_Click"/>
        </StackPanel>
        <dxg:GridControl x:Name="gridFiles" Grid.Row="1">
            <dxg:GridControl.View>
                <dxg:TableView ShowGroupPanel="False" AllowEditing="False" NavigationStyle="Row" ShowIndicator="False"/>
            </dxg:GridControl.View>
            <dxg:GridControl.Columns>
                <dxg:GridColumn FieldName="Name" Header="文件名" Width="160"/>
                <dxg:GridColumn FieldName="FileSize" Header="大小" Width="80"/>
                <dxg:GridColumn FieldName="CreateTime" Header="上传时间" Width="120"/>
            </dxg:GridControl.Columns>
        </dxg:GridControl>
    </Grid>
</UserControl>
```

```csharp
// QQCPA/Controls/FilePanel.xaml.cs
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;

namespace QQCPA.Controls;

public partial class FilePanel : UserControl
{
    private int _ownerId;
    private string _folderRoot;
    private string FolderPath => $"{_folderRoot}{_ownerId}";
    private readonly FileService _fileService = new();

    public FilePanel()
    {
        InitializeComponent();
    }

    /// <summary>绑定实体 ID 与文件夹根（如 "/Customer/Cust"），实际路径 = root + ownerId。</summary>
    public void Bind(int ownerId, string folderRoot)
    {
        _ownerId = ownerId;
        _folderRoot = folderRoot;
        Reload();
    }

    /// <summary>列出当前文件夹的文件记录（公开供测试）。</summary>
    public List<FileManagement> ListFiles()
    {
        using var db = new SageLightDbContext();
        var prefix = FolderPath;
        return db.FileManagements
            .Where(f => f.Path != null && f.Path.StartsWith(prefix))
            .OrderByDescending(f => f.CreateTime)
            .ToList();
    }

    private void Reload()
    {
        gridFiles.ItemsSource = ListFiles();
    }

    private async void BtnUpload_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Multiselect = true };
        if (dlg.ShowDialog() != true) return;
        foreach (var file in dlg.FileNames)
        {
            using var stream = System.IO.File.OpenRead(file);
            var fileName = System.IO.Path.GetFileName(file);
            await _fileService.UploadToFolderAsync(stream, FolderPath, fileName, 0);
        }
        Reload();
    }

    private async void BtnDownload_Click(object sender, RoutedEventArgs e)
    {
        if (gridFiles.GetFocusedRow() is not FileManagement file) return;
        var dlg = new Microsoft.Win32.SaveFileDialog { FileName = file.Name };
        if (dlg.ShowDialog() != true) return;
        await _fileService.DownloadFileAsync(file.FileId, dlg.FileName);
    }

    private async void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (gridFiles.GetFocusedRow() is not FileManagement file) return;
        if (MessageBox.Show($"确定删除「{file.Name}」？", "确认", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        await _fileService.DeleteFileAsync(file.FileId);
        Reload();
    }
}
```

注：`FileService.UploadToFolderAsync(stream, remoteDir, originalFileName, folderId)` 签名按实际；`FileManagement.Path` 字段需与 `FileService` 写入路径约定一致。若不一致，调整 `ListFiles` 的 prefix 过滤。

- [ ] **Step 4: 运行确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~FilePanelTests" -v q`
Expected: PASS。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Controls/FilePanel.xaml QQCPA/Controls/FilePanel.xaml.cs QQCPA.UITests/FilePanelTests.cs
git commit -m "feat(customer): 可复用 FilePanel 附件面板(上传/下载/删除)"
```

---

## Task 3: CustomerWindow 集成 FilePanel

**Files:**
- Modify: `QQCPA/Views/CustomerManagement/CustomerWindow.xaml`（右侧加 GridSplitter + FilePanel）
- Modify: `QQCPA/Views/CustomerManagement/CustomerWindow.xaml.cs`（加载客户后 Bind FilePanel）

- [ ] **Step 1: XAML — 根 Grid 改两列，右侧 FilePanel**

把 `CustomerWindow.xaml` 根 `<Grid>` 改为：
```xml
    <Grid>
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
        </Grid.RowDefinitions>
        <Grid.ColumnDefinitions>
            <ColumnDefinition Width="*"/>
            <ColumnDefinition Width="5"/>
            <ColumnDefinition Width="280"/>
        </Grid.ColumnDefinitions>
        <!-- 工具栏 Grid.Row=0 Grid.ColumnSpan=3 -->
        <!-- TabControl Grid.Row=1 Grid.Column=0 -->
        <GridSplitter Grid.Row="1" Grid.Column="1" Width="5" HorizontalAlignment="Stretch"/>
        <ctrls:FilePanel x:Name="filePanel" Grid.Row="1" Grid.Column="2" Margin="5,0,0,0"/>
    </Grid>
```
加 xmlns:ctrls="clr-namespace:QQCPA.Controls"。工具栏 Border 加 `Grid.ColumnSpan="3"`，TabControl 不变列。

- [ ] **Step 2: 代码隐藏 — Bind**

在 `CustomerWindow.xaml.cs` 加载客户实体后（已有 `LoadCustomer` 之类方法，设置完各字段后）追加：
```csharp
        filePanel.Bind(entity.CustId, "/Customer/Cust");
```
新增模式下 `entity.CustId` 尚未生成，则在保存成功（拿到新 CustId）后 `filePanel.Bind(newCustId, "/Customer/Cust");`。

- [ ] **Step 3: 编译 + 手动 smoke**

Run: `dotnet build QQCPA/QQCPA.csproj -v q`
Expected: 成功。
手动：打开客户编辑窗，右侧出现附件面板，上传一个文件后列表刷新。

- [ ] **Step 4: 提交**

```bash
git add QQCPA/Views/CustomerManagement/CustomerWindow.xaml QQCPA/Views/CustomerManagement/CustomerWindow.xaml.cs
git commit -m "feat(customer): CustomerWindow 集成 FilePanel 附件面板"
```

---

## 后续
S2 完成后启动 S3 ContractListPage（归档列 + NameWithNumber + 6 筛选字段）。
