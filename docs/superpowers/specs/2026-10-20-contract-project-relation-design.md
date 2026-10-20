# 以项目为核心的合同关系改造设计

日期：2026-10-20
状态：待确认
范围：合同与项目关系、合同编号、项目页财务 Tab、客户选择控件

## 1. 背景与目标

当前系统沿用老系统的业务顺序：必须先在「客户管理 → 合同」中创建合同，才能在「项目管理 → 项目」中创建项目，项目必须挂在合同下面。

本次改造把业务主流程反转为**以项目为核心**：

1. 在 `ProjectWindow` 创建项目时不再选择合同；项目保存成功后自动创建一份对应合同。
2. 项目在流程中获得项目编号后，自动为对应合同生成合同编号。
3. `ContractWindow` 的应收、应付、已收、已付、已开发票 5 个 Tab 只保留查看功能，录入功能迁移到 `ProjectWindow`。
4. `ProjectWindow` 不再选择合同，改为只读显示系统自动创建的合同名称与编号；客户字段改为多选下拉选择。
5. 历史合同数据保持相对独立，不做大规模迁移，历史合同的基本信息与财务数据行为尽量保持不变。

## 2. 已确认决策

| 决策点 | 结论 |
|---|---|
| 合同编号存储 | 新增 `Contract_BaseInfo.ContractNumber` 列，存完整编号 |
| 编号稳定性 | 生成后冻结，不随客户/机构改名重算 |
| 项目页财务 Tab 取数口径 | 按当前项目所属合同取数（与合同页一致） |
| 自动合同的字段来源 | 全字段镜像项目 |
| 自动合同的 `Name` | 项目名称 |
| 编号生成时机 | 流程进入 `Flow_Node.isCreateNumber = 1` 的节点时生成项目编号，随后生成合同编号 |
| 自动合同标识 | 新增 `Contract_BaseInfo.IsAutoCreated` 列 |
| 删除项目时的合同 | 仅删除“自动创建 + 无其他项目 + 无财务数据”的孤立合同 |
| 客户选择 | 多选下拉（`ComboBoxEdit` + `CheckedComboBoxStyleSettings`，LookUpEdit 风格） |
| 手动新增合同 | 关闭所有手动新增入口 |
| 项目页财务 Tab 权限 | 复用合同模块权限码 `002002002`–`002002006` |
| 项目页财务 Tab 结构 | 5 个共用 UserControl，项目页平级 Tab，合同页复用为只读 |

## 3. 现状结论（探索结果）

- `Contract_BaseInfo` 现有 19,827 行，表内**没有** `ContractNumber` 列；合同编号由 `Contract_NumberRule.Expression` + `Annual` + `SequenceNumber` + 首个客户名实时计算。
- `Contract_BaseInfo.SequenceNumber` 是库中实际存储的编号片段；`Contract_NumberRule.DigitCapacity` 默认 4 位。
- `Proj_BaseInfo.SequenceNumber` 是库中实际存储的项目编号片段；完整项目编号 `ProjectNumber` 由触发器 `InsertProjectName` / `UpadateProjectName` 调用 `F_GetProjectNumber` 维护。
- 老系统在流程进入 `isCreateNumber = 1` 的节点时调用 `spGenerateProjectNumber`；新系统 `FlowWindow` 目前**完全没有**调用该存储过程。
- 老系统 `spGenerateContractNumber` 会写入合同 `SequenceNumber`，并把合同 `Name` 覆盖为完整编号。
- 历史数据：项目 20,524 个，其中 20,523 个已挂合同、1 个未挂合同；1,116 份合同被多个项目共享，涉及 2,340 个项目；528 份合同没有项目；22 份合同没有 `SequenceNumber`。
- 老系统数据库中 `Proj_NumberRule` 与 `Contract_NumberRule` 均按年度/机构（/服务类型）配置；找不到规则时编号存储过程仍返回成功但不写值，必须由调用方校验。

## 4. 数据模型变更与迁移

### 4.1 新增列

新增脚本 `database/contract-project-relation.sql`（UTF-8 带 BOM，供 `sqlcmd -i` 执行）：

