# 实收列表批量导入（实收信息 + 已收信息）Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在 `RealCollectionListPage` 支持 Excel 批量导入实收单及其已收拆分明细，提供模板下载、逐单预览校验、事务落库，以及可回看的导入批次日志。

**Architecture:** Excel 解析、分组、校验与提交收敛到无 UI 依赖的 `RealCollectionImportService`；批次日志读写/导出在 `RealCollectionImportLogService`；页面只负责文件对话框、预览/日志窗口与刷新。校验复用 `RealCollectionSplitService` 的三道规则，并扩展「同文件内累计占用」参数。

**Tech Stack:** .NET 9 WPF、DevExpress 26.1.4、EF Core 9（SQL Server）、EPPlus 6.2、xUnit 2.9.3。

**Spec:** `docs/superpowers/specs/2026-11-10-real-collection-import-design.md`

## Global Constraints

- DevExpress 包版本必须保持 `26.1.4`，不得升级或改回浮动版本。
- FileServer 运行时不要对整个解决方案构建；用 `dotnet build QQCPA.UITests/QQCPA.UITests.csproj`。
- 跑后端测试前不能有 `QQCPA.exe` 在运行。
- `database/*.sql` 含中文注释，必须以 **UTF-8 BOM** 保存，并用 `sqlcmd -i` 执行。
- 本仓没有 `InternalsVisibleTo`：测试需要的访问点写成 `public` 的 `*ForTest` 成员，沿用现有页面惯例。
- 测试改动真实财务数据后必须在 `finally` 中恢复/删除；测试数据统一 `UITEST_导入_` 前缀。
- 弹出窗口时不要使用 `Application.MainWindow`，用 `ProgressDialog.PickOwnerWindow(...)` 从可见窗口中选择 Owner。
- 现有「导出」格式保持不变，不作为导入模板。

---

## File Structure

| 文件 | 职责 |
|---|---|
| `database/real-collection-import-log.sql` | 批次表、明细表、索引、权限模块 `004002003`、默认授权 |
| `QQCPA/Models/SysRealCollectionImportBatch.cs` | 批次头 EF 实体 |
| `QQCPA/Models/SysRealCollectionImportBatchDetail.cs` | 批次明细 EF 实体 |
| `QQCPA/Data/SageLightDbContext.cs` | 增加两个 `DbSet` |
| `QQCPA/Services/RealCollectionImportService.cs` | 记录类型、模板生成、解析/分组/校验、事务提交 |
| `QQCPA/Services/RealCollectionImportLogService.cs` | 批次保存/查询/导出/权限判定 |
| `QQCPA/Services/RealCollectionSplitService.cs` | 扩展应收校验的 `db` 与 `pendingByProject` 参数 |
| `QQCPA/Views/FinanceManagement/RealCollectionImportPreviewWindow.xaml(.cs)` | 导入预览 |
| `QQCPA/Views/FinanceManagement/RealCollectionImportLogWindow.xaml(.cs)` | 历史批次 + 本次结果 + 导出 |
| `QQCPA/Views/FinanceManagement/RealCollectionListPage.xaml(.cs)` | 三个工具栏按钮与流程编排 |
| `QQCPA.UITests/RealCollectionImportTestData.cs` | 测试夹具：项目取样、xlsx 写入、STA、清理 |
| `QQCPA.UITests/RealCollectionImportSchemaTests.cs` | 表/模块/授权存在性 |
| `QQCPA.UITests/RealCollectionImportTests.cs` | 解析、校验、提交直测 |
| `QQCPA.UITests/RealCollectionImportLogTests.cs` | 日志服务直测 |
| `QQCPA.UITests/RealCollectionImportWindowTests.cs` | 预览/日志窗口直测 |
| `QQCPA.UITests/RealCollectionImportPageTests.cs` | 工具栏与页面导入入口直测 |

---

### Task 1: 导入日志表、权限模块与 EF 实体

**Files:**
- Create: `QQCPA/Models/SysRealCollectionImportBatch.cs`
- Create: `QQCPA/Models/SysRealCollectionImportBatchDetail.cs`
- Modify: `QQCPA/Data/SageLightDbContext.cs`（DbSet 区域，约第 117 行附近）
- Create: `database/real-collection-import-log.sql`
- Test: `QQCPA.UITests/RealCollectionImportSchemaTests.cs`

**Interfaces:**
- Produces: `SageLightDbContext.SysRealCollectionImportBatches` / `SysRealCollectionImportBatchDetails`
- Produces: 表 `Sys_RealCollectionImportBatch` / `Sys_RealCollectionImportBatchDetail`，模块 `004002003`

- [ ] **Step 1: 写 EF 实体**

`QQCPA/Models/SysRealCollectionImportBatch.cs`：

```csharp
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Models;

/// <summary>实收批量导入批次头。</summary>
[Table("Sys_RealCollectionImportBatch")]
public partial class SysRealCollectionImportBatch
{
    [Key]
    [Column("BatchID")]
    public int BatchId { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime CreateTime { get; set; }

    [Column("UserID")]
    public int? UserId { get; set; }

    [StringLength(50)]
    public string UserName { get; set; }

    [StringLength(260)]
    public string FileName { get; set; }

    public int TotalCount { get; set; }

    public int SuccessCount { get; set; }

    public int FailCount { get; set; }
}
```

`QQCPA/Models/SysRealCollectionImportBatchDetail.cs`：

```csharp
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Models;

/// <summary>实收批量导入批次明细（每张实收单一行）。</summary>
[Table("Sys_RealCollectionImportBatchDetail")]
public partial class SysRealCollectionImportBatchDetail
{
    [Key]
    [Column("DetailID")]
    public long DetailId { get; set; }

    [Column("BatchID")]
    public int BatchId { get; set; }

    [StringLength(50)]
    public string Identifier { get; set; }

    [StringLength(100)]
    public string Title { get; set; }

    [Column(TypeName = "money")]
    public decimal? Amount { get; set; }

    public int DetailCount { get; set; }

    [Column(TypeName = "money")]
    public decimal? DetailAmount { get; set; }

    [Column("RealCollectionID")]
    public int? RealCollectionId { get; set; }

    public bool IsSuccess { get; set; }

    [StringLength(1000)]
    public string Message { get; set; }

    [NotMapped]
    public string ResultText => IsSuccess ? "成功" : "失败";
}
```

- [ ] **Step 2: 注册 DbSet**

在 `QQCPA/Data/SageLightDbContext.cs` 的 `SysPerformanceBatchLogDetail` 之后加入：

```csharp
    public virtual DbSet<SysRealCollectionImportBatch> SysRealCollectionImportBatches { get; set; }

    public virtual DbSet<SysRealCollectionImportBatchDetail> SysRealCollectionImportBatchDetails { get; set; }
```

- [ ] **Step 3: 写失败的表结构测试**

`QQCPA.UITests/RealCollectionImportSchemaTests.cs`：

```csharp
using System.Linq;
using QQCPA.Data;
using Xunit;

namespace QQCPA.UITests;

/// <summary>实收导入日志表与 004002003 权限种子必须存在（脚本已执行）。</summary>
[Collection("QQCPA Backend")]
public sealed class RealCollectionImportSchemaTests
{
    public RealCollectionImportSchemaTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-RC-IMP-SCHEMA-01 导入日志表与权限模块存在")]
    public void TablesAndPermissionSeed_Exist()
    {
        using var db = new SageLightDbContext();

        _ = db.SysRealCollectionImportBatches.Select(b => b.BatchId).Take(1).ToList();
        _ = db.SysRealCollectionImportBatchDetails.Select(d => d.DetailId).Take(1).ToList();

        var module = db.SysModules.Find("004002003");
        Assert.NotNull(module);
        Assert.Equal("导入日志", module!.ModuleName);
        Assert.Equal("004002", module.ParentModuleId);

        var roleIds = db.SysRoleModules
            .Where(rm => rm.ModuleId == "004002003" && rm.CanLook == true)
            .Select(rm => rm.RoleId)
            .OrderBy(x => x)
            .ToArray();
        Assert.Contains((short)3, roleIds);
        Assert.Contains((short)34, roleIds);
        Assert.Contains((short)35, roleIds);
    }
}
```

- [ ] **Step 4: 运行测试确认失败**

Run:

```bash
cd /c/Work/Project/QQCPA
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImportSchemaTests" --no-restore
```

Expected: FAIL，SQL 报「对象名 'Sys_RealCollectionImportBatch' 无效」。

- [ ] **Step 5: 写并执行 SQL 脚本**

`database/real-collection-import-log.sql`：

```sql
-- 实收批量导入日志（2026-11-10）
-- 幂等：表/索引/模块/角色授权不存在才创建；物理外键有意省略（与 DB-first 惯例一致）。

IF OBJECT_ID(N'dbo.Sys_RealCollectionImportBatch', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Sys_RealCollectionImportBatch (
        BatchID      INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        CreateTime   DATETIME NOT NULL,
        UserID       INT NULL,
        UserName     NVARCHAR(50) NULL,
        FileName     NVARCHAR(260) NULL,
        TotalCount   INT NOT NULL,
        SuccessCount INT NOT NULL,
        FailCount    INT NOT NULL
    );
END
GO

IF OBJECT_ID(N'dbo.Sys_RealCollectionImportBatchDetail', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Sys_RealCollectionImportBatchDetail (
        DetailID         BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        BatchID          INT NOT NULL,
        Identifier       NVARCHAR(50) NULL,
        Title            NVARCHAR(100) NULL,
        Amount           MONEY NULL,
        DetailCount      INT NOT NULL,
        DetailAmount     MONEY NULL,
        RealCollectionID INT NULL,
        IsSuccess        BIT NOT NULL,
        Message          NVARCHAR(1000) NULL
    );
    CREATE NONCLUSTERED INDEX IX_Sys_RealCollectionImportBatchDetail_BatchID
        ON dbo.Sys_RealCollectionImportBatchDetail (BatchID);
END
GO

-- 权限模块：收款管理 → 导入日志（不挂菜单、不可导航）
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_Module WHERE ModuleID = N'004002003')
    INSERT INTO dbo.Sys_Module
        (ModuleID, ModuleName, ParentModuleID, NavigateUri, isPublic, isListMenu, Sort, CreateTime)
    VALUES
        (N'004002003', N'导入日志', N'004002', NULL, 0, 0, 3, GETDATE());
GO

-- 默认授予：系统管理员(3)、会计(34)、出纳(35)
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_RoleModule WHERE RoleID = 3 AND ModuleID = N'004002003')
    INSERT INTO dbo.Sys_RoleModule (RoleID, ModuleID, CanLook, CreateTime)
    VALUES (3, N'004002003', 1, GETDATE());
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_RoleModule WHERE RoleID = 34 AND ModuleID = N'004002003')
    INSERT INTO dbo.Sys_RoleModule (RoleID, ModuleID, CanLook, CreateTime)
    VALUES (34, N'004002003', 1, GETDATE());
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_RoleModule WHERE RoleID = 35 AND ModuleID = N'004002003')
    INSERT INTO dbo.Sys_RoleModule (RoleID, ModuleID, CanLook, CreateTime)
    VALUES (35, N'004002003', 1, GETDATE());
GO
```

加 BOM 并执行：

```bash
cd /c/Work/Project/QQCPA
printf '\xEF\xBB\xBF' > /tmp/rc-import-log.sql
cat database/real-collection-import-log.sql >> /tmp/rc-import-log.sql
mv /tmp/rc-import-log.sql database/real-collection-import-log.sql
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -d sagelightdb -C -b -i database/real-collection-import-log.sql
```

预期：无错误输出。验证：

```bash
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -d sagelightdb -C -h -1 -W -Q \
"SET NOCOUNT ON; SELECT 'module='+CAST(COUNT(*) AS varchar) FROM Sys_Module WHERE ModuleID='004002003'; SELECT 'grants='+CAST(COUNT(*) AS varchar) FROM Sys_RoleModule WHERE ModuleID='004002003';"
```

预期：`module=1`、`grants=3`。

- [ ] **Step 6: 运行测试确认通过**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImportSchemaTests" --no-restore
```

Expected: PASS。

- [ ] **Step 7: 提交**

```bash
git add database/real-collection-import-log.sql QQCPA/Models/SysRealCollectionImportBatch.cs \
  QQCPA/Models/SysRealCollectionImportBatchDetail.cs QQCPA/Data/SageLightDbContext.cs \
  QQCPA.UITests/RealCollectionImportSchemaTests.cs
