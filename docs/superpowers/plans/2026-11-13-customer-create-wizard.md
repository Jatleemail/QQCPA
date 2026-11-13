# 客户新增向导实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** CustomerWindow 新增客户改为三步向导（基本信息 → 联系人 → 确认创建），顶部用 FlowProgressView 节点条展示进度，并修复窗口内「新增」覆盖原客户的 bug。

**Architecture:** 落库与校验抽成可后端直测的 `CustomerCreateService`（原子保存客户+联系人、重名校验）；向导节点条由纯逻辑 `CustomerWizardSteps` 构造节点数据，复用现有 `Controls/FlowProgressView` 展示；CustomerWindow 增加向导模式（隐藏 Tab 头与旧工具栏，步骤条驱动内容切换），联系人在向导期间存内存列表、最后一步原子落库。

**Tech Stack:** WPF (.NET 9) + DevExpress 26.1.4（钉死版本）；xUnit 后端直测（真实库，DevExpress 工具栏按钮无法 UIA 点击，沿用 BackendSession 模式）。

**Spec:** `docs/superpowers/specs/2026-11-13-customer-create-wizard-design.md`

## Global Constraints

- DevExpress 引用必须钉 26.1.4（浮动 26.1.* 会漂到未注册的 26.1.5 导致构建告警+试用弹窗）
- 跑测试前不能有 QQCPA.exe 在运行（会锁 bin 输出）；构建前 FileServer 不能在运行
- 测试自清理：新增数据用 `UITEST_` 前缀唯一命名，测试结束物理删除
- 旧测试基线：`QQCPA.UITests` 套件当前基线为 6 个失败（钉版本后）；新任务不得新增失败
- 名称查重语义：沿用 `db.CustOrganizations.Any(c => c.Name == name)` 等值比较（库排序规则 Chinese_PRC_CI_AS：大小写不敏感、忽略尾随空格），含已删除客户

## Review Focus

1. **重名变体绕过**：`" ABC "` vs 库内 `"abc"`（大小写/首尾空格差异）——第一步应拦下。测试：同大小写变体/首尾空格变体插入被拒（依赖 CI_AS 排序规则语义）→ Task 1 测试。
2. **联系人孤儿**：联系人未回填新生成的 CustId → 落库后查 CustId 一致性。→ Task 1 测试。
3. **部分落库**：客户写入成功但联系人写入失败 → 必须同一次 SaveChanges 回滚。→ Task 1 测试（用超长字段触发约束失败验证回滚）。
4. **回归：窗口内新增覆盖原客户**（本次要修的 bug）→ 服务层测试断言 Create 永远新增新行、原行 Name 不变。→ Task 1 测试。
5. **向导取消残留**：取消/直接关窗后库内无残留 → 服务层无写操作即无残留（窗口层不落库），由 Task 4 代码走查确认取消路径不调用服务。→ Task 4 步骤内注明。

---

### Task 1: CustomerCreateService（校验 + 原子落库）

**Files:**
- Create: `QQCPA/Services/CustomerCreateService.cs`
- Test: `QQCPA.UITests/CustomerCreateServiceTests.cs`

**Interfaces:**
- Produces:
  - `namespace QQCPA.Services`
  - `public sealed record CustomerCreateResult(bool Success, int CustId, string Error);`
  - `public static class CustomerCreateService { public static CustomerCreateResult Create(SageLightDbContext db, CustOrganization customer, IList<CustConnectionPerson> contacts); public static bool IsDuplicateName(SageLightDbContext db, string name, int excludeCustId = 0); }`
  - `Create` 契约：name 为空 → (false, 0, "名称不能为空")；`IsDuplicateName` 为真 → (false, 0, "客户名称已存在")；成功 → 客户 Add+落库取自增 CustId，联系人全部回填 `CustId = customer.CustId` 并 Add，**一次** `SaveChanges` 后返回 (true, custId, "")。所有写操作单次 SaveChanges = 原子。`customer.CreateTime/CreateUserId` 由调用方（窗口）设置。
  - Task 4 依赖以上三个成员名与签名。

