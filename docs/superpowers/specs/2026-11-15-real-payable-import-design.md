# 实付列表批量导入（实付信息 + 已付信息）设计

日期：2026-11-15
状态：待评审
范围：财务管理 → 付款管理 → 实付管理（`PayableListPage`）

## 1. 背景与目标

`PayableListPage` 当前有两个 tab：

- **实付列表**：`Fina_RealPayable` 主表，工具栏为新增/编辑/删除/刷新/导出/搜索面板。
- **已付列表**：以 `Fina_HasPayable` 为主的合并列表，只读展示。

手工录入路径：`RealPayableWindow` 填写实付金额 → `HasPayableSplitWindow` 把金额拆到项目 →
保存时校验「明细合计 = 实付金额」和「项目应付余额」后落库。

本次在列表页增加与 `RealCollectionListPage` 对齐的 **「导入」「导入模板」「导入日志」**，
用于 Excel 批量导入实付主表与已付明细。

### 已确认的决策

| # | 决策 | 结论 |
|---|---|---|
| 1 | 文件结构 | 双数据 Sheet：`实付信息` + `已付信息`，用新增的「实付单标识」关联主从 |
| 2 | 匹配口径 | 项目/机构/账户/付款方式/付款类型均携带 ID 列，**只按 ID 精确匹配**；合同由项目派生 |
| 3 | 导入语义 | **只新增**，不做更新/覆盖；不支持 upsert |
| 4 | 失败粒度 | **按实付单容错**：单内任一错误整单不导入，其他单继续 |
| 5 | 校验范围 | 与手工录入完全一致：明细合计 = 实付金额、项目必须有应付信息且不超余额；同文件多单累计占用 |
| 6 | 交互流程 | 先解析校验并预览，用户确认后才写入；完成后展示结果 |
| 7 | 模板 | 页面提供「导入模板」，含两个数据 sheet、参考 sheet 与示例行 |
| 8 | 导入日志 | 新建批次表 + 历史批次窗口，永久保留，可查看/导出，权限模块 `004004004` |
| 9 | 日志失败语义 | 数据已写入时日志失败 **不回滚数据**，明确提示并允许导出本次结果 |
| 10 | 代码组织 | 共享 `ExcelImportHelper` 承载与业务无关的 Excel 能力；实付业务服务、日志表、窗口独立 |

## 2. 文件契约

模板固定 5 个 sheet：

1. `实付信息`（数据）
2. `已付信息`（数据）
3. `项目参考`（只读参考）
4. `机构账户参考`（只读参考）
5. `付款方式类型参考`（只读参考，付款方式 + 付款类型字典）

解析时按 **sheet 名**定位数据页，按**第 1 行表头名**定位列（不依赖列顺序），未知列忽略。
表头匹配前去掉首尾空白与全角空格，比较时忽略大小写不敏感以外的差异（与实收导入一致，按原文匹配）。

> 现有「导出」生成的两个 sheet 保持不变，**不作为导入模板**（缺少实付单标识与各类 ID）。

### 2.1 Sheet「实付信息」

| 列名 | 必填 | 规则 |
|---|---|---|
| 实付单标识 | 是 | 文件内唯一；仅用于关联 Sheet2，**不写入数据库**；≤50 字符 |
| 实付内容 | 是 | 写入 `Fina_RealPayable.Title`；≤100 字符 |
| 实付金额 | 是 | 数字且 > 0；四舍五入到 2 位小数 |
| 付款日期 | 否 | 日期单元格或常见日期文本；空 = 导入当天；只取日期部分 |
| 付款方式ID | 否 | 必须存在于 `Sys_Dictionary` 且 `TableName='Fina_RealPayable' AND Type='RealPayableWay'`；空 = 不指定 |
| 付款机构ID | 否 | 必须存在于 `Sys_Institution`；空 = 不指定 |
| 付款账户ID | 否 | 必须存在于 `BankAccount`；空 = 不指定 |
| 流水号 | 否 | ≤50 字符 |
| 收款对象 | 否 | 写入 `Fina_RealPayable.PayableTarget`；≤100 字符 |
| 说明 | 否 | ≤200 字符 |

### 2.2 Sheet「已付信息」

