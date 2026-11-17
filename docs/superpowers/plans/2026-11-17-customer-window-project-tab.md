# 客户窗口精简与「项目」Tab Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 精简客户窗口基本信息与 Tab，新建客户默认「活动」，并新增只读的客户项目列表 Tab。

**Architecture:** 在 `CustomerWindow` 内直接实现，不抽公共项目列表控件。后端抽出两个可直测的小服务：`CustomerCreateService.ResolveActiveStatusId`（活动状态解析）与 `CustomerProjectService.FindForCustomer`（按 `CustomerIDs` 精确查项目）。UI 层只做绑定与打开窗口。

**Tech Stack:** .NET 9 WPF、DevExpress 26.1.4、EF Core 9、xUnit、SQL Server。

**Spec:** `docs/superpowers/specs/2026-11-17-customer-window-project-tab-design.md`

## Global Constraints

- DevExpress 引用固定 26.1.4，不要改版本。
- 构建前必须停止 FileServer，否则全解决方案构建会锁 `QQCPA.FileServer.exe`。
- 运行测试前关闭正在运行的 `QQCPA.exe`。
- 本项目没有 `InternalsVisibleTo`；测试需要访问的类型/成员必须是 `public`。
- 不执行 `git commit` / `git push`，除非用户明确要求。
- 中文注释与字符串按仓库现有风格书写；临时 `.ps1` / `.sql` 文件必须带 UTF-8 BOM。
- 项目客户字段 `Proj_BaseInfo.CustomerIDs` 是逗号/分号混存的文本，必须精确解析 ID，不能用子串匹配作为最终判定。

## Review Focus

1. 客户 ID 是更长 ID 的子串（如客户 123 与项目客户 1230）时不能误匹配 → Task 3 测试。
2. `CustomerIDs` 为 NULL、空串、含分号或空格时不能抛异常 → Task 3 测试。
3. 客户没有任何项目时返回空列表而不是 null/异常 → Task 3 测试。
4. `DataConfig.xml` 有值时返回 44，缺配置时回退字典「活动」→ Task 2 测试。
5. 向导总步数变为 2，越界步数仍抛 `ArgumentOutOfRangeException` → Task 1 测试。

---

### Task 1: 向导两步化

**Files:**
- Modify: `QQCPA/Services/CustomerWizardSteps.cs`
- Test: `QQCPA.UITests/CustomerWizardStepsTests.cs`

**Interfaces:**
- Produces: `CustomerWizardSteps.TotalSteps == 2`；`BuildNodes(int)` 返回节点名为 `基本信息`、`确认创建`。

- [ ] **Step 1: 改测试为两步断言**

把 `CustomerWizardStepsTests` 改成：`BuildNodes(0)` 返回 2 个节点，名称 `["基本信息", "确认创建"]`，第 0 个 `IsCurrent`、第 1 个 `IsPending`；`BuildNodes(1)` 第 0 个 `IsCompleted`、第 1 个 `IsCurrent`；`TotalSteps == 2`；`BuildNodes(-1)` 与 `BuildNodes(2)` 抛 `ArgumentOutOfRangeException`。

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~CustomerWizardStepsTests`
Expected: FAIL（节点数与名称仍为三步）。

- [ ] **Step 3: 实现两步**

在 `CustomerWizardSteps.cs` 中把 `NodeNames` 改为 `{ "基本信息", "确认创建" }`，`TotalSteps` 改为 `2`。其余逻辑不变。

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~CustomerWizardStepsTests`
Expected: PASS。

---

### Task 2: 新建客户状态固定为「活动」

**Files:**
- Modify: `QQCPA/Services/CustomerCreateService.cs`
- Test: `QQCPA.UITests/CustomerCreateServiceTests.cs`

**Interfaces:**
- Produces: `public static short? CustomerCreateService.ResolveActiveStatusId(SageLightDbContext db)`。
- `Create(...)` 在落库前把 `customer.Status` 设为活动状态（若解析得到）。