```sql
IF COL_LENGTH('dbo.Contract_BaseInfo', 'ContractNumber') IS NULL
    ALTER TABLE dbo.Contract_BaseInfo ADD ContractNumber nvarchar(200) NULL;

IF COL_LENGTH('dbo.Contract_BaseInfo', 'IsAutoCreated') IS NULL
    ALTER TABLE dbo.Contract_BaseInfo ADD IsAutoCreated bit NOT NULL
        CONSTRAINT DF_Contract_BaseInfo_IsAutoCreated DEFAULT(0);
```

- `ContractNumber`：完整合同编号，允许 NULL（尚未生成编号的自动合同）。
- `IsAutoCreated`：1 = 由项目自动创建；历史合同全部为 0。
- 脚本可重复执行。

### 4.2 历史合同编号回填

回填逻辑与现有合同列表 SQL 完全一致：

- 按 `Annual` + `InstitutionID` 匹配 `Contract_NumberRule` 的 `Expression`；
- `{CustomerName}` 取 `Cust_Organization` 中第一个匹配客户名（与现有 `TOP 1` 行为一致）；
- `{Annual}` 取合同年度；
- `{SequenceNumber}` 取合同顺序号，空值替换为空串；
- 只更新 `ContractNumber IS NULL` 且 `IsAutoCreated = 0` 的历史合同行（自动创建合同在编号流程生成前本就允许为 NULL，重跑脚本不能把它冻住）。

建议执行前备份：

```sql
SELECT * INTO dbo.Contract_BaseInfo_bak_20261020 FROM dbo.Contract_BaseInfo;
```

回填使用集合化 `UPDATE ... FROM`（不用逐行标量函数），执行后抽样与 `F_GetContracttNumber(ContractID)` 比对，确认无差异。找不到编号规则的合同保持 NULL。

回填后编号冻结：合同基本信息修改不重算 `ContractNumber`。

### 4.3 EF 模型

`QQCPA/Models/ContractBaseInfo.cs`：

- 移除 `ContractNumber` 上的 `[NotMapped]`，保留 `[StringLength(200)]`，映射到新列。
- 新增 `public bool IsAutoCreated { get; set; }`。

`QQCPA/Data/SageLightDbContext.cs`：无需额外配置，按约定映射；如有注释则补充列说明。

### 4.4 列表查询改用存储编号

- `ContractListPage.BaseSql`：
  - `ContractNumber` 改为 `ISNULL(c.ContractNumber, '')`；
  - `NameWithNumber` 使用 `c.ContractNumber`；
  - 删除只为计算编号而存在的 `nr`、`cust1`、`cn` 三个 `OUTER APPLY`。
- `ContractFilter.BuildKeywordWhere`：`cn.ContractNumber` 改为 `c.ContractNumber`。
- `ContractFinanceDataSummaryPage.BaseSql`：`ContractNumber` 改为 `ISNULL(c.ContractNumber, '')`，删除对应编号计算 APPLY。
- `ProjectWindow.FormatContractDisplay` 继续使用 `contract.ContractNumber`；映射后 EF 会自动加载该列。

## 5. 自动建合同

### 5.1 新增服务 `QQCPA/Services/ProjectContractService.cs`

所有项目保存/删除入口共用该服务。服务接受调用方的 `SageLightDbContext`，保证与项目保存处于同一事务。

#### EnsureContractForProject(ProjBaseInfo project, SageLightDbContext db, int userId)

1. `project.ContractId > 0`：加载合同；
   - 合同存在且 `IsAutoCreated = true` → 调用 `SyncContractFromProject`；
   - 合同存在且 `IsAutoCreated = false` → 不修改合同（历史隔离）；
   - 合同不存在（悬空引用）→ 按未挂合同处理，创建新合同并回写。
2. `project.ContractId <= 0`：创建合同并保存，取得 `ContractId` 后回写项目。

字段映射：

| 合同字段 | 项目来源 |
|---|---|
| `Name` | `Name` |
| `Annual` | `Annual` |
| `InstitutionId` | `InstitutionId.ToString()` |
| `Customers` | `CustomerIds` |
| `ServiceOrganization` | `ServiceTargetIds` |
| `ChannelId` | `ChannelId` |
| `SalesUserId` | `SalesUserId?.ToString()` |
| `BeginDate` | `BeginTime` |
| `EndDate` | `FinishTime ?? CompleteTime` |
| `Description` | `Description` |
| `Status` | `DataConfigModel.Instance.ContractStatus["Latent"]`，缺失时用 206 |
| `IsAutoCreated` | `true` |
| `SequenceNumber`、`ContractNumber` | NULL |
| `CreateTime`、`CreateUserId` | 当前时间、当前用户 |