git commit -m "feat(finance): 实收导入日志表与权限模块"
```

---

### Task 2: 拆分校验服务支持同文件累计占用

**Files:**
- Modify: `QQCPA/Services/RealCollectionSplitService.cs`
- Create: `QQCPA.UITests/RealCollectionImportTestData.cs`
- Test: `QQCPA.UITests/RealCollectionImportTests.cs`（先建类，后续任务继续追加）

**Interfaces:**
- Consumes: `SageLightDbContext`
- Produces:
  - `GetProjectReceivableInfo(db, projectId, realCollectionId, decimal pendingAmount = 0m)`
  - `ValidateProjectReceivable(entries, realCollectionId, SageLightDbContext? db = null, IReadOnlyDictionary<int, decimal>? pendingByProject = null)`

- [ ] **Step 1: 写测试夹具**

`QQCPA.UITests/RealCollectionImportTestData.cs`：

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Models;

namespace QQCPA.UITests;

internal static class RealCollectionImportTestData
{
    public sealed record ProjectFixture(
        int ProjectId, int ContractId, decimal Remaining, int ServiceTypeId,
        string Name, string ProjectNumber);

    public static List<ProjectFixture> PickProjects(int count, bool financialService = false,
        decimal minRemaining = 10m)
    {
        using var db = new SageLightDbContext();

        // 默认只取非财务服务项目，避免默认测试还要填起止时间；
        // 需要验证财务服务规则时显式传 financialService: true。
        var candidates = (from p in db.ProjBaseInfos
                          where p.ContractId > 0
                              && (financialService ? p.ServiceTypeId == 68 : p.ServiceTypeId != 68)
                          join r in db.ContractReceiveables on p.ProjectId equals r.ProjectId!.Value
                          group r by new
                          {
                              p.ProjectId, p.ContractId, p.ServiceTypeId,
                              p.Name, p.ProjectNumber
                          }
                          into g
                          select new
                          {
                              g.Key.ProjectId,
                              g.Key.ContractId,
                              g.Key.ServiceTypeId,
                              g.Key.Name,
                              g.Key.ProjectNumber,
                              Receivable = g.Sum(x => x.Amount ?? 0)
                          })
            .Where(x => x.Receivable > 0)
            .OrderByDescending(x => x.Receivable)
            .Take(500)
            .ToList();

        var result = new List<ProjectFixture>();
        foreach (var c in candidates)
        {
            var otherHas = db.FinaHasReceiveds
                .Where(h => h.ProjectId == c.ProjectId)
                .Sum(h => h.Amount ?? 0);
            var remaining = c.Receivable - otherHas;
            if (remaining < minRemaining) continue;
            result.Add(new ProjectFixture(c.ProjectId, c.ContractId, remaining,
                c.ServiceTypeId, c.Name ?? "", c.ProjectNumber ?? ""));
            if (result.Count == count) break;
        }

        if (result.Count < count)
            throw new InvalidOperationException($"找不到 {count} 个满足条件的测试项目");
        return result;
    }

    public static int PickProjectWithoutContract()
    {
        using var db = new SageLightDbContext();
        return db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ContractId <= 0)
            .Select(p => p.ProjectId)
            .First();
    }

    public static (byte InstitutionId, int AccountId) PickInstitutionAndAccount()
    {
        using var db = new SageLightDbContext();
        var institution = db.SysInstitutions.AsNoTracking().OrderBy(i => i.InstitutionId).First();
        var account = db.BankAccounts.AsNoTracking().OrderBy(a => a.AccountId).First();
        return (institution.InstitutionId, account.AccountId);
    }

    public static string WriteWorkbook(Action<ExcelPackage> fill)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        var path = Path.Combine(Path.GetTempPath(), $"rc-import-{Guid.NewGuid():N}.xlsx");
        using var pkg = new ExcelPackage();
        fill(pkg);
        pkg.SaveAs(new FileInfo(path));
        return path;
    }

    public static ExcelWorksheet AddSheet(ExcelPackage pkg, string name, params string[] headers)
    {
        var sheet = pkg.Workbook.Worksheets.Add(name);
        for (var i = 0; i < headers.Length; i++)
            sheet.Cells[1, i + 1].Value = headers[i];
        return sheet;
    }

    public static void AddRow(ExcelWorksheet sheet, int row, params object?[] values)
    {
        for (var i = 0; i < values.Length; i++)
            sheet.Cells[row, i + 1].Value = values[i];
    }

    public static void CleanupByTitlePrefix(string prefix)
    {
        using var db = new SageLightDbContext();
        var ids = db.FinaRealCollections
            .Where(r => r.Title != null && r.Title.StartsWith(prefix))
            .Select(r => r.RealCollectionId).ToList();
        if (ids.Count == 0) return;
        db.FinaHasReceiveds.RemoveRange(
            db.FinaHasReceiveds.Where(h => ids.Contains(h.RealCollectionId!.Value)));
        db.FinaRealCollections.RemoveRange(
            db.FinaRealCollections.Where(r => ids.Contains(r.RealCollectionId)));
        db.SaveChanges();
    }

    public static T RunOnSta<T>(Func<T> action)
    {
        Exception? error = null;
        T result = default!;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(
                    new System.Windows.Threading.DispatcherSynchronizationContext(dispatcher));
                result = action();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(TimeSpan.FromSeconds(180)))
            throw new TimeoutException("STA 线程未在 180 秒内完成");
        if (error is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }
}
```

- [ ] **Step 2: 写失败测试**

`QQCPA.UITests/RealCollectionImportTests.cs`：

```csharp
using System.Collections.Generic;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class RealCollectionImportTests
{
    public RealCollectionImportTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-RC-IMP-02 同文件已保留金额会扣减应收余额")]
    public void ValidateProjectReceivable_WithPendingAllocation_BlocksOverAllocation()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        using var db = new SageLightDbContext();
        // 先保留一半，再分配全额：余额仍为正，因此命中「超过应收余额」而非「已收满」。
        var pending = new Dictionary<int, decimal>
        {
            [project.ProjectId] = project.Remaining / 2m
        };

        var error = RealCollectionSplitService.ValidateProjectReceivable(
            new[] { new RealCollectionSplitService.SplitEntry(
                project.ContractId, project.ProjectId, project.Remaining) },
            realCollectionId: 0,
            db: db,
            pendingByProject: pending);

        Assert.NotNull(error);
        Assert.Contains("超过项目应收余额", error);
    }
}
```

- [ ] **Step 3: 运行测试确认失败**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImportTests" --no-restore
```

Expected: 编译失败（`ValidateProjectReceivable` 没有 `db` / `pendingByProject` 参数）。

- [ ] **Step 4: 修改 `RealCollectionSplitService`**

把 `GetProjectReceivableInfo` 改为：

```csharp
    public static (decimal Receivable, decimal Remaining) GetProjectReceivableInfo(
        SageLightDbContext db, int projectId, int realCollectionId, decimal pendingAmount = 0m)
    {
        var receivable = db.ContractReceiveables
            .Where(r => r.ProjectId == projectId)
            .Sum(r => r.Amount ?? 0);

        var otherHas = db.FinaHasReceiveds
            .Where(h => h.ProjectId == projectId
                && (realCollectionId <= 0 || h.RealCollectionId != realCollectionId))
            .Sum(h => h.Amount ?? 0);

        return (receivable, receivable - otherHas - pendingAmount);
    }
```

把 `ValidateProjectReceivable` 改为：

```csharp
    public static string? ValidateProjectReceivable(
        IEnumerable<SplitEntry> entries,
        int realCollectionId,
        SageLightDbContext? db = null,
        IReadOnlyDictionary<int, decimal>? pendingByProject = null)
    {
        var groups = entries.Where(e => e.ProjectId != null)
            .GroupBy(e => e.ProjectId!.Value)
            .ToList();
        if (groups.Count == 0) return null;

        var owned = db == null;
        db ??= new SageLightDbContext();
        try
        {
            var projectIds = groups.Select(g => g.Key).ToList();
            var names = db.ProjBaseInfos.AsNoTracking()
                .Where(p => projectIds.Contains(p.ProjectId))
                .ToDictionary(p => p.ProjectId, p => p.Name ?? "");

            foreach (var g in groups)
            {
                var projectId = g.Key;
                var name = names.GetValueOrDefault(projectId, $"#{projectId}");
                var pending = pendingByProject?.GetValueOrDefault(projectId) ?? 0m;

                var (receivable, remaining) =
                    GetProjectReceivableInfo(db, projectId, realCollectionId, pending);
                if (receivable == 0)
                    return $"项目「{name}」暂无应收信息，无法分配收款";
                if (remaining <= 0)
                    return $"项目「{name}」已收金额已达到应收金额，无法继续分配";

                var sum = g.Sum(e => e.Amount ?? 0);
                if (sum > remaining)
                    return $"拆分错误：项目「{name}」分配 {sum:F2} 元超过项目应收余额 {remaining:F2} 元";
            }

            return null;
        }
        finally
        {
            if (owned) db.Dispose();
        }
    }
```

- [ ] **Step 5: 运行测试确认通过**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImportTests" --no-restore
```

Expected: PASS。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Services/RealCollectionSplitService.cs \
  QQCPA.UITests/RealCollectionImportTestData.cs QQCPA.UITests/RealCollectionImportTests.cs
git commit -m "feat(finance): 拆分校验支持同文件累计占用"
```

---

### Task 3: 导入数据模型与模板生成

**Files:**
- Create: `QQCPA/Services/RealCollectionImportService.cs`
- Test: `QQCPA.UITests/RealCollectionImportTests.cs`

**Interfaces:**
- Produces:
  - `RealCollectionImportProgress(int Done, int Total, string Current = "")`
  - `RealCollectionImportPreview` / `RealCollectionImportGroup` / `RealCollectionImportDetail`
  - `RealCollectionImportResult` / `RealCollectionImportResultRow`
  - `RealCollectionImportService.CreateTemplate(string path, SageLightDbContext? db = null)`

- [ ] **Step 1: 写失败测试**

在 `RealCollectionImportTests.cs` 追加：

```csharp
using System;
using System.IO;
using System.Linq;
using OfficeOpenXml;

    [Fact(DisplayName = "TC-RC-IMP-03 模板包含四个 sheet 与表头")]
    public void CreateTemplate_WritesFourSheetsWithHeaders()
    {
        var path = Path.Combine(Path.GetTempPath(), $"rc-template-{Guid.NewGuid():N}.xlsx");
        try
        {
            RealCollectionImportService.CreateTemplate(path);

            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var pkg = new ExcelPackage(new FileInfo(path));
            Assert.Equal(
                new[] { "实收信息", "已收信息", "项目参考", "机构账户参考" },
                pkg.Workbook.Worksheets.Select(s => s.Name).ToArray());

            var real = pkg.Workbook.Worksheets["实收信息"];
            Assert.Equal("实收单标识", real.Cells[1, 1].Text);
            Assert.Equal("实收金额", real.Cells[1, 3].Text);
            Assert.Contains("A001", real.Cells[2, 1].Text);

            var detail = pkg.Workbook.Worksheets["已收信息"];
            Assert.Equal("项目ID（勿修改）", detail.Cells[1, 2].Text);

            Assert.True(pkg.Workbook.Worksheets["项目参考"].Dimension.End.Row >= 1);
            Assert.True(pkg.Workbook.Worksheets["机构账户参考"].Dimension.End.Row >= 1);
        }
        finally
        {
            File.Delete(path);
        }
    }
```

- [ ] **Step 2: 运行测试确认失败**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~CreateTemplate_WritesFourSheetsWithHeaders" --no-restore
```

Expected: 编译失败（`RealCollectionImportService` 不存在）。

- [ ] **Step 3: 写服务骨架与模板生成**

`QQCPA/Services/RealCollectionImportService.cs`：

```csharp
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Models;

namespace QQCPA.Services;

public sealed record RealCollectionImportProgress(int Done, int Total, string Current = "");

public sealed class RealCollectionImportPreview
{
    public List<RealCollectionImportGroup> Groups { get; init; } = new();
    public List<string> FileErrors { get; init; } = new();
    public int ImportableCount => Groups.Count(g => g.CanImport);
}

public sealed class RealCollectionImportGroup
{
    public int SourceRowNo { get; init; }
    public string Identifier { get; init; } = "";
    public string Title { get; init; } = "";
    public decimal? Amount { get; init; }
    public DateTime? RealCollectionDate { get; init; }
    public byte? InstitutionId { get; init; }
    public int? AccountId { get; init; }
    public string SerialNumber { get; init; } = "";
    public string Description { get; init; } = "";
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

public static class RealCollectionImportService
{
    public const string RealSheetName = "实收信息";
    public const string DetailSheetName = "已收信息";
    public const string ProjectSheetName = "项目参考";
    public const string AccountSheetName = "机构账户参考";

    public static void CreateTemplate(string path, SageLightDbContext? db = null)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        var owned = db == null;
        db ??= new SageLightDbContext();
        try
        {
            using var pkg = new ExcelPackage();

            var real = pkg.Workbook.Worksheets.Add(RealSheetName);
            var realHeaders = new[]
            {
                "实收单标识", "实收内容", "实收金额", "收款日期",
                "收款机构ID", "收款账户ID", "流水号", "说明"
            };
            WriteHeaders(real, realHeaders);
            real.Cells[2, 1].Value = "示例-A001";
            real.Cells[2, 2].Value = "示例实收款项";
            real.Cells[2, 3].Value = 10000m;
            real.Cells[2, 4].Value = DateTime.Today;
            real.Cells[2, 8].Value = "示例，导入前请替换或删除";
            StyleExampleRow(real, 2, realHeaders.Length);
            real.Cells[1, 1].AddComment("文件内唯一，仅用于关联两个 sheet，不会写入数据库", "QQCPA");
            real.Cells[1, 5].AddComment("填写 Sys_Institution 的机构ID，可留空", "QQCPA");
            real.Cells[1, 6].AddComment("填写 BankAccount 的账户ID，可留空", "QQCPA");
            real.View.FreezePanes(2, 1);
            real.Cells[1, 1, 2, realHeaders.Length].AutoFitColumns(10, 40);

            var detail = pkg.Workbook.Worksheets.Add(DetailSheetName);
            var detailHeaders = new[]
            {
                "实收单标识", "项目ID（勿修改）", "项目编号", "项目名称",
                "合同名称", "金额", "开始时间", "结束时间", "说明"
            };
            WriteHeaders(detail, detailHeaders);
            detail.Cells[2, 1].Value = "示例-A001";
            detail.Cells[2, 2].Value = 999999;
            detail.Cells[2, 3].Value = "示例-项目编号";
            detail.Cells[2, 4].Value = "示例-项目名称";
            detail.Cells[2, 5].Value = "示例-合同名称";
            detail.Cells[2, 6].Value = 10000m;
            detail.Cells[2, 9].Value = "示例，导入前请替换或删除";
            StyleExampleRow(detail, 2, detailHeaders.Length);
            detail.Cells[1, 2].AddComment("填写 Proj_BaseInfo.ProjectID；合同由项目自动带出", "QQCPA");
            detail.Cells[1, 7].AddComment("项目的服务类型为财务服务(68)时必填", "QQCPA");
            detail.Cells[1, 8].AddComment("项目的服务类型为财务服务(68)时必填", "QQCPA");
            detail.View.FreezePanes(2, 1);
            detail.Cells[1, 1, 2, detailHeaders.Length].AutoFitColumns(10, 40);

            var projects = db.ProjBaseInfos.AsNoTracking()
                .Where(p => p.ContractId > 0)
                .Select(p => new { p.ProjectId, p.ProjectNumber, p.Name, p.ContractId })
                .ToList();
            var contractNames = db.ContractBaseInfos.AsNoTracking()
                .Select(c => new { c.ContractId, c.Name })
                .ToDictionary(c => c.ContractId, c => c.Name ?? "");

            var projectSheet = pkg.Workbook.Worksheets.Add(ProjectSheetName);
            WriteHeaders(projectSheet, new[] { "项目ID", "项目编号", "项目名称", "合同名称" });
            for (var i = 0; i < projects.Count; i++)
            {
                var row = i + 2;
                projectSheet.Cells[row, 1].Value = projects[i].ProjectId;
                projectSheet.Cells[row, 2].Value = projects[i].ProjectNumber;
                projectSheet.Cells[row, 3].Value = projects[i].Name;
                projectSheet.Cells[row, 4].Value =
                    contractNames.GetValueOrDefault(projects[i].ContractId, "");
            }
            projectSheet.View.FreezePanes(2, 1);
            projectSheet.Cells[1, 1, Math.Min(projects.Count + 1, 200), 4]
                .AutoFitColumns(10, 50);

            var accountSheet = pkg.Workbook.Worksheets.Add(AccountSheetName);
            WriteHeaders(accountSheet, new[] { "机构ID", "机构名称", "账户ID", "账户名称（账号）" });
            var institutions = db.SysInstitutions.AsNoTracking()
                .OrderBy(i => i.Name)
                .Select(i => new { i.InstitutionId, i.Name })
                .ToList();
            var accounts = db.BankAccounts.AsNoTracking()
                .OrderBy(a => a.AccountName)
                .Select(a => new { a.AccountId, a.AccountName, a.AccountNumber })
                .ToList();
            var max = Math.Max(institutions.Count, accounts.Count);
            for (var i = 0; i < max; i++)
            {
                var row = i + 2;
                if (i < institutions.Count)
                {
                    accountSheet.Cells[row, 1].Value = institutions[i].InstitutionId;
                    accountSheet.Cells[row, 2].Value = institutions[i].Name;
                }
                if (i < accounts.Count)
                {
                    accountSheet.Cells[row, 3].Value = accounts[i].AccountId;
                    accountSheet.Cells[row, 4].Value =
                        $"{accounts[i].AccountName} ({accounts[i].AccountNumber})";
                }
            }
            accountSheet.View.FreezePanes(2, 1);
            accountSheet.Cells[1, 1, Math.Min(max + 1, 200), 4].AutoFitColumns(10, 50);

            pkg.SaveAs(new FileInfo(path));
        }
        finally
        {
            if (owned) db.Dispose();
        }
    }

    public static RealCollectionImportPreview ParseAndValidate(string path,
        SageLightDbContext? db = null)
        => throw new NotImplementedException("Task 4 实现解析与分组");

    public static RealCollectionImportResult Commit(RealCollectionImportPreview preview,
        int userId, IProgress<RealCollectionImportProgress>? progress = null)
        => throw new NotImplementedException("Task 6 实现提交");

    private static void WriteHeaders(ExcelWorksheet sheet, string[] headers)
    {
        for (var i = 0; i < headers.Length; i++)
        {
            var cell = sheet.Cells[1, i + 1];
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
            cell.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.LightGray);
        }
    }

    private static void StyleExampleRow(ExcelWorksheet sheet, int row, int columns)
    {
        var range = sheet.Cells[row, 1, row, columns];
        range.Style.Font.Italic = true;
        range.Style.Font.Color.SetColor(System.Drawing.Color.Gray);
    }
}
```

