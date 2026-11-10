# 实收列表批量导入（实收信息 + 已收信息）设计

日期：2026-11-10
状态：待评审
范围：财务管理 → 收款管理 → 实收管理（`RealCollectionListPage`）

## 1. 背景

`RealCollectionListPage` 当前有两个 tab：

- **实收列表**：`Fina_RealCollection` 主表，工具栏提供新增/编辑/删除/刷新/导出/搜索面板。
- **已收信息**：以 `Fina_HasReceived` 为主的合并列表，只读展示。

手工录入路径是：在 `RealCollectionInfoWindow` 填写 `TxtAmount`（实收金额）→ 点 `BtnInsertDetail`
打开 `HasReceivedSplitWindow` → 把金额拆到合同/项目 → 明细回写 `hasReceivedGrid` → 保存时校验并落库。

本次需求：在列表页支持 **Excel 批量导入实收信息与已收信息**，并保留导入历史。

### 已确认的决策

| # | 决策 | 结论 |
|---|---|---|
| 1 | 文件结构 | 双 Sheet：`实收信息` + `已收信息`，用新增的「实收单标识」关联主从 |
| 2 | 匹配口径 | 项目/机构/账户均携带 ID 列，**只按 ID 精确匹配**；合同由项目派生 |
| 3 | 导入语义 | **只新增**，不做更新/覆盖；不支持 upsert |
| 4 | 失败粒度 | **按实收单容错**：单内任一错误整单不导入，其他单继续 |
| 5 | 校验范围 | 与手工录入三道校验完全一致：合计=金额、财务服务起止必填、项目应收余额 |
| 6 | 交互流程 | 先解析校验并预览，用户确认后才写入；完成后展示结果 |
| 7 | 模板 | 页面提供「导入模板」，含两个数据 sheet 与项目/机构账户参考 sheet |
| 8 | 导入日志 | 新建批次表 + 历史批次窗口，永久保留，可查看/导出，权限模块 `004002003` |
| 9 | 日志失败语义 | 数据已写入时日志失败 **不回滚数据**，明确提示并允许导出本次结果 |

## 2. 文件契约

模板固定 4 个 sheet：

1. `实收信息`（数据）
2. `已收信息`（数据）
3. `项目参考`（只读参考）
4. `机构账户参考`（只读参考）

解析时按 **sheet 名**定位数据页，按**第 1 行表头名**定位列（不依赖列顺序），未知列忽略。
表头匹配前去掉首尾空白与全角空格。

> 现有「导出」生成的两个 sheet 保持不变，**不作为导入模板**（缺少实收单标识与项目/机构/账户 ID）。
> 导入统一使用「导入模板」生成的格式。

### 2.1 Sheet「实收信息」

| 列名 | 必填 | 规则 |
|---|---|---|
| 实收单标识 | 是 | 文件内唯一；仅用于关联 Sheet2，**不写入数据库**；≤50 字符 |
| 实收内容 | 是 | 写入 `Fina_RealCollection.Title`；≤100 字符 |
| 实收金额 | 是 | 数字且 > 0；四舍五入到 2 位小数 |
| 收款日期 | 否 | 日期单元格或常见日期文本；空 = 导入当天；只取日期部分 |
| 收款机构ID | 否 | 必须存在于 `Sys_Institution`；空 = 不指定 |
| 收款账户ID | 否 | 必须存在于 `BankAccount`；空 = 不指定 |
| 流水号 | 否 | ≤50 字符 |
| 说明 | 否 | ≤200 字符 |

### 2.2 Sheet「已收信息」

| 列名 | 必填 | 规则 |
|---|---|---|
| 实收单标识 | 是 | 必须能在「实收信息」中找到；空或找不到 → 该组失败 |
| 项目ID（勿修改） | 是 | 必须存在于 `Proj_BaseInfo` 且 `ContractID > 0` |
| 金额 | 是 | 数字且 > 0；四舍五入到 2 位小数 |
| 开始时间 | 条件必填 | 项目的服务类型为「财务服务」(68) 时必填；只取日期部分 |
| 结束时间 | 条件必填 | 同上 |
| 说明 | 否 | ≤200 字符 |
| 项目编号 | 否 | 仅参考，不参与匹配 |
| 项目名称 | 否 | 仅参考，不参与匹配；已收内容取数据库项目名 |
| 合同名称 | 否 | 仅参考，不参与匹配；合同由项目派生 |