#### SyncContractFromProject(ContractBaseInfo contract, ProjBaseInfo project)

仅当 `contract.IsAutoCreated = true` 时，把上表字段（除 `Status`、`SequenceNumber`、`ContractNumber`、`CreateTime`、`CreateUserId`）同步到合同。`Name` 随项目改名同步。

#### TryDeleteOrphanAutoContract(int contractId, int excludeProjectId, SageLightDbContext db)

删除项目前调用（`excludeProjectId` 为即将删除的项目）：

1. 合同不存在或 `IsAutoCreated = false` → 不删除。
2. 存在其他 `Proj_BaseInfo` 引用同一合同（`ProjectId != excludeProjectId`）→ 不删除。
3. 以下五张表存在任意 `ContractId` 记录 → 不删除：
   - `Contract_Receiveable`
   - `Contract_Payable`
   - `Fina_HasReceived`
   - `Fina_HasPayable`
   - `Fina_Invoice`
4. 否则删除合同（此时无子表记录）。

历史合同（`IsAutoCreated = false`）永远不会被级联删除。

### 5.2 项目保存

`ProjectWindow.SaveProject`：

- 新增项目：`_db.ProjBaseInfos.Add` → `SaveChanges()` 取得 `ProjectId` → 调用 `EnsureContractForProject` → 再次 `SaveChanges()`；两步在同一事务内。
- 修改项目：`CopyEditableFields` → `SaveChanges()` → 调用 `EnsureContractForProject`（历史合同不修改）。
- 保存成功后刷新合同显示、启用财务 Tab，**窗口保持打开**，可继续录入财务数据；关闭时若发生过保存，向调用方回传 `true`。
- 已存在但 `ContractId <= 0` 的项目（当前库中 1 条）在下次保存时自动补建合同。
- 新项目保存时若 `Name` 为空，按老系统 `SetProjectName` 规则生成：首个选中客户名 + 年度 + 服务类型名（无客户时退化为年度 + 服务类型）。否则自动合同会没有名称。

### 5.3 项目删除

`ProjectWindow.BtnDelete_Click` 改为：

1. 用户确认后先 `CancelEdit()` 丢弃两个可编辑财务 Tab 的未保存改动（删除本就要丢弃它们）；
2. 开启事务；
3. 删除项目；
4. 调 `TryDeleteOrphanAutoContract` 判定并删除孤立自动合同；
5. 提交，成功后才设置 `DialogResult` 并关闭；`OnClosing` 在删除已提交时跳过财务未保存提示。

任何一步失败回滚并提示。

`ProjectListPage.DeleteProjects`（单行与批量删除共用）在存储过程返回成功后，按删除前快照的 `ProjectId`/`ContractId` 执行同一套孤立自动合同清理（同一 EF 事务），再刷新列表。

## 6. 编号生成

### 6.1 新增服务 `QQCPA/Services/ProjectNumberService.cs`

使用 ADO.NET（`db.Database.GetDbConnection()` + `DbCommand`）调用现有存储过程，并在 `IsolationLevel.Serializable` 事务中执行，降低并发取到相同顺序号的风险。

#### GenerateForProject(int projectId)

1. 读取项目；项目不存在返回失败。
2. 若 `SequenceNumber` 为空：
   - 先把空串规范为 NULL（`spGenerateProjectNumber` 用 `IS NOT NULL` 判断是否已生成，空串会被误判为已生成）；
   - 调用 `spGenerateProjectNumber @TransationGUID, @RETURN OUTPUT`；
   - 重新读取项目，校验 `SequenceNumber` 非空；
   - 为空 → 返回失败“未配置项目编号规则（Proj_NumberRule）”，不抛异常。
3. 若项目 `ContractId > 0` 且合同 `IsAutoCreated = true`：调用 `GenerateContractNumber(contractId)`。
4. 返回结果对象，包含项目编号、合同编号、错误信息。

`ProjectNumber` 由数据库触发器自动维护，代码不直接写该列。

#### GenerateContractNumber(int contractId)