| 列名 | 必填 | 规则 |
|---|---|---|
| 实付单标识 | 是 | 必须能在「实付信息」中找到；为空 → 记入文件级问题（不形成组）；找不到 → 该组失败 |
| 项目ID（勿修改） | 是 | 必须存在于 `Proj_BaseInfo` 且 `ContractID > 0` |
| 金额 | 是 | 数字且 > 0；四舍五入到 2 位小数 |
| 付款类型ID | 否 | 必须存在于 `Sys_Dictionary` 且 `TableName='Fina_HasPayableType' AND Type='HasPayableType'`；空 = 不指定 |
| 已付内容 | 否 | 写入 `Fina_HasPayable.Title`；空 = 取数据库项目名；≤100 字符 |
| 说明 | 否 | ≤200 字符 |
| 项目编号 | 否 | 仅参考，不参与匹配 |
| 项目名称 | 否 | 仅参考，不参与匹配 |
| 合同名称 | 否 | 仅参考，不参与匹配；合同由项目派生 |

### 2.3 参考 sheet

`项目参考`：`项目ID | 项目编号 | 项目名称 | 合同名称`，只列 `ContractID > 0` 的项目。

`机构账户参考`：`机构ID | 机构名称 | 账户ID | 账户名称（账号）`。

`付款方式类型参考`：`类别 | ID | 名称`，列出 `RealPayableWay` 与 `HasPayableType` 两组字典。

### 2.4 模板示例与说明

- 两个数据 sheet 第 2 行为示例行，灰色斜体，最后一列写「示例，导入前请替换或删除」。
- 示例行使用明显无效的 ID（如 `999999`），避免用户忘记删除时误导入真实数据。
- 表头单元格加批注，说明必填/类型/匹配口径。
- 模板文件名默认：`实付导入模板_yyyyMMdd.xlsx`。

## 3. 解析、分组与校验

### 3.1 解析

- 只接受 `.xlsx`。
- 缺少数据 sheet、缺少必需列、工作表为空 → 抛出 `InvalidDataException`，UI 提示后终止，不写库。
- 数据从第 2 行开始；整行为空则跳过。
- 金额/日期/ID 的单元格解析规则与实收导入共用 `ExcelImportHelper`，行为不变：
  金额支持数值或文本（去货币符号/千分位），日期支持 Excel 日期、OADate 序列号与常见文本，ID 支持数值或文本。
- 「付款日期」为空时在解析阶段取 `DateTime.Today`，预览与提交使用同一值。
- 机构与账户只校验各自存在，**不校验账户是否属于所选机构**（与手工录入一致）。
- 所有长度限制按 §2 校验；超长视为该组错误，不做静默截断（项目名派生出的已付内容除外，见 §4.2）。

### 3.2 分组

与实收导入完全一致：

- 以 Sheet1 的「实付单标识」为分组键；比较时去首尾空白，区分大小写。
- Sheet1 标识为空 → 记入「文件级问题」列表（含行号），不阻断其他行；该行不形成组。
- Sheet1 标识重复 → 所有重复标识的组都失败，原因「实付单标识重复」。
- Sheet2 明细的标识为空 → 记入「文件级问题」列表（含行号），不形成组（与实收导入一致）。
- Sheet2 明细的标识在 Sheet1 中不存在 → 生成一个失败组（无主表），原因「明细引用的实付单标识在实付信息中不存在」。
- 只有主表、没有明细 → 该组失败「未拆分任何明细」。
- 每组记录源 Excel 行号，仅用于错误文案，不写入日志表。

### 3.3 校验顺序

每组依次检查，**收集全部错误后一次展示**（用「；」拼接）：

1. 主表字段解析、必填、长度。
2. 至少一条明细。
3. 明细字段解析、项目存在且 `ContractID > 0`、金额 > 0。
4. **明细合计 = 实付金额**。复用 `RealPayableSplitService.ValidateEntries`。
5. **项目应付余额**。复用扩展后的 `RealPayableSplitService.ValidateProjectPayable`。
   该 API 保持「返回首个失败项目」的现有契约，不改为收集全部项目错误；本组其他字段类错误仍全部收集。
6. 机构/账户存在性。
7. 付款方式/付款类型 ID 存在性。
8. 合同由项目派生，不读取文件中的合同字段。

任一条不过 → 该组 `CanImport = false`，整单不写入；其他组继续。

### 3.4 同文件内累计占用

`ValidateProjectPayable` 当前只查数据库。若同一文件中 A001、A002 都向同一项目分配金额，
预览阶段必须按文件顺序累计，否则会双双通过、落库后超应付。

设计：校验器维护 `reservedByProject`，与实收导入的 `ValidateProjectReceivable` 对齐：