- [ ] **Step 1: 写失败测试**

在 `CustomerCreateServiceTests` 增加：

```csharp
[Fact(DisplayName = "TC-CCS-08 新建客户状态固定为活动")]
public void TC_CCS_08_CreatedCustomerStatusIsActive()
{
    var name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
    using var db = new SageLightDbContext();
    var expected = QQCPA.Config.DataConfigModel.Instance.CustomerStatus["Activity"];

    Assert.Equal((short?)expected, CustomerCreateService.ResolveActiveStatusId(db));

    var result = CustomerCreateService.Create(db, new CustOrganization
    {
        Name = name,
        CreateTime = DateTime.Now,
        CreateUserId = _userId
    }, new List<CustConnectionPerson>());

    Assert.True(result.Success, result.Error);
    var saved = db.CustOrganizations.Find(result.CustId);
    Assert.Equal((short?)expected, saved!.Status);
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~CustomerCreateServiceTests`
Expected: 编译失败（`ResolveActiveStatusId` 不存在）。

- [ ] **Step 3: 实现解析与赋值**

在 `CustomerCreateService` 增加：

```csharp
/// <summary>新建客户默认状态：DataConfig 的 Activity；缺配置时回退字典中名为「活动」的状态。</summary>
public static short? ResolveActiveStatusId(SageLightDbContext db)
{
    if (QQCPA.Config.DataConfigModel.Instance.CustomerStatus.TryGetValue("Activity", out var id))
        return id;

    return db.SysDictionaries.AsNoTracking()
        .Where(d => d.TableName == "Cust_Organization" && d.Type == DictType.Status && d.Name == "活动")
        .Select(d => (short?)d.DictionaryId)
        .FirstOrDefault();
}
```

`Create` 在名称校验通过后、`SaveChanges` 前执行：

```csharp
var activeStatusId = ResolveActiveStatusId(db);
if (activeStatusId.HasValue)
    customer.Status = activeStatusId.Value;
```

补充 `using Microsoft.EntityFrameworkCore;`、`using QQCPA.Helpers;`、`using QQCPA.Config;`（按现有 using 去重）。

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~CustomerCreateServiceTests`
Expected: PASS（含原有 7 个用例）。

---

### Task 3: 客户项目查询服务

**Files:**
- Create: `QQCPA/Services/CustomerProjectService.cs`
- Test: `QQCPA.UITests/CustomerProjectServiceTests.cs`

**Interfaces:**
- Produces: `public static List<ProjBaseInfo> CustomerProjectService.FindForCustomer(SageLightDbContext db, int custId)`。
- 返回按 `CreateTime` 降序、`CustomerIDs` 精确包含 `custId` 的项目；`custId <= 0` 返回空列表。

- [ ] **Step 1: 写失败测试**

新建 `CustomerProjectServiceTests`（`[Collection("QQCPA App")]`，`BackendSession.LoginAsTestUser()`，自清理）：

```csharp
[Fact(DisplayName = "TC-CUSTPROJ-01 只按CustomerIDs精确匹配当前客户")]
public void TC_CUSTPROJ_01_ExactMatch()
{
    using var db = new SageLightDbContext();
    var cust = new CustOrganization { Name = CustPrefix + Guid.NewGuid().ToString("N")[..8], CreateTime = DateTime.Now, CreateUserId = _user.UserId };
    db.CustOrganizations.Add(cust);
    db.SaveChanges();
    var id = cust.CustId;

    var p1 = MakeProject($"{id}", DateTime.Now.AddDays(-1));
    var p2 = MakeProject($"999;{id}", DateTime.Now);
    var p3 = MakeProject($"{id}0", DateTime.Now.AddDays(-2)); // 子串但非精确匹配
    var p4 = MakeProject(null, DateTime.Now.AddDays(-3));
    db.ProjBaseInfos.AddRange(p1, p2, p3, p4);
    db.SaveChanges();

    var result = CustomerProjectService.FindForCustomer(db, id);

    Assert.Equal(new[] { p2.ProjectId, p1.ProjectId }, result.Select(r => r.ProjectId));
    Assert.Empty(CustomerProjectService.FindForCustomer(db, 0));
}
```

`MakeProject` 使用与 `ProjectCrudTests` 相同的最小必填字段（`InstitutionId=1`、`ServiceTypeId=5`、`ReferenceId=1`、`Annual="2022"`、`Status=0`、`TransationGuid`、`CreateTime`、`BeginTime`、`CreateUserId`），名称加唯一前缀。

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~CustomerProjectServiceTests`
Expected: 编译失败（服务不存在）。

