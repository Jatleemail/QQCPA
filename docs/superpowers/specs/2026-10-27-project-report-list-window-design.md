# 项目报告菜单、列表与报告窗口设计

- 日期：2026-10-27
- 状态：设计已确认，待实施
- 范围：项目管理新增“项目报告”菜单/列表页/报告窗口；报告主表接入“项目报告流程”；修复 ProjectWindow“报告信息”Tab 选中行不回显的问题并按老系统复核报告增删改。

## 1. 目标

1. 在“项目管理”菜单下新增“项目报告”菜单，点击直接显示项目报告列表。
2. 列表展示 `Proj_ReportInfo` 的报告数据，包含新增的“报告名称”字段：
   报告名称、项目名称、子编号、服务子类、报告份数、报告形式、防伪编号、签字人、领取方式、编号、客户名称。
3. 点击“报告名称”打开模态“项目报告窗口”，可编辑报告字段并展示/操作“项目报告流程”。
4. 历史无流程报告显示“历史数据，无流程信息”，同时允许补启动流程。
5. 修复 ProjectWindow“报告信息”Tab 选中行后底部表单不回显、无法修改的缺陷，并对照老系统复核新增/编辑/删除报告。

## 2. 非目标

- 不重写工作流引擎；复用 `FlowWindow` / `FlowProgressBuilder`。
- 不在新窗口提供报告的新增/删除；新增/删除仍留在 ProjectWindow 的“报告信息”Tab。
- 不改变 `Proj_SignReport`（报告修改记录）流程。
- 不引入独立权限管理页面；权限复用 `003002002`。

## 3. 现状与根因

### 3.1 菜单与页面

- 左侧菜单由 `Sys_Module` 驱动：`MainWindow.xaml.cs:97-139`，过滤 `isListMenu = true`，按 `ParentModuleID` 递归建树。
- 点击节点后 `Session.CurrentModuleId = ModuleID`，再由 `MainWindow.ResolvePage`（`MainWindow.xaml.cs:303-381`）硬编码映射到 UserControl。
- 当前 003 下没有独立的项目报告菜单；报告只存在于 ProjectWindow 的“报告信息”Tab。

### 3.2 报告数据

- `Proj_ReportInfo` 已有字段：`SunReportNumber`、`ProjectID`、`ServiceCampanyID`、`SunServiceTypeID`、`PreventMark`、`ReportTime`、`ReportType`、`ReportNum`、`AccountantLeader`、`TakenType`、`TakenPerson`、`Status`、`TransationGUID`、`CreateTime`、`CreateUserID`。
- **没有“报告名称”字段**，也没有生成逻辑。
- `TransationGUID` 是遗留列：老系统新增报告时会写入 GUID，但当前 QQCPA 代码未使用；报告主表没有实际运行的流程。
- 当前实际运行的报告流程是 `Proj_SignReport`（报告修改记录）流程，模块 `003002003`。

### 3.3 报告 Tab 缺陷根因

- `ProjectWindow.xaml:409` 在 `GridControl` 上挂了 `SelectionChanged="ReportGrid_SelectionChanged"`。
- DevExpress 26.1 的 `GridControl.SelectionMode` 默认是 `None`，点行只改变 FocusedRow，不触发 SelectionChanged。
- 因此 `ReportGrid_SelectionChanged` 从未执行，`BindReportEditForm` 从未被调用，底部表单一直为空。
- 其他网格（`ProjectListPage`、`InvoiceListPage`）均在 `TableView` 上挂 `FocusedRowChanged`，本项目应保持一致。

## 4. 方案选择