1. 读取合同；`ContractNumber` 非空 → 直接返回该编号（幂等）。
2. `IsAutoCreated = false` → 不生成（历史合同保持原状）。
3. 若合同 `SequenceNumber` 已有值但 `ContractNumber` 为空（例如历史遗留数据），直接用 `F_GetContracttNumber` 补算 `ContractNumber`，不再调用存储过程，避免重复递增序号。
4. 调用 `spGenerateContractNumber @ContractID, @RETURN OUTPUT`。
5. 重新读取合同，校验 `SequenceNumber` 非空；为空 → 返回失败“未配置合同编号规则（Contract_NumberRule）”。
6. 计算 `ContractNumber = dbo.F_GetContracttNumber(ContractID)`。
7. 保存：
   - `ContractNumber` = 计算结果；
   - `Name` 恢复为项目名称（存储过程会把 `Name` 覆盖为编号）；
   - `Status` = `DataConfigModel.Instance.ContractStatus["Activity"]`，缺失时用 208。
8. 返回生成的编号。

编号生成后冻结，后续任何合同基本信息修改都不重算 `ContractNumber`。

### 6.2 流程触发

`QQCPA/Views/ProjectManagement/FlowWindow.xaml.cs`：

- `ExecuteStart`：保存流程记录并调用 `SyncRecordStatus` 后，若 `startNode.IsCreateNumber == true`，调用 `GenerateForProjectByTransationGuid(_transationGuid)`。
- `ExecuteGoto`：进入 `nextNode` 后，若 `nextNode.IsCreateNumber == true`，调用同一方法。
- `ExecuteBack`：不生成。
- `GenerateForProjectByTransationGuid`：按 `TransationGuid` 找到项目并调用 `GenerateForProject`。

失败处理：

- 项目编号生成失败：流程仍保留（已提交），提示失败原因。
- 项目编号成功、合同编号失败：提示“项目编号已生成，但合同编号生成失败：<原因>”。
- 项目编号已存在：跳过项目编号，仍尝试补合同编号（幂等）。

`ProjectWindow.FlowWin_Closed` 已调用 `RefreshProjectFromDb()`，会自动刷新 `ProjectNumberText` 与合同显示。

## 7. 界面改造

### 7.1 5 个共用财务 Tab 控件

新增目录 `QQCPA/Controls/Finance/`：

| 控件 | 内容 | 编辑能力 |
|---|---|---|
| `ReceiveableTabControl` | 应收工具条 + 表格 + 表单 | 可编辑 |
| `PayableTabControl` | 应付工具条 + 表格 + 表单 | 可编辑 |
| `HasReceivedTabControl` | 已收表格 + “新增已收” | 只读 + 打开实收窗口 |
| `HasPayableTabControl` | 已付表格 | 只读 |
| `InvoiceTabControl` | 已开发票表格 | 只读 |

统一接口：

- 依赖属性：`ContractId`、`DefaultProjectId`、`IsReadOnly`。
- 方法/属性：`Load()`、`HasUnsavedChanges`、`CancelEdit()`。
- 权限内置：
  - 应收 `002002002`、应付 `002002003`、已收 `002002004`、已付 `002002005`、发票 `002002006`；
  - “新增已收”使用 `004002001` 的 `CanCreate`；
  - `Session.CurrentUser == null` 时保持现有“全开”调试语义。
- 应收/应付的项目选择：列出同合同下的项目；新建行默认 `DefaultProjectId`。
- 数据读写复用 `ContractFinanceService`。

### 7.2 ProjectWindow

- **合同行**：
  - 保留只读 `ContractTextBox` 与“...”查看按钮；
  - 移除“+”选择按钮、`SelectContract()`、`BuildContractSelectionItems()`；
  - 显示规则：
    - 未保存新项目：`保存后自动创建合同`
    - `IsAutoCreated` 且有编号：`Name（ContractNumber）`
    - `IsAutoCreated` 且无编号：`Name（编号待生成）`
    - 历史合同有编号：`Name（ContractNumber）`
    - 历史合同有名称但无编号：`Name`
    - 历史合同无名称：`（无名称合同 #id）`