- [ ] **Step 3: 实现服务**

新建 `QQCPA/Services/CustomerProjectService.cs`：

```csharp
public static class CustomerProjectService
{
    public static List<ProjBaseInfo> FindForCustomer(SageLightDbContext db, int custId)
    {
        if (custId <= 0) return new List<ProjBaseInfo>();

        var token = custId.ToString();
        var candidates = db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.CustomerIds != null && p.CustomerIds.Contains(token))
            .OrderByDescending(p => p.CreateTime)
            .ToList();

        return candidates
            .Where(p => ParseIds(p.CustomerIds).Contains(custId))
            .ToList();
    }

    private static HashSet<int> ParseIds(string? ids)
    {
        var set = new HashSet<int>();
        if (string.IsNullOrEmpty(ids)) return set;
        foreach (var part in ids.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(part.Trim(), out var id)) set.Add(id);
        return set;
    }
}
```

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~CustomerProjectServiceTests`
Expected: PASS。

---

### Task 4: 客户窗口布局与字段隐藏（XAML）

**Files:**
- Modify: `QQCPA/Views/CustomerManagement/CustomerWindow.xaml`

**Interfaces:**
- Consumes: 无。
- Produces: `tabControl` 占满内容区；8 个基本信息字段折叠；联系人/合同 Tab 折叠。后续 Task 5 在此结构上插入项目 Tab。

- [ ] **Step 1: 隐藏 8 个基本信息字段**

给以下标签与控件加 `Visibility="Collapsed"`：

| 字段 | 控件 |
|---|---|
| 状态 | `CmbStatus` |
| 服务类型 | `CmbCustomerType` |
| 客户类别 | `CmbCategory` |
| 负责部门 | `TxtOrgName` + `BtnSelectOrg` 所在的 `Grid` 及其标签 |
| 组织形式 | `CmbOrgType`（原本已折叠，保持） |
| 所属行业 | `CmbTrade` |
| 地址 | `TxtAddress` |
| 邮编 | `TxtZipcode` |

可见字段只剩：`TxtName`、销售渠道、业务人员。

- [ ] **Step 2: TabControl 占满窗口**

- `tabControl` 增加 `Grid.ColumnSpan="3"`。
- `WizConfirmPanel` 增加 `Grid.ColumnSpan="3"`。
- `GridSplitter` 增加 `Visibility="Collapsed"`。
- `filePanel` 保持 `Visibility="Collapsed"` 不动。

- [ ] **Step 3: 隐藏联系人/合同 Tab**

给 `tabContacts`、`tabContracts` 增加 `Visibility="Collapsed"`（保留 `IsEnabled="False"` 与内容）。

- [ ] **Step 4: 构建确认**

Run: `dotnet build QQCPA/QQCPA.csproj`
Expected: 构建成功，0 error。

---

### Task 5: 新增「项目」Tab 与打开项目窗

**Files:**
- Modify: `QQCPA/Views/CustomerManagement/CustomerWindow.xaml`
- Modify: `QQCPA/Views/CustomerManagement/CustomerWindow.xaml.cs`

**Interfaces:**
- Consumes: `CustomerProjectService.FindForCustomer(db, custId)`（Task 3）；`ProjectListRow`、`ProjectWindowLauncher`（`QQCPA.Views.ProjectManagement`）。
- Produces: `tabProjects`、`gridProjects`、`LoadProjects()`、`SetToolbarForProjects()`。

- [ ] **Step 1: 在 `tabBaseInfo` 之后插入项目 Tab**

在 `CustomerWindow.xaml` 的基本信息 `</TabItem>` 与联系人 Tab 之间加入：

```xml
<TabItem x:Name="tabProjects" Header="项目">
    <Grid Margin="5">
        <dxg:GridControl x:Name="gridProjects" MouseDoubleClick="ProjectGrid_MouseDoubleClick">
            <dxg:GridControl.Columns>
                <dxg:GridColumn FieldName="StatusText" Header="状态" Width="110">
                    <dxg:GridColumn.CellTemplate>
                        <DataTemplate>
                            <TextBlock Text="{Binding RowData.Row.StatusText}"
                                       ToolTip="{Binding RowData.Row.StatusText}"
                                       TextTrimming="CharacterEllipsis"
                                       VerticalAlignment="Center" Margin="5,0"/>
                        </DataTemplate>
                    </dxg:GridColumn.CellTemplate>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="ProjectNumber" Header="项目编号" Width="Auto"/>
                <dxg:GridColumn FieldName="Name" Header="项目名称" Width="Auto">
                    <dxg:GridColumn.DisplayTemplate>
                        <ControlTemplate>
                            <TextBlock Text="{Binding Value}"
                                       Foreground="#FF0072C6"
                                       TextDecorations="Underline"
                                       Background="Transparent"
                                       Cursor="Hand"
                                       VerticalAlignment="Center"
                                       MouseLeftButtonUp="ProjectName_Click"/>
                        </ControlTemplate>
                    </dxg:GridColumn.DisplayTemplate>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="ServiceTypeName" Header="服务类型" Width="100"/>
                <dxg:GridColumn FieldName="SubServiceTypeName" Header="子服务类型" Width="120"/>
                <dxg:GridColumn FieldName="SalesUserName" Header="业务人员" Width="90"/>
                <dxg:GridColumn FieldName="BeginTime" Header="开始日期" Width="100">
                    <dxg:GridColumn.EditSettings>
                        <dxe:DateEditSettings DisplayFormat="d"/>
                    </dxg:GridColumn.EditSettings>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="PmUserName" Header="项目经理" Width="80"/>
                <dxg:GridColumn FieldName="AssistantUserName" Header="项目助理" Width="100"/>
            </dxg:GridControl.Columns>
            <dxg:GridControl.View>
                <dxg:TableView x:Name="ProjectGridView"
                               AutoWidth="False" ShowGroupPanel="False" AllowEditing="False"
                               NavigationStyle="Row" ShowVerticalLines="True" ShowHorizontalLines="True"
                               RowMinHeight="26" AllowPerPixelScrolling="True"/>
            </dxg:GridControl.View>
        </dxg:GridControl>
    </Grid>