- [ ] **Step 1: 写失败测试** `QQCPA.UITests/CustomerCreateServiceTests.cs`

  `[Collection("QQCPA App")]`、`IDisposable` 自清理，参考 `CustomerCrudTests.cs` 模式（`BackendSession.LoginAsTestUser()`、`Session.CurrentModuleId = BackendSession.CustomerModuleId`、`UITEST_CREATE_` 前缀）。用例：
  - TC-CCS-01 成功创建：空库中唯一名客户 + 2 个联系人 → Success=true；重开 db 断言客户存在、两条联系人 `CustId == 结果 CustId`（孤儿检查）、`CreateTime/CreateUserId` 为传入值
  - TC-CCS-02 重名拦截：先插一条 `"UITEST_CREATE_X"`，再以同名（含大小写变体 `"uitest_create_x"` 与首尾空格变体 `"  UITEST_CREATE_X  "`）Create → Success=false、Error="客户名称已存在"、库内仍只有 1 行
  - TC-CCS-03 空名拦截：Name="" → Success=false、Error="名称不能为空"
  - TC-CCS-04 联系人可为空：contacts 传空列表 → Success=true
  - TC-CCS-05 原子回滚：合法客户 + 一条 `Name` 超长（> 列宽，如 500 字符）的联系人 → SaveChanges 抛异常由 Create 捕获返回 (false, 0, …)；重开 db 断言**客户也未落库**
  - TC-CCS-06 IsDuplicateName：对已存在名返回 true、对 excludeCustId 自身返回 false

- [ ] **Step 2: 跑测试确认失败**

  Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~CustomerCreateServiceTests"`
  Expected: 编译失败（CustomerCreateService 不存在）

- [ ] **Step 3: 实现 `QQCPA/Services/CustomerCreateService.cs`**

  按 Interfaces 契约实现。注意：捕获 `DbUpdateException` 转 (false,0,错误消息)；不吞非数据库异常。

- [ ] **Step 4: 跑测试确认通过**

  Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~CustomerCreateServiceTests"`
  Expected: 6 个用例全 PASS

- [ ] **Step 5: Commit**

  ```bash
  git add QQCPA/Services/CustomerCreateService.cs QQCPA.UITests/CustomerCreateServiceTests.cs
  git commit -m "feat(customer): 客户新增服务（重名校验+客户联系人原子落库）"
  ```

---

### Task 2: CustomerWizardSteps（节点条数据）

**Files:**
- Create: `QQCPA/Services/CustomerWizardSteps.cs`
- Test: `QQCPA.UITests/CustomerWizardStepsTests.cs`

**Interfaces:**
- Consumes: `QQCPA.Views.ProjectManagement.FlowNodeItem`（`QQCPA/Views/ProjectManagement/FlowProgressBuilder.cs:202`，属性 NodeName/StatusText/CompleteTimeText/ToolTipText/IsFirst/IsCurrent/IsCompleted/IsPending）
- Produces: `namespace QQCPA.Services`；`public static class CustomerWizardSteps { public const int TotalSteps = 3; public static List<FlowNodeItem> BuildNodes(int currentStep); }`
  - 契约：节点名依次「基本信息 / 联系人 / 确认创建」；step<当前步 IsCompleted=true 且 StatusText="已完成"；等于当前步 IsCurrent=true 且 StatusText="进行中"；之后 IsPending=true 且 StatusText="未开始"；首节点 IsFirst=true；currentStep 越界（<0 或 >=TotalSteps）抛 `ArgumentOutOfRangeException`
  - Task 4 依赖以上成员名与签名。

- [ ] **Step 1: 写失败测试**

  纯逻辑无需数据库：不用 Collection，直接 new。断言：BuildNodes(0) 三个节点的四态标志与 StatusText；BuildNodes(1)/BuildNodes(2) 各节点状态；首节点 IsFirst=true 且仅它为 true；越界抛 ArgumentOutOfRangeException。

- [ ] **Step 2: 跑测试确认失败**

  Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~CustomerWizardStepsTests"`
  Expected: 编译失败

- [ ] **Step 3: 实现**（循环构造，无需算法说明）

- [ ] **Step 4: 跑测试确认通过**

  Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~CustomerWizardStepsTests"`
  Expected: PASS

- [ ] **Step 5: Commit**

  ```bash
  git add QQCPA/Services/CustomerWizardSteps.cs QQCPA.UITests/CustomerWizardStepsTests.cs
  git commit -m "feat(customer): 客户新增向导节点条数据构造（三步固定节点）"
  ```

---

### Task 3: CustomerWindow XAML 向导骨架

**Files:**
- Modify: `QQCPA/Views/CustomerManagement/CustomerWindow.xaml`
- Modify: `QQCPA/Views/CustomerManagement/CustomerWindow.xaml.cs`（仅最小代码后置，使 XAML 可编译）

