# 实付批量导入实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在 `PayableListPage` 提供「导入 / 导入模板 / 导入日志」，批量写入实付主表与已付明细。

**Architecture:** 先抽出与业务无关的 `ExcelImportHelper` 供实收/实付共用，再按实收导入的既有模式实现独立的实付解析/校验/提交服务、日志服务、预览与日志窗口，最后接线到页面工具栏。校验与手工录入完全一致，提交按实付单独立事务。

**Tech Stack:** .NET 9 WPF、DevExpress 26.1.4、EF Core、EPPlus、xUnit。

**Spec:** `docs/superpowers/specs/2026-11-15-real-payable-import-design.md`

## Global Constraints

- DevExpress 包保持 `26.1.4`，不得升级或改为浮动版本。
- `QQCPA.FileServer.exe` 运行时不要构建 `QQCPA.sln`；统一构建 `QQCPA.UITests/QQCPA.UITests.csproj`。
- 跑后端测试前不得有 `QQCPA.exe` 在运行。
- `database/*.sql` 必须保存为 **UTF-8 BOM**，用 `sqlcmd -i` 执行；连接 `Server=localhost;Database=sagelightdb;User Id=sa;Password=1qaz!QAZ`。
- 导入只接受 `.xlsx`；只新增，不更新；按实付单容错，单组失败不影响其他组。
- 日志权限模块固定 `004004004`，默认授予角色 3/34/35 的 `CanLook=1`。
- 测试数据统一 `UITEST_实付导入_` 前缀，`finally` 中清理本次创建的实付、已付与批次记录。
- 不修改手工录入路径的现有行为；`RealPayableSplitService` 新增参数必须是可选的。

## Review Focus

1. **Excel 日期单元格是 OADate 数字（未设日期格式）**：应解析为日期而不是报「格式不正确」→ Task 1 `TryReadDate_OADateSerial`。
2. **金额文本带 `￥` / `¥` / 千分位**：应正确转为 decimal 而不是整组失败 → Task 1 `TryReadDecimal_TextWithCurrencyAndThousands`。
3. **同一文件多个实付单占用同一项目**：预览阶段必须累计占用，后一组超余额要失败 → Task 6 `Parse_SameFileCumulativeAllocation_SecondGroupFails`。
4. **重复标识 / 孤儿明细**：应形成失败组并展示行号，且不写任何库 → Task 6 `Parse_DuplicateIdentifier_FailsGroup`、`Parse_OrphanDetail_FailsGroup`。
5. **提交中途数据库写入失败**：必须回滚，不能留下无明细的实付主表 → Task 7 `Commit_MidWriteFailure_RollsBackWithoutOrphanMaster`。

---

### Task 1: 抽取 `ExcelImportHelper` 并回归实收导入

**Files:**
- Create: `QQCPA/Helpers/ExcelImportHelper.cs`
- Modify: `QQCPA/Services/RealCollectionImportService.cs`（删除重复的私有 Excel 助手，改为调用新类）
- Test: `QQCPA.UITests/ExcelImportHelperTests.cs`

**Interfaces:**
- Consumes: 无。
- Produces:
```csharp
public static class ExcelImportHelper
{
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
}
```

- [ ] **Step 1: 写失败的助手测试**

创建 `QQCPA.UITests/ExcelImportHelperTests.cs`，覆盖：金额文本 `"￥1,234.56"` → `1234.56`；OADate 序列号 → 对应日期；缺列抛 `InvalidDataException` 且消息含「缺少必需列」；空行判定；`byte` 越界返回 false。

```csharp
[Fact(DisplayName = "TC-EXCEL-HELPER-01 金额文本带货币符号与千分位")]
public void TryReadDecimal_TextWithCurrencyAndThousands()
{
    using var pkg = new ExcelPackage();
    var sheet = pkg.Workbook.Worksheets.Add("s");
    sheet.Cells[1, 1].Value = "￥1,234.56";
    Assert.True(ExcelImportHelper.TryReadDecimal(sheet.Cells[1, 1], out var value));
    Assert.Equal(1234.56m, value);
}

[Fact(DisplayName = "TC-EXCEL-HELPER-02 未设格式的日期按 OADate 解析")]
public void TryReadDate_OADateSerial()
{
    using var pkg = new ExcelPackage();
    var sheet = pkg.Workbook.Worksheets.Add("s");
    var expected = new DateTime(2026, 11, 15);
    sheet.Cells[1, 1].Value = expected.ToOADate();
    Assert.True(ExcelImportHelper.TryReadDate(sheet.Cells[1, 1], out var value));
    Assert.Equal(expected, value);
}

[Fact(DisplayName = "TC-EXCEL-HELPER-03 缺少必需列抛格式错误")]
public void RequireColumn_Missing_Throws()
{
    using var pkg = new ExcelPackage();
    var sheet = pkg.Workbook.Worksheets.Add("实付信息");
    sheet.Cells[1, 1].Value = "实付内容";
    var ex = Assert.Throws<InvalidDataException>(() =>
        ExcelImportHelper.RequireColumn(sheet, "实付金额"));
    Assert.Contains("缺少必需列", ex.Message);
    Assert.Contains("实付金额", ex.Message);
}

[Fact(DisplayName = "TC-EXCEL-HELPER-04 空行与 byte 越界")]
public void IsRowEmpty_And_TryReadByte()
{
    using var pkg = new ExcelPackage();
    var sheet = pkg.Workbook.Worksheets.Add("s");
    sheet.Cells[2, 1].Value = " ";
    Assert.True(ExcelImportHelper.IsRowEmpty(sheet, 2));

    sheet.Cells[1, 1].Value = 300;
    Assert.False(ExcelImportHelper.TryReadByte(sheet.Cells[1, 1], out _));
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ExcelImportHelperTests"`
Expected: 编译失败，`ExcelImportHelper` 不存在。