</TabItem>
```

- [ ] **Step 2: 加项目名称解析字典与加载方法**

在 `CustomerWindow.xaml.cs`：

- 加 `using QQCPA.Views.ProjectManagement;`、`using Microsoft.EntityFrameworkCore;`。
- 加字段：

```csharp
private Dictionary<int, string> _userNameLookup = new();
private Dictionary<int, string> _serviceTypeLookup = new();
private Dictionary<int, string> _subServiceTypeLookup = new();
private Dictionary<short, string> _projectStatusLookup = new();
```

- 在 `LoadComboBoxData()` 末尾构建字典（与 `ProjectListPage.InitializeSearchControls` 同口径）：
  - 用户：来自现有 `_salesUsers`。
  - 服务类型：`SysFileDictionaries` 中 `FileType == "ServiceSystem" && Level == 2`。
  - 子服务类型：`ParentId` 属于上述 Level 2 的节点。
  - 项目状态：`SysProjectDictionaries` 的 `ProjectDictionaryId -> Name`。

- 实现 `LoadProjects()`：`_custId <= 0` 时清空；否则调用 `CustomerProjectService.FindForCustomer(_db, _custId)`，映射为 `ProjectListRow`：

```csharp
ProjectId = p.ProjectId,
ProjectNumber = p.ProjectNumber ?? "",
Name = p.Name ?? "",
Status = p.Status,
StatusText = _projectStatusLookup.TryGetValue(p.Status, out var s) ? s : p.Status.ToString(),
ServiceTypeName = LookupServiceType(p.ServiceTypeId),
SubServiceTypeName = LookupSubServiceType(p.SubServiceTypeId),
SalesUserName = LookupUserName(p.SalesUserId),
BeginTime = p.BeginTime,
PmUserName = LookupUserName(p.PmuserId),
AssistantUserName = LookupNames(p.AssistantUserIds),
CustomerIds = p.CustomerIds,
Model = p
```

实现三个查找辅助方法：`LookupServiceType(int)`、`LookupSubServiceType(int?)`、`LookupUserName(int?)`、`LookupNames(string?)`。

- [ ] **Step 3: 打开项目窗**

```csharp
private void ProjectName_Click(object sender, MouseButtonEventArgs e) => OpenFocusedProject();