### 2.3 参考 sheet

`项目参考`：

| 列 |
|---|
| 项目ID |
| 项目编号 |
| 项目名称 |
| 合同名称 |

只列出 `ContractID > 0` 的项目（与拆分对话框的项目下拉口径一致）。

`机构账户参考`：

| 列 |
|---|
| 机构ID |
| 机构名称 |
| 账户ID |
| 账户名称（账号） |

### 2.4 模板示例与说明

- 两个数据 sheet 第 2 行为示例行，灰色斜体，最后一列写「示例，导入前请替换或删除」。
- 示例行使用明显无效的 ID（如 `999999`），避免用户忘记删除时误导入真实数据。
- 表头单元格加批注，说明必填/类型/匹配口径。
- 模板文件名默认：`实收导入模板_yyyyMMdd.xlsx`。

## 3. 解析、分组与校验

### 3.1 解析

- 只接受 `.xlsx`。
- 缺少数据 sheet、缺少必需列、工作表为空 → 抛出 `InvalidDataException`，UI 提示后终止，不写库。
- 数据从第 2 行开始；整行为空则跳过。
- 金额：Excel 数值单元格或文本；去除空白与货币符号后按 `decimal` 解析，四舍五入 2 位小数。
- 日期：Excel 日期单元格或文本，依次尝试 `yyyy-MM-dd`、`yyyy/M/d`、`yyyy-MM-dd HH:mm:ss`、`yyyy/M/d H:mm:ss`；只取 `.Date`。
  「收款日期」为空时在解析阶段取 `DateTime.Today`，预览与提交使用同一值。
- ID：Excel 数值或文本；`机构ID` 必须能转为 `byte`，`账户ID`/`项目ID` 转为 `int`。
- 机构与账户只校验各自存在，**不校验账户是否属于所选机构**（与手工录入一致）。
- 所有长度限制按 §2 校验；超长视为该组错误，不做静默截断（项目名派生出的已收内容除外，见 §4.2）。

### 3.2 分组

- 以 Sheet1 的「实收单标识」为分组键；比较时去首尾空白，区分大小写。
- Sheet1 标识为空 → 记入「文件级问题」列表（含行号），不阻断其他行；该行不形成组。
- Sheet1 标识重复 → 所有重复标识的组都失败，原因「实收单标识重复」。
- Sheet2 明细的标识在 Sheet1 中不存在 → 生成一个失败组（无主表），原因「明细引用的实收单标识在实收信息中不存在」，并列出明细所在行号。
- 只有主表、没有明细 → 该组失败「未拆分任何明细」。
- 每组记录源 Excel 行号，仅用于错误文案，不写入日志表。

### 3.3 校验顺序

每组依次检查，**收集全部错误后一次展示**（用「；」拼接）：

1. 主表字段解析、必填、长度。
2. 至少一条明细。
3. 明细字段解析、项目存在且 `ContractID > 0`、金额 > 0。
4. **明细合计 = 实收金额**。复用 `RealCollectionSplitService.ValidateEntries`。
5. **财务服务项目开始/结束时间必填**。复用 `ValidateFinancialPeriods`。
6. **项目应收余额**。复用扩展后的 `ValidateProjectReceivable`。
7. 机构/账户存在性。
8. 合同由项目派生，不读取文件中的合同字段。

任一条不过 → 该组 `CanImport = false`，整单不写入；其他组继续。

### 3.4 同文件内累计占用

`ValidateProjectReceivable` 当前只查数据库。若同一文件中 A001、A002 都向同一项目分配金额，
预览阶段必须按文件顺序累计，否则会双双通过、落库后超应收。

设计：校验器维护 `reservedByProject`：

```
对每个 ready 组（按 Sheet1 出现顺序）：
    available = DB 应收余额 − 先前组已保留金额
    校验本组分配 ≤ available
    若本组通过，把本组分配累加到 reservedByProject
```

`RealCollectionSplitService.ValidateProjectReceivable` 增加可选参数：

```csharp
public static string? ValidateProjectReceivable(
    IEnumerable<SplitEntry> entries,
    int realCollectionId,
    SageLightDbContext? db = null,
    IReadOnlyDictionary<int, decimal>? pendingByProject = null)
```