```
对每个 ready 组（按 Sheet1 出现顺序）：
    available = DB 应付余额 − 先前组已保留金额
    校验本组分配 ≤ available
    若本组通过，把本组分配累加到 reservedByProject
```

`RealPayableSplitService.ValidateProjectPayable` 增加可选参数：

```csharp
public static string? ValidateProjectPayable(
    IEnumerable<SplitEntry> entries,
    int realPayableId,
    SageLightDbContext? db = null,
    IReadOnlyDictionary<int, decimal>? pendingByProject = null)
```

- `db` 为空时保持现有行为（内部新建上下文并释放）。
- `pendingByProject` 从余额中扣减。
- 现有手工录入调用点不传新参数，行为不变。

## 4. 提交

### 4.1 事务与顺序

结果行与预览组一一对应：`CanImport = false` 的组直接转成失败结果行（不写库），
`CanImport = true` 的组逐组提交；这样预览汇总、导入完成提示与日志批次计数始终一致。
只提交 `CanImport = true` 的组，**每组一个独立事务**：

1. 用当前数据库重新执行 §3.3 的校验（提交前复校验，防止预览后数据变化）。
2. 校验失败 → 该组记失败，继续下一组。
3. 插入 `Fina_RealPayable`：`Title/Amount/RealPayableWay/PayableTarget/PayableTime/
   InstitutionId/AccountId/SerialNumber/Description`，
   并设置 `CreateTime = DateTime.Now`、`CreateUserId = userId`、`RelationId = Guid.NewGuid().ToString()`。
4. `SaveChanges()` 取得 `RealPayableId`。
5. 构造 `List<FinaHasPayable>`（`HasPayableId = 0`）并调用
   `RealPayableSplitService.ApplyPendingDetails(db, realPayableId, details, payableDate, userId)`。
6. `Commit()`。

异常处理：

- 任一步异常 → `Rollback()` + `ChangeTracker.Clear()`，该组记失败，继续下一组。
- 不允许出现「主表已写、明细未写」的脏单。
- 单组失败不影响已成功组；不设整批回滚。

### 4.2 明细字段

| 字段 | 取值 |
|---|---|
| `HasPayableId` | 0（新增） |
| `RealPayableId` | `ApplyPendingDetails` 回填 |
| `ContractId` | 项目派生 |
| `ProjectId` | 文件中的项目ID |
| `Amount` / `BalanceAmount` | 文件金额；`ApplyPendingDetails` 回填余额 |
| `HasPayableType` | 文件中的付款类型ID；空则 null |
| `Title` | 文件中的「已付内容」；空则数据库项目名；超过 100 字符截断到 100 |
| `Description` | 文件说明 |
| `HasPayableNumber` | `ApplyPendingDetails` 调用 `FinanceNumberService.NextNumber` 生成 `FKxxx` |
| `HasPayableDate` | `ApplyPendingDetails` 回填为实付付款日期 |
| `CreateTime` / `CreateUserId` | `ApplyPendingDetails` 设置 |

### 4.3 进度

`Commit` 接收 `IProgress<RealPayableImportProgress>`：`Done/Total/Current`。
页面复用 `ProgressDialog.RunModalAsync`，标题「正在导入实付数据」，
当前文本「正在导入：{标识} {实付内容}」。

## 5. 导入日志

### 5.1 数据表

脚本：`database/real-payable-import-log.sql`（幂等，UTF-8 BOM，沿用 `database/*.sql` 风格）。

`Sys_RealPayableImportBatch`：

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

`Sys_RealPayableImportBatchDetail`：

| 列 | 类型 | 说明 |
|---|---|---|
| DetailID | bigint IDENTITY PK | |
| BatchID | int NOT NULL | 索引 `IX_..._BatchID` |
| Identifier | nvarchar(50) NULL | 实付单标识（文件内） |
| Title | nvarchar(100) NULL | 实付内容 |
| Amount | money NULL | 实付金额 |
| DetailCount | int NOT NULL | 明细数 |
| DetailAmount | money NULL | 明细合计 |
| RealPayableID | int NULL | 成功时回填 |
| IsSuccess | bit NOT NULL | |
| Message | nvarchar(1000) NULL | 失败原因，超长截断 |

计数从明细派生，不信任调用方汇总；明细按 1000 行分块 `SaveChanges`，每块后 `ChangeTracker.Clear()`。

### 5.2 权限模块

脚本中新增 `Sys_Module`：

| 字段 | 值 |
|---|---|
| ModuleID | `004004004` |
| ModuleName | 导入日志 |
| ParentModuleID | `004004` |
| NavigateUri | 空 |
| isPublic | 0 |
| isListMenu | 0 |
| Sort | 4 |