- **客户字段**：
  - `ListBoxEdit CustomerListBox` 替换为 `ComboBoxEdit CustomerComboBox`，并设置 `ComboBoxEdit.StyleSettings = CheckedComboBoxStyleSettings`（本版本 DevExpress 没有独立的 `CheckedComboBoxEdit` 控件）；
  - `ItemsSource = _customers`、`DisplayMember = Name`、`ValueMember = CustId`、`IsTextEditable = true`；
  - 勾选项通过 `SelectedItems`（`LookUpEditBase` 属性）读写；
  - 创建/修改时可勾选，查看态禁用；
  - 保存时按勾选顺序拼回逗号分隔的 `CustomerIds`，未解析到的历史 ID 原样保留；
  - 移除 `CustomerListBox_MouseDoubleClick`。
- **数据绑定**：
  - 项目字段优先；仅当项目字段为空时用合同字段兜底；
  - `BuildCustomerIds` / `BuildServiceTargetIds` 不再反向覆盖项目已选值；
  - 销售渠道/业务人员原本只读并从合同带入；新流程没有合同可选，改为在项目渠道/业务人员为空时，用第一个选中客户的 `Channel` / `Sales` 兜底（与老系统从客户建合同的行为一致）。
- **新增 5 个平级 Tab**：放在“基本信息”之后，各自托管一个共用控件。
  - 未保存项目时禁用，提示“请先保存项目”；
  - 同步修改 `DisableOtherTabs` / `EnableOtherTabs`，把 5 个新 Tab 纳入启停范围；
  - 切换 Tab 时懒加载；
  - 切换 Tab/关闭窗口时用 `HasUnsavedChanges` + `CancelEdit()` 守卫。
- **保存/新建/删除**：按第 5 节接入服务；`BtnCreate_Click` 重置 5 个财务控件与合同显示。

### 7.3 ContractWindow

- 5 个财务 Tab 内容替换为共用控件，`IsReadOnly = true`：
  - 删除原应收/应付工具条、表单、CRUD 事件与编辑态字段；
  - 删除“新增已收”按钮（由共用控件内部按权限决定，只读模式下不显示）。
- 顶部工具栏移除“新增”，不再支持新建合同模式。
- `IsAutoCreated = true` 的合同：基本信息只读，提示“该合同由项目自动创建，请在项目中修改”。
- 历史合同：基本信息仍可修改；财务 Tab 只读。
- “关联项目”Tab 保持只读，行为不变。
- 标题显示 `Name（ContractNumber）`（编号为空时只显示名称）。
- `HasSavedChanges` 语义保持不变，供调用方刷新列表。

### 7.4 ContractListPage / CustomerWindow

- `ContractListPage`：移除工具栏“新增”按钮与 `BtnAdd_Click`；列表编号改读存储列。
- `CustomerWindow` 合同 Tab：移除“新增合同”入口，保留修改/删除。

## 8. 权限

| 位置 | 权限码 |
|---|---|
| 项目页应收 Tab / 按钮 | `002002002` |
| 项目页应付 Tab / 按钮 | `002002003` |
| 项目页已收 Tab | `002002004` |
| 项目页已付 Tab | `002002005` |
| 项目页已开发票 Tab | `002002006` |
| 新增已收 | `004002001` 的 `CanCreate` |
| 合同基本信息修改（历史合同） | `002002001` 的 `CanModify` |

现有 `Sys_Module` / `Sys_RoleModule` 数据已包含上述权限码，不需要新增权限数据。

`ProjectWindow` 在 `Window_Loaded` 按上述权限码隐藏无 CanLook 的财务 Tab；`Session.CurrentUser == null`（调试直测）视为有权限。

## 9. 历史数据影响

| 数据 | 数量 | 影响 |
|---|---:|---|
| 合同 | 19,827 | 新增两列；`ContractNumber` 回填；`IsAutoCreated = 0` |
| 项目 | 20,524 | 20,523 个已有合同，不重建；1 个未挂合同的项目在下次保存时补建 |
| 共享合同 | 1,116 份合同 / 2,340 个项目 | 项目页财务 Tab 按合同取数，会看到同合同下其他项目的数据；编辑会影响同合同项目（已确认接受） |
| 无项目合同 | 528 | 保持原样，仅回填编号 |
| 无顺序号合同 | 22 | 回填为不含序号的编号；找不到规则则保持 NULL |
| 应收 / 应付 | 20,605 / 14,570 | 零迁移；合同页变只读，项目页增加录入入口 |
| 已收 / 已付 | 20,830 / 15,008 | 零迁移；合同页只读，项目页已收可新增、已付只读 |
| 已开发票 | 18,855 | 零迁移；合同页与项目页均只读 |