| 决策点 | 采用方案 | 备选与取舍 |
|---|---|---|
| 流程接入 | 复用 `FlowWindow` + `FlowProgressBuilder`，新增 `003002002` 状态同步 | 另写流程引擎：重复实现、风险高，否决 |
| 列表数据 | `EntityServerModeSource + FromSqlRaw`（参照 `ContractListPage`） | 客户端全量加载：2.4 万行，否决 |
| 表单复用 | 抽共享 `ReportInfoService`，新窗口复制报告 Tab 布局 | 抽 UserControl 重构 ProjectWindow：一致性更好但回归风险高，暂不采用 |
| 报告名称 | 落库字段 + 服务层重算，界面只读 | 查询时临时拼接：不满足“新增字段”，否决 |

## 5. 数据模型与报告名称

### 5.1 新字段

- 表：`Proj_ReportInfo`
- 列：`ReportName nvarchar(200) NULL`
- EF：`ProjReportInfo.ReportName`，在 `SageLightDbContext` 配置最大长度 200。
- 索引：增加 `IX_Proj_ReportInfo_ProjectID`（该表当前只有主键索引，ProjectWindow 与新窗口都按 ProjectID 取报告）。

### 5.2 生成规则

`ReportNameService.Build(projectName, subServiceName)`：

- 项目名称与服务子类都为空：返回空字符串。
- 只有项目名称：返回项目名称。
- 只有服务子类：返回服务子类名称（不补前导 `-`）。
- 两者都有：`项目名称 + "-" + 服务子类名称`。

服务子类来源：

1. 优先 `Proj_ReportInfo.SunServiceTypeID` 对应的 `Sys_FileDictionary.Name`；
2. 为空时回退 `Proj_BaseInfo.SubServiceTypeID`；
3. 仍为空则只用项目名称。

### 5.3 联动更新

| 触发点 | 行为 |
|---|---|
| 新增报告 | 新增时名称 = 项目名称（此时尚无服务子类） |
| 保存报告 | 按当前 `SunServiceTypeID` 重算当前报告 |
| 保存项目 | 项目名称或 `SubServiceTypeID` 变更后，重算该项目全部报告 |
| 历史数据升级 | SQL 脚本按同一规则一次性回填 |

界面中“报告名称”只读。字典名称后续被改名不会自动追溯，需批量重算（文档注明，不在本次做后台任务）。

### 5.4 回填脚本

`database/proj-report-name.sql`（UTF-8 BOM，幂等）：

```sql
IF COL_LENGTH('dbo.Proj_ReportInfo', 'ReportName') IS NULL
    ALTER TABLE dbo.Proj_ReportInfo ADD ReportName nvarchar(200) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_Proj_ReportInfo_ProjectID'
                 AND object_id = OBJECT_ID('dbo.Proj_ReportInfo'))
    CREATE NONCLUSTERED INDEX IX_Proj_ReportInfo_ProjectID
        ON dbo.Proj_ReportInfo(ProjectID);
GO
-- UPDATE 必须单独成批：同一批次在编译期就要解析 ReportName，
-- 此时新列尚未创建会报 207。事务跨 GO 仍由同一连接持有。

UPDATE r
SET ReportName =
    CASE
        WHEN LTRIM(RTRIM(ISNULL(p.Name, ''))) = ''
            THEN LTRIM(RTRIM(ISNULL(sub.Name, '')))
        WHEN LTRIM(RTRIM(ISNULL(sub.Name, ''))) = ''
            THEN LTRIM(RTRIM(p.Name))
        ELSE LTRIM(RTRIM(p.Name)) + '-' + LTRIM(RTRIM(sub.Name))
    END
FROM dbo.Proj_ReportInfo r
LEFT JOIN dbo.Proj_BaseInfo p ON p.ProjectID = r.ProjectID
LEFT JOIN dbo.Sys_FileDictionary sub
       ON sub.FileDictionaryID = COALESCE(r.SunServiceTypeID, p.SubServiceTypeID);
```

本机实测：24,198 行报告，其中 106 行 `SunServiceTypeID` 为空，回退项目子服务类型或仅项目名称。

## 6. 菜单与列表页

### 6.1 菜单

`database/proj-report-menu.sql`：