- `db` 为空时保持现有行为（内部新建上下文）。
- `pendingByProject` 从余额中扣减。
- 现有手工录入调用点不传新参数，行为不变。
- `GetProjectReceivableInfo` 同样增加可选 `db` 参数，避免批处理时的 N+1 上下文创建。

## 4. 提交

### 4.1 事务与顺序

只提交预览中 `CanImport = true` 的组。**每组一个独立事务**：

1. 用当前数据库重新执行 §3.3 的校验（提交前复校验，防止预览后数据变化）。
2. 校验失败 → 该组记失败，继续下一组。
3. 插入 `Fina_RealCollection`：`Title/Amount/RealCollectionTime/InstitutionId/AccountId/SerialNumber/Description`，
   并设置 `CreateTime = DateTime.Now`、`CreateUserId = userId`、`RelationId = Guid.NewGuid().ToString()`。
4. `SaveChanges()` 取得 `RealCollectionId`。
5. 构造 `List<FinaHasReceived>`（`HasReceivedId = 0`）并调用
   `RealCollectionSplitService.ApplyPendingDetails(db, realCollectionId, details, receivedDate, userId)`。
6. `Commit()`。

异常处理：

- 任一步异常 → `Rollback()` + `ChangeTracker.Clear()`，该组记失败，继续下一组。
- 不允许出现「主表已写、明细未写」的脏单。
- 单组失败不影响已成功组；不设整批回滚。

### 4.2 明细字段

| 字段 | 取值 |
|---|---|
| `HasReceivedId` | 0（新增） |
| `RealCollectionId` | `ApplyPendingDetails` 回填 |
| `ContractId` | 项目派生 |
| `ProjectId` | 文件中的项目ID |
| `Amount` / `BalanceAmount` | 文件金额；`ApplyPendingDetails` 回填余额 |
| `BeginTime` / `EndTime` | 文件值；非财务服务项目可为空 |
| `Description` | 文件说明 |
| `Title` | 数据库项目名；超过 100 字符截断到 100 |
| `HasReceivedNumber` | `ApplyPendingDetails` 调用 `FinanceNumberService.NextNumber` 生成 `SKxxx` |
| `PaymentsReceivedDate` | `ApplyPendingDetails` 回填为实收收款日期 |
| `CreateTime` / `CreateUserId` | `ApplyPendingDetails` 设置 |

### 4.3 进度

`Commit` 接收 `IProgress<RealCollectionImportProgress>`：`Done/Total/Current`。
页面复用 `ProgressDialog.RunModalAsync`，标题「正在导入实收数据」，
当前文本「正在导入：{标识} {实收内容}」。

## 5. 导入日志

### 5.1 数据表

脚本：`database/real-collection-import-log.sql`（幂等，UTF-8 BOM，沿用 `database/*.sql` 风格）。

`Sys_RealCollectionImportBatch`：

| 列 | 类型 | 说明 |
|---|---|---|
| BatchID | int IDENTITY PK | |
| CreateTime | datetime NOT NULL | |
| UserID | int NULL | 操作人 |
| UserName | nvarchar(50) NULL | 操作人姓名快照 |
| FileName | nvarchar(260) NULL | 导入文件名 |
| TotalCount | int NOT NULL | 组数 |
| SuccessCount | int NOT NULL | 成功组数 |
| FailCount | int NOT NULL | 失败组数 |

`Sys_RealCollectionImportBatchDetail`：

| 列 | 类型 | 说明 |
|---|---|---|
| DetailID | bigint IDENTITY PK | |
| BatchID | int NOT NULL | 索引 `IX_..._BatchID` |
| Identifier | nvarchar(50) NULL | 实收单标识（文件内） |
| Title | nvarchar(100) NULL | 实收内容 |
| Amount | money NULL | 实收金额 |
| DetailCount | int NOT NULL | 明细数 |
| DetailAmount | money NULL | 明细合计 |
| RealCollectionID | int NULL | 成功时回填 |
| IsSuccess | bit NOT NULL | |
| Message | nvarchar(1000) NULL | 失败原因，超长截断 |

计数从明细派生，不信任调用方汇总；明细按 1000 行分块 `SaveChanges`，每块后 `ChangeTracker.Clear()`。

### 5.2 权限模块

脚本中新增 `Sys_Module`：

| 字段 | 值 |
|---|---|
| ModuleID | `004002003` |
| ModuleName | 导入日志 |
| ParentModuleID | `004002` |
| NavigateUri | 空 |
| isPublic | 0 |
| isListMenu | 0 |
| Sort | 3 |

