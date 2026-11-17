# 客户窗口精简与「项目」Tab 设计（2026-11-17）

## 意图与背景

客户窗口（`CustomerWindow`）当前沿用老系统的完整表单：11 个基本信息字段、联系人/合同两个 Tab，右侧还保留着已隐藏的附件面板列。业务要求窗口聚焦「客户 + 其项目」：

- 基本信息只保留日常需要维护的字段；
- 新建客户后状态一律为「活动」；
- 窗口内容区占满整窗；
- 隐藏联系人/合同 Tab；
- 新增「项目」Tab，展示当前客户的项目，并沿用项目列表的打开方式。

已与用户确认：新建向导**改为两步**；项目范围**只按 `Proj_BaseInfo.CustomerIDs`**（不查合同兜底）。

## 目标

1. 隐藏基本信息的 8 项：状态、服务类型、客户类别、负责部门、组织形式、所属行业、地址、邮编。
2. 新建客户时自动设置状态为「活动」（`DataConfig.xml` 中 `CustomerStatus/Activity`，当前值 44）。
3. `tabControl` 横跨整窗宽度（不再给附件面板留固定 280px 列）。
4. `tabContacts`、`tabContracts` 隐藏。
5. 新增「项目」Tab：列出 `Proj_BaseInfo.CustomerIDs` 包含当前客户的项目；点击项目名称（或双击行）打开 `ProjectWindow`。

## 非目标

- 不改变客户列表页、联系人管理页、合同窗口。
- 不恢复附件面板；不删除其代码，仍保持隐藏。
- 不把项目列表做成可编辑/可删除/可导出；「项目」Tab 只读。
- 不动项目与合同的自动关联逻辑。

## 方案选择

**项目列表实现方式**

- ① **在 CustomerWindow 内直接实现（已选）**：复制 `ProjectGridView` 的列定义与交互（名称超链接、双击打开项目窗），只加载当前客户的项目。改动局限在客户窗口，风险低。
- ② **抽取共享项目列表控件**：让 `ProjectListPage` 与客户窗口复用同一个控件。`ProjectListPage` 还带着群聊/文件右栏、批量删除勾选、导出、搜索面板等客户窗口不需要的机制，抽取会改动已稳定页面，收益不抵风险。

**项目范围**

- ① **仅 `Proj_BaseInfo.CustomerIDs`（已选，用户确认）**：口径明确，与项目表单的「客户」字段一致。
- ② 项目客户字段为空时回退合同 `Customers`：更全，但用户明确不要。

## 设计

### 基本信息

- 在 XAML 中给以下标签与控件加 `Visibility="Collapsed"`：
  - `CmbStatus`（状态）
  - `CmbCustomerType`（服务类型）
  - `CmbCategory`（客户类别）
  - `TxtOrgName` + `BtnSelectOrg` 所在 Grid（负责部门）
  - `CmbOrgType`（组织形式，原本已隐藏）
  - `CmbTrade`（所属行业）
  - `TxtAddress`（地址）
  - `TxtZipcode`（邮编）
- 可见字段只剩：名称、销售渠道、业务人员。
- 折叠后的 `Auto` 行自然收为零高，不改 Grid 行列定义。

### 新建客户的默认值

- 新增 `ResolveActiveStatusId()`：优先取 `DataConfigModel.Instance.CustomerStatus["Activity"]`，配置缺失时回退到字典中名称为「活动」的状态；都取不到则不强制写值。
- `ClearBaseInfoFields()` 改为：
  - 状态选中「活动」；
  - 其余隐藏字段清空（下拉 `SelectedItem = null`、文本框置空、`_selectedOrgId = ""`）。
- `CustomerCreateService.Create` 统一把新建客户的状态设为活动状态（向导保存走这里）；`SaveBaseInfo` 新增分支同样显式设置，避免依赖隐藏控件的绑定。
- 编辑已有客户时，`FillBaseInfoFields` 仍回填原值，隐藏字段原样保存，不清空。