不回填、不删除、不重写任何现有财务记录。

## 10. 测试计划

### 10.1 后端测试（`QQCPA.UITests`，使用 `BackendSession`）

1. `ProjectContractServiceTests`
   - 新建项目自动创建合同，字段镜像正确，`IsAutoCreated = 1`，`ContractId` 回写。
   - 修改项目时自动合同同步；历史合同（`IsAutoCreated = 0`）不被修改。
   - 删除项目：孤立自动合同被删除；有其他项目引用或有财务数据时保留。
2. `ProjectNumberServiceTests`
   - 使用测试专用年度（如 `9999`）与临时 `Proj_NumberRule` / `Contract_NumberRule`；
   - 调用 `GenerateForProject`，断言 `Proj_BaseInfo.SequenceNumber`、`ProjectNumber`、合同 `SequenceNumber`、`ContractNumber`；
   - 断言重复调用幂等；
   - 清理临时项目、合同与规则。
3. `ContractFinanceServiceTests`：回归应收/应付 CRUD 与删除引用校验。
4. `ContractListQueryTests` / `ContractListPagePerformanceTests`：改用存储编号列后结果正确、性能不回退。
5. `ContractWindowTabTests`：财务 Tab 只读、无新增/修改/删除入口。
6. `ContractSelectTests`：项目窗口不再提供合同选择，合同显示规则正确。

### 10.2 手动验证（账号 `liujw/961217`）

1. 新建项目不选合同 → 保存后自动创建合同；多选客户可保存、回显。
2. 项目页录入应收/应付 → 合同页可见但无新增/修改/删除按钮。
3. 启动流程并流转到 `isCreateNumber` 节点 → 项目编号与合同编号生成；项目窗显示更新。
4. 历史共享合同项目 → 财务 Tab 显示合同口径数据。
5. 历史合同窗口 → 基本信息可改，财务 Tab 只读。
6. 删除项目 → 自动合同按第 5.1 节规则删除或保留；历史合同不受影响。

### 10.3 环境前置

- 数据库脚本使用 `sqlcmd -i` 执行，文件必须带 UTF-8 BOM（中文注释行否则会吞掉下一行）。
- 全量构建前停止 `QQCPA.FileServer`（运行时锁定自身 exe）。
- 跑后端测试前确保没有 `QQCPA.exe` 在运行。
- DevExpress 引用保持 26.1.4，避免试用弹窗与构建告警。

## 11. 实施顺序

1. 数据库脚本（两列 + 回填 + 校验）与 EF 模型。
2. `ProjectContractService`、`ProjectNumberService` + 后端测试。
3. 5 个共用财务 Tab 控件 + `ContractWindow` 只读改造。
4. `ProjectWindow` 合同显示、客户多选下拉、5 个 Tab、保存/删除联动。
5. `FlowWindow` 编号触发。
6. 关闭手动新增入口；合同列表/财务汇总 SQL 切换到存储列。
7. 全量构建、测试、手动验证。

## 12. 风险与不在本次范围

### 12.1 风险

- 历史编号回填必须与现有列表显示一致；执行前备份并抽样比对，发现差异先修正回填 SQL。
- 共享合同的历史项目在项目页编辑财务数据会影响同合同的其他项目；这是已确认的产品取舍。
- 现有编号存储过程没有显式行锁，高并发下理论上可能取到相同顺序号；本次用可序列化事务降低风险，不改存储过程。
- 删除自动合同时不会回退 `Contract_NumberRule.SequenceNumber`，编号会出现空号（业务可接受）。
- 合同列表 SQL 由 APPLY 改为读列，需用现有性能测试确认不回退。
- 共用 Tab 控件抽取属于结构性重构，需保持合同页原有行为不变。

### 12.2 不在本次范围

- 合同编号/项目编号规则的配置界面改造。
- 已收/已付主从窗口（财务模块）的重构。
- 自动合同的发票开具、已付录入功能扩展（保持只读）。
- 历史合同的大规模数据迁移或合并。
- 多公司/多租户隔离。