`Sys_RoleModule` 默认授予角色 3（系统管理员）、34（会计）、35（出纳），`CanLook = 1`。
脚本用 `IF NOT EXISTS` 保证幂等。

权限判定（纯函数便于直测）：

```csharp
public static bool CanUse(bool isLoggedIn, bool isSuperUser, bool hasPermission)
    => !isLoggedIn || isSuperUser || hasPermission;

public static bool CanUse(SageLightDbContext db)
    => CanUse(Session.IsLoggedIn, ProjectFilePermission.IsSuperUser(db),
              Session.HasPermission(ModuleCode)); // ModuleCode = "004002003"
```

### 5.3 日志窗口

`RealCollectionImportLogWindow`，结构对齐 `PerformanceBatchLogWindow`：

- 上方批次列表：批次、时间、操作人、文件、总数、成功、失败。
- 下方选中批次明细：标识、实收内容、金额、明细数、明细合计、实收单 ID、结果、失败原因。
  「结果」列由 `IsSuccess` 映射为「成功/失败」；可用 `[NotMapped] ResultText` 属性承载。
- 按钮：刷新、导出当前批次、关闭。
- 双模式：
  - **历史模式**：`new RealCollectionImportLogWindow(int? initialBatchId)`，从数据库加载；
    指定批次不存在时回落到第一条。
  - **本次兜底模式**：`new RealCollectionImportLogWindow(RealCollectionImportResult result, string fileName)`，
    日志落库失败时用内存结果构造一条 `BatchID = 0` 的展示批次，刷新禁用，导出仍可用。
- 直测钩子：`BatchItemsForTest`、`DetailItemsForTest`、`SelectedBatchForTest`。

### 5.4 导出

- 历史批次：`ExportBatch(batchId, path)`，一个 sheet「导入日志」，列为
  `标识、实收内容、金额、明细数、明细合计、实收单ID、结果、失败原因`。
- 兜底模式：`ExportResult(result, fileName, path)`，列相同。
- 默认文件名：`实收导入日志_{BatchID}_{yyyyMMddHHmm}.xlsx`。
- 表头加粗、冻结首行、金额 `N2`、按前 200 行估宽。

### 5.5 记录时机与失败语义

1. `Commit` 得到实际结果。
2. `SaveBatch(result, fileName, userId, userName)` 一个事务写批次头 + 明细，返回 `BatchID`。
3. 日志失败 → 包装为 `RealCollectionImportLogException`（携带已完成的 `Result`），
   **不回滚实收数据**；页面提示「实收已写入 N 单（成功 X / 失败 Y），但导入日志保存失败：...」，
   然后打开兜底模式日志窗口，允许导出本次结果。

## 6. UI 与交互

### 6.1 工具栏

顺序：`新增 | 编辑 | 删除 | 刷新 | 导出 | 导入 | 导入模板 | 导入日志 | 搜索面板`。

| 按钮 | 图标 | 权限 |
|---|---|---|
| 导入 | `upload.png` | `Session.CanCreate(Session.CurrentModuleId)`；无权限提示，与「新增」一致 |
| 导入模板 | `download.png` | 页面可访问即可，不额外校验 |
| 导入日志 | `download.png` | `RealCollectionImportLogService.CanUse(db)`；无权限时隐藏 |

未登录（`Session.CurrentUser == null`，设计期/直测）时日志权限放行，沿用本仓惯例。

### 6.2 导入流程

1. `OpenFileDialog` 选择 `.xlsx`。
2. `ParseAndValidate(path)`。**文件格式错误**（缺 sheet/列、空表）→ `MessageBox`，不进入预览。
3. `RealCollectionImportPreviewWindow`：
   - 列：标识、状态、实收内容、实收金额、明细数、明细合计、原因。
   - 顶部展示 `FileErrors`（如「实收信息 第 5 行：实收单标识为空」），不参与分组。
   - 汇总：`共 N 单，可导入 M 单，失败 K 单`。
   - `确认导入` 仅在 `M > 0` 时可用；`取消` 关闭。
4. 确认后在 `ProgressDialog` 中后台执行 `Commit`。
5. 写日志（成功或兜底），`ReloadData()`，打开日志窗口并选中本批次。
6. 刷新失败但数据已写入时，如实提示「已导入，刷新列表失败」。

### 6.3 预览窗口

