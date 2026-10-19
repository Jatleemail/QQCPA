# ContractWindow 应收/应付/已收填写与工具栏图标设计

日期：2026-10-19
状态：已确认
范围：客户管理 → 合同编辑窗口（ContractWindow）

## 1. 背景

新系统 `ContractWindow` 的应收信息、应付信息、已收信息等 6 个数据 Tab 目前只是占位：

- Tab 在 XAML 中 `IsEnabled="False"`，内部 `TableView AllowEditing="False"`。
- code-behind 只做按 `ContractId` 的懒加载查询，没有任何新增/修改/删除/保存逻辑。
- 只对基本信息做了权限判断（`moduleCode + "001"`）；从客户窗口、项目窗口、首页打开时 `moduleCode` 为空，权限被整体绕过。
- 新建合同保存基本信息后立即 `Close()`，无法继续录入 Tab 数据。
- 窗口顶部工具栏 5 个按钮没有图标。

老系统 `SageLightApplicationSourceCode/.../CustomerManagement/ContractWindow` 的实现是本次复刻依据：

- 应收/应付：上方只读表格 + 下方 DataForm，由工具栏驱动增删改；权限码分别为 `002002002`、`002002003`。
- 已收/已付：合同窗口内只读；新增打开财务模块的实收/实付窗口。
- 保存基本信息后窗口保持打开，可继续录入。
- 已使用检查：合同下存在任何 `Fina_HasReceived` / `Fina_HasPayable` 时，禁止删除应收/应付行。

### 已确认的决策

1. 已收信息复刻老系统：合同窗口内保持只读，提供“新增已收”入口打开实收窗口。
2. 应收/应付采用 Tab 内的“工具条 + 表格 + 编辑表单”，不改造全局工具栏。

## 2. 权限模型

### 2.1 模块码

`ContractWindow` 固定使用合同模块基码 `002002`，从 `DataConfig.xml` 的 `ModuleIDByPage["ContractPage"]` 读取，读取失败时使用常量 `002002`。不再使用调用方传入的 `moduleCode` 决定权限。

### 2.2 Tab 可见性（CanLook）

| Tab | 权限码 |
|---|---|
| 基本信息 | 常显 |
| 应收信息 | `002002002` |
| 应付信息 | `002002003` |
| 已收信息 | `002002004` |
| 已付信息 | `002002005` |
| 已开发票 | `002002006` |
| 关联项目 | `002002007` |

无 `CanLook` 时 Tab `Visibility = Collapsed`。

### 2.3 操作按钮

| 操作 | 权限码 |
|---|---|
| 应收 新增/修改/删除 | `002002002` 的 `CanCreate/CanModify/CanDelete` |
| 应付 新增/修改/删除 | `002002003` 的 `CanCreate/CanModify/CanDelete` |
| 新增已收（打开实收窗口） | `004002001` 的 `CanCreate` |
| 基本信息 新增/修改/删除 | `002002001`（保持现有语义） |

无权限的按钮 `Collapsed`。未登录（`Session.CurrentUser == null`，设计期/测试）时保持全开。

## 3. 应收 / 应付 Tab

### 3.1 布局

每个 Tab 内自上而下：

1. 工具条：新增、修改、删除、保存、取消（`dx:SimpleButton`，16px SVG 图标）。
2. 只读表格（`TableView AllowEditing="False"`），选中行驱动下方表单。
3. 编辑表单（`Grid` + `TextEdit/SpinEdit/DateEdit/ComboBoxEdit`），编辑态由工具条控制。

### 3.2 字段

应收（`Contract_Receiveable`）：

- 应收内容 `Title`（必填）
- 项目 `ProjectId`（必填；弹窗只列当前合同的项目）
- 金额 `Amount`（必填，≥ 0）
- 开始时间 `BeginTime`
- 结束时间 `EndTime`
- 收款类型 `ReceiveableType`（字典 `PaymentType`）
- 说明 `Description`

应付（`Contract_Payable`）：

- 应付内容 `Title`（必填）
- 项目 `ProjectId`（可空，与老系统一致）
- 金额 `Amount`（必填，≥ 0）
- 付款类型 `AccountPayableType`（字典 `HasPayableType`）
- 付款方式 `AccountPayableWay`（字典 `PaymentType`）
- 说明 `Description`

表格列显示项目编号/名称与字典中文名，不显示原始数值。

### 3.3 数据流