- `Sys_Module` 新增 `003007`：
  - `ModuleName = '项目报告'`
  - `ParentModuleID = '003'`
  - `NavigateUri = 'ProjectManagement/ProjectReportListPage.xaml'`
  - `isListMenu = 1`
  - `isPublic = 0`
  - `Sort = 310`
  - `IconUri` 使用现成菜单图标或留空（回退 `Normal.png`）
- `Sys_RoleModule`：从 `003002002` 复制到 `003007`（`CanLook/CanCreate/CanModify/CanDelete/CanManage`），保证现有报告权限角色能看到菜单。
- `MainWindow.ResolvePage` 项目管理分支增加：
  `"ProjectManagement/ProjectReportListPage" => new ProjectReportListPage()`

### 6.2 页面权限

- 页面固定使用 `ReportModuleCode = "003002002"` 判断 `Session.CanLook/CanCreate/CanModify/CanDelete`。
- 注意：选中菜单后 `Session.CurrentModuleId = "003007"`，页面内不能直接用 `CurrentModuleId` 做报告权限判断。

### 6.3 列表页 `ProjectReportListPage`

参照 `ContractListPage`：

- `EntityServerModeSource` + `FromSqlRaw`，`DefaultSorting = ReportId DESC`。
- Keyless 实体 `ProjReportListRow` 映射查询结果。
- 列：

| 列 | 字段 |
|---|---|
| 报告名称 | `ReportName`（蓝色超链接，点击打开窗口） |
| 项目名称 | `ProjectName` |
| 子编号 | `SunReportNumber` |
| 服务子类 | `SunServiceTypeName` |
| 报告份数 | `ReportNum` |
| 报告形式 | `ReportTypeName` |
| 防伪编号 | `PreventMark` |
| 签字人 | `AccountantLeaderName` |
| 领取方式 | `TakenTypeName` |
| 编号 | `ProjectNumber`（项目编号） |
| 客户名称 | `CustomerName` |

- 查询 SQL（SQL Server 2022，支持 `STRING_AGG` / `STRING_SPLIT`，与 `ContractListPage` 已有用法一致）：

```sql
SELECT
    r.ReportID AS ReportId,
    ISNULL(r.ReportName, '') AS ReportName,
    ISNULL(p.Name, '') AS ProjectName,
    ISNULL(r.SunReportNumber, '') AS SunReportNumber,
    ISNULL(sub.Name, ISNULL(psub.Name, '')) AS SunServiceTypeName,
    ISNULL(r.ReportNum, 0) AS ReportNum,
    ISNULL(rt.Name, '') AS ReportTypeName,
    ISNULL(r.PreventMark, '') AS PreventMark,
    ISNULL(signers.Names, '') AS AccountantLeaderName,
    ISNULL(tt.Name, '') AS TakenTypeName,
    ISNULL(p.ProjectNumber, '') AS ProjectNumber,
    ISNULL(cust.Names, '') AS CustomerName
FROM Proj_ReportInfo r
LEFT JOIN Proj_BaseInfo p ON p.ProjectID = r.ProjectID
LEFT JOIN Sys_FileDictionary sub ON sub.FileDictionaryID = r.SunServiceTypeID
LEFT JOIN Sys_FileDictionary psub ON psub.FileDictionaryID = p.SubServiceTypeID
LEFT JOIN Sys_ProjectDictionary rt
       ON rt.ProjectDictionaryID = r.ReportType AND rt.ProjectDictionary = 'ReportType'
LEFT JOIN Sys_ProjectDictionary tt
       ON tt.ProjectDictionaryID = r.TakenType AND tt.ProjectDictionary = 'TakenType'
OUTER APPLY (
    SELECT STRING_AGG(u.Name, ',') AS Names
    FROM Sys_User u
    WHERE u.UserID IN (SELECT TRY_CAST(s.value AS int)
                       FROM STRING_SPLIT(ISNULL(r.AccountantLeader, ''), ',') s)
) signers
OUTER APPLY (
    SELECT STRING_AGG(c.Name, ',') AS Names
    FROM Cust_Organization c
    WHERE c.CustID IN (SELECT TRY_CAST(s.value AS int)
                       FROM STRING_SPLIT(ISNULL(p.CustomerIDs, ''), ',') s)
) cust
```