### 新增向导改为两步

- `CustomerWizardSteps`：`NodeNames = { "基本信息", "确认创建" }`，`TotalSteps = 2`。
- `RefreshWizardUi()`：`confirmStep = _wizardStep == 1`；非确认步只显示 `tabBaseInfo`（用 `SelectedItem` 而不是 `SelectedIndex`，避免新增 Tab 后索引错位）。
- 第 0 步仍是名称必填 + 查重；第 1 步为确认创建。
- 确认摘要去掉地址与联系人，改为显示「客户名称 / 状态：活动」。
- 向导保存传空联系人列表；联系人相关代码保留（Tab 隐藏后不再可达），不在本次删除。

### Tab 结构

- `tabControl` 与 `WizConfirmPanel` 设 `Grid.ColumnSpan="3"`；`GridSplitter` 设 `Visibility="Collapsed"`。附件面板保持 `Collapsed`。
- `tabContacts`、`tabContracts` 设 `Visibility="Collapsed"`（保留内容与代码，便于以后恢复）。
- 新增 `tabProjects`（Header「项目」），放在基本信息之后：
  - `GridControl` + `TableView`（`AllowEditing=False`、`ShowGroupPanel=False`、`NavigationStyle=Row`）。
  - 列参考 `ProjectGridView`，去掉批量删除勾选列：状态、项目编号、项目名称（超链接）、服务类型、子服务类型、业务人员、开始日期、项目经理、项目助理。
  - 项目名称列用 `DisplayTemplate` + `TextBlock`（下划线、手型光标、透明背景），点击后打开项目窗。
  - 双击任意行同样打开项目窗（与 `ProjectListPage` 一致）。

### 项目数据加载

- 仅在 `_custId > 0` 时加载。
- 查询：`ProjBaseInfos` 中 `CustomerIds` 非空且包含当前客户 ID 字符串的行；取回后在内存中按 `,`/`;` 拆分并**精确匹配** ID，排除 `12` 命中 `112` 这类子串误报。
- 排序：`CreateTime` 降序（与项目列表一致）。
- 名称解析：用户（项目经理/助理）、服务类型、子服务类型、项目状态使用本窗口加载的字典做 O(1) 查找。
- 状态列展示项目状态字典文本（不走流程状态优先逻辑；本次只读列表以真实状态为准）。
- 行模型复用 `ProjectListRow`（只填本 Tab 用到的字段），点击名称时按 `ProjectId` 懒加载完整 `ProjBaseInfo`，再调用 `ProjectWindowLauncher.Open(Window.GetWindow(this), entity)`。
- 项目窗返回 `true` 后重新加载项目列表。

### 工具栏

- 新增 `_nowTab = "ProjectTabItem"` 分支：隐藏新增/修改/删除/保存/取消（项目在项目模块维护）。
- `TabControl_SelectionChanged` 增加 `tabProjects` 映射；未保存修改检查仍只针对基本信息/联系人。

## 约束与风险

- 客户窗口是模态窗；项目窗以客户窗口为 Owner 模态打开，关闭后回到项目 Tab。
- `tabControl` 跨列后，若将来恢复附件面板，需要同时撤销 `ColumnSpan` 并恢复 Splitter。
- 项目客户字段是逗号/分号混存的文本，必须精确解析，不能只用 SQL `LIKE` 判定。
- 隐藏的基本信息字段在编辑时仍参与保存（保持原值），避免误清空历史数据。

## 验证

- `dotnet build QQCPA.sln`（注意：FileServer 运行时全解决方案构建会锁文件，需先停止）。
- 更新 `CustomerWizardStepsTests` 为两步断言。
- 新增/调整后端直测：客户创建后 `Status == Activity`；项目 Tab 查询只返回 `CustomerIDs` 精确包含当前客户的项目。
- UI 手工验证：新建客户两步向导、隐藏字段不可见、窗口占满、项目 Tab 可点名称打开项目窗。