- [ ] **Step 3: 实现 `ExcelImportHelper`**

从 `RealCollectionImportService` 原样迁移以下实现，保持消息与行为不变：`GetSheet`、`Normalize`、`FindColumn`、`RequireColumn`、`IsRowEmpty`、`IsBlank`、`TryReadDecimal`（含 `RoundMoney` 私有助手）、`TryReadDate`、`TryReadInt`、`TryReadByte`、`WriteHeaders`、`StyleExampleRow`、`Truncate`。

- [ ] **Step 4: 运行助手测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ExcelImportHelperTests"`
Expected: 4 passed。

- [ ] **Step 5: 让 `RealCollectionImportService` 改用助手**

删除 `RealCollectionImportService` 中与上面同名的私有方法，所有调用改为 `ExcelImportHelper.Xxx(...)`。注意保留 `ExcelPackage`/`ExcelWorksheet`/`ExcelRange` 的 `using OfficeOpenXml;`（模板生成仍需 EPPlus 类型）。

- [ ] **Step 6: 运行实收导入回归**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImport"`
Expected: 现有全部实收导入测试通过，无行为变更。

- [ ] **Step 7: 提交**

```bash
git add QQCPA/Helpers/ExcelImportHelper.cs QQCPA/Services/RealCollectionImportService.cs QQCPA.UITests/ExcelImportHelperTests.cs
git commit -m "refactor(finance): 抽取 ExcelImportHelper 供实收/实付导入共用"
```

---

### Task 2: 实付导入测试数据与项目应付累计校验

**Files:**
- Create: `QQCPA.UITests/RealPayableImportTestData.cs`
- Modify: `QQCPA/Services/RealPayableSplitService.cs`（`ValidateProjectPayable` 增加可选参数）
- Test: `QQCPA.UITests/RealPayableImportTests.cs`（本任务只放第一个用例）

**Interfaces:**
- Consumes: `RealPayableSplitService.GetProjectPayableInfo(db, projectId, realPayableId)`（已有）、`SageLightDbContext`。
- Produces:
```csharp
public static string? ValidateProjectPayable(
    IEnumerable<SplitEntry> entries,
    int realPayableId,
    SageLightDbContext? db = null,
    IReadOnlyDictionary<int, decimal>? pendingByProject = null);

internal sealed record ProjectFixture(
    int ProjectId, int ContractId, decimal Remaining,
    string Name, string ProjectNumber);

internal static class RealPayableImportTestData
{
    public static List<ProjectFixture> PickProjects(int count, decimal minRemaining = 10m);
    public static int PickProjectWithoutContract();
    public static (byte InstitutionId, int AccountId) PickInstitutionAndAccount();
    public static (short? PayWayId, short PayTypeId) PickDictionaries();
    public static string WriteWorkbook(Action<ExcelPackage> fill);
    public static ExcelWorksheet AddSheet(ExcelPackage pkg, string name, params string[] headers);
    public static void AddRow(ExcelWorksheet sheet, int row, params object?[] values);
    public static void CleanupByTitlePrefix(string prefix);
    public static T RunOnSta<T>(Func<T> action);
}
```

- [ ] **Step 1: 写项目应付累计校验失败用例**

在 `QQCPA.UITests/RealPayableImportTests.cs` 写：

```csharp
[Fact(DisplayName = "TC-RP-IMP-02 同文件已保留金额会扣减应付余额")]
public void ValidateProjectPayable_WithPendingAllocation_BlocksOverAllocation()
{
    var project = RealPayableImportTestData.PickProjects(1)[0];
    using var db = new SageLightDbContext();
    var pending = new Dictionary<int, decimal> { [project.ProjectId] = project.Remaining / 2m };

    var error = RealPayableSplitService.ValidateProjectPayable(
        new[] { new RealPayableSplitService.SplitEntry(
            project.ContractId, project.ProjectId, project.Remaining) },
        realPayableId: 0,
        db: db,
        pendingByProject: pending);

    Assert.NotNull(error);
    Assert.Contains("超过项目应付余额", error);
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealPayableImportTests"`
Expected: 编译失败（新参数/测试数据类不存在）。

- [ ] **Step 3: 创建 `RealPayableImportTestData`**

按 `RealCollectionImportTestData` 的结构实现。`PickProjects` 的查询口径：

```csharp
var candidates = (from p in db.ProjBaseInfos
                  where p.ContractId > 0
                  join cp in db.ContractPayables on p.ProjectId equals cp.ProjectId!.Value
                  group cp by new { p.ProjectId, p.ContractId, p.Name, p.ProjectNumber } into g
                  select new
                  {
                      g.Key.ProjectId, g.Key.ContractId, g.Key.Name,
                      g.Key.ProjectNumber, Payable = g.Sum(x => x.Amount ?? 0)
                  })
    .Where(x => x.Payable > 0)
    .OrderByDescending(x => x.Payable)
    .Take(500)
    .ToList();
```