- [ ] **Step 4: 运行测试确认通过**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~CreateTemplate_WritesFourSheetsWithHeaders" --no-restore
```

Expected: PASS。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/RealCollectionImportService.cs QQCPA.UITests/RealCollectionImportTests.cs
git commit -m "feat(finance): 实收导入模板与数据模型"
```

---

### Task 4: Excel 解析与分组

**Files:**
- Modify: `QQCPA/Services/RealCollectionImportService.cs`
- Test: `QQCPA.UITests/RealCollectionImportTests.cs`

**Interfaces:**
- Produces: `RealCollectionImportService.ParseAndValidate(path, db)` 读取两个 sheet、按标识分组、填充 `FileErrors`，解析失败组 `CanImport = false`
- Consumes: Task 3 的记录类型

- [ ] **Step 1: 写失败测试**

在 `RealCollectionImportTests.cs` 追加（顶部补 `using System.IO; using System.Linq; using OfficeOpenXml;` 已有则复用）：

```csharp
    private static string WriteValidWorkbook(
        RealCollectionImportTestData.ProjectFixture project,
        string identifier = "A001",
        decimal amount = 10m,
        string title = "UITEST_导入_测试",
        string? masterIdentifier = null)
    {
        return RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额", "收款日期",
                "收款机构ID", "收款账户ID", "流水号", "说明");
            RealCollectionImportTestData.AddRow(real, 2, identifier, title, amount,
                DateTime.Today, null, null, null, null);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "项目编号", "项目名称",
                "合同名称", "金额", "开始时间", "结束时间", "说明");
            RealCollectionImportTestData.AddRow(detail, 2, masterIdentifier ?? identifier,
                project.ProjectId, project.ProjectNumber, project.Name, "", amount, null, null, null);
        });
    }

    [Fact(DisplayName = "TC-RC-IMP-04 正常文件解析为可导入分组")]
    public void Parse_ValidFile_ReturnsImportableGroup()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var path = WriteValidWorkbook(project);
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            Assert.Empty(preview.FileErrors);
            Assert.Equal(1, preview.ImportableCount);
            var group = preview.Groups.Single();
            Assert.Equal("A001", group.Identifier);
            Assert.Equal(10m, group.Amount);
            Assert.Equal(1, group.DetailCount);
            Assert.Equal(10m, group.DetailAmount);
            Assert.Equal(project.ProjectId, group.Details.Single().ProjectId);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-05 缺少工作表抛格式错误")]
    public void Parse_MissingSheet_Throws()
    {
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
            RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额"));
        try
        {
            Assert.Throws<InvalidDataException>(() =>
                RealCollectionImportService.ParseAndValidate(path));
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-06 缺少必需列抛格式错误")]
    public void Parse_MissingRequiredColumn_Throws()
    {
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            RealCollectionImportTestData.AddSheet(pkg, "实收信息", "实收单标识", "实收内容");
            RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
        });
        try
        {
            var ex = Assert.Throws<InvalidDataException>(() =>
                RealCollectionImportService.ParseAndValidate(path));
            Assert.Contains("实收金额", ex.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-07 空行跳过、空标识记入文件级问题")]
    public void Parse_BlankRowsAndBlankIdentifier()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "有效", 10m);
            RealCollectionImportTestData.AddRow(real, 3, null, null, null);
            RealCollectionImportTestData.AddRow(real, 4, "", "空标识", 10m);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            Assert.Equal(1, preview.ImportableCount);
            Assert.Contains(preview.FileErrors, e => e.Contains("第 4 行"));
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-08 标识重复整组失败")]
    public void Parse_DuplicateIdentifier_FailsGroup()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "第一条", 10m);
            RealCollectionImportTestData.AddRow(real, 3, "A001", "第二条", 10m);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("重复", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-09 孤儿明细形成失败组")]
    public void Parse_OrphanDetail_FailsGroup()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "有效", 10m);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
            RealCollectionImportTestData.AddRow(detail, 3, "B001", project.ProjectId, 10m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            Assert.Equal(1, preview.ImportableCount);
            var orphan = preview.Groups.Single(g => g.Identifier == "B001");
            Assert.False(orphan.CanImport);
            Assert.Contains("不存在", orphan.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-10 金额/日期非法整组失败")]
    public void Parse_BadMoneyAndDate_FailsGroup()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额", "收款日期");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "坏值", "abc", "not-a-date");

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("实收金额", group.Message);
            Assert.Contains("收款日期", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-11 主表无明细整组失败")]
    public void Parse_MasterWithoutDetails_FailsGroup()
    {
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "无明细", 10m);
            RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("未拆分", group.Message);
        }
        finally { File.Delete(path); }
    }
```