`Sys_RoleModule` 默认授予角色 3（系统管理员）、34（会计）、35（出纳），`CanLook = 1`。
脚本用 `IF NOT EXISTS` 保证幂等。`004004001~003` 已被应付/实付/已付占用，`004004004` 当前空闲。

权限判定（纯函数便于直测）：

```csharp
public static bool CanUse(bool isLoggedIn, bool isSuperUser, bool hasPermission)
    => !isLoggedIn || isSuperUser || hasPermission;

public static bool CanUse(SageLightDbContext db)
    => CanUse(Session.IsLoggedIn, ProjectFilePermission.IsSuperUser(db),
              Session.HasPermission(ModuleCode)); // ModuleCode = "004004004"
```

### 5.3 日志窗口

`RealPayableImportLogWindow`，结构对齐 `RealCollectionImportLogWindow`：

- 上方批次列表：批次、时间、操作人、文件、总数、成功、失败。
- 下方选中批次明细：标识、实付内容、金额、明细数、明细合计、实付单 ID、结果、失败原因。
- 按钮：刷新、导出当前批次、关闭。
- 双模式：
  - **历史模式**：`new RealPayableImportLogWindow(int? initialBatchId)`，从数据库加载；
    指定批次不存在时回落到第一条。
  - **本次兜底模式**：`new RealPayableImportLogWindow(RealPayableImportResult result, string fileName)`，
    日志落库失败时用内存结果构造一条 `BatchID = 0` 的展示批次，刷新禁用，导出仍可用。
- 直测钩子：`BatchItemsForTest`、`DetailItemsForTest`、`SelectedBatchForTest`。

### 5.4 导出

- 历史批次：`ExportBatch(batchId, path)`，一个 sheet「导入日志」，列为
  `标识、实付内容、金额、明细数、明细合计、实付单ID、结果、失败原因`。
- 兜底模式：`ExportResult(result, fileName, path)`，列相同。
- 默认文件名：`实付导入日志_{BatchID}_{yyyyMMddHHmm}.xlsx`。
- 表头加粗、冻结首行、金额 `N2`、按前 200 行估宽。

### 5.5 记录时机与失败语义

1. `Commit` 得到实际结果。
2. `SaveBatch(result, fileName, userId, userName)` 一个事务写批次头 + 明细，返回 `BatchID`。
3. 日志失败 → **不回滚实付数据**；页面提示
   「实付已写入 N 单（成功 X / 失败 Y），但导入日志保存失败：...」，
   然后打开兜底模式日志窗口，允许导出本次结果。

## 6. UI 与交互

### 6.1 工具栏

顺序：`新增 | 编辑 | 删除 | 刷新 | 导出 | 导入 | 导入模板 | 导入日志 | 搜索面板`。

| 按钮 | 图标 | 权限 |
|---|---|---|
| 导入 | `upload.png` | `Session.CanCreate(Session.CurrentModuleId)`；无权限提示，与「新增」一致 |
| 导入模板 | `download.png` | 页面可访问即可，不额外校验 |
| 导入日志 | `download.png` | `RealPayableImportLogService.CanUse(db)`；无权限时隐藏 |

未登录（`Session.CurrentUser == null`，设计期/直测）时日志权限放行，沿用本仓惯例。

### 6.2 导入流程

1. `OpenFileDialog` 选择 `.xlsx`。
2. `ParseAndValidate(path)`。**文件格式错误**（缺 sheet/列、空表）→ `MessageBox`，不进入预览。
3. `RealPayableImportPreviewWindow`：
   - 列：标识、状态、实付内容、实付金额、明细数、明细合计、原因。
   - 顶部展示 `FileErrors`（如「实付信息 第 5 行：实付单标识为空」），不参与分组。
   - 汇总：`共 N 单，可导入 M 单，失败 K 单`。
   - `确认导入` 仅在 `M > 0` 时可用；`取消` 关闭。
4. 确认后在 `ProgressDialog` 中后台执行 `Commit`。
5. 写日志（成功或兜底），`ReloadData()`，打开日志窗口并选中本批次。
6. 刷新失败但数据已写入时，如实提示「已导入，刷新列表失败」。

### 6.3 弹出窗口所有者

弹出预览/日志窗口时不要使用 `Application.MainWindow`。复用
`ProgressDialog.PickOwnerWindow(Application.Current.Windows...)` 从当前可见窗口中选择 Owner，
避免登录窗口已关闭时抛「之前未显示的 Window」。