private void ProjectGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenFocusedProject();

private void OpenFocusedProject()
{
    if (gridProjects.GetFocusedRow() is not ProjectListRow row) return;
    var model = _db.ProjBaseInfos.AsNoTracking().FirstOrDefault(p => p.ProjectId == row.ProjectId);
    if (model == null) return;
    if (ProjectWindowLauncher.Open(Window.GetWindow(this), model) == true)
        LoadProjects();
}
```

- [ ] **Step 4: 工具栏与 Tab 切换**

- `SetToolbarState()` 增加 `case "ProjectTabItem": SetToolbarForProjects(); break;`。
- 新增 `SetToolbarForProjects()`：把 `BtnToolbarCreate/Modify/Delete/Save/Cancel` 全部设为 `Collapsed`。
- `TabControl_SelectionChanged()` 的映射增加 `"tabProjects" => "ProjectTabItem"`；在设置 `_nowTab` 后，若为 `ProjectTabItem` 则调用 `LoadProjects()`。

- [ ] **Step 5: 构建确认**

Run: `dotnet build QQCPA/QQCPA.csproj`
Expected: 构建成功，0 error。

---

### Task 6: 向导 UI 适配两步与新建默认值

**Files:**
- Modify: `QQCPA/Views/CustomerManagement/CustomerWindow.xaml.cs`

**Interfaces:**
- Consumes: `CustomerWizardSteps.TotalSteps == 2`（Task 1）；`CustomerCreateService.ResolveActiveStatusId`（Task 2）。
- Produces: 新建向导两步；新建客户隐藏字段留空、状态「活动」；`SaveBaseInfo` 新增分支同样写活动状态。

- [ ] **Step 1: 新建默认值**

- 在字段区加 `private short? _activeStatusId;`，在 `LoadComboBoxData()` 里赋值：
  `_activeStatusId = CustomerCreateService.ResolveActiveStatusId(_db);`
- `ClearBaseInfoFields()` 改为：
  - `CmbStatus.SelectedItem = _statuses.FirstOrDefault(d => d.DictionaryId == _activeStatusId);`
  - `CmbCustomerType.SelectedItem = null; CmbCategory.SelectedItem = null; CmbOrgType.SelectedItem = null; CmbTrade.SelectedItem = null;`
  - `TxtAddress.Text = ""; TxtZipcode.Text = ""; TxtOrgName.Text = ""; _selectedOrgId = "";`
  - 其余现有清空逻辑保留。
- `SaveBaseInfo()` 的新增分支（`_editItem == null`）在 `Add` 前加：
  `newCust.Status = _activeStatusId ?? newCust.Status;`

- [ ] **Step 2: 向导两步 UI**

- `EnterWizardMode()` 中删除 `tabContacts.IsEnabled = true;`（Tab 已隐藏），其余保留。
- `RefreshWizardUi()`：
  - `bool confirmStep = _wizardStep == 1;`
  - 非确认步：`tabControl.SelectedItem = tabBaseInfo;`，`ToolbarBorder.Visibility = Visibility.Collapsed;`
  - 确认摘要改为：
    `$"客户名称：{TxtName.Text.Trim()}\n状态：活动\n\n点击「保存」创建客户。"`
  - 删除按 `_wizardStep` 设置 `tabControl.SelectedIndex` 与联系人工具栏可见性的旧逻辑。
- `BtnPrevStep_Click()`、`BtnNextStep_Click()`、`BtnWizardSave_Click()` 删除 `CanLeaveContactStep()` 调用。
- 删除 `CanLeaveContactStep()` 方法（已无调用点）。
- `BtnWizardSave_Click()` 传给 `CustomerCreateService.Create` 的联系人改为 `new List<CustConnectionPerson>()`；`cust.Status` 由服务统一设置。
- 第 0 步仍是名称必填 + `CustomerCreateService.IsDuplicateName` 查重。

- [ ] **Step 3: 构建与测试**

Run: `dotnet build QQCPA/QQCPA.csproj`
Expected: 构建成功。

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~CustomerWizardStepsTests|FullyQualifiedName~CustomerCreateServiceTests|FullyQualifiedName~CustomerProjectServiceTests"`
Expected: PASS。