- 顶部工具栏：刷新、记录数；顶部关键字查询（报告名称/项目名称/子编号/防伪编号/项目编号）。
- 点击“报告名称”单元格 → `ProjectReportWindow(reportId)`。
- 页面关闭/卸载时释放 server mode 源和查询 DbContext（同 ContractListPage）。

## 7. 项目报告窗口 `ProjectReportWindow`

模态 `DXWindow`，标题 `项目报告 - {ReportName}`，约 1000×760。

### 7.1 报告编辑区

字段与 ProjectWindow 报告 Tab 一致：

- 只读：报告名称、项目名称、编号（项目编号）。
- 可编辑：服务单位、子编号、服务子类、报告份数、报告形式、防伪编号、签字人、领取人、领取方式、报告日期、开始日期、结束日期。
- 服务单位/签字人使用选择按钮（复用 ProjectWindow 的 `SelectionItem` 选择模式）。
- 服务子类下拉按项目 `ServiceTypeID` 过滤（`Sys_FileDictionary` 的 `ParentID`），无匹配时回退全部子类。
- 报告形式/领取方式取 `Sys_ProjectDictionary`。
- 权限与锁定：
  - 无 `003002002.CanModify` 时整表只读。
  - 项目完成态且非项目修改角色时，沿用 `ReportPermission.IsFieldLockedAtComplete` 的字段锁定（与 ProjectWindow 一致）。
- 保存：校验报告份数为非负整数；写回 `Proj_ReportInfo`；调用 `ReportNameService` 重算名称；刷新标题/列表。

### 7.2 流程区

- 进度：`FlowProgressBuilder.Build(history, templateNodes)`，复用 ProjectWindow 的进度模板样式。
- 历史明细：只读表格显示节点、处理人、完成时间、处理意见。
- 状态文本：当前节点、待处理人、报告状态（`Sys_ProjectDictionary Status`）。
- 按钮：
  - “启动流程”：无 `Flow_DealTransation` 记录时可用；若报告状态不是 90/空，先提示状态会被重置，用户确认后再保存表单、必要时补 `TransationGuid`，再打开 `FlowWindow("003002002", isStart: true, guid, project.ServiceTypeId)`。用户取消时不得产生任何写库副作用。
  - “流转”：存在 `IsCurrentDeal` 记录且当前用户在该记录 `ToDoUser` 中时可用；保存表单后打开 `FlowWindow("003002002", isStart: false, guid, ...)`。FlowWindow 内继续提供退回。
  - 流程结束后仅展示进度/历史，不再提供启动/流转。
- 无流程记录时按 GUID 区分：
  - `TransationGUID` 为空（老系统遗留、从未分配流程实例）→ 显示“历史数据，无流程信息”。
  - `TransationGUID` 非空但没有 `Flow_DealTransation` 记录 → 显示“流程未启动”。
  - 两种情况都按用户确认允许“启动流程”（GUID 为空则生成并保存；若报告状态不是 90/空，启动前提示状态会被重置）。

### 7.3 流程接线改动

报告流程只认 `003002002` 的 FlowID（历史遗留报告可能与修改报告流程 FlowID 15 共用 GUID，不能按 GUID 混读）；启动时若 GUID 已被其他流程/修改记录占用则生成新 GUID。
- `FlowWindow.SyncRecordStatus` 增加：
  `case "003002002":` → 按 `TransationGuid` 找 `Proj_ReportInfo`，写 `Status = node.Status`。
- 新报告创建时写入 `Status = 90（NotStart）`、`TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant()`（对齐老系统）。
- `FlowWindow.LoadAvailableFlows` 按 `FlowFormTypes.ModuleId = "003002002"` 自动找到“项目报告流程表单/项目报告流程”，无需额外配置。