## 7. 代码组织

### 7.1 共享底层

新增 `QQCPA/Helpers/ExcelImportHelper.cs`（静态类），承载与业务无关的 Excel 能力：

```csharp
public static ExcelWorksheet GetSheet(ExcelPackage pkg, string name);
public static string Normalize(string? text);
public static int FindColumn(ExcelWorksheet sheet, string header);
public static int RequireColumn(ExcelWorksheet sheet, string header);
public static bool IsRowEmpty(ExcelWorksheet sheet, int row);
public static bool IsBlank(ExcelRange cell);
public static bool TryReadDecimal(ExcelRange cell, out decimal value);
public static bool TryReadDate(ExcelRange cell, out DateTime value);
public static bool TryReadInt(ExcelRange cell, out int value);
public static bool TryReadByte(ExcelRange cell, out byte value);
public static void WriteHeaders(ExcelWorksheet sheet, string[] headers);
public static void StyleExampleRow(ExcelWorksheet sheet, int row, int columns);
public static string Truncate(string? value, int max);
```

`RealCollectionImportService` 改为调用该助手，删除自身重复实现；解析/校验/提交逻辑不变，
由现有 `RealCollectionImportTests` 等回归覆盖。`RealPayableImportService` 复用同一助手。

### 7.2 新增文件

| 文件 | 职责 |
|---|---|
| `QQCPA/Helpers/ExcelImportHelper.cs` | Excel 列定位、单元格解析、表头/示例行样式 |
| `QQCPA/Services/RealPayableImportService.cs` | 解析、分组、校验、提交、模板生成；无 UI 依赖 |
| `QQCPA/Services/RealPayableImportLogService.cs` | 批次保存、查询、导出、权限判定 |
| `QQCPA/Models/SysRealPayableImportBatch.cs` | EF 实体 |
| `QQCPA/Models/SysRealPayableImportBatchDetail.cs` | EF 实体 |
| `QQCPA/Data/SageLightDbContext.cs` | 增加两个 `DbSet` |
| `QQCPA/Services/RealPayableSplitService.cs` | `ValidateProjectPayable` 增加可选 `db`/`pendingByProject` 参数 |
| `QQCPA/Views/FinanceManagement/RealPayableImportPreviewWindow.xaml(.cs)` | 预览 |
| `QQCPA/Views/FinanceManagement/RealPayableImportLogWindow.xaml(.cs)` | 历史批次 + 本次结果 + 导出 |
| `QQCPA/Views/FinanceManagement/PayableListPage.xaml(.cs)` | 三个按钮与流程编排 |
| `database/real-payable-import-log.sql` | 表、索引、权限模块、默认授权 |
| `QQCPA.UITests/RealPayableImport*.cs` | 服务直测 + 日志/窗口/页面/表结构直测 |

### 7.3 对外接口

```csharp
// RealPayableImportService
public sealed record RealPayableImportProgress(int Done, int Total, string Current = "");
public static RealPayableImportPreview ParseAndValidate(string path, SageLightDbContext? db = null);
public static RealPayableImportResult Commit(RealPayableImportPreview preview, int userId,
    IProgress<RealPayableImportProgress>? progress = null);
public static void CreateTemplate(string path, SageLightDbContext? db = null);

// RealPayableImportLogService
public const string ModuleCode = "004004004";
public static int SaveBatch(RealPayableImportResult result, string fileName,
    int? userId, string userName);
public static List<SysRealPayableImportBatch> LoadBatches();
public static List<SysRealPayableImportBatchDetail> LoadDetails(int batchId);
public static void ExportBatch(int batchId, string path);
public static void ExportResult(RealPayableImportResult result, string fileName, string path);
public static bool CanUse(bool isLoggedIn, bool isSuperUser, bool hasPermission);
public static bool CanUse(SageLightDbContext db);
```

数据模型与实收导入同构，字段改为实付语义：