- [ ] **Step 2: 运行测试确认失败**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImportTests" --no-restore
```

Expected: FAIL（`ParseAndValidate` 抛 `NotImplementedException`）。

- [ ] **Step 3: 实现解析与分组**

在 `RealCollectionImportService.cs` 中，用以下实现替换 `ParseAndValidate` 的 `NotImplementedException`：

```csharp
    public static RealCollectionImportPreview ParseAndValidate(string path,
        SageLightDbContext? db = null)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        using var pkg = new ExcelPackage(new FileInfo(path));
        var realSheet = GetSheet(pkg, RealSheetName);
        var detailSheet = GetSheet(pkg, DetailSheetName);

        var preview = new RealCollectionImportPreview();
        var masters = ReadMasters(realSheet, preview.FileErrors);
        var details = ReadDetails(detailSheet, preview.FileErrors);
        BuildGroups(masters, details, preview);

        var owned = db == null;
        db ??= new SageLightDbContext();
        try
        {
            ValidateGroups(db, preview);
        }
        finally
        {
            if (owned) db.Dispose();
        }

        return preview;
    }

    private static ExcelWorksheet GetSheet(ExcelPackage pkg, string name)
    {
        var sheet = pkg.Workbook.Worksheets
            .FirstOrDefault(s => Normalize(s.Name) == name);
        if (sheet == null)
            throw new InvalidDataException($"Excel 中缺少工作表「{name}」");
        if (sheet.Dimension == null)
            throw new InvalidDataException($"工作表「{name}」为空");
        return sheet;
    }

    private static string Normalize(string? text)
        => (text ?? "").Replace(" ", "").Replace("　", "").Trim();

    private static int FindColumn(ExcelWorksheet sheet, string header)
    {
        var target = Normalize(header);
        for (var c = 1; c <= sheet.Dimension!.End.Column; c++)
        {
            if (Normalize(sheet.Cells[1, c].Text) == target) return c;
        }
        return 0;
    }

    private static int RequireColumn(ExcelWorksheet sheet, string header)
    {
        var col = FindColumn(sheet, header);
        if (col == 0)
            throw new InvalidDataException($"工作表「{sheet.Name}」缺少必需列「{header}」");
        return col;
    }

    private sealed class ParsedMaster
    {
        public int RowNo { get; init; }
        public string Identifier { get; init; } = "";
        public string Title { get; init; } = "";
        public decimal? Amount { get; init; }
        public DateTime? Date { get; init; }
        public byte? InstitutionId { get; init; }
        public int? AccountId { get; init; }
        public string SerialNumber { get; init; } = "";
        public string Description { get; init; } = "";
        public List<string> Errors { get; init; } = new();
    }

    private sealed class ParsedDetail
    {
        public int RowNo { get; init; }
        public string Identifier { get; init; } = "";
        public int ProjectId { get; init; }
        public decimal? Amount { get; init; }
        public DateTime? BeginTime { get; init; }
        public DateTime? EndTime { get; init; }
        public string Description { get; init; } = "";
        public List<string> Errors { get; init; } = new();
    }

    private static List<ParsedMaster> ReadMasters(ExcelWorksheet sheet, List<string> fileErrors)
    {
        var idCol = RequireColumn(sheet, "实收单标识");
        var titleCol = RequireColumn(sheet, "实收内容");
        var amountCol = RequireColumn(sheet, "实收金额");
        var dateCol = FindColumn(sheet, "收款日期");
        var institutionCol = FindColumn(sheet, "收款机构ID");
        var accountCol = FindColumn(sheet, "收款账户ID");
        var serialCol = FindColumn(sheet, "流水号");
        var descCol = FindColumn(sheet, "说明");

        var rows = new List<ParsedMaster>();
        for (var row = 2; row <= sheet.Dimension!.End.Row; row++)
        {
            var id = (sheet.Cells[row, idCol].Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(id) && IsRowEmpty(sheet, row))
                continue;
            if (string.IsNullOrWhiteSpace(id))
            {
                fileErrors.Add($"实收信息 第 {row} 行：实收单标识为空");
                continue;
            }

            var errors = new List<string>();
            var title = (sheet.Cells[row, titleCol].Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(title))
                errors.Add("实收内容不能为空");
            else if (title.Length > 100)
                errors.Add("实收内容不能超过 100 个字符");

            decimal? amount = null;
            if (!TryReadDecimal(sheet.Cells[row, amountCol], out var parsedAmount)
                || parsedAmount <= 0)
                errors.Add("实收金额必须为大于 0 的数字");
            else
                amount = parsedAmount;

            DateTime? date = null;
            if (dateCol > 0 && !IsBlank(sheet.Cells[row, dateCol]))
            {
                if (TryReadDate(sheet.Cells[row, dateCol], out var parsedDate))
                    date = parsedDate;
                else
                    errors.Add("收款日期格式不正确");
            }
            date ??= DateTime.Today;

            byte? institutionId = null;
            if (institutionCol > 0 && !IsBlank(sheet.Cells[row, institutionCol]))
            {
                if (TryReadByte(sheet.Cells[row, institutionCol], out var parsedInstitution))
                    institutionId = parsedInstitution;
                else
                    errors.Add("收款机构ID必须为 0-255 的整数");
            }

            int? accountId = null;
            if (accountCol > 0 && !IsBlank(sheet.Cells[row, accountCol]))
            {
                if (TryReadInt(sheet.Cells[row, accountCol], out var parsedAccount))
                    accountId = parsedAccount;
                else
                    errors.Add("收款账户ID必须为整数");
            }

            var serial = serialCol > 0
                ? (sheet.Cells[row, serialCol].Text ?? "").Trim() : "";
            if (serial.Length > 50) errors.Add("流水号不能超过 50 个字符");

            var description = descCol > 0
                ? (sheet.Cells[row, descCol].Text ?? "").Trim() : "";
            if (description.Length > 200) errors.Add("说明不能超过 200 个字符");

            rows.Add(new ParsedMaster
            {
                RowNo = row,
                Identifier = id,
                Title = title,
                Amount = amount,
                Date = date,
                InstitutionId = institutionId,
                AccountId = accountId,
                SerialNumber = serial,
                Description = description,
                Errors = errors
            });
        }
        return rows;
    }

    private static List<ParsedDetail> ReadDetails(ExcelWorksheet sheet, List<string> fileErrors)
    {
        var idCol = RequireColumn(sheet, "实收单标识");
        var projectCol = RequireColumn(sheet, "项目ID（勿修改）");
        var amountCol = RequireColumn(sheet, "金额");
        var beginCol = FindColumn(sheet, "开始时间");
        var endCol = FindColumn(sheet, "结束时间");
        var descCol = FindColumn(sheet, "说明");

        var rows = new List<ParsedDetail>();
        for (var row = 2; row <= sheet.Dimension!.End.Row; row++)
        {
            var id = (sheet.Cells[row, idCol].Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(id) && IsRowEmpty(sheet, row))
                continue;
            if (string.IsNullOrWhiteSpace(id))
            {
                fileErrors.Add($"已收信息 第 {row} 行：实收单标识为空");
                continue;
            }

            var errors = new List<string>();
            if (!TryReadInt(sheet.Cells[row, projectCol], out var projectId) || projectId <= 0)
                errors.Add("项目ID必须为大于 0 的整数");

            if (!TryReadDecimal(sheet.Cells[row, amountCol], out var amount) || amount <= 0)
                errors.Add("金额必须为大于 0 的数字");

            DateTime? begin = null;
            if (beginCol > 0 && !IsBlank(sheet.Cells[row, beginCol]))
            {
                if (TryReadDate(sheet.Cells[row, beginCol], out var parsedBegin))
                    begin = parsedBegin;
                else
                    errors.Add("开始时间格式不正确");
            }

            DateTime? end = null;
            if (endCol > 0 && !IsBlank(sheet.Cells[row, endCol]))
            {
                if (TryReadDate(sheet.Cells[row, endCol], out var parsedEnd))
                    end = parsedEnd;
                else
                    errors.Add("结束时间格式不正确");
            }

            var description = descCol > 0
                ? (sheet.Cells[row, descCol].Text ?? "").Trim() : "";
            if (description.Length > 200) errors.Add("说明不能超过 200 个字符");

            rows.Add(new ParsedDetail
            {
                RowNo = row,
                Identifier = id,
                ProjectId = projectId,
                Amount = amount,
                BeginTime = begin,
                EndTime = end,
                Description = description,
                Errors = errors
            });
        }
        return rows;
    }

    private static void BuildGroups(List<ParsedMaster> masters, List<ParsedDetail> details,
        RealCollectionImportPreview preview)
    {
        var detailByIdentifier = details
            .GroupBy(d => d.Identifier, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        foreach (var masterGroup in masters.GroupBy(m => m.Identifier, StringComparer.Ordinal))
        {
            var master = masterGroup.First();
            detailByIdentifier.TryGetValue(master.Identifier, out var groupDetails);
            groupDetails ??= new List<ParsedDetail>();

            var errors = new List<string>(master.Errors);
            if (masterGroup.Count() > 1)
                errors.Add("实收单标识重复");
            if (groupDetails.Count == 0)
                errors.Add("未拆分任何明细");
            foreach (var detail in groupDetails)
                errors.AddRange(detail.Errors);

            preview.Groups.Add(new RealCollectionImportGroup
            {
                SourceRowNo = master.RowNo,
                Identifier = master.Identifier,
                Title = master.Title,
                Amount = master.Amount,
                RealCollectionDate = master.Date,
                InstitutionId = master.InstitutionId,
                AccountId = master.AccountId,
                SerialNumber = master.SerialNumber,
                Description = master.Description,
                DetailCount = groupDetails.Count,
                DetailAmount = groupDetails.Sum(d => d.Amount ?? 0),
                Details = groupDetails.Select(d => new RealCollectionImportDetail
                {
                    SourceRowNo = d.RowNo,
                    ProjectId = d.ProjectId,
                    Amount = d.Amount ?? 0,
                    BeginTime = d.BeginTime,
                    EndTime = d.EndTime,
                    Description = d.Description
                }).ToList(),
                CanImport = errors.Count == 0,
                Message = string.Join("；", errors)
            });
        }

        var masterIds = masters.Select(m => m.Identifier)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var orphan in details
                     .Where(d => !masterIds.Contains(d.Identifier))
                     .GroupBy(d => d.Identifier, StringComparer.Ordinal))
        {
            var list = orphan.ToList();
            var errors = new List<string> { "明细引用的实收单标识在实收信息中不存在" };
            errors.AddRange(list.SelectMany(d => d.Errors));

            preview.Groups.Add(new RealCollectionImportGroup
            {
                SourceRowNo = list[0].RowNo,
                Identifier = orphan.Key,
                DetailCount = list.Count,
                DetailAmount = list.Sum(d => d.Amount ?? 0),
                Details = list.Select(d => new RealCollectionImportDetail
                {
                    SourceRowNo = d.RowNo,
                    ProjectId = d.ProjectId,
                    Amount = d.Amount ?? 0,
                    BeginTime = d.BeginTime,
                    EndTime = d.EndTime,
                    Description = d.Description
                }).ToList(),
                CanImport = false,
                Message = string.Join("；", errors)
            });
        }
    }

    private static void ValidateGroups(SageLightDbContext db, RealCollectionImportPreview preview)
    {
        // Task 5 实现逐组业务校验。
    }

    private static bool IsRowEmpty(ExcelWorksheet sheet, int row)
    {
        for (var c = 1; c <= sheet.Dimension!.End.Column; c++)
        {
            if (!IsBlank(sheet.Cells[row, c])) return false;
        }
        return true;
    }

    private static bool IsBlank(ExcelRange cell)
        => string.IsNullOrWhiteSpace(cell.Text) && cell.Value == null;

    private static bool TryReadDecimal(ExcelRange cell, out decimal value)
    {
        switch (cell.Value)
        {
            case decimal d: value = RoundMoney(d); return true;
            case double dbl: value = RoundMoney((decimal)dbl); return true;
            case int i: value = i; return true;
            case long l: value = l; return true;
            case float f: value = RoundMoney((decimal)f); return true;
        }

        var text = (cell.Text ?? "").Trim()
            .Replace("￥", "").Replace("¥", "").Replace(",", "");
        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value)
            || decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out value))
        {
            value = RoundMoney(value);
            return true;
        }
        value = 0;
        return false;
    }

    private static decimal RoundMoney(decimal value)
        => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    private static bool TryReadDate(ExcelRange cell, out DateTime value)
    {
        if (cell.Value is DateTime dt)
        {
            value = dt.Date;
            return true;
        }

        var text = (cell.Text ?? "").Trim();
        var formats = new[]
        {
            "yyyy-MM-dd", "yyyy/M/d", "yyyy-MM-dd HH:mm:ss",
            "yyyy/M/d H:mm:ss", "yyyy年M月d日"
        };
        if (DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out dt)
            || DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.None, out dt))
        {
            value = dt.Date;
            return true;
        }
        value = default;
        return false;
    }

    private static bool TryReadInt(ExcelRange cell, out int value)
    {
        if (cell.Value is double d && d == Math.Floor(d)) { value = (int)d; return true; }
        if (cell.Value is int i) { value = i; return true; }
        if (cell.Value is long l && l is >= int.MinValue and <= int.MaxValue)
        {
            value = (int)l;
            return true;
        }
        return int.TryParse((cell.Text ?? "").Trim(), out value);
    }

    private static bool TryReadByte(ExcelRange cell, out byte value)
    {
        if (TryReadInt(cell, out var i) && i is >= byte.MinValue and <= byte.MaxValue)
        {
            value = (byte)i;
            return true;
        }
        value = 0;
        return false;
    }
```

- [ ] **Step 4: 运行测试确认通过**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImportTests" --no-restore
```