`RealCollectionImportPreviewWindow`：

- 只读网格，失败原因列自动换行/提示。
- `PreviewForTest` 暴露预览对象。
- `DialogResult = true` 表示用户确认导入。

### 6.4 所有者窗口

弹出预览/日志窗口时不要使用 `Application.MainWindow`。复用
`ProgressDialog.PickOwnerWindow(Application.Current.Windows...)` 从当前可见窗口中选择 Owner，
避免登录窗口已关闭时抛「之前未显示的 Window」。

## 7. 代码组织

| 文件 | 职责 |
|---|---|
| `QQCPA/Services/RealCollectionImportService.cs` | 解析、分组、校验、提交、模板生成；无 UI 依赖 |
| `QQCPA/Services/RealCollectionImportLogService.cs` | 批次保存、查询、导出、权限判定 |
| `QQCPA/Models/SysRealCollectionImportBatch.cs` | EF 实体 |
| `QQCPA/Models/SysRealCollectionImportBatchDetail.cs` | EF 实体 |
| `QQCPA/Data/SageLightDbContext.cs` | 增加两个 `DbSet` |
| `QQCPA/Services/RealCollectionSplitService.cs` | `ValidateProjectReceivable`/`GetProjectReceivableInfo` 增加可选参数 |
| `QQCPA/Views/FinanceManagement/RealCollectionImportPreviewWindow.xaml(.cs)` | 预览 |
| `QQCPA/Views/FinanceManagement/RealCollectionImportLogWindow.xaml(.cs)` | 历史批次 + 本次结果 + 导出 |
| `QQCPA/Views/FinanceManagement/RealCollectionListPage.xaml(.cs)` | 三个按钮与流程编排 |
| `database/real-collection-import-log.sql` | 表、索引、权限模块、默认授权 |
| `QQCPA.UITests/RealCollectionImportTests.cs` 等 | 服务直测 + 窗口直测 |

`RealCollectionImportService` 对外接口（示意）：

```csharp
public static RealCollectionImportPreview ParseAndValidate(string path);
public static RealCollectionImportResult Commit(
    RealCollectionImportPreview preview, int userId,
    IProgress<RealCollectionImportProgress>? progress = null);
public static void CreateTemplate(string path);
```

`RealCollectionImportLogService`：

```csharp
public const string ModuleCode = "004002003";
public static int SaveBatch(RealCollectionImportResult result, string fileName,
    int? userId, string userName);
public static List<SysRealCollectionImportBatch> LoadBatches();
public static List<SysRealCollectionImportBatchDetail> LoadDetails(int batchId);
public static void ExportBatch(int batchId, string path);
public static void ExportResult(RealCollectionImportResult result,
    string fileName, string path);
public static bool CanUse(bool isLoggedIn, bool isSuperUser, bool hasPermission);
public static bool CanUse(SageLightDbContext db);
```

数据模型（示意）：

```csharp
public sealed class RealCollectionImportPreview
{
    public List<RealCollectionImportGroup> Groups { get; init; } = new();
    public List<string> FileErrors { get; init; } = new();  // 标识为空等无法成组的行
    public int ImportableCount => Groups.Count(g => g.CanImport);
}

public sealed class RealCollectionImportGroup
{
    public int SourceRowNo { get; init; }          // 仅用于错误文案
    public string Identifier { get; init; } = "";
    public string Title { get; init; } = "";
    public decimal? Amount { get; init; }
    public int DetailCount { get; init; }
    public decimal DetailAmount { get; init; }
    public List<RealCollectionImportDetail> Details { get; init; } = new();
    public bool CanImport { get; set; }
    public string Message { get; set; } = "";
}

public sealed class RealCollectionImportDetail
{
    public int SourceRowNo { get; init; }
    public int ProjectId { get; init; }
    public decimal Amount { get; init; }
    public DateTime? BeginTime { get; init; }
    public DateTime? EndTime { get; init; }
    public string Description { get; init; } = "";
}

public sealed class RealCollectionImportResult
{
    public List<RealCollectionImportResultRow> Rows { get; init; } = new();
    public int Total => Rows.Count;
    public int Success => Rows.Count(r => r.IsSuccess);
    public int Fail => Total - Success;
}

public sealed class RealCollectionImportResultRow
{
    public string Identifier { get; init; } = "";
    public string Title { get; init; } = "";
    public decimal? Amount { get; init; }
    public int DetailCount { get; init; }
    public decimal DetailAmount { get; init; }
    public int? RealCollectionId { get; init; }
    public bool IsSuccess { get; init; }
    public string Message { get; init; } = "";
}
```