逐个用 `db.FinaHasPayables.Where(h => h.ProjectId == c.ProjectId).Sum(h => h.Amount ?? 0)` 计算 `Remaining = Payable - Paid`，只保留 `Remaining >= minRemaining` 的项目。`PickDictionaries` 取 `SysDictionary` 中 `Fina_RealPayable/RealPayableWay` 与 `Fina_HasPayableType/HasPayableType` 各第一条。`CleanupByTitlePrefix` 先按前缀找 `FinaRealPayable` 的 ID，再删对应 `FinaHasPayable`，最后删主表。

- [ ] **Step 4: 扩展 `ValidateProjectPayable`**

签名改为可选参数；内部采用 owned-db 模式（`db == null` 时新建并在 `finally` 释放）。每个项目：

```csharp
var pending = pendingByProject?.GetValueOrDefault(projectId) ?? 0m;
var (payable, remaining) = GetProjectPayableInfo(db, projectId, realPayableId);
remaining -= pending;
```

其余判断文案保持原样。手工录入的两个调用点不传新参数。

- [ ] **Step 5: 运行新用例与既有拆分/编号回归**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealPayableImportTests|FullyQualifiedName~RealPayableSplitE2ETests|FullyQualifiedName~FinanceNumberAndPeriodTests|FullyQualifiedName~ContractFinanceServiceTests"`
Expected: 全部通过。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Services/RealPayableSplitService.cs QQCPA.UITests/RealPayableImportTestData.cs QQCPA.UITests/RealPayableImportTests.cs
git commit -m "feat(finance): 实付项目应付校验支持同文件累计占用"
```

---

### Task 3: 导入日志表、权限模块与 EF 实体

**Files:**
- Create: `database/real-payable-import-log.sql`
- Create: `QQCPA/Models/SysRealPayableImportBatch.cs`
- Create: `QQCPA/Models/SysRealPayableImportBatchDetail.cs`
- Modify: `QQCPA/Data/SageLightDbContext.cs:123-125`（在实收日志 DbSet 之后追加两个）
- Test: `QQCPA.UITests/RealPayableImportSchemaTests.cs`

**Interfaces:**
- Consumes: 无。
- Produces:
```csharp
public partial class SysRealPayableImportBatch
{
    public int BatchId { get; set; }
    public DateTime CreateTime { get; set; }
    public int? UserId { get; set; }
    public string UserName { get; set; }
    public string FileName { get; set; }
    public int TotalCount { get; set; }
    public int SuccessCount { get; set; }
    public int FailCount { get; set; }
}

public partial class SysRealPayableImportBatchDetail
{
    public long DetailId { get; set; }
    public int BatchId { get; set; }
    public string Identifier { get; set; }
    public string Title { get; set; }
    public decimal? Amount { get; set; }
    public int DetailCount { get; set; }
    public decimal? DetailAmount { get; set; }
    public int? RealPayableId { get; set; }
    public bool IsSuccess { get; set; }
    public string Message { get; set; }
    public string ResultText { get; } // [NotMapped]，成功/失败
}