## 8. ProjectWindow 报告 Tab 修复与老系统对齐

### 8.1 选中回显修复

- `ProjectWindow.xaml`：移除 `ReportGrid` 上的 `SelectionChanged`，在 `ReportGridView` 增加 `FocusedRowChanged="ReportGrid_FocusedRowChanged"`。
- `ProjectWindow.xaml.cs`：
  - 新 handler 读取 `GetFocusedRow()`；非空则 `_selectedReport = row; BindReportEditForm(row)`；为空则清空表单与 `_selectedReport`；更新表单可用状态。
  - `LoadReports()` 加载完成后：优先恢复原 `_selectedReport.ReportId` 的选中行；找不到则选择第一行（若有）；都没有则清空表单。
  - 保存/刷新/取消重载后保持当前行回显，避免“保存后表单又空了”。

### 8.2 老系统对齐

| 行为 | 老系统 | 当前实现 | 本次处理 |
|---|---|---|---|
| 新建报告默认值 | `Status=NotStart(90)`、`TransationGUID`、创建人/时间 | 只写创建人/时间 | 补齐 `Status=90` 与 GUID |
| 新建后取消 | 丢弃内存态新行 | 已落库，取消只清 `_newlyCreatedReportId`，留下空报告 | 取消时删除本次新增且未保存的报告 |
| 选中→表单 | DataGrid + DataForm 共享 CurrentItem | SelectionChanged 不触发 | 改 FocusedRowChanged |
| 编辑入口 | 工具栏“修改” | 顶部“修改”进入报告编辑态 | 保持；验证按钮在报告 Tab 可达 |
| 保存校验 | 仅 DataForm 校验（无必填） | 仅报告份数非负 | 保持一致 |
| 删除保护 | `HasSignReport` | 同样检查 `Proj_SignReports` | 保持一致 |

### 8.3 报告增删改回归

- 选中行 → 表单字段回显。
- 点“修改” → 字段可编辑；保存 → 数据库更新、名称重算、选中保持。
- 新增 → 取消：新报告被删除，不留空行。
- 新增 → 保存：落库且 `Status=90`、`TransationGuid` 非空。
- 删除：无修改记录可删；有 `Proj_SignReport` 时拒绝。

## 9. 测试计划

### 9.1 后端/服务测试

- `ReportNameServiceTests`：
  - 项目名 + 子类 → `项目名-子类`
  - 仅项目名 / 仅子类 / 都为空
  - 报告子类为空时回退项目子类
  - `RefreshForProject` 更新所有报告
- `ReportFlowServiceTests`：
  - 无 GUID / 有 GUID 无记录 / 有记录 三种状态
  - 启动前补 GUID
  - 当前处理人判断
- `ProjReportListRow` 查询测试：
  - 列映射、签字人/客户 CSV 解析、报告形式/领取方式名称
- `FlowWindow.SyncRecordStatus`：
  - 003002002 节点状态写入 `Proj_ReportInfo.Status`

### 9.2 窗口/集成测试

- `ProjectWindowReportCrudTests`（沿用 `ProjectWindowReportPermissionTests` 的窗口夹具）：
  - 聚焦报告行 → `ReportSubNumberTextBox`/`ReportNumTextBox` 等回显正确（可锁住本次 SelectionChanged 缺陷）。
  - 修改 → 保存 → 数据库值更新、表单仍回显。
  - 新增 → 取消 → 报告行被删除。
  - 新增 → 保存 → `Status=90`、`TransationGuid` 非空。
  - 删除（有/无修改记录）。
- `ProjectReportListTests`：
  - 列表 SQL 返回字段正确；点击报告名称打开窗口。
- 现有回归：`WorkflowCrudTests`、`ReportModificationServiceTests`、`ReportHistoryWindowTests`、`ProjectWindowReportPermissionTests`、`FlowProgressBuilderTests`。