---

### Task 7: 全量验证

**Files:** 无新增。

- [ ] **Step 1: 停止 FileServer / QQCPA 进程**

Run: `taskkill /F /IM QQCPA.FileServer.exe`（若不存在会报错，忽略）与 `taskkill /F /IM QQCPA.exe`（同上）。

- [ ] **Step 2: 构建解决方案**

Run: `dotnet build QQCPA.sln`
Expected: 0 error。

- [ ] **Step 3: 跑相关测试**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~CustomerWizardStepsTests|FullyQualifiedName~CustomerCreateServiceTests|FullyQualifiedName~CustomerProjectServiceTests|FullyQualifiedName~CustomerCrudTests"`
Expected: 全部 PASS。

- [ ] **Step 4: 手工 UI 验证清单**

启动 `QQCPA.exe`，登录 liujw：

1. 客户管理 → 新增：向导只有「基本信息 → 确认创建」两步。
2. 基本信息页看不到状态/服务类型/客户类别/负责部门/组织形式/所属行业/地址/邮编。
3. 保存后到数据库/列表中确认新客户状态为「活动」。
4. 打开该客户：窗口只有「基本信息」「项目」两个可见 Tab，TabControl 占满窗口。
5. 给该客户建一个项目（项目模块），回到客户窗口的项目 Tab：能看到该项目；点项目名称或双击行能打开项目窗。
6. 打开一个已有客户：确认原状态、服务类型等隐藏字段没有被清空（数据库值不变）。

---

## Self-Review

- **Spec coverage:** 隐藏字段/活动状态/占满窗口/隐藏两个 Tab/项目 Tab/两步向导均有任务覆盖。
- **Type consistency:** `ResolveActiveStatusId` 返回 `short?`，`_activeStatusId` 为 `short?`，`ProjBaseInfo.Status` 为 `short`；`_projectStatusLookup` 键为 `short`。一致。
- **Review Focus:** 五条均对应 Task 1/2/3 的测试。
- **Proportion:** 计划以接口与测试为主，未展开实现体。