public DbSet<SysRealPayableImportBatch> SysRealPayableImportBatches { get; set; }
public DbSet<SysRealPayableImportBatchDetail> SysRealPayableImportBatchDetails { get; set; }
```

- [ ] **Step 1: 写失败的表结构测试**

```csharp
[Fact(DisplayName = "TC-RP-IMP-SCHEMA-01 导入日志表与权限模块存在")]
public void TablesAndPermissionSeed_Exist()
{
    using var db = new SageLightDbContext();
    _ = db.SysRealPayableImportBatches.Select(b => b.BatchId).Take(1).ToList();
    _ = db.SysRealPayableImportBatchDetails.Select(d => d.DetailId).Take(1).ToList();

    var module = db.SysModules.Find("004004004");
    Assert.NotNull(module);
    Assert.Equal("导入日志", module!.ModuleName);
    Assert.Equal("004004", module.ParentModuleId);

    var roleIds = db.SysRoleModules
        .Where(rm => rm.ModuleId == "004004004" && rm.CanLook == true)
        .Select(rm => rm.RoleId).OrderBy(x => x).ToArray();
    Assert.Contains((short)3, roleIds);
    Assert.Contains((short)34, roleIds);
    Assert.Contains((short)35, roleIds);
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealPayableImportSchemaTests"`
Expected: 编译失败（DbSet 不存在）。

- [ ] **Step 3: 写 SQL 脚本并加 BOM**

`database/real-payable-import-log.sql` 内容按设计 §5.1/§5.2：两张表、`IX_Sys_RealPayableImportBatchDetail_BatchID`、模块 `004004004`、角色 3/34/35 授权，全部 `IF NOT EXISTS` 幂等。写完后确保带 BOM：

```bash
powershell -NoProfile -Command "$p='database\real-payable-import-log.sql'; $t=[IO.File]::ReadAllText($p,[Text.Encoding]::UTF8); [IO.File]::WriteAllText($p,$t,[Text.UTF8Encoding]::new($true))"
```

- [ ] **Step 4: 执行脚本并验证**

Run: `sqlcmd -S localhost -U sa -P '1qaz!QAZ' -d sagelightdb -i database/real-payable-import-log.sql`
Expected: 无错误。

Run: `sqlcmd -S localhost -U sa -P '1qaz!QAZ' -d sagelightdb -Q "SET NOCOUNT ON; SELECT COUNT(*) FROM Sys_Module WHERE ModuleID='004004004'; SELECT COUNT(*) FROM Sys_RoleModule WHERE ModuleID='004004004' AND CanLook=1;"`
Expected: 1 和 3。

- [ ] **Step 5: 创建实体并注册 DbSet**

实体按 `SysRealCollectionImportBatch(Detail)` 镜像，表名、列名与 SQL 完全一致；`RealPayableId` 映射列 `RealPayableID`；`ResultText` 用 `[NotMapped]`。在 `SageLightDbContext` 实收日志 DbSet 之后插入两个新 DbSet。

- [ ] **Step 6: 运行表结构测试**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealPayableImportSchemaTests"`
Expected: PASS。

- [ ] **Step 7: 提交**

```bash
git add database/real-payable-import-log.sql QQCPA/Models/SysRealPayableImportBatch.cs QQCPA/Models/SysRealPayableImportBatchDetail.cs QQCPA/Data/SageLightDbContext.cs QQCPA.UITests/RealPayableImportSchemaTests.cs
git commit -m "feat(finance): 实付导入日志表与 004004004 权限模块"
```

---

### Task 4: 实付导入日志服务

**Files:**
- Create: `QQCPA/Services/RealPayableImportLogService.cs`
- Create/Modify: `QQCPA/Services/RealPayableImportService.cs`（本任务只放结果模型，Task 5 追加其余模型与服务）
- Test: `QQCPA.UITests/RealPayableImportLogTests.cs`

**Interfaces:**
- Consumes: Task 3 的两个实体与 DbSet；`ProjectFilePermission.IsSuperUser(db)`、`Session.IsLoggedIn`、`Session.HasPermission`。
- Produces:
```csharp
// 本任务先在 RealPayableImportService.cs 中定义结果模型，供日志服务与 Task 5-7 共用。
public sealed record RealPayableImportProgress(int Done, int Total, string Current = "");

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

public static class RealPayableImportLogService
{
    public const string ModuleCode = "004004004";
    public static bool CanUse(bool isLoggedIn, bool isSuperUser, bool hasPermission);
    public static bool CanUse(SageLightDbContext db);
    public static int SaveBatch(RealPayableImportResult result, string fileName, int? userId, string userName);
    public static List<SysRealPayableImportBatch> LoadBatches();
    public static List<SysRealPayableImportBatchDetail> LoadDetails(int batchId);
    public static void ExportBatch(int batchId, string path);
    public static void ExportResult(RealPayableImportResult result, string fileName, string path);
}
```

- [ ] **Step 1: 写日志服务失败测试**

镜像 `RealCollectionImportLogTests`，用例：
- `SaveBatch_PersistsHeaderAndDetails`：两条结果（一成功一失败），断言计数、操作人、文件名、`RealPayableId`、`ResultText`。
- `ExportBatch_WritesExcel`：断言 sheet 名「导入日志」、列 1/2/7/8 内容。
- `CanUse_PureRules`：四种组合。

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealPayableImportLogTests"`
Expected: 编译失败。

- [ ] **Step 3: 实现服务**

在 `RealPayableImportService.cs` 先写入上面的 `RealPayableImportProgress`、`RealPayableImportResult`、`RealPayableImportResultRow` 三个模型（Task 5 只追加预览/分组模型与模板逻辑，不重复定义）。

`SaveBatch` 一个事务写头 + 按 1000 行分块写明细，每块后 `ChangeTracker.Clear()`；`LoadBatches` 按 `BatchId DESC`；`LoadDetails` 按 `DetailId`；导出列：`标识、实付内容、金额、明细数、明细合计、实付单ID、结果、失败原因`，表头加粗、冻结首行、金额 `N2`、前 200 行估宽；`ExportBatch` 从数据库取，`ExportResult` 从内存取，文件名注释写进 `A1` 批注。

- [ ] **Step 4: 运行日志测试**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealPayableImportLogTests"`
Expected: 3 passed。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/RealPayableImportLogService.cs QQCPA/Services/RealPayableImportService.cs QQCPA.UITests/RealPayableImportLogTests.cs
git commit -m "feat(finance): 实付导入日志服务"
```

---

### Task 5: 导入服务数据模型与模板生成

**Files:**
- Modify: `QQCPA/Services/RealPayableImportService.cs`（Task 4 已创建，本任务追加预览模型与模板逻辑）
- Test: `QQCPA.UITests/RealPayableImportTests.cs`（追加模板用例）

**Interfaces:**
- Consumes: `ExcelImportHelper`、`SageLightDbContext`、Task 4 已定义的结果模型。
- Produces:
```csharp
public sealed class RealPayableImportPreview
{
    public List<RealPayableImportGroup> Groups { get; init; } = new();
    public List<string> FileErrors { get; init; } = new();
    public int ImportableCount => Groups.Count(g => g.CanImport);
}

public sealed class RealPayableImportGroup { /* 按设计 §7.3 字段 */ }
public sealed class RealPayableImportDetail { /* 按设计 §7.3 字段 */ }

public static class RealPayableImportService
{
    public const string RealSheetName = "实付信息";
    public const string DetailSheetName = "已付信息";
    public const string ProjectSheetName = "项目参考";
    public const string AccountSheetName = "机构账户参考";
    public const string DictionarySheetName = "付款方式类型参考";
    public static void CreateTemplate(string path, SageLightDbContext? db = null);
}
```

（`RealPayableImportProgress/Result/ResultRow` 已在 Task 4 定义，本任务只追加 `Preview/Group/Detail` 与模板逻辑。）

- [ ] **Step 1: 写模板失败测试**

```csharp
[Fact(DisplayName = "TC-RP-IMP-03 模板包含五个 sheet 与表头")]
public void CreateTemplate_WritesFiveSheetsWithHeaders()
{
    var path = Path.Combine(Path.GetTempPath(), $"rp-template-{Guid.NewGuid():N}.xlsx");
    try
    {
        RealPayableImportService.CreateTemplate(path);
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        using var pkg = new ExcelPackage(new FileInfo(path));
        Assert.Equal(
            new[] { "实付信息", "已付信息", "项目参考", "机构账户参考", "付款方式类型参考" },
            pkg.Workbook.Worksheets.Select(s => s.Name).ToArray());

        var master = pkg.Workbook.Worksheets["实付信息"];
        Assert.Equal("实付单标识", master.Cells[1, 1].Text);
        Assert.Equal("实付金额", master.Cells[1, 3].Text);
        Assert.Contains("A001", master.Cells[2, 1].Text);

        var detail = pkg.Workbook.Worksheets["已付信息"];
        Assert.Equal("项目ID（勿修改）", detail.Cells[1, 2].Text);
        Assert.Equal("付款类型ID", detail.Cells[1, 4].Text);

        Assert.True(pkg.Workbook.Worksheets["项目参考"].Dimension.End.Row >= 1);
        Assert.True(pkg.Workbook.Worksheets["机构账户参考"].Dimension.End.Row >= 1);
        Assert.True(pkg.Workbook.Worksheets["付款方式类型参考"].Dimension.End.Row >= 1);
    }
    finally { File.Delete(path); }
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealPayableImportTests"`
Expected: 编译失败（服务不存在）。

- [ ] **Step 3: 实现数据模型与模板**

按设计 §2、§7.3 定义全部 record/class。`CreateTemplate`：
- 主表表头：`实付单标识、实付内容、实付金额、付款日期、付款方式ID、付款机构ID、付款账户ID、流水号、收款对象、说明`；示例行 `示例-A001 / 示例实付款项 / 10000 / DateTime.Today / 空 / 空 / 空 / 空 / 示例收款对象 / 示例，导入前请替换或删除`。
- 明细表头（按设计 §2.2）：`实付单标识、项目ID（勿修改）、金额、付款类型ID、已付内容、说明、项目编号、项目名称、合同名称`；示例行 `示例-A001 / 999999 / 10000 / 空 / 空 / 示例，导入前请替换或删除 / 示例-项目编号 / 示例-项目名称 / 示例-合同名称`。
- 表头批注说明必填/ID 口径；示例行灰色斜体；冻结首行；估宽。
- `项目参考`、`机构账户参考` 与实收模板相同；`付款方式类型参考` 列为 `类别、ID、名称`，先列 `付款方式` 再列 `付款类型`。

- [ ] **Step 4: 运行模板测试**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~CreateTemplate_WritesFiveSheetsWithHeaders"`
Expected: PASS。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/RealPayableImportService.cs QQCPA.UITests/RealPayableImportTests.cs
git commit -m "feat(finance): 实付导入数据模型与模板生成"
```

---

### Task 6: 解析、分组与校验

**Files:**
- Modify: `QQCPA/Services/RealPayableImportService.cs`
- Test: `QQCPA.UITests/RealPayableImportTests.cs`

**Interfaces:**
- Consumes: Task 2 的 `ValidateProjectPayable`；`RealPayableSplitService.ValidateEntries`；`ExcelImportHelper`。
- Produces:
```csharp
public static RealPayableImportPreview ParseAndValidate(string path, SageLightDbContext? db = null);
```

- [ ] **Step 1: 写解析/校验失败测试**

在 `RealPayableImportTests.cs` 追加以下用例（测试数据用 `RealPayableImportTestData`）：

| 编号 | 用例 | 关键断言 |
|---|---|---|
| TC-RP-IMP-04 | 正常文件解析为可导入分组 | `ImportableCount == 1`；组金额/明细数/项目ID 正确 |
| TC-RP-IMP-05 | 缺少工作表抛格式错误 | `InvalidDataException` |
| TC-RP-IMP-06 | 缺少必需列抛格式错误 | 消息含「实付金额」 |
| TC-RP-IMP-07 | 空行跳过、空标识记文件级问题 | `FileErrors` 含「第 4 行」 |
| TC-RP-IMP-26 | 明细 sheet 标识为空记文件级问题 | `FileErrors` 含「已付信息」和行号，不形成组 |
| TC-RP-IMP-08 | 标识重复整组失败 | 消息含「重复」 |
| TC-RP-IMP-09 | 孤儿明细形成失败组 | 消息含「不存在」 |
| TC-RP-IMP-10 | 金额/日期非法整组失败 | 消息含「实付金额」和「付款日期」 |
| TC-RP-IMP-11 | 主表无明细整组失败 | 消息含「未拆分」 |
| TC-RP-IMP-12 | 明细合计不等于实付金额整组失败 | 消息含「不等于实付金额」 |
| TC-RP-IMP-13 | 项目不存在整组失败 | 消息含「不存在」 |
| TC-RP-IMP-14 | 项目无合同整组失败 | 消息含「没有关联合同」 |
| TC-RP-IMP-15 | 项目无应付信息整组失败 | 消息含「暂无应付信息」 |
| TC-RP-IMP-16 | 项目应付超限整组失败 | 消息含「超过项目应付余额」 |
| TC-RP-IMP-17 | 同文件累计占用第二组失败 | 第一组可导入，第二组失败 |
| TC-RP-IMP-18 | 机构/账户/付款方式/付款类型不存在 | 消息分别含「付款机构ID」「付款账户ID」「付款方式ID」「付款类型ID」 |
| TC-RP-IMP-19 | 有效机构/账户/字典可通过 | 组字段与输入一致 |
| TC-RP-IMP-24 | 标识超过 50 字符整组失败 | 消息含「50」 |

写入辅助方法 `WriteValidWorkbook(project, identifier = "A001", amount = 10m, title = "UITEST_实付导入_测试")`，生成双 sheet 最小合法文件。

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealPayableImportTests"`
Expected: `ParseAndValidate` 不存在，编译失败。

- [ ] **Step 3: 实现解析与分组**

镜像 `RealCollectionImportService`：
- `GetSheet`/`RequireColumn` 用助手；按表头找列。
- `ReadMasters`：解析主表 10 列，长度/金额/日期/byte/int 校验；日期空取 `DateTime.Today`。
- `ReadDetails`：解析明细 9 列；`付款类型ID` 可空；`已付内容` 可空（空则提交时取项目名）。
- `BuildGroups`：主表按标识分组；空标识进 `FileErrors`；重复标识整组失败；无明细失败；孤儿明细生成失败组。
- `ValidateGroups`：按文件顺序维护 `reservedByProject`；通过 `ValidateGroup` 后累加各项目金额。
- `ValidateGroup`：主表金额 >0、至少有明细、明细合计 = 实付金额（`ValidateEntries`）、项目存在且 `ContractId > 0`、付款方式/类型字典存在、机构/账户存在、项目应付（`ValidateProjectPayable(..., pendingByProject)`）。错误用「；」拼接，单组失败不阻断其他组。

- [ ] **Step 4: 运行全部解析/校验用例**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealPayableImportTests"`
Expected: 除提交类用例（尚未写）外全部通过。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/RealPayableImportService.cs QQCPA.UITests/RealPayableImportTests.cs
git commit -m "feat(finance): 实付导入解析、分组与业务校验"
```

---

### Task 7: 提交与进度

**Files:**
- Modify: `QQCPA/Services/RealPayableImportService.cs`
- Test: `QQCPA.UITests/RealPayableImportTests.cs`

**Interfaces:**
- Consumes: `RealPayableSplitService.ApplyPendingDetails(db, realPayableId, pending, payableDate, userId)`；`FinanceNumberService`（由前者调用）。
- Produces:
```csharp
public static RealPayableImportResult Commit(
    RealPayableImportPreview preview, int userId,
    IProgress<RealPayableImportProgress>? progress = null);
```

- [ ] **Step 1: 写提交失败测试**

| 编号 | 用例 | 关键断言 |
|---|---|---|
| TC-RP-IMP-20 | 提交写入主表与明细并生成已付编号 | 主表标题/金额/日期/付款方式正确；明细项目/合同/金额/余额/类型正确；`HasPayableNumber` 以 `FK` 开头；`HasPayableDate == PayableTime` |
| TC-RP-IMP-21 | 部分成功只写入合法组 | `Rows.Count==2`、`Success==1`、`Fail==1`；坏组行 `IsSuccess==false` 且标题不存在 |
| TC-RP-IMP-22 | 提交前复校验失败不留下无明细主表 | 预览后占用项目余额；提交失败且主表不存在 |
| TC-RP-IMP-25 | 主表已写、明细写失败时整组回滚 | 合成 500 字符明细说明，第二次 `SaveChanges` 失败；结果失败且无主表、无明细 |
| TC-RP-IMP-28 | 主表写入即失败时回滚且不留下主表 | 合成超长标题组，第一次 `SaveChanges` 失败；结果失败且无主表 |
| TC-RP-IMP-23 | 提交进度按可导入组报告 | `Total==1`，最后一次 `Done==1` |

`BuildResult` 清理逻辑复用 `CleanupByTitlePrefix(ImportTitlePrefix)`。

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealPayableImportTests"`
Expected: `Commit` 不存在，编译失败。

- [ ] **Step 3: 实现 `Commit`/`CommitOne`**

镜像实收：
- 对每个 `preview.Groups` 产出一行结果：`CanImport == false` → `ToFailureRow`；可导入 → 报告进度并 `CommitOne`。
- `CommitOne`：`BeginTransaction` → `ValidateGroup` 复校验 → 插入 `FinaRealPayable`（字段见设计 §4.1，`CreateTime=DateTime.Now`、`CreateUserId=userId`、`RelationId=Guid.NewGuid().ToString()`）→ `SaveChanges` → 构造 `List<FinaHasPayable>`（`HasPayableId=0`，`ContractId` 由项目派生，`Title` 为空时取项目名并截断 100，`HasPayableType`、`Description` 来自明细）→ `ApplyPendingDetails` → `Commit`；异常回滚 + `ChangeTracker.Clear()`。
- 项目名/合同名从 `ProjBaseInfos` 一次查询取字典，避免 N+1。

- [ ] **Step 4: 运行提交用例**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealPayableImportTests"`
Expected: 全部通过。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/RealPayableImportService.cs QQCPA.UITests/RealPayableImportTests.cs
git commit -m "feat(finance): 实付导入提交与进度"
```

---

### Task 8: 预览窗口与日志窗口

**Files:**
- Create: `QQCPA/Views/FinanceManagement/RealPayableImportPreviewWindow.xaml`
- Create: `QQCPA/Views/FinanceManagement/RealPayableImportPreviewWindow.xaml.cs`
- Create: `QQCPA/Views/FinanceManagement/RealPayableImportLogWindow.xaml`
- Create: `QQCPA/Views/FinanceManagement/RealPayableImportLogWindow.xaml.cs`
- Test: `QQCPA.UITests/RealPayableImportWindowTests.cs`

**Interfaces:**
- Consumes: Task 4 的 `RealPayableImportResult`/日志服务，Task 5/6/7 的 `RealPayableImportPreview`。
- Produces:
```csharp
public partial class RealPayableImportPreviewWindow : Window
{
    public RealPayableImportPreviewWindow(RealPayableImportPreview preview);
    public RealPayableImportPreview PreviewForTest { get; }
    public IReadOnlyList<PreviewRow> RowsForTest { get; }
}

public partial class RealPayableImportLogWindow : Window
{
    public RealPayableImportLogWindow();                    // 历史模式，选第一条
    public RealPayableImportLogWindow(int? initialBatchId); // 历史模式，选指定批次
    public RealPayableImportLogWindow(RealPayableImportResult result, string fileName); // 兜底模式
    public void LoadBatches(int? selectBatchId = null);
    public IEnumerable BatchItemsForTest { get; }
    public IEnumerable DetailItemsForTest { get; }
    public SysRealPayableImportBatch? SelectedBatchForTest { get; }
    public void DownloadLog();
}
```

- [ ] **Step 1: 写窗口失败测试**

镜像 `RealCollectionImportWindowTests`：
- `TC-RP-IMP-WIN-01` 兜底模式显示本次结果，`BtnRefresh.IsEnabled == false`。
- `TC-RP-IMP-WIN-02` 历史模式选中指定批次并显示明细。
- `TC-RP-IMP-WIN-03` 预览窗口显示汇总「可导入 1」「失败 1」且确认按钮可用。
- `TC-RP-IMP-WIN-04` 无任何可导入组时确认按钮禁用。

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealPayableImportWindowTests"`
Expected: 编译失败。

- [ ] **Step 3: 实现预览窗口**

镜像 `RealCollectionImportPreviewWindow`：标题「实付导入预览」，列 `Identifier/StatusText/Title/Amount/DetailCount/DetailAmount/Message`，顶部 `TxtFileErrors` 与 `TxtSummary`（「共 N 单，可导入 M 单，失败 K 单」），`BtnConfirm` 仅在 `ImportableCount > 0` 时可用。

- [ ] **Step 4: 实现日志窗口**

镜像 `RealCollectionImportLogWindow`：标题「实付导入日志」；批次列与明细列按设计 §5.3；历史/兜底双模式；按钮刷新/导出当前批次/关闭；`DownloadLog` 默认文件名 `实付导入日志_{批次}_{yyyyMMddHHmm}.xlsx`，兜底模式用 `实付导入日志_本次_{yyyyMMddHHmm}.xlsx`。

- [ ] **Step 5: 运行窗口测试**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealPayableImportWindowTests"`
Expected: 4 passed。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Views/FinanceManagement/RealPayableImportPreviewWindow.xaml QQCPA/Views/FinanceManagement/RealPayableImportPreviewWindow.xaml.cs QQCPA/Views/FinanceManagement/RealPayableImportLogWindow.xaml QQCPA/Views/FinanceManagement/RealPayableImportLogWindow.xaml.cs QQCPA.UITests/RealPayableImportWindowTests.cs
git commit -m "feat(finance): 实付导入预览与日志窗口"
```

---

### Task 9: `PayableListPage` 工具栏与导入流程

**Files:**
- Modify: `QQCPA/Views/FinanceManagement/PayableListPage.xaml`
- Modify: `QQCPA/Views/FinanceManagement/PayableListPage.xaml.cs`
- Test: `QQCPA.UITests/RealPayableImportPageTests.cs`

**Interfaces:**
- Consumes: `RealPayableImportService`、`RealPayableImportLogService`、两个窗口、`ProgressDialog.RunModalAsync`/`PickOwnerWindow`。
- Produces:
```csharp
public RealPayableImportResult ImportFileForTest(string path);
public BarButtonItem ImportButtonForTest { get; }
public BarButtonItem ImportTemplateButtonForTest { get; }
public BarButtonItem ImportLogButtonForTest { get; }
```

- [ ] **Step 1: 写页面失败测试**

```csharp
[Fact(DisplayName = "TC-RP-IMP-PAGE-01 工具栏存在导入/模板/日志按钮")]
public void Page_HasImportButtons()
{
    var names = RealPayableImportTestData.RunOnSta(() =>
    {
        var page = new PayableListPage();
        return (page.ImportButtonForTest != null,
                page.ImportTemplateButtonForTest != null,
                page.ImportLogButtonForTest != null);
    });
    Assert.True(names.Item1 && names.Item2 && names.Item3);
}

[Fact(DisplayName = "TC-RP-IMP-PAGE-02 页面导入入口写入主表与明细")]
public void Page_ImportFileForTest_WritesMasterAndDetails()
{
    // 登录测试用户，CurrentModuleId = BackendSession.PayableModuleId
    // 写最小合法 workbook，调用 page.ImportFileForTest(path)
    // 断言 result.Success == 1，主表与明细存在
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealPayableImportPageTests"`
Expected: 编译失败（按钮/测试缝不存在）。

- [ ] **Step 3: 在 XAML 增加三个按钮**

在 `btnExport` 之后按顺序插入：
```xml
<dxb:BarButtonItemLink BarItemName="btnImport"/>
<dxb:BarButtonItemLink BarItemName="btnImportTemplate"/>
<dxb:BarButtonItemLink BarItemName="btnImportLog"/>
```
并定义 `btnImport`（`upload.png`）、`btnImportTemplate`（`download.png`）、`btnImportLog`（`download.png`，`IsVisible="False"`），`ItemClick` 分别指向 `BtnImport_Click`、`BtnImportTemplate_Click`、`BtnImportLog_Click`。

- [ ] **Step 4: 实现页面流程**

镜像 `RealCollectionListPage`：
- `InitializeServerMode` 末尾：`using (var permDb = new SageLightDbContext()) btnImportLog.IsVisible = RealPayableImportLogService.CanUse(permDb);`
- `BtnImportTemplate_Click`：`SaveFileDialog` 默认 `实付导入模板_{yyyyMMdd}.xlsx`，调用 `CreateTemplate`，成功/失败提示。
- `BtnImport_Click`：检查 `Session.CanCreate(Session.CurrentModuleId)`（提示「您没有导入实付的权限」）→ `OpenFileDialog` → `ParseAndValidate` → `RealPayableImportPreviewWindow`（`ShowOwnedWindow`）→ 确认后 `ProgressDialog.RunModalAsync("正在导入实付数据", ...)` 后台 `Commit` → `SaveBatch` → `ReloadData()` → 打开日志窗口（有权限选本批次，无权限/保存失败用兜底模式）。该方法为 `async void`，数据提交后的刷新/日志/打开窗口异常必须在本方法内逐个 `try/catch`，不能逃出事件处理器。
- `BtnImportLog_Click`：`CanUse` 检查（提示「您没有查看导入日志的权限」）→ 打开日志窗口。
- `ImportFileForTest`：同实收，`ParseAndValidate` + `Commit`。
- `ShowOwnedWindow` 用 `ProgressDialog.PickOwnerWindow`，不要用 `Application.MainWindow`。

- [ ] **Step 5: 运行页面测试**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealPayableImportPageTests"`
Expected: 2 passed。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Views/FinanceManagement/PayableListPage.xaml QQCPA/Views/FinanceManagement/PayableListPage.xaml.cs QQCPA.UITests/RealPayableImportPageTests.cs
git commit -m "feat(finance): 实付列表接入批量导入工具栏"
```

---

### Task 10: 全量验证与收尾

**Files:**
- Modify: 无新增；必要时修正前序任务的实现/测试。

**Interfaces:**
- Consumes: 全部前序任务。
- Produces: 可交付的完整功能。

- [ ] **Step 1: 确认环境**

确认 `QQCPA.exe` 未运行；`QQCPA.FileServer.exe` 可以运行但不要构建整个解决方案。

- [ ] **Step 2: 构建测试项目**

Run: `dotnet build QQCPA.UITests/QQCPA.UITests.csproj`
Expected: Build succeeded，0 errors。

- [ ] **Step 3: 运行实付导入相关全套测试**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealPayableImport|FullyQualifiedName~ExcelImportHelper"`
Expected: 全部通过。

- [ ] **Step 4: 运行受影响的既有回归**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImport|FullyQualifiedName~RealPayableSplit|FullyQualifiedName~FinanceNumberAndPeriod|FullyQualifiedName~ContractFinanceService"`
Expected: 全部通过；若出现既有环境性失败（DevExpress 试用弹窗等），单独记录并与本次改动区分。

- [ ] **Step 5: 手工冒烟（可选，按本机能力）**

- 打开 `PayableListPage`，确认三个按钮可见；无日志权限时「导入日志」隐藏。
- 下载模板，填一条合法数据（项目 ID 从「项目参考」取），导入预览→确认→日志窗口显示本批次。
- 用同一文件再导一次，确认是新增而非覆盖（设计明确不做去重）。

- [ ] **Step 6: 提交收尾**

只暂存本次功能涉及的文件（工作区存在与本功能无关的 `QQCPA/App.xaml.cs`、`QQCPA/Helpers/ButtonIconHelper.cs`，不要一起提交）：

```bash
git add QQCPA/Helpers/ExcelImportHelper.cs \
        QQCPA/Services/RealCollectionImportService.cs \
        QQCPA/Services/RealPayableSplitService.cs \
        QQCPA/Services/RealPayableImportService.cs \
        QQCPA/Services/RealPayableImportLogService.cs \
        QQCPA/Models/SysRealPayableImportBatch.cs \
        QQCPA/Models/SysRealPayableImportBatchDetail.cs \
        QQCPA/Data/SageLightDbContext.cs \
        QQCPA/Views/FinanceManagement/RealPayableImportPreviewWindow.xaml \
        QQCPA/Views/FinanceManagement/RealPayableImportPreviewWindow.xaml.cs \
        QQCPA/Views/FinanceManagement/RealPayableImportLogWindow.xaml \
        QQCPA/Views/FinanceManagement/RealPayableImportLogWindow.xaml.cs \
        QQCPA/Views/FinanceManagement/PayableListPage.xaml \
        QQCPA/Views/FinanceManagement/PayableListPage.xaml.cs \
        database/real-payable-import-log.sql \
        QQCPA.UITests/ExcelImportHelperTests.cs \
        QQCPA.UITests/RealPayableImportTestData.cs \
        QQCPA.UITests/RealPayableImportTests.cs \
        QQCPA.UITests/RealPayableImportLogTests.cs \
        QQCPA.UITests/RealPayableImportWindowTests.cs \
        QQCPA.UITests/RealPayableImportPageTests.cs \
        QQCPA.UITests/RealPayableImportSchemaTests.cs \
        docs/superpowers/specs/2026-11-15-real-payable-import-design.md \
        docs/superpowers/plans/2026-11-15-real-payable-import.md
git commit -m "test(finance): 实付批量导入全量验证"
```