`Commit` 将预览组转换为结果行：实际成功时 `RealCollectionId` 有值；预览失败或提交失败时
`IsSuccess = false` 且 `Message` 为原因。日志明细直接由结果行映射。

## 8. 错误处理

| 场景 | 处理 |
|---|---|
| 文件无法读取 / 缺 sheet / 缺列 / 空表 | `MessageBox` 提示格式错误，不进入预览、不写库 |
| 主表/明细字段非法 | 该组失败，预览展示原因；其他组继续 |
| Sheet1 标识为空 | 记入预览顶部 `FileErrors`，不形成组，不阻断其他行 |
| 标识重复 / 孤儿明细 | 相关组失败，预览展示行号与原因 |
| 提交前复校验失败 | 该组记失败，不写主表 |
| 提交过程中异常 | 单组回滚 + `ChangeTracker.Clear()`，记失败，继续下一组 |
| 日志落库失败 | 数据保留，弹窗如实告知，打开兜底模式，允许导出结果 |
| 刷新列表失败 | 提示「已导入，刷新列表失败」，不谎报导入失败 |
| 导出失败 | 提示错误信息，不关闭窗口 |

## 9. 测试

环境前提（沿用本仓约定）：

- DevExpress 引用保持 `26.1.4`。
- FileServer 运行时不要构建整个解决方案；用 `dotnet build QQCPA.UITests/QQCPA.UITests.csproj`。
- 跑后端测试前不能有 `QQCPA.exe` 在运行。
- `database/*.sql` 必须 UTF-8 BOM，用 `sqlcmd -i` 执行。
- 本机无合成键鼠输入：交互走 `*ForTest` 直测，不依赖 FlaUI 键鼠驱动。

### 9.1 模板与解析

1. 模板包含 4 个 sheet、正确表头、示例行、参考数据。
2. 正常文件：两组均可导入，明细数/合计正确。
3. 缺 sheet / 缺必需列 / 空表 → `InvalidDataException`。
4. 标识重复 → 相关组失败。
5. 孤儿明细 → 生成失败组。
6. 空行跳过；金额/日期/ID 非法 → 组失败。
7. 项目不存在 / 项目无合同 → 组失败。
8. 机构/账户 ID 不存在 → 组失败。
9. 合计 ≠ 实收金额 → 组失败。
10. 财务服务项目缺开始/结束时间 → 组失败。
11. 项目应收超限 → 组失败。
12. **同文件两组占用同一项目、累计超限 → 后一组失败**。

### 9.2 提交

13. 成功组写入主表 + 明细，金额/合同/项目/收款日期正确，`SKxxx` 编号生成。
14. 部分成功：好组写入、坏组跳过，计数正确。
15. 单组失败回滚后无脏主表（可用临时测试项目/应收数据构造提交前失效场景，`finally` 恢复）。
16. 提交前复校验生效：预览后可导入的组，在库中数据变化后提交失败。

### 9.3 日志

17. `SaveBatch` 批次头计数与明细一致。
18. `LoadBatches` / `LoadDetails` 返回正确顺序与内容。
19. `ExportBatch` Excel 行数/列内容匹配。
20. `CanUse` 纯函数四种组合。
21. 日志窗口历史模式与兜底模式均可构造并显示行。

### 9.4 UI

22. 工具栏存在「导入」「导入模板」「导入日志」。
23. 无新增权限时「导入」提示拒绝；无日志权限时「导入日志」隐藏。
24. 预览窗口正确显示可导入/失败行与汇总。
25. 导入完成后日志窗口选中本批次。

测试数据统一 `UITEST_导入_` 前缀，`finally` 中删除本次创建的
`Fina_RealCollection`、`Fina_HasReceived`、批次头/明细；如修改了测试项目的应收数据，必须恢复。

## 10. 不在本次范围

- 更新已有实收单 / upsert。
- 重复导入检测（同一文件重复导入会生成重复数据）。
- 附件、共享设置、工作流。
- 导入时按名称/编号兜底匹配。
- 模板下拉数据校验（参考 sheet 足够）。
- 导入日志的删除/清理（永久保留）。
- 已收记录的独立导入（本次只通过实收单下的明细导入）。