- 加载：按 `ContractId` 查询为非跟踪列表，绑定表格。
- 新增：要求 `_contractId > 0`（基本信息已保存），否则提示“请先保存基本信息”。
- 保存：新增时补 `CreateTime/CreateUserId`；修改时按主键 `Find` 后逐字段赋值；删除按主键 `Find` 后 `Remove`。每次操作使用独立 `SageLightDbContext`，与基本信息编辑上下文隔离。
- 保存成功：刷新表格、清空/退出编辑态。
- 切换 Tab 或关闭窗口时，若应收/应付处于编辑态，提示是否放弃未保存修改（复用现有提示风格）。

### 3.4 删除引用校验

复刻老系统 `CanDeleteProcedure`：

- 删除应收前：若 `Fina_HasReceived` 中存在与该应收行同合同（`ContractId`）的记录，拒绝并提示“该应收信息已被使用，不能删除”。
- 删除应付前：若 `Fina_HasPayable` 中存在与该应付行同合同（`ContractId`）的记录，拒绝并提示“该应付信息已被使用，不能删除”。

## 4. 已收信息 Tab

- 表格保持只读。
- Tab 内工具条只保留“新增已收”（按权限显示）。
- 点击后打开 `RealCollectionInfoWindow` 新建模式，并传入当前 `ContractId`。
- `RealCollectionInfoWindow` 与其拆分窗口增加可选 `contractId` 参数：拆分项目列表只包含该合同下的项目，合同自动带出。
- 实收窗口关闭后刷新已收表格。
- 已付 Tab 本次保持只读。

## 5. 新建合同与合同删除

- 基本信息保存成功后不关闭窗口：设置 `_contractId`、绑定附件、启用数据 Tab、退出编辑态，可继续录入。
- 关闭窗口时仍向调用方回传“已保存”，保证合同列表刷新。
- 合同删除按老系统顺序：
  1. 存在 `Proj_BaseInfo` 引用 → 拒绝；
  2. 否则删除该合同的 `Contract_Receiveable`、`Contract_Payable`；
  3. 再删除 `Contract_BaseInfo`。

## 6. 工具栏 SVG 图标

沿用实收/实付窗口的写法：

```csharp
private static ImageSource LoadIcon(string resourcePath)
    => new DXImageExtension(resourcePath).ProvideValue(null) as ImageSource
       ?? throw new InvalidOperationException($"内置 SVG 图标不存在：{resourcePath}");
```

图标映射：

| 按钮 | SVG |
|---|---|
| 新增 | `svgimages/xaf/action_new.svg` |
| 修改 | `svgimages/xaf/action_edit.svg` |
| 删除 | `svgimages/xaf/action_delete.svg` |
| 保存 | `svgimages/xaf/action_save.svg` |
| 取消 | `svgimages/xaf/action_cancel.svg` |
| 选择项目 | `svgimages/xaf/action_search.svg` |
| 新增已收 | `svgimages/xaf/action_new.svg` |

主工具栏按钮宽度调整为 72，图标 16×16。

## 7. 代码结构

新增 `QQCPA/Services/ContractFinanceService.cs`：

- 应收：`ListReceiveables`、`SaveReceiveable`、`DeleteReceiveable`、`ValidateReceiveable`。
- 应付：`ListPayables`、`SavePayable`、`DeletePayable`、`ValidatePayable`。
- 校验方法返回 `string?`（null 表示通过），与 `RealCollectionSplitService` 风格一致。
- 所有写操作内部创建 `SageLightDbContext` 并 `SaveChanges`。

UI（`ContractWindow`）只负责装载表单、调用服务、刷新表格与提示。

## 8. 测试

- 新增后端测试（`QQCPA.UITests`，使用 `BackendSession`）：
  - 应收/应付新增、修改、删除。
  - 必填与金额校验。
  - 删除引用拦截（构造 `Fina_HasReceived/Fina_HasPayable` 后删除应被拒绝）。
  - 权限码与 `Session` 判断（Tab 级权限数据已存在）。
- 构建整个解决方案，运行测试套件。
- 使用测试账号 `liujw/961217` 手动验证三个 Tab 与图标。

## 9. 不在本次范围

- 已付信息 Tab 的录入功能（保持只读）。
- 发票、关联项目 Tab 的编辑功能。
- 数据库索引与表结构调整。
- 已收/已付的财务主从窗口重构。