### 9.3 界面验证

- 以 `liujw/961217` 登录：
  1. 项目管理 → 项目报告菜单出现，列表列与数据正确。
  2. 点击报告名称 → 窗口打开，字段回显。
  3. 历史无流程报告 → 显示“历史数据，无流程信息”，启动按钮可用。
  4. 启动“项目报告流程” → 生成 `Flow_DealTransation`，进度显示“报告发起”，状态变为 92。
  5. 流转 → 审核/出具/完成，状态同步。
  6. 回到 ProjectWindow 报告 Tab：选中行回显、修改保存、新增取消、删除。

## 10. 迁移与回滚

- 迁移脚本：
  - `database/proj-report-name.sql`（加列 + 回填 + 索引）
  - `database/proj-report-menu.sql`（菜单 + 权限）
- 脚本使用 `IF NOT EXISTS` / `COL_LENGTH`，可重复执行。
- 回滚：
  - 删除 `Sys_RoleModule`/`Sys_Module` 的 003007 行；
  - 删除 `IX_Proj_ReportInfo_ProjectID`；
  - 保留 `ReportName` 列（代码回滚后旧代码忽略该列），如需彻底回滚再删列。

## 11. 风险

- **列表性能**：2.4 万行；必须走 server mode，默认按 `ReportID DESC` 排序；`OUTER APPLY` 解析签字人/客户 CSV 的代价需在实现时实测。
- **历史数据**：老系统给部分报告写过 GUID 但没有流转记录；以“是否存在 `Flow_DealTransation` 记录”判定无流程，不能只看 GUID。
- **状态覆盖**：历史报告启动流程会把状态重置为起始节点状态（92），启动前提示。
- **名称快照**：字典改名不会自动更新已存名称；本次不做后台批量刷新。
- **权限**：新菜单 003007 的可见性依赖从 003002002 复制的 `Sys_RoleModule`；若后续新增角色，需要同步授权。

## 12. 涉及文件

新增：

- `database/proj-report-name.sql`
- `database/proj-report-menu.sql`
- `QQCPA/Models/ProjReportListRow.cs`（keyless 查询实体）
- `QQCPA/Services/ReportNameService.cs`
- `QQCPA/Services/ReportFlowService.cs`
- `QQCPA/Views/ProjectManagement/ProjectReportListPage.xaml/.cs`
- `QQCPA/Views/ProjectManagement/ProjectReportWindow.xaml/.cs`
- `QQCPA.UITests/ReportNameServiceTests.cs`
- `QQCPA.UITests/ReportFlowServiceTests.cs`
- `QQCPA.UITests/ProjectReportListTests.cs`
- `QQCPA.UITests/ProjectWindowReportCrudTests.cs`

修改：

- `QQCPA/Models/ProjReportInfo.cs`（ReportName）
- `QQCPA/Data/SageLightDbContext.cs`（ReportName 配置、ProjReportListRows DbSet）
- `QQCPA/MainWindow.xaml.cs`（ResolvePage 映射）
- `QQCPA/Views/ProjectManagement/ProjectWindow.xaml`（FocusedRowChanged）
- `QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs`（选中回显、默认值、取消回滚、名称重算）
- `QQCPA/Views/ProjectManagement/FlowWindow.xaml.cs`（003002002 状态同步）
- `QQCPA/DataConfig.xml`（可选：PageModuleID 映射；本次直接用常量可不改）

## 13. 验收标准

- 项目管理下出现“项目报告”菜单，列表 11 列与需求一致。
- 报告名称为“项目名称-服务子类”，存量回填，新建/修改联动。
- 点击报告名称打开模态窗口，可编辑并保存。
- 有流程的报告展示进度/历史并可流转；无流程报告显示历史提示并可启动流程。
- ProjectWindow 报告 Tab 选中行回显，创建/编辑/删除按老系统行为工作。
- 上述测试全部通过，界面走查截图留档。