**Interfaces:**
- Consumes: `Controls/FlowProgressView`（`ItemsSource` 属性，`QQCPA/Controls/FlowProgressView.xaml.cs:14`）；Task 2 的 `CustomerWizardSteps.BuildNodes`
- Produces（x:Name，Task 4 依赖）: `FlowProgressHost`（FlowProgressView 实例）、`WizardNavBar`（向导底部导航 Border）、`BtnPrevStep`、`BtnNextStep`、`BtnWizardSave`、`BtnWizardExit`、`WizConfirmPanel`（第 3 步确认摘要 Border，含 TextBlock `WizSummaryText`）、`WizardToolbarSpacer` 无需——旧工具栏 Border 命名为 `ToolbarBorder` 便于整体隐藏

- [ ] **Step 1: XAML 改造**

  布局：根 Grid 增行。Row0 工具栏 Border 命名 `ToolbarBorder`；新 Row1 放 `<controls:FlowProgressView x:Name="FlowProgressHost"/>`（Collapsed 起始，加 xmlns:controls）；TabControl 移入 Row2；新 Row3 放 `WizardNavBar`（Collapsed 起始，水平 StackPanel：BtnPrevStep「上一步」、BtnNextStep「下一步」、BtnWizardSave「保存」、BtnWizardExit「退出向导」，右侧对齐）；`WizConfirmPanel`（Collapsed，含 WizSummaryText TextBlock）与 TabControl 同 Grid 单元叠放（向导第 3 步显示时隐藏 TabControl）。
  Tab 头隐藏：在窗口资源里定义 `TabHeaderHiddenStyle`（TargetType TabItem，Setter Visibility=Collapsed），向导模式时把它赋给 `tabControl.ItemContainerStyle`，退出向导时置回 null——只改 Tab 头可见性，不动 TabControl 内容本身。

- [ ] **Step 2: 代码后置最小骨架（仅使可编译，逻辑 Task 4）**

  xaml.cs 新增字段 `private bool _wizardMode; private int _wizardStep;`；四个按钮 Click 处理器空方法占位；TabControl 加一个 x:Name 已有 `tabControl`。XAML 里向导 Tab 头隐藏：给 TabControl 加 `ItemContainerStyle`（Style TargetType TabItem，Setter Visibility=Collapsed, x:Name "TabHeaderHiddenStyle"）作为资源，仅向导模式应用。

- [ ] **Step 3: 构建通过**

  Run: `dotnet build QQCPA/QQCPA.csproj`
  Expected: 0 errors（QQCPA.exe 未运行时）

- [ ] **Step 4: Commit**

  ```bash
  git add QQCPA/Views/CustomerManagement/CustomerWindow.xaml QQCPA/Views/CustomerManagement/CustomerWindow.xaml.cs
  git commit -m "feat(customer): 客户新增向导窗口骨架（节点条+导航栏+确认面板）"
  ```

---

### Task 4: 向导模式集成（步骤流转 / 联系人内存化 / bug 修复）

**Files:**
- Modify: `QQCPA/Views/CustomerManagement/CustomerWindow.xaml.cs`

**Interfaces:**
- Consumes: Task 1 `CustomerCreateService.Create/IsDuplicateName`、`CustomerCreateResult`；Task 2 `CustomerWizardSteps.BuildNodes/TotalSteps`；Task 3 全部 x:Name
- Produces: 无（窗口内部逻辑）

- [ ] **Step 1: 向导模式进入/渲染**

  `EnterWizardMode()`：`_wizardMode=true; _wizardStep=0`；`ClearBaseInfoFields()`；联系人切内存源 `_wizardContacts`（`List<CustConnectionPerson>` 字段）并 `gridContacts.ItemsSource=_wizardContacts`（非向导时 LoadContacts 恢复原查询源）；`ToolbarBorder.Visibility=Collapsed`、`WizardNavBar.Visibility=Visible`、应用 TabHeaderHiddenStyle；`RefreshWizardUi()`。
  `RefreshWizardUi()`：`FlowProgressHost.ItemsSource = CustomerWizardSteps.BuildNodes(_wizardStep); FlowProgressHost.Visibility=Visible;`；`_wizardStep<2` → `tabControl.SelectedIndex=_wizardStep; tabControl.Visibility=Visible; WizConfirmPanel.Visibility=Collapsed`；`_wizardStep==2` → tabControl 隐藏、WizConfirmPanel 显示，`WizSummaryText` 填摘要（客户名 `TxtName.Text.Trim()`、联系人条数 `_wizardContacts.Count`）、BtnNextStep 隐藏、BtnWizardSave 显示；BtnPrevStep.IsEnabled = `_wizardStep>0`；向导期间 baseInfo 字段只在 `_wizardStep==0` 启用、联系人表单只在 `_wizardStep==1` 启用（复用 `SetBaseInfoEnabled`/`SetContactFormEnabled`）。
  构造函数：`item == null` 时改调 `EnterWizardMode()`（替换原 `BeginBaseInfoEdit()`），其余不变；`CreateBaseInfo()`（工具栏「新增」，bug 修复点）改调 `EnterWizardMode()` —— `_editItem` 保持只读不变，向导保存走服务层 Add 分支，不再可能覆盖原客户。