Expected: PASS（Task 2 与 Task 4 的测试全部通过）。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/RealCollectionImportService.cs QQCPA.UITests/RealCollectionImportTests.cs
git commit -m "feat(finance): 实收导入 Excel 解析与分组"
```

---

### Task 5: 逐组业务校验

**Files:**
- Modify: `QQCPA/Services/RealCollectionImportService.cs`
- Test: `QQCPA.UITests/RealCollectionImportTests.cs`

**Interfaces:**
- Produces: `ValidateGroups` 按文件顺序累计 `pendingByProject`，逐组填充 `CanImport` / `Message`
- Consumes: Task 2 的 `ValidateProjectReceivable(..., db, pendingByProject)`

- [ ] **Step 1: 写失败测试**

在 `RealCollectionImportTests.cs` 追加：

```csharp
    [Fact(DisplayName = "TC-RC-IMP-12 明细合计不等于实收金额整组失败")]
    public void Parse_SumMismatch_FailsGroup()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "合计不符", 100m);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 90m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("不等于实收金额", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-13 项目不存在整组失败")]
    public void Parse_UnknownProject_FailsGroup()
    {
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "坏项目", 10m);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", 999999, 10m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("不存在", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-14 项目无合同整组失败")]
    public void Parse_ProjectWithoutContract_FailsGroup()
    {
        var projectId = RealCollectionImportTestData.PickProjectWithoutContract();
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "无合同", 10m);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", projectId, 10m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("没有关联合同", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-15 财务服务项目缺起止时间整组失败")]
    public void Parse_FinancialServiceMissingPeriod_FailsGroup()
    {
        var project = RealCollectionImportTestData.PickProjects(1, financialService: true)[0];
        var path = WriteValidWorkbook(project);
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("开始时间和结束时间", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-16 项目应收超限整组失败")]
    public void Parse_ReceivableExceeded_FailsGroup()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var amount = project.Remaining + 1m;
        var path = WriteValidWorkbook(project, amount: amount);
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("超过项目应收余额", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-17 同文件两组占用同一项目时第二组失败")]
    public void Parse_SameFileCumulativeAllocation_SecondGroupFails()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        // 预留 0.50 元，保证第一组通过、第二组仍有正余额但因 1 元超限而失败。
        var firstAmount = project.Remaining - 0.5m;
        Assert.True(firstAmount > 0);
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "第一组", firstAmount);
            RealCollectionImportTestData.AddRow(real, 3, "A002", "第二组", 1m);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, firstAmount);
            RealCollectionImportTestData.AddRow(detail, 3, "A002", project.ProjectId, 1m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            Assert.True(preview.Groups.Single(g => g.Identifier == "A001").CanImport);
            var second = preview.Groups.Single(g => g.Identifier == "A002");
            Assert.False(second.CanImport);
            Assert.Contains("超过项目应收余额", second.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-18 机构/账户不存在整组失败")]
    public void Parse_InvalidInstitutionAndAccount_FailsGroup()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额", "收款机构ID", "收款账户ID");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "坏机构", 10m, 250, 999999);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("收款机构ID", group.Message);
            Assert.Contains("收款账户ID", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-19 有效机构/账户可通过")]
    public void Parse_ValidInstitutionAndAccount_Passes()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var (institutionId, accountId) = RealCollectionImportTestData.PickInstitutionAndAccount();
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额", "收款机构ID", "收款账户ID");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "有效机构", 10m,
                institutionId, accountId);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            Assert.Equal(1, preview.ImportableCount);
            Assert.Equal(institutionId, preview.Groups.Single().InstitutionId);
            Assert.Equal(accountId, preview.Groups.Single().AccountId);
        }
        finally { File.Delete(path); }
    }
```

- [ ] **Step 2: 运行测试确认失败**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImportTests" --no-restore
```

Expected: FAIL（当前 `ValidateGroups` 为空，坏数据组仍被标记为可导入）。

- [ ] **Step 3: 实现逐组校验**

把 `ValidateGroups` 的空实现替换为：

```csharp
    private static void ValidateGroups(SageLightDbContext db, RealCollectionImportPreview preview)
    {
        var pending = new Dictionary<int, decimal>();
        foreach (var group in preview.Groups)
        {
            if (!group.CanImport) continue;
            var error = ValidateGroup(db, group, pending);
            if (error != null)
            {
                group.CanImport = false;
                group.Message = string.IsNullOrWhiteSpace(group.Message)
                    ? error
                    : group.Message + "；" + error;
                continue;
            }

            foreach (var detail in group.Details)
                pending[detail.ProjectId] =
                    pending.GetValueOrDefault(detail.ProjectId) + detail.Amount;
        }
    }

    private static string? ValidateGroup(SageLightDbContext db, RealCollectionImportGroup group,
        IReadOnlyDictionary<int, decimal>? pendingByProject)
    {
        if (group.Amount is not decimal masterAmount || masterAmount <= 0)
            return "实收金额无效";
        if (group.Details.Count == 0)
            return "未拆分任何明细";

        var errors = new List<string>();
        var sum = group.Details.Sum(d => d.Amount);
        if (sum != masterAmount)
            errors.Add($"明细合计 {sum:F2} 不等于实收金额 {masterAmount:F2}");

        var projectIds = group.Details.Select(d => d.ProjectId).Distinct().ToList();
        var projects = db.ProjBaseInfos.AsNoTracking()
            .Where(p => projectIds.Contains(p.ProjectId))
            .Select(p => new { p.ProjectId, p.ContractId, p.ServiceTypeId, p.Name })
            .ToDictionary(p => p.ProjectId);

        foreach (var detail in group.Details)
        {
            if (!projects.TryGetValue(detail.ProjectId, out var project))
                errors.Add($"项目ID {detail.ProjectId} 不存在");
            else if (project.ContractId <= 0)
                errors.Add($"项目「{project.Name}」没有关联合同");
        }

        var validDetails = group.Details
            .Where(d => projects.ContainsKey(d.ProjectId))
            .ToList();
        if (validDetails.Count > 0)
        {
            var entries = validDetails.Select(d =>
                new RealCollectionSplitService.SplitEntry(
                    projects[d.ProjectId].ContractId, d.ProjectId, d.Amount, 0,
                    d.BeginTime, d.EndTime)).ToList();

            var serviceTypes = projects.Values
                .ToDictionary(p => p.ProjectId, p => p.ServiceTypeId);
            var periodError = RealCollectionSplitService.ValidateFinancialPeriods(
                entries, serviceTypes);
            if (periodError != null) errors.Add(periodError);

            if (sum == masterAmount)
            {
                var receivableError = RealCollectionSplitService.ValidateProjectReceivable(
                    entries, realCollectionId: 0, db: db,
                    pendingByProject: pendingByProject);
                if (receivableError != null) errors.Add(receivableError);
            }
        }

        if (group.InstitutionId is byte institutionId
            && !db.SysInstitutions.AsNoTracking()
                .Any(i => i.InstitutionId == institutionId))
            errors.Add($"收款机构ID {institutionId} 不存在");

        if (group.AccountId is int accountId
            && !db.BankAccounts.AsNoTracking()
                .Any(a => a.AccountId == accountId))
            errors.Add($"收款账户ID {accountId} 不存在");

        return errors.Count == 0 ? null : string.Join("；", errors);
    }
```

- [ ] **Step 4: 运行测试确认通过**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImportTests" --no-restore
```

Expected: PASS。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/RealCollectionImportService.cs QQCPA.UITests/RealCollectionImportTests.cs
git commit -m "feat(finance): 实收导入逐组校验与累计应收校验"
```

---

### Task 6: 按实收单事务提交

**Files:**
- Modify: `QQCPA/Services/RealCollectionImportService.cs`
- Test: `QQCPA.UITests/RealCollectionImportTests.cs`

**Interfaces:**
- Consumes: `RealCollectionSplitService.ApplyPendingDetails`、`FinanceNumberService`
- Produces: `RealCollectionImportService.Commit(preview, userId, progress)`
- Produces: `RealCollectionImportResultRow` 每张实收单的实际结果

- [ ] **Step 1: 写失败测试**

在 `RealCollectionImportTests.cs` 追加：

```csharp
    private const string ImportTitlePrefix = "UITEST_导入_";

    [Fact(DisplayName = "TC-RC-IMP-20 提交写入主表与明细并生成已收编号")]
    public void Commit_WritesMasterAndDetails()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var title = ImportTitlePrefix + Guid.NewGuid().ToString("N")[..8];
        var path = WriteValidWorkbook(project, amount: 10m, title: title);
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var result = RealCollectionImportService.Commit(preview, userId: 1);

            var row = result.Rows.Single();
            Assert.True(row.IsSuccess);
            Assert.NotNull(row.RealCollectionId);

            using var db = new SageLightDbContext();
            var master = db.FinaRealCollections.AsNoTracking()
                .Single(r => r.RealCollectionId == row.RealCollectionId!.Value);
            Assert.Equal(title, master.Title);
            Assert.Equal(10m, master.Amount);
            Assert.Equal(DateTime.Today, master.RealCollectionTime!.Value.Date);

            var detail = db.FinaHasReceiveds.AsNoTracking()
                .Single(h => h.RealCollectionId == master.RealCollectionId);
            Assert.Equal(project.ProjectId, detail.ProjectId);
            Assert.Equal(project.ContractId, detail.ContractId);
            Assert.Equal(10m, detail.Amount);
            Assert.Equal(10m, detail.BalanceAmount);
            Assert.Equal(project.Name, detail.Title);
            Assert.StartsWith("SK", detail.HasReceivedNumber);
            Assert.Equal(master.RealCollectionTime, detail.PaymentsReceivedDate);
        }
        finally
        {
            File.Delete(path);
            RealCollectionImportTestData.CleanupByTitlePrefix(ImportTitlePrefix);
        }
    }

    [Fact(DisplayName = "TC-RC-IMP-21 部分成功只写入合法组")]
    public void Commit_PartialSuccess_WritesOnlyValidGroup()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var goodTitle = ImportTitlePrefix + "好_" + Guid.NewGuid().ToString("N")[..6];
        var badTitle = ImportTitlePrefix + "坏_" + Guid.NewGuid().ToString("N")[..6];
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", goodTitle, 10m);
            RealCollectionImportTestData.AddRow(real, 3, "A002", badTitle, 100m);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
            RealCollectionImportTestData.AddRow(detail, 3, "A002", project.ProjectId, 90m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var result = RealCollectionImportService.Commit(preview, userId: 1);

            Assert.Equal(1, result.Success);
            Assert.Equal(1, result.Fail);

            using var db = new SageLightDbContext();
            Assert.True(db.FinaRealCollections.AsNoTracking().Any(r => r.Title == goodTitle));
            Assert.False(db.FinaRealCollections.AsNoTracking().Any(r => r.Title == badTitle));
        }
        finally
        {
            File.Delete(path);
            RealCollectionImportTestData.CleanupByTitlePrefix(ImportTitlePrefix);
        }
    }

    [Fact(DisplayName = "TC-RC-IMP-22 提交前复校验失败不留下无明细主表")]
    public void Commit_RevalidationFailure_LeavesNoOrphanMaster()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var title = ImportTitlePrefix + "复校验_" + Guid.NewGuid().ToString("N")[..6];
        var path = WriteValidWorkbook(project, amount: 10m, title: title);
        int? consumedId = null;
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            Assert.Equal(1, preview.ImportableCount);

            // 预览后把项目剩余应收全部占掉，使提交前复校验失败。
            using (var db = new SageLightDbContext())
            {
                var consumed = new QQCPA.Models.FinaHasReceived
                {
                    ProjectId = project.ProjectId,
                    Amount = project.Remaining,
                    BalanceAmount = project.Remaining,
                    Title = ImportTitlePrefix + "占用",
                    CreateTime = DateTime.Now
                };
                db.FinaHasReceiveds.Add(consumed);
                db.SaveChanges();
                consumedId = consumed.HasReceivedId;
            }

            var result = RealCollectionImportService.Commit(preview, userId: 1);
            Assert.False(result.Rows.Single().IsSuccess);

            using (var db = new SageLightDbContext())
                Assert.False(db.FinaRealCollections.AsNoTracking()
                    .Any(r => r.Title == title));
        }
        finally
        {
            if (consumedId.HasValue)
            {
                using var db = new SageLightDbContext();
                var row = db.FinaHasReceiveds.Find(consumedId.Value);
                if (row != null)
                {
                    db.FinaHasReceiveds.Remove(row);
                    db.SaveChanges();
                }
            }
            File.Delete(path);
            RealCollectionImportTestData.CleanupByTitlePrefix(ImportTitlePrefix);
        }
    }

    private sealed class CollectProgress : IProgress<RealCollectionImportProgress>
    {
        public List<RealCollectionImportProgress> Items { get; } = new();
        public void Report(RealCollectionImportProgress value) => Items.Add(value);
    }

    [Fact(DisplayName = "TC-RC-IMP-23 提交进度按可导入组报告")]
    public void Commit_ReportsProgress()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var title = ImportTitlePrefix + "进度_" + Guid.NewGuid().ToString("N")[..6];
        var path = WriteValidWorkbook(project, amount: 10m, title: title);
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var progress = new CollectProgress();
            RealCollectionImportService.Commit(preview, userId: 1, progress: progress);

            Assert.Contains(progress.Items, p => p.Total == 1);
            Assert.Equal(1, progress.Items.Last().Done);
        }
        finally
        {
            File.Delete(path);
            RealCollectionImportTestData.CleanupByTitlePrefix(ImportTitlePrefix);
        }
    }
```

- [ ] **Step 2: 运行测试确认失败**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImportTests" --no-restore
```

Expected: FAIL（`Commit` 抛 `NotImplementedException`）。

- [ ] **Step 3: 实现提交**

在 `RealCollectionImportService.cs` 中，用以下实现替换 `Commit` 的 `NotImplementedException`，并追加私有方法：

```csharp
    public static RealCollectionImportResult Commit(RealCollectionImportPreview preview,
        int userId, IProgress<RealCollectionImportProgress>? progress = null)
    {
        var rows = new List<RealCollectionImportResultRow>();
        var total = preview.Groups.Count(g => g.CanImport);
        var done = 0;

        using var db = new SageLightDbContext();
        foreach (var group in preview.Groups)
        {
            if (!group.CanImport)
            {
                rows.Add(ToFailureRow(group));
                continue;
            }

            progress?.Report(new RealCollectionImportProgress(done, total,
                $"正在导入：{group.Identifier} {group.Title}"));
            rows.Add(CommitOne(db, group, userId));
            done++;
        }

        progress?.Report(new RealCollectionImportProgress(done, total, ""));
        return new RealCollectionImportResult { Rows = rows };
    }

    private static RealCollectionImportResultRow ToFailureRow(
        RealCollectionImportGroup group, string? message = null)
        => new()
        {
            Identifier = group.Identifier,
            Title = group.Title,
            Amount = group.Amount,
            DetailCount = group.DetailCount,
            DetailAmount = group.DetailAmount,
            RealCollectionId = null,
            IsSuccess = false,
            Message = Truncate(message ?? group.Message, 1000)
        };

    private static RealCollectionImportResultRow CommitOne(
        SageLightDbContext db, RealCollectionImportGroup group, int userId)
    {
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? tx = null;
        try
        {
            tx = db.Database.BeginTransaction();

            var error = ValidateGroup(db, group, pendingByProject: null);
            if (error != null)
            {
                tx.Rollback();
                return ToFailureRow(group, error);
            }

            var projectIds = group.Details.Select(d => d.ProjectId).Distinct().ToList();
            var projects = db.ProjBaseInfos.AsNoTracking()
                .Where(p => projectIds.Contains(p.ProjectId))
                .Select(p => new { p.ProjectId, p.ContractId, p.Name })
                .ToDictionary(p => p.ProjectId);

            var receivedDate = group.RealCollectionDate ?? DateTime.Today;
            var master = new FinaRealCollection
            {
                Title = group.Title,
                Amount = group.Amount,
                RealCollectionTime = receivedDate,
                InstitutionId = group.InstitutionId,
                AccountId = group.AccountId,
                SerialNumber = group.SerialNumber,
                Description = group.Description,
                CreateTime = DateTime.Now,
                CreateUserId = userId,
                RelationId = Guid.NewGuid().ToString()
            };
            db.FinaRealCollections.Add(master);
            db.SaveChanges();

            var details = group.Details.Select(d => new FinaHasReceived
            {
                HasReceivedId = 0,
                ContractId = projects[d.ProjectId].ContractId,
                ProjectId = d.ProjectId,
                Amount = d.Amount,
                BalanceAmount = d.Amount,
                BeginTime = d.BeginTime,
                EndTime = d.EndTime,
                Description = d.Description,
                Title = Truncate(projects[d.ProjectId].Name ?? "", 100)
            }).ToList();

            RealCollectionSplitService.ApplyPendingDetails(
                db, master.RealCollectionId, details, receivedDate, userId);

            tx.Commit();
            db.ChangeTracker.Clear();
            return new RealCollectionImportResultRow
            {
                Identifier = group.Identifier,
                Title = group.Title,
                Amount = group.Amount,
                DetailCount = group.DetailCount,
                DetailAmount = group.DetailAmount,
                RealCollectionId = master.RealCollectionId,
                IsSuccess = true,
                Message = ""
            };
        }
        catch (Exception ex)
        {
            try { tx?.Rollback(); } catch { }
            db.ChangeTracker.Clear();
            return ToFailureRow(group, ex.Message);
        }
        finally
        {
            tx?.Dispose();
        }
    }

    private static string Truncate(string? value, int max)
        => string.IsNullOrEmpty(value) || value.Length <= max ? value ?? "" : value[..max];
```

- [ ] **Step 4: 运行测试确认通过**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImportTests" --no-restore
```

Expected: PASS。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/RealCollectionImportService.cs QQCPA.UITests/RealCollectionImportTests.cs
git commit -m "feat(finance): 实收导入按单事务提交"
```

---

### Task 7: 导入日志服务与导出

**Files:**
- Create: `QQCPA/Services/RealCollectionImportLogService.cs`
- Test: `QQCPA.UITests/RealCollectionImportLogTests.cs`

**Interfaces:**
- Produces:
  - `RealCollectionImportLogService.ModuleCode = "004002003"`
  - `CanUse(bool isLoggedIn, bool isSuperUser, bool hasPermission)` / `CanUse(SageLightDbContext db)`
  - `SaveBatch(result, fileName, userId, userName)`
  - `LoadBatches()` / `LoadDetails(batchId)`
  - `ExportBatch(batchId, path)` / `ExportResult(result, fileName, path)`

- [ ] **Step 1: 写失败测试**

`QQCPA.UITests/RealCollectionImportLogTests.cs`：

```csharp
using System;
using System.IO;
using System.Linq;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class RealCollectionImportLogTests
{
    public RealCollectionImportLogTests() => TestConfigBootstrap.Ensure();

    private static RealCollectionImportResult BuildResult()
        => new()
        {
            Rows = new[]
            {
                new RealCollectionImportResultRow
                {
                    Identifier = "A001", Title = "UITEST_导入_日志",
                    Amount = 10m, DetailCount = 1, DetailAmount = 10m,
                    RealCollectionId = 123, IsSuccess = true, Message = ""
                },
                new RealCollectionImportResultRow
                {
                    Identifier = "A002", Title = "UITEST_导入_日志失败",
                    Amount = 100m, DetailCount = 1, DetailAmount = 90m,
                    RealCollectionId = null, IsSuccess = false,
                    Message = "明细合计 90.00 不等于实收金额 100.00"
                }
            }
        };

    [Fact(DisplayName = "TC-RC-IMP-LOG-01 批次头与明细落库")]
    public void SaveBatch_PersistsHeaderAndDetails()
    {
        var batchId = RealCollectionImportLogService.SaveBatch(
            BuildResult(), "UITEST_导入_日志.xlsx", 1, "tester");
        try
        {
            var header = RealCollectionImportLogService.LoadBatches()
                .Single(b => b.BatchId == batchId);
            Assert.Equal(2, header.TotalCount);
            Assert.Equal(1, header.SuccessCount);
            Assert.Equal(1, header.FailCount);
            Assert.Equal("tester", header.UserName);
            Assert.Equal("UITEST_导入_日志.xlsx", header.FileName);

            var details = RealCollectionImportLogService.LoadDetails(batchId);
            Assert.Equal(2, details.Count);
            Assert.True(details[0].IsSuccess);
            Assert.Equal(123, details[0].RealCollectionId);
            Assert.False(details[1].IsSuccess);
            Assert.Contains("不等于实收金额", details[1].Message);
            Assert.Equal("失败", details[1].ResultText);
        }
        finally
        {
            DeleteBatch(batchId);
        }
    }

    [Fact(DisplayName = "TC-RC-IMP-LOG-02 导出当前批次 Excel")]
    public void ExportBatch_WritesExcel()
    {
        var batchId = RealCollectionImportLogService.SaveBatch(
            BuildResult(), "UITEST_导入_日志.xlsx", 1, "tester");
        var path = Path.Combine(Path.GetTempPath(), $"rc-log-{Guid.NewGuid():N}.xlsx");
        try
        {
            RealCollectionImportLogService.ExportBatch(batchId, path);
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var pkg = new ExcelPackage(new FileInfo(path));
            var sheet = pkg.Workbook.Worksheets["导入日志"];
            Assert.Equal("标识", sheet.Cells[1, 1].Text);
            Assert.Equal("A001", sheet.Cells[2, 1].Text);
            Assert.Equal("成功", sheet.Cells[2, 7].Text);
            Assert.Equal("A002", sheet.Cells[3, 1].Text);
            Assert.Equal("失败", sheet.Cells[3, 7].Text);
            Assert.Contains("不等于实收金额", sheet.Cells[3, 8].Text);
        }
        finally
        {
            DeleteBatch(batchId);
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact(DisplayName = "TC-RC-IMP-LOG-03 日志权限纯函数规则")]
    public void CanUse_PureRules()
    {
        Assert.True(RealCollectionImportLogService.CanUse(false, false, false));
        Assert.True(RealCollectionImportLogService.CanUse(true, true, false));
        Assert.True(RealCollectionImportLogService.CanUse(true, false, true));
        Assert.False(RealCollectionImportLogService.CanUse(true, false, false));
    }

    private static void DeleteBatch(int batchId)
    {
        using var db = new SageLightDbContext();
        db.SysRealCollectionImportBatchDetails
            .RemoveRange(db.SysRealCollectionImportBatchDetails.Where(d => d.BatchId == batchId));
        db.SysRealCollectionImportBatches
            .RemoveRange(db.SysRealCollectionImportBatches.Where(b => b.BatchId == batchId));
        db.SaveChanges();
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImportLogTests" --no-restore
```

Expected: 编译失败（`RealCollectionImportLogService` 不存在）。

- [ ] **Step 3: 实现日志服务**

`QQCPA/Services/RealCollectionImportLogService.cs`：

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;

namespace QQCPA.Services;

/// <summary>实收批量导入批次日志：保存、查询、导出、权限判定。</summary>
public static class RealCollectionImportLogService
{
    /// <summary>导入日志权限模块码（Sys_Module 004002003）。</summary>
    public const string ModuleCode = "004002003";

    public static bool CanUse(bool isLoggedIn, bool isSuperUser, bool hasPermission)
        => !isLoggedIn || isSuperUser || hasPermission;

    public static bool CanUse(SageLightDbContext db)
        => CanUse(Session.IsLoggedIn, ProjectFilePermission.IsSuperUser(db),
                  Session.HasPermission(ModuleCode));

    public static int SaveBatch(RealCollectionImportResult result, string fileName,
        int? userId, string userName)
    {
        using var db = new SageLightDbContext();
        using var tx = db.Database.BeginTransaction();
        try
        {
            var header = new SysRealCollectionImportBatch
            {
                CreateTime = DateTime.Now,
                UserId = userId,
                UserName = Truncate(userName, 50),
                FileName = Truncate(fileName, 260),
                TotalCount = result.Total,
                SuccessCount = result.Success,
                FailCount = result.Fail
            };
            db.SysRealCollectionImportBatches.Add(header);
            db.SaveChanges();

            foreach (var chunk in result.Rows.Chunk(1000))
            {
                db.SysRealCollectionImportBatchDetails.AddRange(
                    chunk.Select(r => new SysRealCollectionImportBatchDetail
                    {
                        BatchId = header.BatchId,
                        Identifier = Truncate(r.Identifier, 50),
                        Title = Truncate(r.Title, 100),
                        Amount = r.Amount,
                        DetailCount = r.DetailCount,
                        DetailAmount = r.DetailAmount,
                        RealCollectionId = r.RealCollectionId,
                        IsSuccess = r.IsSuccess,
                        Message = Truncate(r.Message, 1000)
                    }));
                db.SaveChanges();
                db.ChangeTracker.Clear();
            }

            tx.Commit();
            return header.BatchId;
        }
        catch
        {
            try { tx.Rollback(); } catch { }
            throw;
        }
    }

    public static List<SysRealCollectionImportBatch> LoadBatches()
    {
        using var db = new SageLightDbContext();
        return db.SysRealCollectionImportBatches.AsNoTracking()
            .OrderByDescending(b => b.BatchId)
            .ToList();
    }

    public static List<SysRealCollectionImportBatchDetail> LoadDetails(int batchId)
    {
        using var db = new SageLightDbContext();
        return db.SysRealCollectionImportBatchDetails.AsNoTracking()
            .Where(d => d.BatchId == batchId)
            .OrderBy(d => d.DetailId)
            .ToList();
    }

    public static void ExportBatch(int batchId, string path)
    {
        using var db = new SageLightDbContext();
        var batch = db.SysRealCollectionImportBatches.AsNoTracking()
            .FirstOrDefault(b => b.BatchId == batchId);
        Export(LoadDetails(batchId).Select(d => new LogRow(
            d.Identifier ?? "", d.Title ?? "", d.Amount, d.DetailCount,
            d.DetailAmount, d.RealCollectionId, d.IsSuccess, d.Message ?? "")),
            batch?.FileName ?? "", path);
    }

    public static void ExportResult(RealCollectionImportResult result,
        string fileName, string path)
        => Export(result.Rows.Select(r => new LogRow(
            r.Identifier, r.Title, r.Amount, r.DetailCount,
            r.DetailAmount, r.RealCollectionId, r.IsSuccess, r.Message)), fileName, path);

    private sealed record LogRow(string Identifier, string Title, decimal? Amount,
        int DetailCount, decimal? DetailAmount, int? RealCollectionId,
        bool IsSuccess, string Message);

    private static void Export(IEnumerable<LogRow> rows, string fileName, string path)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        using var pkg = new ExcelPackage();
        var sheet = pkg.Workbook.Worksheets.Add("导入日志");
        var headers = new[]
        {
            "标识", "实收内容", "金额", "明细数", "明细合计",
            "实收单ID", "结果", "失败原因"
        };
        for (var i = 0; i < headers.Length; i++)
        {
            var cell = sheet.Cells[1, i + 1];
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
            cell.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.LightGray);
        }

        var row = 2;
        foreach (var item in rows)
        {
            sheet.Cells[row, 1].Value = item.Identifier;
            sheet.Cells[row, 2].Value = item.Title;
            if (item.Amount.HasValue)
            {
                sheet.Cells[row, 3].Value = item.Amount.Value;
                sheet.Cells[row, 3].Style.Numberformat.Format = "N2";
            }
            sheet.Cells[row, 4].Value = item.DetailCount;
            if (item.DetailAmount.HasValue)
            {
                sheet.Cells[row, 5].Value = item.DetailAmount.Value;
                sheet.Cells[row, 5].Style.Numberformat.Format = "N2";
            }
            if (item.RealCollectionId.HasValue)
                sheet.Cells[row, 6].Value = item.RealCollectionId.Value;
            sheet.Cells[row, 7].Value = item.IsSuccess ? "成功" : "失败";
            sheet.Cells[row, 8].Value = item.Message;
            row++;
        }

        sheet.View.FreezePanes(2, 1);
        sheet.Cells[1, 1, Math.Min(row, 200), headers.Length].AutoFitColumns(10, 60);
        if (!string.IsNullOrWhiteSpace(fileName))
            sheet.Cells[1, 1].AddComment($"导入文件：{fileName}", "QQCPA");
        pkg.SaveAs(new FileInfo(path));
    }

    private static string Truncate(string? value, int max)
        => string.IsNullOrEmpty(value) || value.Length <= max ? value ?? "" : value[..max];
}
```

- [ ] **Step 4: 运行测试确认通过**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImportLogTests" --no-restore
```

Expected: PASS。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/RealCollectionImportLogService.cs QQCPA.UITests/RealCollectionImportLogTests.cs
git commit -m "feat(finance): 实收导入日志服务与导出"
```

---

### Task 8: 导入日志窗口

**Files:**
- Create: `QQCPA/Views/FinanceManagement/RealCollectionImportLogWindow.xaml`
- Create: `QQCPA/Views/FinanceManagement/RealCollectionImportLogWindow.xaml.cs`
- Test: `QQCPA.UITests/RealCollectionImportWindowTests.cs`

**Interfaces:**
- Consumes: `RealCollectionImportLogService`、`RealCollectionImportResult`
- Produces:
  - `RealCollectionImportLogWindow(int? initialBatchId)`
  - `RealCollectionImportLogWindow(RealCollectionImportResult result, string fileName)`
  - 直测钩子 `BatchItemsForTest` / `DetailItemsForTest` / `SelectedBatchForTest`

- [ ] **Step 1: 写失败测试**

`QQCPA.UITests/RealCollectionImportWindowTests.cs`：

```csharp
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using QQCPA.Data;
using QQCPA.Services;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class RealCollectionImportWindowTests
{
    public RealCollectionImportWindowTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-RC-IMP-WIN-01 兜底模式显示本次结果")]
    public void LogWindow_FallbackMode_ShowsSyntheticBatch()
    {
        var result = new RealCollectionImportResult
        {
            Rows = new[]
            {
                new RealCollectionImportResultRow
                {
                    Identifier = "A001", Title = "UITEST_导入_窗口",
                    Amount = 10m, DetailCount = 1, DetailAmount = 10m,
                    RealCollectionId = 1, IsSuccess = true, Message = ""
                }
            }
        };

        var counts = RealCollectionImportTestData.RunOnSta(() =>
        {
            var window = new RealCollectionImportLogWindow(result, "test.xlsx");
            try
            {
                // x:Name 字段是 internal（本仓没有 InternalsVisibleTo），测试用 FindName。
                var refresh = (DevExpress.Xpf.Core.SimpleButton)window.FindName("BtnRefresh");
                return (
                    BatchCount: window.BatchItemsForTest.Cast<object>().Count(),
                    DetailCount: window.DetailItemsForTest.Cast<object>().Count(),
                    RefreshEnabled: refresh.IsEnabled);
            }
            finally { window.Close(); }
        });

        Assert.Equal(1, counts.BatchCount);
        Assert.Equal(1, counts.DetailCount);
        Assert.False(counts.RefreshEnabled);
    }

    [Fact(DisplayName = "TC-RC-IMP-WIN-02 历史模式选中指定批次")]
    public void LogWindow_HistoryMode_SelectsBatch()
    {
        var result = new RealCollectionImportResult
        {
            Rows = new[]
            {
                new RealCollectionImportResultRow
                {
                    Identifier = "A001", Title = "UITEST_导入_历史",
                    Amount = 10m, DetailCount = 1, DetailAmount = 10m,
                    RealCollectionId = 2, IsSuccess = true, Message = ""
                }
            }
        };
        var batchId = RealCollectionImportLogService.SaveBatch(result, "history.xlsx", 1, "tester");
        try
        {
            var state = RealCollectionImportTestData.RunOnSta(() =>
            {
                var window = new RealCollectionImportLogWindow(batchId);
                try
                {
                    return (
                        Selected: window.SelectedBatchForTest?.BatchId,
                        DetailCount: window.DetailItemsForTest.Cast<object>().Count());
                }
                finally { window.Close(); }
            });

            Assert.Equal(batchId, state.Selected);
            Assert.Equal(1, state.DetailCount);
        }
        finally
        {
            using var db = new SageLightDbContext();
            db.SysRealCollectionImportBatchDetails
                .RemoveRange(db.SysRealCollectionImportBatchDetails.Where(d => d.BatchId == batchId));
            db.SysRealCollectionImportBatches
                .RemoveRange(db.SysRealCollectionImportBatches.Where(b => b.BatchId == batchId));
            db.SaveChanges();
        }
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImportWindowTests" --no-restore
```

Expected: 编译失败（窗口不存在）。

- [ ] **Step 3: 写窗口 XAML**

`QQCPA/Views/FinanceManagement/RealCollectionImportLogWindow.xaml`：

```xml
<Window x:Class="QQCPA.Views.FinanceManagement.RealCollectionImportLogWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:dx="http://schemas.devexpress.com/winfx/2008/xaml/core"
        xmlns:dxg="http://schemas.devexpress.com/winfx/2008/xaml/grid"
        xmlns:dxe="http://schemas.devexpress.com/winfx/2008/xaml/editors"
        Title="实收导入日志" Width="1000" Height="650"
        WindowStartupLocation="CenterOwner" ShowInTaskbar="False">
    <Grid Margin="8">
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="2*"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="3*"/>
        </Grid.RowDefinitions>

        <StackPanel Grid.Row="0" Orientation="Horizontal" Margin="0,0,0,5">
            <dx:SimpleButton x:Name="BtnRefresh" Content="刷新" Width="70" Height="26"
                             Click="BtnRefresh_Click"/>
            <dx:SimpleButton x:Name="BtnDownload" Content="导出当前批次" Width="110" Height="26"
                             Margin="5,0,0,0" Click="BtnDownload_Click"/>
            <dx:SimpleButton x:Name="BtnClose" Content="关闭" Width="70" Height="26"
                             Margin="5,0,0,0" Click="BtnClose_Click"/>
        </StackPanel>

        <dxg:GridControl Grid.Row="1" x:Name="gridBatches" AutoPopulateColumns="False"
                         CurrentItemChanged="GridBatches_CurrentItemChanged">
            <dxg:GridControl.View>
                <dxg:TableView AllowEditing="False" ShowGroupPanel="False" NavigationStyle="Row"/>
            </dxg:GridControl.View>
            <dxg:GridControl.Columns>
                <dxg:GridColumn FieldName="BatchId" Header="批次" Width="60"/>
                <dxg:GridColumn FieldName="CreateTime" Header="时间" Width="140">
                    <dxg:GridColumn.EditSettings>
                        <dxe:DateEditSettings DisplayFormat="yyyy-MM-dd HH:mm"/>
                    </dxg:GridColumn.EditSettings>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="UserName" Header="操作人" Width="80"/>
                <dxg:GridColumn FieldName="FileName" Header="文件" Width="240"/>
                <dxg:GridColumn FieldName="TotalCount" Header="总数" Width="60"/>
                <dxg:GridColumn FieldName="SuccessCount" Header="成功" Width="60"/>
                <dxg:GridColumn FieldName="FailCount" Header="失败" Width="60"/>
            </dxg:GridControl.Columns>
        </dxg:GridControl>

        <TextBlock Grid.Row="2" Text="导入明细" FontWeight="Bold" Margin="0,6,0,3"/>

        <dxg:GridControl Grid.Row="3" x:Name="gridDetails" AutoPopulateColumns="False">
            <dxg:GridControl.View>
                <dxg:TableView AllowEditing="False" ShowGroupPanel="False" NavigationStyle="Row"/>
            </dxg:GridControl.View>
            <dxg:GridControl.Columns>
                <dxg:GridColumn FieldName="Identifier" Header="标识" Width="90"/>
                <dxg:GridColumn FieldName="Title" Header="实收内容" Width="180"/>
                <dxg:GridColumn FieldName="Amount" Header="金额" Width="100">
                    <dxg:GridColumn.EditSettings>
                        <dxe:TextEditSettings Mask="N2" MaskType="Numeric"/>
                    </dxg:GridColumn.EditSettings>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="DetailCount" Header="明细数" Width="70"/>
                <dxg:GridColumn FieldName="DetailAmount" Header="明细合计" Width="100">
                    <dxg:GridColumn.EditSettings>
                        <dxe:TextEditSettings Mask="N2" MaskType="Numeric"/>
                    </dxg:GridColumn.EditSettings>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="RealCollectionId" Header="实收单ID" Width="90"/>
                <dxg:GridColumn FieldName="ResultText" Header="结果" Width="60"/>
                <dxg:GridColumn FieldName="Message" Header="失败原因" Width="260"/>
            </dxg:GridControl.Columns>
        </dxg:GridControl>
    </Grid>
</Window>
```

- [ ] **Step 4: 写窗口代码**

`QQCPA/Views/FinanceManagement/RealCollectionImportLogWindow.xaml.cs`：

```csharp
using DevExpress.Xpf.Grid;
using Microsoft.Win32;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.FinanceManagement;

/// <summary>实收导入日志：上方批次历史、下方选中批次明细；支持本次结果的兜底展示。</summary>
public partial class RealCollectionImportLogWindow : Window
{
    private bool _suppressDetailLoad;
    private readonly RealCollectionImportResult? _fallbackResult;
    private readonly string _fallbackFileName = "";

    public RealCollectionImportLogWindow() : this(null) { }

    public RealCollectionImportLogWindow(int? initialBatchId)
    {
        InitializeComponent();
        LoadBatches(initialBatchId);
    }

    public RealCollectionImportLogWindow(RealCollectionImportResult result, string fileName)
    {
        InitializeComponent();
        _fallbackResult = result;
        _fallbackFileName = fileName;
        BtnRefresh.IsEnabled = false;

        gridBatches.ItemsSource = new[]
        {
            new SysRealCollectionImportBatch
            {
                BatchId = 0,
                CreateTime = DateTime.Now,
                FileName = fileName,
                TotalCount = result.Total,
                SuccessCount = result.Success,
                FailCount = result.Fail
            }
        };
        gridDetails.ItemsSource = result.Rows.Select(r => new SysRealCollectionImportBatchDetail
        {
            Identifier = r.Identifier,
            Title = r.Title,
            Amount = r.Amount,
            DetailCount = r.DetailCount,
            DetailAmount = r.DetailAmount,
            RealCollectionId = r.RealCollectionId,
            IsSuccess = r.IsSuccess,
            Message = r.Message
        }).ToList();
    }

    public void LoadBatches(int? selectBatchId = null)
    {
        var batches = RealCollectionImportLogService.LoadBatches();
        gridBatches.ItemsSource = batches;

        var target = selectBatchId.HasValue
            ? batches.FirstOrDefault(b => b.BatchId == selectBatchId.Value)
            : null;
        target ??= batches.FirstOrDefault();
        if (target == null)
        {
            gridDetails.ItemsSource = null;
            return;
        }

        _suppressDetailLoad = true;
        try { gridBatches.SelectedItem = target; }
        finally { _suppressDetailLoad = false; }

        gridDetails.ItemsSource = RealCollectionImportLogService.LoadDetails(target.BatchId);
    }

    private void GridBatches_CurrentItemChanged(object sender, CurrentItemChangedEventArgs e)
    {
        if (_suppressDetailLoad || _fallbackResult != null) return;
        gridDetails.ItemsSource = e.NewItem is SysRealCollectionImportBatch batch
            ? RealCollectionImportLogService.LoadDetails(batch.BatchId)
            : null;
    }

    public void DownloadLog()
    {
        var dialog = new SaveFileDialog
        {
            Filter = "Excel Files (*.xlsx)|*.xlsx",
            FileName = _fallbackResult != null
                ? $"实收导入日志_本次_{DateTime.Now:yyyyMMddHHmm}.xlsx"
                : $"实收导入日志_{((gridBatches.SelectedItem as SysRealCollectionImportBatch)?.BatchId ?? 0)}_{DateTime.Now:yyyyMMddHHmm}.xlsx"
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            if (_fallbackResult != null)
            {
                RealCollectionImportLogService.ExportResult(
                    _fallbackResult, _fallbackFileName, dialog.FileName);
            }
            else if (gridBatches.SelectedItem is SysRealCollectionImportBatch batch)
            {
                RealCollectionImportLogService.ExportBatch(batch.BatchId, dialog.FileName);
            }
            else
            {
                MessageBox.Show("请先选择一个批次", "提示");
                return;
            }

            MessageBox.Show("导出成功", "提示");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导出失败：{ex.Message}", "提示");
        }
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e)
        => LoadBatches((gridBatches.SelectedItem as SysRealCollectionImportBatch)?.BatchId);

    private void BtnDownload_Click(object sender, RoutedEventArgs e) => DownloadLog();

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    public IEnumerable BatchItemsForTest => gridBatches.ItemsSource as IEnumerable;

    public IEnumerable DetailItemsForTest => gridDetails.ItemsSource as IEnumerable;

    public SysRealCollectionImportBatch? SelectedBatchForTest
        => gridBatches.SelectedItem as SysRealCollectionImportBatch;
}
```

- [ ] **Step 5: 运行测试确认通过**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImportWindowTests" --no-restore
```

Expected: PASS。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Views/FinanceManagement/RealCollectionImportLogWindow.xaml \
  QQCPA/Views/FinanceManagement/RealCollectionImportLogWindow.xaml.cs \
  QQCPA.UITests/RealCollectionImportWindowTests.cs
git commit -m "feat(finance): 实收导入日志窗口"
```

---

### Task 9: 导入预览窗口

**Files:**
- Create: `QQCPA/Views/FinanceManagement/RealCollectionImportPreviewWindow.xaml`
- Create: `QQCPA/Views/FinanceManagement/RealCollectionImportPreviewWindow.xaml.cs`
- Test: `QQCPA.UITests/RealCollectionImportWindowTests.cs`

**Interfaces:**
- Consumes: `RealCollectionImportPreview`
- Produces: `RealCollectionImportPreviewWindow(preview)`，确认返回 `DialogResult = true`
- Produces: `PreviewForTest` / `RowsForTest`

- [ ] **Step 1: 写失败测试**

在 `RealCollectionImportWindowTests.cs` 追加：

```csharp
    [Fact(DisplayName = "TC-RC-IMP-WIN-03 预览窗口显示汇总与可导入状态")]
    public void PreviewWindow_ShowsSummaryAndRows()
    {
        var preview = new RealCollectionImportPreview
        {
            Groups = new List<RealCollectionImportGroup>
            {
                new()
                {
                    Identifier = "A001", Title = "可导入", Amount = 10m,
                    DetailCount = 1, DetailAmount = 10m, CanImport = true
                },
                new()
                {
                    Identifier = "A002", Title = "失败", Amount = 100m,
                    DetailCount = 1, DetailAmount = 90m, CanImport = false,
                    Message = "明细合计 90.00 不等于实收金额 100.00"
                }
            }
        };

        var state = RealCollectionImportTestData.RunOnSta(() =>
        {
            var window = new RealCollectionImportPreviewWindow(preview);
            try
            {
                // x:Name 字段是 internal（本仓没有 InternalsVisibleTo），测试用 FindName。
                var summary = (System.Windows.Controls.TextBlock)window.FindName("TxtSummary");
                var confirm = (DevExpress.Xpf.Core.SimpleButton)window.FindName("BtnConfirm");
                return (
                    Rows: window.RowsForTest.Count,
                    Summary: summary.Text,
                    ConfirmEnabled: confirm.IsEnabled);
            }
            finally { window.Close(); }
        });

        Assert.Equal(2, state.Rows);
        Assert.Contains("可导入 1", state.Summary);
        Assert.Contains("失败 1", state.Summary);
        Assert.True(state.ConfirmEnabled);
    }

    [Fact(DisplayName = "TC-RC-IMP-WIN-04 无任何可导入组时禁用确认")]
    public void PreviewWindow_NoImportable_DisablesConfirm()
    {
        var preview = new RealCollectionImportPreview
        {
            Groups = new List<RealCollectionImportGroup>
            {
                new()
                {
                    Identifier = "A001", Title = "失败", Amount = 100m,
                    DetailCount = 1, DetailAmount = 90m, CanImport = false,
                    Message = "明细合计 90.00 不等于实收金额 100.00"
                }
            }
        };

        var enabled = RealCollectionImportTestData.RunOnSta(() =>
        {
            var window = new RealCollectionImportPreviewWindow(preview);
            try
            {
                var confirm = (DevExpress.Xpf.Core.SimpleButton)window.FindName("BtnConfirm");
                return confirm.IsEnabled;
            }
            finally { window.Close(); }
        });

        Assert.False(enabled);
    }
```

- [ ] **Step 2: 运行测试确认失败**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~PreviewWindow" --no-restore
```

Expected: 编译失败（预览窗口不存在）。

- [ ] **Step 3: 写预览窗口 XAML**

`QQCPA/Views/FinanceManagement/RealCollectionImportPreviewWindow.xaml`：

```xml
<Window x:Class="QQCPA.Views.FinanceManagement.RealCollectionImportPreviewWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:dx="http://schemas.devexpress.com/winfx/2008/xaml/core"
        xmlns:dxg="http://schemas.devexpress.com/winfx/2008/xaml/grid"
        xmlns:dxe="http://schemas.devexpress.com/winfx/2008/xaml/editors"
        Title="实收导入预览" Width="1000" Height="650"
        WindowStartupLocation="CenterOwner" ShowInTaskbar="False">
    <Grid Margin="8">
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
        </Grid.RowDefinitions>

        <TextBlock Grid.Row="0" x:Name="TxtFileErrors" Foreground="#FFC00000"
                   TextWrapping="Wrap" Margin="0,0,0,5"/>
        <TextBlock Grid.Row="1" x:Name="TxtSummary" FontWeight="Bold" Margin="0,0,0,5"/>

        <dxg:GridControl Grid.Row="2" x:Name="gridPreview" AutoPopulateColumns="False">
            <dxg:GridControl.View>
                <dxg:TableView AllowEditing="False" ShowGroupPanel="False" NavigationStyle="Row"/>
            </dxg:GridControl.View>
            <dxg:GridControl.Columns>
                <dxg:GridColumn FieldName="Identifier" Header="标识" Width="90"/>
                <dxg:GridColumn FieldName="StatusText" Header="状态" Width="70"/>
                <dxg:GridColumn FieldName="Title" Header="实收内容" Width="180"/>
                <dxg:GridColumn FieldName="Amount" Header="实收金额" Width="100">
                    <dxg:GridColumn.EditSettings>
                        <dxe:TextEditSettings Mask="N2" MaskType="Numeric"/>
                    </dxg:GridColumn.EditSettings>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="DetailCount" Header="明细数" Width="70"/>
                <dxg:GridColumn FieldName="DetailAmount" Header="明细合计" Width="100">
                    <dxg:GridColumn.EditSettings>
                        <dxe:TextEditSettings Mask="N2" MaskType="Numeric"/>
                    </dxg:GridColumn.EditSettings>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="Message" Header="原因" Width="320"/>
            </dxg:GridControl.Columns>
        </dxg:GridControl>

        <StackPanel Grid.Row="3" Orientation="Horizontal" HorizontalAlignment="Right"
                    Margin="0,8,0,0">
            <dx:SimpleButton x:Name="BtnConfirm" Content="确认导入" Width="100" Height="28"
                             Click="Confirm_Click"/>
            <dx:SimpleButton x:Name="BtnCancel" Content="取消" Width="80" Height="28"
                             Margin="8,0,0,0" Click="Cancel_Click"/>
        </StackPanel>
    </Grid>
</Window>
```

- [ ] **Step 4: 写预览窗口代码**

`QQCPA/Views/FinanceManagement/RealCollectionImportPreviewWindow.xaml.cs`：

```csharp
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.FinanceManagement;

/// <summary>导入预览：逐单显示可导入/失败原因，确认后才写入。</summary>
public partial class RealCollectionImportPreviewWindow : Window
{
    public sealed class PreviewRow
    {
        public string Identifier { get; init; } = "";
        public string StatusText { get; init; } = "";
        public string Title { get; init; } = "";
        public decimal? Amount { get; init; }
        public int DetailCount { get; init; }
        public decimal DetailAmount { get; init; }
        public string Message { get; init; } = "";
    }

    private readonly RealCollectionImportPreview _preview;

    public RealCollectionImportPreviewWindow(RealCollectionImportPreview preview)
    {
        InitializeComponent();
        _preview = preview;

        TxtFileErrors.Text = string.Join(Environment.NewLine, preview.FileErrors);
        TxtFileErrors.Visibility = preview.FileErrors.Count == 0
            ? Visibility.Collapsed
            : Visibility.Visible;

        var failed = preview.Groups.Count - preview.ImportableCount;
        TxtSummary.Text =
            $"共 {preview.Groups.Count} 单，可导入 {preview.ImportableCount} 单，失败 {failed} 单";

        gridPreview.ItemsSource = preview.Groups.Select(g => new PreviewRow
        {
            Identifier = g.Identifier,
            StatusText = g.CanImport ? "可导入" : "失败",
            Title = g.Title,
            Amount = g.Amount,
            DetailCount = g.DetailCount,
            DetailAmount = g.DetailAmount,
            Message = g.Message
        }).ToList();

        BtnConfirm.IsEnabled = preview.ImportableCount > 0;
    }

    public RealCollectionImportPreview PreviewForTest => _preview;

    public IReadOnlyList<PreviewRow> RowsForTest
        => (gridPreview.ItemsSource as IEnumerable<PreviewRow>)?.ToList()
           ?? new List<PreviewRow>();

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
```

- [ ] **Step 5: 运行测试确认通过**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImportWindowTests" --no-restore
```

Expected: PASS。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Views/FinanceManagement/RealCollectionImportPreviewWindow.xaml \
  QQCPA/Views/FinanceManagement/RealCollectionImportPreviewWindow.xaml.cs \
  QQCPA.UITests/RealCollectionImportWindowTests.cs
git commit -m "feat(finance): 实收导入预览窗口"
```

---

### Task 10: 列表页工具栏与流程编排

**Files:**
- Modify: `QQCPA/Views/FinanceManagement/RealCollectionListPage.xaml`
- Modify: `QQCPA/Views/FinanceManagement/RealCollectionListPage.xaml.cs`
- Test: `QQCPA.UITests/RealCollectionImportPageTests.cs`

**Interfaces:**
- Consumes: `RealCollectionImportService`、`RealCollectionImportLogService`、两个窗口
- Produces: 工具栏 `btnImport` / `btnImportTemplate` / `btnImportLog`
- Produces: `public RealCollectionImportResult ImportFileForTest(string path)` 直测缝

- [ ] **Step 1: 写失败测试**

`QQCPA.UITests/RealCollectionImportPageTests.cs`：

```csharp
using System;
using System.IO;
using System.Linq;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Services;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class RealCollectionImportPageTests
{
    private const string TitlePrefix = "UITEST_导入_";

    public RealCollectionImportPageTests()
    {
        TestConfigBootstrap.Ensure();
        BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.CollectionModuleId;
    }

    [Fact(DisplayName = "TC-RC-IMP-PAGE-01 工具栏存在导入/模板/日志按钮")]
    public void Page_HasImportButtons()
    {
        var names = RealCollectionImportTestData.RunOnSta(() =>
        {
            var page = new RealCollectionListPage();
            return (
                Import: page.ImportButtonForTest != null,
                Template: page.ImportTemplateButtonForTest != null,
                Log: page.ImportLogButtonForTest != null);
        });

        Assert.True(names.Import);
        Assert.True(names.Template);
        Assert.True(names.Log);
    }

    [Fact(DisplayName = "TC-RC-IMP-PAGE-02 页面导入入口写入主表与明细")]
    public void Page_ImportFileForTest_WritesMasterAndDetails()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var title = TitlePrefix + Guid.NewGuid().ToString("N")[..8];
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", title, 10m);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
        });

        try
        {
            Assert.True(Session.CanCreate(Session.CurrentModuleId),
                "测试用户应有收款管理新增权限");

            var result = RealCollectionImportTestData.RunOnSta(() =>
            {
                var page = new RealCollectionListPage();
                return page.ImportFileForTest(path);
            });

            Assert.Equal(1, result.Success);
            using var db = new SageLightDbContext();
            var master = db.FinaRealCollections.AsNoTracking()
                .Single(r => r.Title == title);
            Assert.Equal(10m, master.Amount);
            Assert.True(db.FinaHasReceiveds.AsNoTracking()
                .Any(h => h.RealCollectionId == master.RealCollectionId));
        }
        finally
        {
            File.Delete(path);
            RealCollectionImportTestData.CleanupByTitlePrefix(TitlePrefix);
        }
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImportPageTests" --no-restore
```

Expected: FAIL（工具栏没有按钮 / `ImportFileForTest` 不存在）。

- [ ] **Step 3: 修改页面 XAML**

在 `RealCollectionListPage.xaml` 的 `Bar.ItemLinks` 中，「导出」之后加入：

```xml
                        <dxb:BarButtonItemLink BarItemName="btnImport"/>
                        <dxb:BarButtonItemLink BarItemName="btnImportTemplate"/>
                        <dxb:BarButtonItemLink BarItemName="btnImportLog"/>
```

在 `BarManager.Items` 中，「导出」按钮之后加入：

```xml
                <dxb:BarButtonItem x:Name="btnImport" Content="导入"
                                   Glyph="/QQCPA;component/Assets/Icons/ActionIcon/upload.png"
                                   GlyphSize="Small" BarItemDisplayMode="ContentAndGlyph"
                                   ItemClick="BtnImport_Click"/>
                <dxb:BarButtonItem x:Name="btnImportTemplate" Content="导入模板"
                                   Glyph="/QQCPA;component/Assets/Icons/ActionIcon/download.png"
                                   GlyphSize="Small" BarItemDisplayMode="ContentAndGlyph"
                                   ItemClick="BtnImportTemplate_Click"/>
                <dxb:BarButtonItem x:Name="btnImportLog" Content="导入日志"
                                   Glyph="/QQCPA;component/Assets/Icons/ActionIcon/download.png"
                                   GlyphSize="Small" BarItemDisplayMode="ContentAndGlyph"
                                   IsVisible="False"
                                   ItemClick="BtnImportLog_Click"/>
```

- [ ] **Step 4: 修改页面代码**

在 `RealCollectionListPage.xaml.cs` 顶部补 using：

```csharp
using Microsoft.Win32;
using QQCPA.Services;
using System.Threading.Tasks;
```

在 `InitializeServerMode` 末尾（`LoadMergedDetails();` 之后）加入日志按钮权限：

```csharp
        using (var permDb = new SageLightDbContext())
            btnImportLog.IsVisible = RealCollectionImportLogService.CanUse(permDb);
```

在工具栏事件区域追加：

```csharp
    /// <summary>直测缝：不经过文件对话框，按页面同一服务路径解析并提交。</summary>
    public RealCollectionImportResult ImportFileForTest(string path)
    {
        var preview = RealCollectionImportService.ParseAndValidate(path);
        return RealCollectionImportService.Commit(preview, Session.CurrentUser?.UserId ?? 0);
    }

    // 直测缝：x:Name 字段是 internal，测试程序集用属性取按钮。
    public DevExpress.Xpf.Bars.BarButtonItem ImportButtonForTest => btnImport;

    public DevExpress.Xpf.Bars.BarButtonItem ImportTemplateButtonForTest => btnImportTemplate;

    public DevExpress.Xpf.Bars.BarButtonItem ImportLogButtonForTest => btnImportLog;

    private void BtnImportTemplate_Click(object sender, ItemClickEventArgs e)
    {
        var dialog = new System.Windows.Forms.SaveFileDialog
        {
            Filter = "Excel Files (*.xlsx)|*.xlsx",
            FileName = $"实收导入模板_{DateTime.Now:yyyyMMdd}.xlsx"
        };
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;

        try
        {
            RealCollectionImportService.CreateTemplate(dialog.FileName);
            MessageBox.Show("模板生成成功", "提示", MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"模板生成失败：{ex.Message}", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void BtnImport_Click(object sender, ItemClickEventArgs e)
    {
        if (!Session.CanCreate(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有导入实收的权限", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Excel Files (*.xlsx)|*.xlsx",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true) return;

        RealCollectionImportPreview preview;
        try
        {
            preview = RealCollectionImportService.ParseAndValidate(dialog.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导入文件解析失败：{ex.Message}", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (ShowOwnedWindow(new RealCollectionImportPreviewWindow(preview)) != true)
            return;

        var userId = Session.CurrentUser?.UserId ?? 0;
        RealCollectionImportResult result;
        try
        {
            result = await KnowledgeManagement.ProgressDialog.RunModalAsync(
                "正在导入实收数据",
                dlg => Task.Run(() => RealCollectionImportService.Commit(
                    preview, userId,
                    new Progress<RealCollectionImportProgress>(p =>
                        dlg.Report(new KnowledgeManagement.ProgressState(
                            p.Done, p.Total, p.Current))))));
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导入失败：{ex.Message}", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        int? batchId = null;
        string? logError = null;
        try
        {
            batchId = RealCollectionImportLogService.SaveBatch(
                result, System.IO.Path.GetFileName(dialog.FileName),
                Session.CurrentUser?.UserId, Session.CurrentUser?.Name);
        }
        catch (Exception ex)
        {
            logError = ex.Message;
        }

        try
        {
            ReloadData();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导入已完成，但刷新列表失败：{ex.Message}", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        var fileName = System.IO.Path.GetFileName(dialog.FileName);
        bool canViewHistory;
        using (var permDb = new SageLightDbContext())
            canViewHistory = RealCollectionImportLogService.CanUse(permDb);

        if (batchId.HasValue && canViewHistory)
        {
            ShowOwnedWindow(new RealCollectionImportLogWindow(batchId));
        }
        else
        {
            if (!batchId.HasValue)
            {
                MessageBox.Show(
                    $"实收已写入 {result.Success} 单（成功 {result.Success} / 失败 {result.Fail}），" +
                    $"但导入日志保存失败：{logError}",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            // 无历史日志权限时只展示本次结果，不暴露其他批次。
            ShowOwnedWindow(new RealCollectionImportLogWindow(result, fileName));
        }
    }

    private void BtnImportLog_Click(object sender, ItemClickEventArgs e)
    {
        using var db = new SageLightDbContext();
        if (!RealCollectionImportLogService.CanUse(db))
        {
            MessageBox.Show("您没有查看导入日志的权限", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ShowOwnedWindow(new RealCollectionImportLogWindow());
    }

    private static bool? ShowOwnedWindow(Window window)
    {
        window.Owner = KnowledgeManagement.ProgressDialog.PickOwnerWindow(
            Application.Current?.Windows?.OfType<Window>() ?? Enumerable.Empty<Window>());
        return window.ShowDialog();
    }
```

- [ ] **Step 5: 运行测试确认通过**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImportPageTests" --no-restore
```

Expected: PASS。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Views/FinanceManagement/RealCollectionListPage.xaml \
  QQCPA/Views/FinanceManagement/RealCollectionListPage.xaml.cs \
  QQCPA.UITests/RealCollectionImportPageTests.cs
git commit -m "feat(finance): 实收列表批量导入入口"
```

---

### Task 11: 全量回归验证

**Files:**
- 无新增；验证 Task 1–10 的集成结果

- [ ] **Step 1: 确认没有 QQCPA.exe 在运行**

Run:

```bash
tasklist | grep -i "QQCPA.exe" || true
```

Expected: 无输出；若有，先关闭应用。

- [ ] **Step 2: 构建主程序与测试工程**

Run:

```bash
cd /c/Work/Project/QQCPA
dotnet build QQCPA.UITests/QQCPA.UITests.csproj
```

Expected: 构建成功，0 errors。

- [ ] **Step 3: 跑本次新增测试**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build --filter "FullyQualifiedName~RealCollectionImport"
```

Expected: 全部 PASS。

- [ ] **Step 4: 跑实收/拆分既有测试防回归**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build --filter "FullyQualifiedName~RealCollection"
```

Expected: 既有 `RealCollectionExportTests`、`RealCollectionSplitTests`、`RealCollectionSplitE2ETests` 等全部 PASS。

- [ ] **Step 5: 检查工作区**

Run:

```bash
git status --short
```

Expected: 只有预期内的改动；测试临时文件与 `UITEST_导入_` 数据已清理。

- [ ] **Step 6: 最终提交（如有剩余改动）**

```bash
git add -A
git commit -m "test(finance): 实收批量导入回归验证"
```

---

## Self-Review

**Spec coverage:**

- 双 Sheet 契约 / 标识关联 / 参考 sheet → Task 3、4
- 只新增、按单容错 → Task 6
- 三道校验 + 同文件累计占用 → Task 2、5
- 预览再写入 → Task 9、10
- 日志表 / 权限 / 历史窗口 / 兜底模式 / 导出 → Task 1、7、8
- 工具栏三按钮与权限 → Task 10
- 测试与环境约束 → Task 11 + 各任务测试

**Type consistency:**

- `RealCollectionImportGroup` 在 Task 3 定义，Task 4 填充、Task 5 校验、Task 6 提交，字段名一致。
- `RealCollectionImportResultRow` 在 Task 3 定义，Task 6 产出、Task 7 日志映射、Task 10 窗口展示，字段名一致。
- `ValidateProjectReceivable(entries, realCollectionId, db, pendingByProject)` 在 Task 2 定义，Task 5 使用。
- `RealCollectionImportLogService` 方法名在 Task 7 定义，Task 8/10 使用。

**Placeholder scan:** 无 TBD/TODO；所有代码步骤均给出可执行内容。