```csharp
public sealed class RealPayableImportPreview
{
    public List<RealPayableImportGroup> Groups { get; init; } = new();
    public List<string> FileErrors { get; init; } = new();
    public int ImportableCount => Groups.Count(g => g.CanImport);
}

public sealed class RealPayableImportGroup
{
    public int SourceRowNo { get; init; }
    public string Identifier { get; init; } = "";
    public string Title { get; init; } = "";
    public decimal? Amount { get; init; }
    public DateTime? PayableDate { get; init; }
    public short? RealPayableWay { get; init; }
    public byte? InstitutionId { get; init; }
    public int? AccountId { get; init; }
    public string SerialNumber { get; init; } = "";
    public string PayableTarget { get; init; } = "";
    public string Description { get; init; } = "";
    public int DetailCount { get; init; }
    public decimal DetailAmount { get; init; }
    public List<RealPayableImportDetail> Details { get; init; } = new();
    public bool CanImport { get; set; }
    public string Message { get; set; } = "";
}

public sealed class RealPayableImportDetail
{
    public int SourceRowNo { get; init; }
    public int ProjectId { get; init; }
    public decimal Amount { get; init; }
    public short? HasPayableType { get; init; }
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
}

public sealed class RealPayableImportResult
{
    public List<RealPayableImportResultRow> Rows { get; init; } = new();
    public int Total => Rows.Count;
    public int Success => Rows.Count(r => r.IsSuccess);
    public int Fail => Total - Success;
}

public sealed class RealPayableImportResultRow
{
    public string Identifier { get; init; } = "";
    public string Title { get; init; } = "";
    public decimal? Amount { get; init; }
    public int DetailCount { get; init; }
    public decimal DetailAmount { get; init; }
    public int? RealPayableId { get; init; }
    public bool IsSuccess { get; init; }
    public string Message { get; init; } = "";
}
```

页面直测缝与实收一致：

```csharp
public RealPayableImportResult ImportFileForTest(string path);
public BarButtonItem ImportButtonForTest { get; }
public BarButtonItem ImportTemplateButtonForTest { get; }
public BarButtonItem ImportLogButtonForTest { get; }
```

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

### 9.1 共享助手与回归

1. `ExcelImportHelper` 的金额/日期/ID/空行解析用例。
2. 现有实收导入 25+ 用例全部通过（证明抽助手无行为变更）。

### 9.2 模板与解析

3. 模板包含 5 个 sheet、正确表头、示例行、参考数据（含付款方式/类型）。
4. 正常文件：两组均可导入，明细数/合计正确。
5. 缺 sheet / 缺必需列 / 空表 → `InvalidDataException`。
6. 标识重复 → 相关组失败。
7. 孤儿明细 → 生成失败组。
8. 空行跳过；金额/日期/ID 非法 → 组失败。
9. 项目不存在 / 项目无合同 → 组失败。
10. 机构/账户/付款方式/付款类型 ID 不存在 → 组失败。
11. 合计 ≠ 实付金额 → 组失败。
12. 项目应付超限 / 项目无应付信息 → 组失败。
13. **同文件两组占用同一项目、累计超限 → 后一组失败**。

### 9.3 提交

14. 成功组写入主表 + 明细，金额/合同/项目/付款日期/付款方式/付款类型正确，`FKxxx` 编号生成。
15. 部分成功：好组写入、坏组跳过，计数正确。
16. 单组失败回滚后无脏主表（提交前复校验失效场景，`finally` 恢复）。
17. 提交前复校验生效：预览后可导入的组，在库中数据变化后提交失败。
18. 进度按可导入组报告。

### 9.4 日志

19. `SaveBatch` 批次头计数与明细一致。
20. `LoadBatches` / `LoadDetails` 返回正确顺序与内容。
21. `ExportBatch` Excel 行数/列内容匹配。
22. `CanUse` 纯函数四种组合。
23. 日志窗口历史模式与兜底模式均可构造并显示行。

### 9.5 页面与表结构

24. 工具栏存在「导入」「导入模板」「导入日志」。
25. 无新增权限时「导入」提示拒绝；无日志权限时「导入日志」隐藏。
26. `PayableListPage.ImportFileForTest` 写入主表与明细。
27. 新表与 `004004004` 权限种子存在，角色 3/34/35 授权。

测试数据统一 `UITEST_实付导入_` 前缀，`finally` 中删除本次创建的
`Fina_RealPayable`、`Fina_HasPayable`、批次头/明细；如修改了测试项目的应付数据，必须恢复。

## 10. 不在本次范围

- 更新已有实付单 / upsert。
- 重复导入检测（同一文件重复导入会生成重复数据）。
- 附件、共享设置、工作流。
- 导入时按名称/编号兜底匹配。
- 模板下拉数据校验（参考 sheet 足够）。
- 导入日志的删除/清理（永久保留）。
- 已付记录的独立导入（本次只通过实付单下的明细导入）。
- 把预览/日志窗口做成通用组件（本次仅共享底层 Excel 助手）。