- [ ] **Step 2: 导航与保存/退出**

  `BtnPrevStep_Click`：`_wizardStep--; RefreshWizardUi()`。`BtnNextStep_Click`：step0 → 校验 `TxtName` 非空 + `CustomerCreateService.IsDuplicateName(_db, TxtName.Text.Trim())` 为假（重名弹"客户名称已存在"并停留），通过后 `_wizardStep=1; RefreshWizardUi()`；step1 → `_wizardStep=2; RefreshWizardUi()`。
  `BtnWizardSave_Click`：构造 `CustOrganization`（复用 `ApplyBaseInfoToEntity` 到新实体，`CreateTime=DateTime.Now; CreateUserId=Session.CurrentUser?.UserId`），`CustomerCreateService.Create(_db, cust, _wizardContacts)`；失败弹 Error；成功后复用 SaveBaseInfo 的收尾（filePanel.Bind、提示、`DialogResult=true; Close()`）。
  `BtnWizardExit_Click`：确认弹窗；`_editItem != null`（编辑窗内的向导）→ 退出向导恢复原客户（`_wizardMode=false; ToolbarBorder/WizardNavBar/FlowProgressHost 复位; tabControl.Visibility=Visible; 移除 TabHeaderHiddenStyle; FillBaseInfoFields(_editItem); LoadContacts();`），`_editItem == null`（全新窗）→ `Close()`。**退出路径不得调用 CustomerCreateService**（Review Focus 5：无落库）。
  `SetToolbarState()` 开头加 `if (_wizardMode) return;`（向导期间旧工具栏已隐藏，状态机不参与）。
- [ ] **Step 3: 联系人内存化**

  `CreateContact()`/`ModifyContact()`/`DeleteContact()`/`SaveContact()`/`CancelContactEdit()` 各开头分支 `if (_wizardMode)`：不再查库、不要求 `_custId>0`——Create 清表单进编辑；Save 新增时 new `CustConnectionPerson{ CustId=0, CreateTime, CreateUserId }` 加入 `_wizardContacts`、修改时改内存对象，`gridContacts.ItemsSource` 重新赋值或改用 `ObservableCollection<CustConnectionPerson>`（推荐后者，一次声明）；Delete 从列表移除。既有非向导路径逐字保留。
- [ ] **Step 4: 全量构建 + 套件回归**

  Run: `dotnet build QQCPA.sln`（QQCPA.exe、FileServer 均未运行时），再 `dotnet test QQCPA.UITests`
  Expected: 构建 0 errors；测试除既有基线 6 个失败外无新增失败（新测试全过）

- [ ] **Step 5: Commit**

  ```bash
  git add QQCPA/Views/CustomerManagement/CustomerWindow.xaml.cs QQCPA/Views/CustomerManagement/CustomerWindow.xaml
  git commit -m "feat(customer): 新增客户三步向导（步骤流转+联系人内存化+窗口内新增覆盖bug修复）"
  ```

---

### Task 5: 文档与记忆

**Files:**
- Modify: `docs/superpowers/specs/2026-11-13-customer-create-wizard-design.md`（无变更则跳过）

- [ ] **Step 1: 手动冒烟说明**

  完成后提示用户手动验证（本机 UIA 无法点击 DevExpress 工具栏）：登录 liujw → 客户列表「新增」→ 三步向导 + 节点条颜色流转 → 第一步输入库内已有客户名被拦 → 联系人增删 → 取消不落库；再在已打开客户窗口点「新增」确认不覆盖原客户。

- [ ] **Step 2: Commit（如有文档变更）**
