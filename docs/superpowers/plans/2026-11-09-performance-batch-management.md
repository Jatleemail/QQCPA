# 项目财务总表搜索与批处理绩效管理 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 为「项目财务总表」增加关键词搜索、可回导的绩效 Excel 导出、带进度与失败明细的批量绩效导入，以及仅财务角色可见的批处理日志。

**Architecture:** Excel 读写与批量更新收敛到无 UI 依赖的 `PerformanceBatchService`；页面只负责文件对话框、进度框与窗口展示。批处理历史落在两张新表，权限复用现有「模块码 + 角色授权」体系（新增 `004001002`）。

**Tech Stack:** .NET 9 WPF、DevExpress 26.1.4、EF Core 9（SQL Server）、EPPlus 6.2、xUnit + FlaUI 测试工程。

**Spec:** `docs/superpowers/specs/2026-11-09-performance-batch-management-design.md`

## Global Constraints

- DevExpress 包版本必须保持 `26.1.4`，不得升级或改回浮动版本。
- FileServer 运行时不要对整个解决方案构建；用 `dotnet build QQCPA.UITests/QQCPA.UITests.csproj`（只构建主程序 + 测试工程）。
- `database/*.sql` 含中文注释，必须以 **UTF-8 BOM** 保存，并用 `sqlcmd -i` 执行；否则 PowerShell/sqlcmd 按 GBK 解码会吞行。
- 测试改动真实数据（`Proj_BaseInfo.IsPerformance`、批次日志表）后必须在 `finally` 中恢复/删除。
- 本仓没有 `InternalsVisibleTo`：测试需要的访问点写成 `public` 的 `*ForTest` 成员，沿用现有页面惯例。
- 未登录（`Session.CurrentUser == null`）时权限判定放行，与 `ProjectReportWindow` 等现有页面一致。

---

### Task 1: 数据库表、权限模块与 EF 实体

**Files:**
- Create: `database/performance-batch-log.sql`
- Create: `QQCPA/Models/SysPerformanceBatchLog.cs`
- Create: `QQCPA/Models/SysPerformanceBatchLogDetail.cs`
- Modify: `QQCPA/Data/SageLightDbContext.cs`（DbSet 区域，约第 100–130 行）
- Test: `QQCPA.UITests/PerformanceBatchSchemaTests.cs`

**Interfaces:**
- Produces: `SageLightDbContext.SysPerformanceBatchLogs`、`SageLightDbContext.SysPerformanceBatchLogDetails`
- Produces: 模块码常量 `PerformanceBatchService.ModuleCode = "004001002"`（Task 2 定义）

- [ ] **Step 1: 写 SQL 脚本**

`database/performance-batch-log.sql`：

```sql
-- 项目财务总表「批处理绩效」日志表与权限模块（2026-11-09）
-- 幂等：表/索引/模块/角色授权不存在才创建；物理外键有意省略（与 DB-first 惯例一致）。

IF OBJECT_ID(N'dbo.Sys_PerformanceBatchLog', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Sys_PerformanceBatchLog (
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

IF OBJECT_ID(N'dbo.Sys_PerformanceBatchLogDetail', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Sys_PerformanceBatchLogDetail (
        DetailID      BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        BatchID       INT NOT NULL,
        RowNo         INT NOT NULL,
        ProjectID     INT NULL,
        ProjectNumber NVARCHAR(100) NULL,
        ProjectName   NVARCHAR(200) NULL,
        OldValue      BIT NULL,
        NewValue      BIT NULL,
        IsSuccess     BIT NOT NULL,
        Message       NVARCHAR(200) NULL
    );
    CREATE NONCLUSTERED INDEX IX_Sys_PerformanceBatchLogDetail_BatchID
        ON dbo.Sys_PerformanceBatchLogDetail (BatchID);
END
GO

-- 权限模块：财务总表 → 批处理日志（不挂菜单、不可导航）
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_Module WHERE ModuleID = N'004001002')
    INSERT INTO dbo.Sys_Module
        (ModuleID, ModuleName, ParentModuleID, NavigateUri, isPublic, isListMenu, Sort, CreateTime)
    VALUES
        (N'004001002', N'批处理日志', N'004001001', NULL, 0, 0, 2, GETDATE());
GO

-- 默认授予：系统管理员(3)、会计(34)、出纳(35)
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_RoleModule WHERE RoleID = 3 AND ModuleID = N'004001002')
    INSERT INTO dbo.Sys_RoleModule (RoleID, ModuleID, CanLook, CreateTime)
    VALUES (3, N'004001002', 1, GETDATE());
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_RoleModule WHERE RoleID = 34 AND ModuleID = N'004001002')
    INSERT INTO dbo.Sys_RoleModule (RoleID, ModuleID, CanLook, CreateTime)
    VALUES (34, N'004001002', 1, GETDATE());
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_RoleModule WHERE RoleID = 35 AND ModuleID = N'004001002')
    INSERT INTO dbo.Sys_RoleModule (RoleID, ModuleID, CanLook, CreateTime)
    VALUES (35, N'004001002', 1, GETDATE());
GO
```

- [ ] **Step 2: 加 BOM 并执行脚本**

```bash
cd /c/Work/Project/QQCPA
printf '\xEF\xBB\xBF' > /tmp/perf-log.sql
cat database/performance-batch-log.sql >> /tmp/perf-log.sql
mv /tmp/perf-log.sql database/performance-batch-log.sql
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -d sagelightdb -C -b -i database/performance-batch-log.sql
```

预期：无错误输出。随后验证：

```bash
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -d sagelightdb -C -h -1 -W -Q \
"SET NOCOUNT ON; SELECT 'module='+CAST(COUNT(*) AS varchar) FROM Sys_Module WHERE ModuleID='004001002'; SELECT 'grants='+CAST(COUNT(*) AS varchar) FROM Sys_RoleModule WHERE ModuleID='004001002';"
```

预期：`module=1`、`grants=3`。

- [ ] **Step 3: 写实体**

`QQCPA/Models/SysPerformanceBatchLog.cs`：

```csharp
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Models;

[Table("Sys_PerformanceBatchLog")]
public partial class SysPerformanceBatchLog
{
    [Key]
    [Column("BatchID")]
    public int BatchId { get; set; }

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

`QQCPA/Models/SysPerformanceBatchLogDetail.cs`：

```csharp
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Models;

[Table("Sys_PerformanceBatchLogDetail")]
public partial class SysPerformanceBatchLogDetail
{
    [Key]
    [Column("DetailID")]
    public long DetailId { get; set; }

    [Column("BatchID")]
    public int BatchId { get; set; }

    public int RowNo { get; set; }

    [Column("ProjectID")]
    public int? ProjectId { get; set; }

    [StringLength(100)]
    public string ProjectNumber { get; set; }

    [StringLength(200)]
    public string ProjectName { get; set; }

    public bool? OldValue { get; set; }

    public bool? NewValue { get; set; }

    public bool IsSuccess { get; set; }

    [StringLength(200)]
    public string Message { get; set; }

    [NotMapped]
    public string OldText => OldValue is null ? "" : OldValue.Value ? "是" : "否";

    [NotMapped]
    public string NewText => NewValue is null ? "" : NewValue.Value ? "是" : "否";

    [NotMapped]
    public string ResultText => IsSuccess ? "成功" : "失败";
}
```

- [ ] **Step 4: 注册 DbSet**

在 `QQCPA/Data/SageLightDbContext.cs` 的 DbSet 列表中加入（按字母序放在 `SysOrganizations` 附近即可）：

```csharp
    public virtual DbSet<SysPerformanceBatchLog> SysPerformanceBatchLogs { get; set; }

    public virtual DbSet<SysPerformanceBatchLogDetail> SysPerformanceBatchLogDetails { get; set; }
```

- [ ] **Step 5: 写失败测试**

`QQCPA.UITests/PerformanceBatchSchemaTests.cs`：

```csharp
using System.Linq;
using QQCPA.Data;
using Xunit;

namespace QQCPA.UITests;

/// <summary>批处理日志表与 004001002 权限种子必须存在（脚本已执行）。</summary>
[Collection("QQCPA Backend")]
public sealed class PerformanceBatchSchemaTests
{
    public PerformanceBatchSchemaTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-PBATCH-SCHEMA-01 日志表与权限模块存在")]
    public void TablesAndPermissionSeed_Exist()
    {
        using var db = new SageLightDbContext();

        // 触发真实查询以证明两张表存在（不依赖表内是否有数据）
        _ = db.SysPerformanceBatchLogs.Select(b => b.BatchId).Take(1).ToList();
        _ = db.SysPerformanceBatchLogDetails.Select(d => d.DetailId).Take(1).ToList();

        var module = db.SysModules.Find("004001002");
        Assert.NotNull(module);
        Assert.Equal("批处理日志", module!.ModuleName);
        Assert.Equal("004001001", module.ParentModuleId);

        var roleIds = db.SysRoleModules
            .Where(rm => rm.ModuleId == "004001002" && rm.CanLook == true)
            .Select(rm => rm.RoleId)
            .OrderBy(x => x)
            .ToArray();
        Assert.Equal(new short[] { 3, 34, 35 }, roleIds);
    }
}
```

- [ ] **Step 6: 构建并跑测试**

```bash
dotnet build QQCPA.UITests/QQCPA.UITests.csproj -v q --nologo
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build \
  --filter "FullyQualifiedName~PerformanceBatchSchemaTests" -v q --nologo
```

预期：1 个测试通过。

- [ ] **Step 7: 提交**

```bash
git add database/performance-batch-log.sql QQCPA/Models/SysPerformanceBatchLog.cs \
  QQCPA/Models/SysPerformanceBatchLogDetail.cs QQCPA/Data/SageLightDbContext.cs \
  QQCPA.UITests/PerformanceBatchSchemaTests.cs
git commit -m "$(cat <<'EOF'
feat(finance): 批处理绩效日志表与 004001002 权限模块

Co-Authored-By: Claude Code <noreply@anthropic.com>
EOF
)"
```

---

### Task 2: 绩效导出与权限判定

**Files:**
- Create: `QQCPA/Services/PerformanceBatchService.cs`
- Create: `QQCPA.UITests/PerformanceBatchExportTests.cs`

**Interfaces:**
- Consumes: `ProFinanceSummaryDisplayRow`（`QQCPA.Views.FinanceManagement`）
- Produces: `PerformanceBatchService.ModuleCode`、`Export(IReadOnlyList<ProFinanceSummaryDisplayRow>, string)`、`CanUse(bool, bool, bool)`、`CanUse(SageLightDbContext)`

- [ ] **Step 1: 写 exporter 骨架**

`QQCPA/Services/PerformanceBatchService.cs`：

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Views.FinanceManagement;

namespace QQCPA.Services;

/// <summary>
/// 项目财务总表的绩效导出/导入与批处理日志。
/// 所有方法不依赖 UI，测试直接传临时文件路径。
/// </summary>
public static class PerformanceBatchService
{
    /// <summary>批处理日志权限模块码（Sys_Module 004001002）。</summary>
    public const string ModuleCode = "004001002";

    public const string PerformanceHeader = "绩效";
    public const string ProjectIdHeader = "项目ID（勿修改）";

    /// <summary>权限判定（纯函数，便于直测）。未登录放行，其余看超管或模块权限。</summary>
    public static bool CanUse(bool isLoggedIn, bool isSuperUser, bool hasPermission)
        => !isLoggedIn || isSuperUser || hasPermission;

    public static bool CanUse(SageLightDbContext db)
        => CanUse(Session.IsLoggedIn, ProjectFilePermission.IsSuperUser(db),
                  Session.HasPermission(ModuleCode));

    /// <summary>导出全部展示字段；绩效列写「是/否」并带下拉校验，最后一列为项目ID。</summary>
    public static void Export(IReadOnlyList<ProFinanceSummaryDisplayRow> rows, string path)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;

        using var pkg = new ExcelPackage();
        var sheet = pkg.Workbook.Worksheets.Add("项目财务绩效");

        var headers = new[]
        {
            PerformanceHeader, "项目编号", "项目名称",
            "应收金额", "已收金额", "未收金额", "收款结算",
            "应付金额", "已付金额", "未付金额", "付款结算", "利润",
            ProjectIdHeader
        };
        for (var c = 0; c < headers.Length; c++)
            sheet.Cells[1, c + 1].Value = headers[c];

        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            var row = i + 2;
            sheet.Cells[row, 1].Value = r.IsPerformance ? "是" : "否";
            sheet.Cells[row, 2].Value = r.ProjectNumber;
            sheet.Cells[row, 3].Value = r.Name;
            sheet.Cells[row, 4].Value = r.AccountReceiveable;
            sheet.Cells[row, 5].Value = r.HasAmount;
            sheet.Cells[row, 6].Value = r.NotHasAmount;
            sheet.Cells[row, 7].Value = r.RecivedBalanceAmount;
            sheet.Cells[row, 8].Value = r.Payable;
            sheet.Cells[row, 9].Value = r.HasPayable;
            sheet.Cells[row, 10].Value = r.NotPayable;
            sheet.Cells[row, 11].Value = r.PayableBalanceAmount;
            sheet.Cells[row, 12].Value = r.Profit;
            sheet.Cells[row, 13].Value = r.ProjectId;
        }

        var lastRow = Math.Max(rows.Count + 1, 2);
        sheet.Cells[2, 4, lastRow, 12].Style.Numberformat.Format = "#,##0.00";

        var headerRange = sheet.Cells[1, 1, 1, headers.Length];
        headerRange.Style.Font.Bold = true;
        headerRange.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
        headerRange.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.LightGray);
        if (rows.Count > 0)
        {
            var validation = sheet.DataValidations.AddListValidation($"A2:A{rows.Count + 1}");
            validation.Formula.Values.Add("是");
            validation.Formula.Values.Add("否");
            validation.ShowErrorMessage = true;
            validation.ErrorTitle = "绩效";
            validation.Error = "请选择 是 或 否";
        }
        sheet.View.FreezePanes(2, 1);
        // 只按前 200 行估宽：2 万行全量 AutoFit 会变成秒级操作。
        var fitRows = Math.Min(rows.Count + 1, 200);
        sheet.Cells[1, 1, fitRows, headers.Length].AutoFitColumns(10, 40);

        pkg.SaveAs(new FileInfo(path));
    }
}
```

- [ ] **Step 2: 写失败测试**

`QQCPA.UITests/PerformanceBatchExportTests.cs`：

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using OfficeOpenXml;
using QQCPA.Services;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

public sealed class PerformanceBatchExportTests
{
    [Fact(DisplayName = "TC-PBATCH-EXP-01 绩效导出含全部字段、是/否与下拉校验")]
    public void Export_WritesAllColumnsAndValidation()
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        var path = Path.Combine(Path.GetTempPath(), $"perf-exp-{Guid.NewGuid():N}.xlsx");
        try
        {
            var rows = new List<ProFinanceSummaryDisplayRow>
            {
                new()
                {
                    ProjectId = 101, ProjectNumber = "P-101", Name = "甲项目",
                    AccountReceiveable = 1000m, HasAmount = 300m,
                    Payable = 400m, HasPayable = 100m, IsPerformance = true
                },
                new()
                {
                    ProjectId = 102, ProjectNumber = "P-102", Name = "乙项目",
                    AccountReceiveable = 2000m, HasAmount = 0m,
                    Payable = 500m, HasPayable = 0m, IsPerformance = false
                }
            };

            PerformanceBatchService.Export(rows, path);

            using var pkg = new ExcelPackage(new FileInfo(path));
            var sheet = pkg.Workbook.Worksheets[0];
            Assert.Equal("绩效", sheet.Cells[1, 1].Text);
            Assert.Equal("项目ID（勿修改）", sheet.Cells[1, 13].Text);
            Assert.Equal(13, sheet.Dimension.End.Column);
            Assert.Equal("是", sheet.Cells[2, 1].Text);
            Assert.Equal("否", sheet.Cells[3, 1].Text);
            Assert.Equal("P-101", sheet.Cells[2, 2].Text);
            Assert.Equal("甲项目", sheet.Cells[2, 3].Text);
            Assert.Equal(101d, sheet.Cells[2, 13].GetValue<double>());
            Assert.Equal(700m, Convert.ToDecimal(sheet.Cells[2, 6].Value)); // 未收 = 1000 - 300
            Assert.Equal(600m, Convert.ToDecimal(sheet.Cells[2, 12].Value)); // 利润 = 1000 - 400
            Assert.NotEmpty(sheet.DataValidations);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact(DisplayName = "TC-PBATCH-PERM-01 权限判定：未登录放行、超管放行、无权限拒绝")]
    public void CanUse_PureRules()
    {
        Assert.True(PerformanceBatchService.CanUse(isLoggedIn: false, isSuperUser: false, hasPermission: false));
        Assert.True(PerformanceBatchService.CanUse(true, true, false));
        Assert.True(PerformanceBatchService.CanUse(true, false, true));
        Assert.False(PerformanceBatchService.CanUse(true, false, false));
    }
}
```

- [ ] **Step 3: 跑测试（先红后绿）**

```bash
dotnet build QQCPA.UITests/QQCPA.UITests.csproj -v q --nologo
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build \
  --filter "FullyQualifiedName~PerformanceBatchExportTests" -v q --nologo
```

预期：2 个测试通过。若 `AutoFitColumns` 造成列宽断言无关，不要断言列宽。

- [ ] **Step 4: 提交**

```bash
git add QQCPA/Services/PerformanceBatchService.cs QQCPA.UITests/PerformanceBatchExportTests.cs
git commit -m "$(cat <<'EOF'
feat(finance): 绩效 Excel 导出与批处理权限判定

Co-Authored-By: Claude Code <noreply@anthropic.com>
EOF
)"
```

---

### Task 3: 导入解析、校验与逐行更新

**Files:**
- Modify: `QQCPA/Services/PerformanceBatchService.cs`
- Create: `QQCPA.UITests/PerformanceBatchImportTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record PerformanceBatchProgress(int Done, int Total, string Current = null);`
  - `public sealed record PerformanceImportRow(int RowNo, int? ProjectId, string ProjectNumber, string ProjectName, bool? OldValue, bool? NewValue, bool IsSuccess, string Message);`
  - `public sealed class PerformanceImportResult { int Total; int Success; int Fail; List<PerformanceImportRow> Rows; }`
  - `public static PerformanceImportResult Import(string path, IProgress<PerformanceBatchProgress> progress = null)`

- [ ] **Step 1: 写失败测试**

`QQCPA.UITests/PerformanceBatchImportTests.cs`：

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class PerformanceBatchImportTests
{
    private readonly ITestOutputHelper _out;
    public PerformanceBatchImportTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-PBATCH-IMP-01 逐行继续：成功/无变化/非法值/不存在/重复")]
    public void Import_ContinuesPerRow_AndReportsFailures()
    {
        TestConfigBootstrap.Ensure();
        using var db = new SageLightDbContext();
        var samples = db.ProjBaseInfos.AsNoTracking()
            .OrderBy(p => p.ProjectId).Take(4)
            .Select(p => new { p.ProjectId, p.ProjectNumber, p.Name, p.IsPerformance })
            .ToList();
        Assert.Equal(4, samples.Count);

        var originals = samples.ToDictionary(s => s.ProjectId, s => s.IsPerformance);
        var path = Path.Combine(Path.GetTempPath(), $"perf-imp-{Guid.NewGuid():N}.xlsx");
        try
        {
            var a = samples[0];
            var b = samples[1];
            var c = samples[2];
            var d = samples[3];

            WriteXlsx(path, new (string id, string perf)[]
            {
                (a.ProjectId.ToString(), !(a.IsPerformance ?? false) ? "是" : "否"), // 成功
                (b.ProjectId.ToString(), (b.IsPerformance ?? false) ? "是" : "否"),  // 无变化
                (c.ProjectId.ToString(), "随便"),                                     // 非法值
                ("999999999", "是"),                                                   // 不存在
                (d.ProjectId.ToString(), "是"),                                        // 重复1
                (d.ProjectId.ToString(), "否"),                                        // 重复2
            });

            // 用同步收集器：xUnit 线程没有 SynchronizationContext，Progress<T> 会异步投递，
            // 断言时列表可能还没填完。
            var reports = new CollectProgress();
            var result = PerformanceBatchService.Import(path, reports);

            _out.WriteLine(string.Join("\n", result.Rows.Select(
                r => $"{r.RowNo}:{r.ProjectId}:{r.IsSuccess}:{r.Message}")));

            Assert.Equal(6, result.Total);
            Assert.Equal(2, result.Success);
            Assert.Equal(4, result.Fail);
            Assert.Contains(result.Rows, r => r.Message == "文件内项目ID重复" && !r.IsSuccess);
            Assert.Contains(result.Rows, r => r.Message == "项目不存在" && !r.IsSuccess);
            Assert.Contains(result.Rows, r => r.Message == "绩效值应为 是/否" && !r.IsSuccess);
            Assert.NotEmpty(reports.Items);
            Assert.Equal(6, reports.Items.Last().Done);
            Assert.Equal(6, reports.Items.Last().Total);

            using var check = new SageLightDbContext();
            var aNow = check.ProjBaseInfos.AsNoTracking()
                .Where(p => p.ProjectId == a.ProjectId).Select(p => p.IsPerformance).Single();
            Assert.Equal(!(a.IsPerformance ?? false), aNow);
        }
        finally
        {
            foreach (var (id, value) in originals)
            {
                using var restore = new SageLightDbContext();
                restore.Database.ExecuteSqlRaw(
                    "UPDATE Proj_BaseInfo SET IsPerformance = @p0 WHERE ProjectID = @p1", value, id);
            }
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static void WriteXlsx(string path, IEnumerable<(string id, string perf)> rows)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        using var pkg = new ExcelPackage();
        var sheet = pkg.Workbook.Worksheets.Add("Sheet1");
        sheet.Cells[1, 1].Value = "绩效";
        sheet.Cells[1, 2].Value = "项目编号";
        sheet.Cells[1, 3].Value = "项目ID（勿修改）";
        var r = 2;
        foreach (var (id, perf) in rows)
        {
            sheet.Cells[r, 1].Value = perf;
            sheet.Cells[r, 3].Value = id;
            r++;
        }
        pkg.SaveAs(new FileInfo(path));
    }

    private sealed class CollectProgress : IProgress<PerformanceBatchProgress>
    {
        public List<PerformanceBatchProgress> Items { get; } = new();
        public void Report(PerformanceBatchProgress value) => Items.Add(value);
    }
}
```

- [ ] **Step 2: 跑测试确认失败**

```bash
dotnet build QQCPA.UITests/QQCPA.UITests.csproj -v q --nologo
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build \
  --filter "FullyQualifiedName~PerformanceBatchImportTests" -v q --nologo
```

预期：编译失败（`Import` 与记录类型不存在）。

- [ ] **Step 3: 实现 Import**

在 `PerformanceBatchService.cs` 追加（放在 `Export` 之后）：

```csharp
    /// <summary>导入进度：Done/Total + 当前处理的项目描述。</summary>
    public sealed record PerformanceBatchProgress(int Done, int Total, string Current = null);

    /// <summary>导入结果的一行。</summary>
    public sealed record PerformanceImportRow(
        int RowNo, int? ProjectId, string ProjectNumber, string ProjectName,
        bool? OldValue, bool? NewValue, bool IsSuccess, string Message);

    public sealed class PerformanceImportResult
    {
        public int Total { get; init; }
        public int Success { get; init; }
        public int Fail { get; init; }
        public List<PerformanceImportRow> Rows { get; init; } = new();
    }

    /// <summary>读取第一个工作表，逐行校验并更新；单行失败不影响其他行。</summary>
    public static PerformanceImportResult Import(
        string path, IProgress<PerformanceBatchProgress> progress = null)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;

        using var pkg = new ExcelPackage(new FileInfo(path));
        var sheet = pkg.Workbook.Worksheets.FirstOrDefault()
            ?? throw new InvalidDataException("Excel 中没有工作表");
        if (sheet.Dimension == null)
            throw new InvalidDataException("Excel 工作表为空");

        var idCol = FindHeaderColumn(sheet, t =>
            t.StartsWith("项目ID", StringComparison.OrdinalIgnoreCase));
        var perfCol = FindHeaderColumn(sheet, t => t == PerformanceHeader);
        if (idCol == 0 || perfCol == 0)
            throw new InvalidDataException("缺少必需列：项目ID / 绩效");

        var raw = new List<(int RowNo, int? ProjectId, string PerfText, bool? PerfBool)>();
        for (var row = 2; row <= sheet.Dimension.End.Row; row++)
        {
            var idCell = sheet.Cells[row, idCol];
            var perfCell = sheet.Cells[row, perfCol];
            var perfText = perfCell.Text?.Trim() ?? "";
            if (string.IsNullOrEmpty(idCell.Text?.Trim()) && string.IsNullOrEmpty(perfText))
                continue;

            TryReadProjectId(idCell, out var id, out var idValid);
            bool? perfBool = perfCell.Value is bool b ? b : null;
            raw.Add((row, idValid ? id : (int?)null, perfText, perfBool));
        }

        var duplicateIds = raw.Where(x => x.ProjectId.HasValue)
            .GroupBy(x => x.ProjectId!.Value)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet();

        using var db = new SageLightDbContext();
        var projects = LoadProjectSnapshots(db,
            raw.Where(x => x.ProjectId.HasValue).Select(x => x.ProjectId!.Value).Distinct().ToList());

        var rows = new List<PerformanceImportRow>(raw.Count);
        var success = 0;
        var total = raw.Count;

        for (var i = 0; i < raw.Count; i++)
        {
            var item = raw[i];
            var label = $"第 {item.RowNo} 行";
            if (item.ProjectId.HasValue && projects.TryGetValue(item.ProjectId.Value, out var snap))
                label = $"{snap.ProjectNumber} {snap.Name}".Trim();

            progress?.Report(new PerformanceBatchProgress(i, total, label));

            projects.TryGetValue(item.ProjectId ?? -1, out var project);
            var rowResult = ImportOne(db, item, project, duplicateIds);
            rows.Add(rowResult);
            if (rowResult.IsSuccess) success++;
        }
        progress?.Report(new PerformanceBatchProgress(total, total, ""));

        return new PerformanceImportResult
        {
            Total = total,
            Success = success,
            Fail = total - success,
            Rows = rows
        };
    }

    private sealed record ProjectSnapshot(
        int ProjectId, string ProjectNumber, string Name, bool? IsPerformance);

    private static Dictionary<int, ProjectSnapshot> LoadProjectSnapshots(
        SageLightDbContext db, List<int> ids)
    {
        var result = new Dictionary<int, ProjectSnapshot>();
        foreach (var chunk in ids.Chunk(1000))
        {
            var chunkIds = chunk.ToList();
            var rows = db.ProjBaseInfos.AsNoTracking()
                .Where(p => chunkIds.Contains(p.ProjectId))
                .Select(p => new { p.ProjectId, p.ProjectNumber, p.Name, p.IsPerformance })
                .ToList();
            foreach (var r in rows)
                result[r.ProjectId] = new ProjectSnapshot(
                    r.ProjectId, r.ProjectNumber ?? "", r.Name ?? "", r.IsPerformance);
        }
        return result;
    }

    private static PerformanceImportRow ImportOne(
        SageLightDbContext db,
        (int RowNo, int? ProjectId, string PerfText, bool? PerfBool) item,
        ProjectSnapshot project,
        HashSet<int> duplicateIds)
    {
        string number = project?.ProjectNumber ?? "";
        string name = project?.Name ?? "";
        bool? oldValue = project?.IsPerformance;

        PerformanceImportRow Fail(string message) => new(
            item.RowNo, item.ProjectId, number, name, oldValue, null, false, message);

        if (!item.ProjectId.HasValue)
            return Fail("项目ID无效");

        if (!TryParsePerformance(item.PerfBool, item.PerfText, out var target))
            return Fail("绩效值应为 是/否");

        if (duplicateIds.Contains(item.ProjectId.Value))
            return Fail("文件内项目ID重复");

        if (project == null)
            return Fail("项目不存在");

        if ((project.IsPerformance ?? false) == target)
            return new PerformanceImportRow(item.RowNo, item.ProjectId, number, name,
                oldValue, target, true, "成功（无变化）");

        try
        {
            db.Database.ExecuteSqlRaw(
                "UPDATE Proj_BaseInfo SET IsPerformance = @p0 WHERE ProjectID = @p1",
                target, item.ProjectId.Value);
            return new PerformanceImportRow(item.RowNo, item.ProjectId, number, name,
                oldValue, target, true, "成功");
        }
        catch (Exception ex)
        {
            var message = ex.Message.Length > 200 ? ex.Message[..200] : ex.Message;
            return new PerformanceImportRow(item.RowNo, item.ProjectId, number, name,
                oldValue, null, false, message);
        }
    }

    private static int FindHeaderColumn(ExcelWorksheet sheet, Func<string, bool> match)
    {
        for (var c = 1; c <= sheet.Dimension.End.Column; c++)
        {
            var text = sheet.Cells[1, c].Text?.Trim() ?? "";
            if (match(text)) return c;
        }
        return 0;
    }

    private static void TryReadProjectId(ExcelRange cell, out int id, out bool valid)
    {
        id = 0;
        valid = false;
        switch (cell.Value)
        {
            case int i:
                id = i;
                valid = true;
                break;
            case double d when d == Math.Floor(d) && d >= int.MinValue && d <= int.MaxValue:
                id = (int)d;
                valid = true;
                break;
            default:
                valid = int.TryParse((cell.Text ?? "").Trim(), out id);
                break;
        }
    }

    private static bool TryParsePerformance(bool? boolValue, string text, out bool value)
    {
        if (boolValue.HasValue)
        {
            value = boolValue.Value;
            return true;
        }
        switch ((text ?? "").Trim().ToLowerInvariant())
        {
            case "是": case "y": case "yes": case "true": case "1":
                value = true; return true;
            case "否": case "n": case "no": case "false": case "0":
                value = false; return true;
            default:
                value = false; return false;
        }
    }
```

需要 using：文件顶部已有 `System`、`System.Collections.Generic`、`System.IO`、`System.Linq`、`OfficeOpenXml`、`QQCPA.Data`、`QQCPA.Helpers`、`QQCPA.Views.FinanceManagement`。`ExecuteSqlRaw` 需要 `Microsoft.EntityFrameworkCore`（补 using）。

- [ ] **Step 4: 跑测试确认通过**

```bash
dotnet build QQCPA.UITests/QQCPA.UITests.csproj -v q --nologo
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build \
  --filter "FullyQualifiedName~PerformanceBatchImportTests" -v q --nologo
```

预期：1 个测试通过。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/PerformanceBatchService.cs QQCPA.UITests/PerformanceBatchImportTests.cs
git commit -m "$(cat <<'EOF'
feat(finance): 批量绩效导入校验与逐行更新

Co-Authored-By: Claude Code <noreply@anthropic.com>
EOF
)"
```

---

### Task 4: 批次落库、历史查询与日志导出

**Files:**
- Modify: `QQCPA/Services/PerformanceBatchService.cs`
- Create: `QQCPA.UITests/PerformanceBatchLogTests.cs`

**Interfaces:**
- Consumes: Task 1 实体与 DbSet、Task 3 的 `PerformanceImportResult`
- Produces:
  - `SaveBatch(PerformanceImportResult, string fileName, int? userId, string userName) : int`
  - `RunImport(string path, IProgress<PerformanceBatchProgress> progress, string fileName, int? userId, string userName) : int`
  - `LoadBatches() : List<SysPerformanceBatchLog>`
  - `LoadDetails(int batchId) : List<SysPerformanceBatchLogDetail>`
  - `ExportBatchLog(int batchId, string path)`

- [ ] **Step 1: 写失败测试**

`QQCPA.UITests/PerformanceBatchLogTests.cs`：

```csharp
using System;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class PerformanceBatchLogTests
{
    [Fact(DisplayName = "TC-PBATCH-LOG-01 批次头/明细落库，日志可再导出")]
    public void RunImport_PersistsBatch_AndExportsLog()
    {
        TestConfigBootstrap.Ensure();
        using var db = new SageLightDbContext();
        var sample = db.ProjBaseInfos.AsNoTracking().OrderBy(p => p.ProjectId)
            .Select(p => new { p.ProjectId, p.IsPerformance }).First();
        var original = sample.IsPerformance;

        var importPath = Path.Combine(Path.GetTempPath(), $"perf-log-{Guid.NewGuid():N}.xlsx");
        var exportPath = Path.Combine(Path.GetTempPath(), $"perf-log-out-{Guid.NewGuid():N}.xlsx");
        int? batchId = null;
        try
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using (var pkg = new ExcelPackage())
            {
                var sheet = pkg.Workbook.Worksheets.Add("Sheet1");
                sheet.Cells[1, 1].Value = "绩效";
                sheet.Cells[1, 3].Value = "项目ID（勿修改）";
                sheet.Cells[2, 1].Value = (original ?? false) ? "否" : "是";
                sheet.Cells[2, 3].Value = sample.ProjectId;
                pkg.SaveAs(new FileInfo(importPath));
            }

            batchId = PerformanceBatchService.RunImport(
                importPath, null, Path.GetFileName(importPath), 211, "刘建伟");

            var header = PerformanceBatchService.LoadBatches().Single(b => b.BatchId == batchId);
            Assert.Equal(1, header.TotalCount);
            Assert.Equal(1, header.SuccessCount);
            Assert.Equal(0, header.FailCount);
            Assert.Equal("刘建伟", header.UserName);

            var details = PerformanceBatchService.LoadDetails(batchId.Value);
            Assert.Single(details);
            Assert.True(details[0].IsSuccess);
            Assert.Equal(sample.ProjectId, details[0].ProjectId);

            PerformanceBatchService.ExportBatchLog(batchId.Value, exportPath);
            using var outPkg = new ExcelPackage(new FileInfo(exportPath));
            var outSheet = outPkg.Workbook.Worksheets[0];
            Assert.Equal("行号", outSheet.Cells[1, 1].Text);
            Assert.Equal(2, outSheet.Dimension.End.Row);
        }
        finally
        {
            if (batchId.HasValue)
            {
                using var cleanup = new SageLightDbContext();
                cleanup.SysPerformanceBatchLogDetails
                    .Where(d => d.BatchId == batchId.Value)
                    .ExecuteDelete();
                cleanup.SysPerformanceBatchLogs
                    .Where(b => b.BatchId == batchId.Value)
                    .ExecuteDelete();
            }
            using (var restore = new SageLightDbContext())
            {
                restore.Database.ExecuteSqlRaw(
                    "UPDATE Proj_BaseInfo SET IsPerformance = @p0 WHERE ProjectID = @p1",
                    original, sample.ProjectId);
            }
            if (File.Exists(importPath)) File.Delete(importPath);
            if (File.Exists(exportPath)) File.Delete(exportPath);
        }
    }
}
```

- [ ] **Step 2: 跑测试确认失败**

```bash
dotnet build QQCPA.UITests/QQCPA.UITests.csproj -v q --nologo
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build \
  --filter "FullyQualifiedName~PerformanceBatchLogTests" -v q --nologo
```

预期：编译失败（方法不存在）。

- [ ] **Step 3: 实现落库与日志查询/导出**

在 `PerformanceBatchService.cs` 追加：

```csharp
    /// <summary>把一次导入结果写成批次头 + 明细，返回批次ID。</summary>
    public static int SaveBatch(PerformanceImportResult result, string fileName,
        int? userId, string userName)
    {
        using var db = new SageLightDbContext();
        var header = new SysPerformanceBatchLog
        {
            CreateTime = DateTime.Now,
            UserId = userId,
            UserName = userName,
            FileName = fileName,
            TotalCount = result.Total,
            SuccessCount = result.Success,
            FailCount = result.Fail
        };
        db.SysPerformanceBatchLogs.Add(header);
        db.SaveChanges();

        foreach (var chunk in result.Rows.Chunk(1000))
        {
            var details = chunk.Select(r => new SysPerformanceBatchLogDetail
            {
                BatchId = header.BatchId,
                RowNo = r.RowNo,
                ProjectId = r.ProjectId,
                ProjectNumber = r.ProjectNumber,
                ProjectName = r.ProjectName,
                OldValue = r.OldValue,
                NewValue = r.NewValue,
                IsSuccess = r.IsSuccess,
                Message = r.Message
            }).ToList();
            db.SysPerformanceBatchLogDetails.AddRange(details);
            db.SaveChanges();
            db.ChangeTracker.Clear();
        }
        return header.BatchId;
    }

    /// <summary>导入 + 落库，返回批次ID。UI 的进度框直接消费 progress。</summary>
    public static int RunImport(string path, IProgress<PerformanceBatchProgress> progress,
        string fileName, int? userId, string userName)
    {
        var result = Import(path, progress);
        return SaveBatch(result, fileName, userId, userName);
    }

    public static List<SysPerformanceBatchLog> LoadBatches()
    {
        using var db = new SageLightDbContext();
        return db.SysPerformanceBatchLogs.AsNoTracking()
            .OrderByDescending(b => b.BatchId)
            .ToList();
    }

    public static List<SysPerformanceBatchLogDetail> LoadDetails(int batchId)
    {
        using var db = new SageLightDbContext();
        return db.SysPerformanceBatchLogDetails.AsNoTracking()
            .Where(d => d.BatchId == batchId)
            .OrderBy(d => d.RowNo)
            .ToList();
    }

    /// <summary>由明细实时生成可下载的日志 Excel。</summary>
    public static void ExportBatchLog(int batchId, string path)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        var details = LoadDetails(batchId);

        using var pkg = new ExcelPackage();
        var sheet = pkg.Workbook.Worksheets.Add("批处理日志");
        var headers = new[] { "行号", "项目ID", "项目编号", "项目名称", "原绩效", "新绩效", "结果", "失败原因" };
        for (var c = 0; c < headers.Length; c++)
            sheet.Cells[1, c + 1].Value = headers[c];

        for (var i = 0; i < details.Count; i++)
        {
            var d = details[i];
            var row = i + 2;
            sheet.Cells[row, 1].Value = d.RowNo;
            sheet.Cells[row, 2].Value = d.ProjectId;
            sheet.Cells[row, 3].Value = d.ProjectNumber;
            sheet.Cells[row, 4].Value = d.ProjectName;
            sheet.Cells[row, 5].Value = d.OldText;
            sheet.Cells[row, 6].Value = d.NewText;
            sheet.Cells[row, 7].Value = d.ResultText;
            sheet.Cells[row, 8].Value = d.Message;
        }
        sheet.Cells[1, 1, 1, headers.Length].Style.Font.Bold = true;
        sheet.View.FreezePanes(2, 1);
        var fitRows = Math.Min(details.Count + 1, 200);
        sheet.Cells[1, 1, fitRows, headers.Length].AutoFitColumns(10, 60);

        pkg.SaveAs(new FileInfo(path));
    }
```

补 `using QQCPA.Models;`、`using Microsoft.EntityFrameworkCore;`。

- [ ] **Step 4: 跑测试确认通过**

```bash
dotnet build QQCPA.UITests/QQCPA.UITests.csproj -v q --nologo
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build \
  --filter "FullyQualifiedName~PerformanceBatchLogTests" -v q --nologo
```

预期：1 个测试通过。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/PerformanceBatchService.cs QQCPA.UITests/PerformanceBatchLogTests.cs
git commit -m "$(cat <<'EOF'
feat(finance): 批处理日志落库、历史查询与日志导出

Co-Authored-By: Claude Code <noreply@anthropic.com>
EOF
)"
```

---

### Task 5: 关键词搜索

**Files:**
- Modify: `QQCPA/Views/FinanceManagement/ProFinanceDataSummaryPage.xaml`（Row 0 区域）
- Modify: `QQCPA/Views/FinanceManagement/ProFinanceDataSummaryPage.xaml.cs`
- Test: `QQCPA.UITests/ProFinanceKeywordSearchTests.cs`

**Interfaces:**
- Produces:
  - `public void ApplyKeywordFilter(string keyword)`
  - `public IReadOnlyList<ProFinanceSummaryDisplayRow> DisplayRowsForTest { get; }`
  - `public string SummaryReceiveableForTest { get; }`
  - 测试用控件名：`TxtKeyword`、`BtnKeywordSearch`

- [ ] **Step 1: 写失败测试**

`QQCPA.UITests/ProFinanceKeywordSearchTests.cs`：

```csharp
using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ProFinanceKeywordSearchTests
{
    [Fact(DisplayName = "TC-PROFIN-SEARCH-01 关键字按编号/名称过滤，清空恢复")]
    public void Keyword_FiltersRows_AndClears()
    {
        TestConfigBootstrap.Ensure();
        var observed = RunOnSta(() =>
        {
            var page = new ProFinanceDataSummaryPage();
            var window = new Window
            {
                Width = 1400, Height = 900, ShowActivated = false, Content = page
            };
            window.Show();
            page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

            var total = page.DisplayRowsForTest.Count;
            var sample = page.DisplayRowsForTest.First(r =>
                !string.IsNullOrWhiteSpace(r.ProjectNumber) || !string.IsNullOrWhiteSpace(r.Name));
            var keyword = !string.IsNullOrWhiteSpace(sample.ProjectNumber)
                ? sample.ProjectNumber
                : sample.Name;

            page.ApplyKeywordFilter(keyword);
            var filtered = page.DisplayRowsForTest.ToList();

            page.ApplyKeywordFilter("");
            var restored = page.DisplayRowsForTest.Count;

            window.Close();
            return (total, keyword, filtered, restored,
                    summary: page.SummaryReceiveableForTest);
        });

        Assert.True(observed.total > 0, "库中没有项目数据");
        Assert.NotEmpty(observed.filtered);
        Assert.True(observed.filtered.Count <= observed.total);
        Assert.All(observed.filtered, r =>
            Assert.True(
                (r.ProjectNumber ?? "").Contains(observed.keyword, StringComparison.OrdinalIgnoreCase) ||
                (r.Name ?? "").Contains(observed.keyword, StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(observed.total, observed.restored);
    }

    private static T RunOnSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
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
        if (error != null) throw new InvalidOperationException("STA 执行失败", error);
        return result;
    }
}
```

- [ ] **Step 2: 跑测试确认失败**

```bash
dotnet build QQCPA.UITests/QQCPA.UITests.csproj -v q --nologo
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build \
  --filter "FullyQualifiedName~ProFinanceKeywordSearchTests" -v q --nologo
```

预期：编译失败（`ApplyKeywordFilter` / `DisplayRowsForTest` 不存在）。

- [ ] **Step 3: 改 XAML**

把 `ProFinanceDataSummaryPage.xaml` 中现有的：

```xml
            <StackPanel Grid.Row="0" Orientation="Horizontal" HorizontalAlignment="Right" Margin="0,0,0,3">
                <Button x:Name="SearchToggleBtn" ...>
```

替换为：

```xml
            <Grid Grid.Row="0" Margin="0,0,0,3">
                <StackPanel Orientation="Horizontal" HorizontalAlignment="Left">
                    <TextBlock Text="关键字：" VerticalAlignment="Center" Margin="0,0,5,0" Foreground="#555"/>
                    <dxe:TextEdit x:Name="TxtKeyword" Width="220" Height="26"
                                  NullText="项目编号/项目名称"/>
                    <dx:SimpleButton x:Name="BtnKeywordSearch" Content="查询" Width="70" Height="26"
                                     Margin="5,0,0,0" Click="BtnKeywordSearch_Click"/>
                </StackPanel>
                <StackPanel Orientation="Horizontal" HorizontalAlignment="Right">
                    <Button x:Name="SearchToggleBtn" Click="SearchToggleBtn_Click"
                            Padding="10,3,10,3" Height="28">
                        <Button.Content>
                            <StackPanel Orientation="Horizontal">
                                <Image Margin="0,0,3,0" Source="/Assets/Icons/ActionIcon/configure.png" Width="16" Height="16"/>
                                <TextBlock VerticalAlignment="Center" Text="搜索面板" FontSize="12"/>
                            </StackPanel>
                        </Button.Content>
                    </Button>
                </StackPanel>
            </Grid>
```

- [ ] **Step 4: 改 code-behind**

在字段区加入：

```csharp
    private string _keyword = string.Empty;
```

在 `LoadData()` 把：

```csharp
        gridControl.ItemsSource = _allRows;
        UpdateSummaryFooter();
```

替换为：

```csharp
        ApplyKeywordFilter(_keyword);
```

在 `#region 筛选面板` 区域加入：

```csharp
    private void BtnKeywordSearch_Click(object sender, RoutedEventArgs e)
        => ApplyKeywordFilter(TxtKeyword.Text);

    /// <summary>按项目编号/名称过滤当前全量行；空关键字恢复全量。</summary>
    public void ApplyKeywordFilter(string keyword)
    {
        _keyword = (keyword ?? string.Empty).Trim();
        if (_keyword.Length == 0)
        {
            gridControl.ItemsSource = _allRows;
        }
        else
        {
            gridControl.ItemsSource = _allRows
                .Where(r => Contains(r.ProjectNumber, _keyword) || Contains(r.Name, _keyword))
                .ToList();
        }
        UpdateSummaryFooter();
    }

    private static bool Contains(string value, string keyword)
        => (value ?? string.Empty).Contains(keyword, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<ProFinanceSummaryDisplayRow> DisplayRowsForTest
        => (gridControl.ItemsSource as IEnumerable<ProFinanceSummaryDisplayRow>)?.ToList()
           ?? new List<ProFinanceSummaryDisplayRow>();

    public string SummaryReceiveableForTest => TxtSumReceiveable.Text;
```

需要补 `using System.Collections.Generic;`（已有 `System.Collections.Generic`? 文件顶部已有 `System.Collections.Generic` —— 检查：当前 using 有 System.Collections.Generic，是的有）。

- [ ] **Step 5: 跑测试确认通过**

```bash
dotnet build QQCPA.UITests/QQCPA.UITests.csproj -v q --nologo
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build \
  --filter "FullyQualifiedName~ProFinanceKeywordSearchTests" -v q --nologo
```

预期：1 个测试通过。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Views/FinanceManagement/ProFinanceDataSummaryPage.xaml \
  QQCPA/Views/FinanceManagement/ProFinanceDataSummaryPage.xaml.cs \
  QQCPA.UITests/ProFinanceKeywordSearchTests.cs
git commit -m "$(cat <<'EOF'
feat(finance): 项目财务总表关键词搜索

Co-Authored-By: Claude Code <noreply@anthropic.com>
EOF
)"
```

---

### Task 6: 页面入口与导入/日志交互

**Files:**
- Modify: `QQCPA/Views/FinanceManagement/ProFinanceDataSummaryPage.xaml.cs`
- Modify: `QQCPA/Views/FinanceManagement/FinanceSummaryPage.xaml`
- Modify: `QQCPA/Views/FinanceManagement/FinanceSummaryPage.xaml.cs`

**Interfaces:**
- Consumes: `PerformanceBatchService.RunImport(...)`、`PerformanceBatchLogWindow`（Task 7）
- Produces:
  - `ProFinanceDataSummaryPage.ExportPerformance()`
  - `ProFinanceDataSummaryPage.ImportPerformanceAsync() : Task`
  - `ProFinanceDataSummaryPage.OpenPerformanceBatchLog()`
  - `FinanceSummaryPage.UpdateProjectToolsState()`

- [ ] **Step 1: 在 ProFinanceDataSummaryPage 加三个入口**

在 `#region 导出` 区域追加（保留原有 `ExportToExcel`）：

```csharp
    /// <summary>绩效导出：全部展示字段 + 项目ID，绩效列为可编辑的 是/否。</summary>
    public void ExportPerformance()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Excel Files (*.xlsx)|*.xlsx",
            FileName = $"项目财务绩效_{DateTime.Now:yyyyMMddHHmm}.xlsx"
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            PerformanceBatchService.Export(DisplayRowsForTest, dialog.FileName);
            MessageBox.Show("导出成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导出失败：{ex.Message}", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>批处理绩效导入：进度框 + 结果/日志窗口。</summary>
    public async Task ImportPerformanceAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Excel Files (*.xlsx)|*.xlsx",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true) return;

        int batchId;
        try
        {
            batchId = await KnowledgeManagement.ProgressDialog.RunModalAsync(
                "正在批量更新绩效",
                dlg => Task.Run(() => PerformanceBatchService.RunImport(
                    dialog.FileName,
                    new Progress<PerformanceBatchProgress>(p =>
                        dlg.Report(new KnowledgeManagement.ProgressState(
                            p.Done, p.Total, p.Current))),
                    System.IO.Path.GetFileName(dialog.FileName),
                    Session.CurrentUser?.UserId,
                    Session.CurrentUser?.Name)));
        }
        catch (Exception ex)
        {
            MessageBox.Show($"批量导入失败：{ex.Message}", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        LoadData();
        ShowOwnedWindow(new PerformanceBatchLogWindow(batchId));
    }

    public void OpenPerformanceBatchLog()
        => ShowOwnedWindow(new PerformanceBatchLogWindow());

    private static void ShowOwnedWindow(Window window)
    {
        window.Owner = KnowledgeManagement.ProgressDialog.PickOwnerWindow(
            Application.Current?.Windows?.OfType<Window>() ?? System.Linq.Enumerable.Empty<Window>());
        window.ShowDialog();
    }
```

需要的 using：`System.Threading.Tasks`、`QQCPA.Models`（无）、`QQCPA.Services`、`System.Windows`（已有）、`System.Linq`（已有）。

注意 `DisplayRowsForTest` 的类型是 `IReadOnlyList<ProFinanceSummaryDisplayRow>`，与 `Export` 参数一致。

- [ ] **Step 2: 工具栏 XAML**

`FinanceSummaryPage.xaml` 的 Bar.ItemLinks 增加三行：

```xml
                        <dxb:BarButtonItemLink BarItemName="btnPerformanceExport"/>
                        <dxb:BarButtonItemLink BarItemName="btnPerformanceImport"/>
                        <dxb:BarButtonItemLink BarItemName="btnPerformanceLog"/>
```

`BarManager.Items` 增加三个 BarButtonItem：

```xml
                <dxb:BarButtonItem x:Name="btnPerformanceExport"
                                   Content="绩效导出"
                                   Glyph="/QQCPA;component/Assets/Icons/ActionIcon/export.png"
                                   GlyphSize="Small"
                                   BarItemDisplayMode="ContentAndGlyph"
                                   ItemClick="BtnPerformanceExport_Click"/>
                <dxb:BarButtonItem x:Name="btnPerformanceImport"
                                   Content="批处理绩效导入"
                                   Glyph="/QQCPA;component/Assets/Icons/ActionIcon/upload.png"
                                   GlyphSize="Small"
                                   BarItemDisplayMode="ContentAndGlyph"
                                   ItemClick="BtnPerformanceImport_Click"/>
                <dxb:BarButtonItem x:Name="btnPerformanceLog"
                                   Content="批处理日志"
                                   Glyph="/QQCPA;component/Assets/Icons/ActionIcon/download.png"
                                   GlyphSize="Small"
                                   BarItemDisplayMode="ContentAndGlyph"
                                   ItemClick="BtnPerformanceLog_Click"/>
```

TabControl 增加事件：

```xml
        <TabControl Grid.Row="1" x:Name="tabControl" Margin="5" Padding="5"
                    SelectionChanged="TabControl_SelectionChanged">
```

- [ ] **Step 3: FinanceSummaryPage code-behind**

```csharp
using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Services;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.FinanceManagement;

public partial class FinanceSummaryPage : UserControl
{
    public FinanceSummaryPage()
    {
        InitializeComponent();
        Loaded += (_, __) => UpdateProjectToolsState();
    }

    private void BtnRefresh_Click(object s, ItemClickEventArgs e)
    {
        if (tabContract.IsSelected)
            contractPage.LoadData();
        else
            projectPage.LoadData();
    }

    private void BtnExport_Click(object s, ItemClickEventArgs e)
    {
        if (tabContract.IsSelected)
            contractPage.ExportToExcel();
        else
            projectPage.ExportToExcel();
    }

    private void BtnPerformanceExport_Click(object s, ItemClickEventArgs e)
        => projectPage.ExportPerformance();

    private async void BtnPerformanceImport_Click(object s, ItemClickEventArgs e)
        => await projectPage.ImportPerformanceAsync();

    private void BtnPerformanceLog_Click(object s, ItemClickEventArgs e)
        => projectPage.OpenPerformanceBatchLog();

    private void TabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // 不做 OriginalSource 过滤：子控件的选择变化冒泡上来时重算一次也无副作用。
        UpdateProjectToolsState();
    }

    /// <summary>项目 tab 才启用绩效相关按钮；批处理权限仅财务角色可见。</summary>
    public void UpdateProjectToolsState()
    {
        var onProject = tabProject.IsSelected;
        btnPerformanceExport.IsEnabled = onProject;

        using var db = new SageLightDbContext();
        var canBatch = PerformanceBatchService.CanUse(db);
        btnPerformanceImport.IsVisible = canBatch;
        btnPerformanceLog.IsVisible = canBatch;
        btnPerformanceImport.IsEnabled = onProject;
        btnPerformanceLog.IsEnabled = onProject;
    }

    // ---- 直测钩子（本仓无 InternalsVisibleTo） ----
    public BarButtonItem PerformanceExportButtonForTest => btnPerformanceExport;
    public BarButtonItem PerformanceImportButtonForTest => btnPerformanceImport;
    public BarButtonItem PerformanceLogButtonForTest => btnPerformanceLog;
    public TabItem ProjectTabForTest => tabProject;
    public TabItem ContractTabForTest => tabContract;
}
```

- [ ] **Step 4: 构建（此时 `PerformanceBatchLogWindow` 尚未创建，编译失败是预期的，进入 Task 7 后一起通过）**

```bash
dotnet build QQCPA.UITests/QQCPA.UITests.csproj -v q --nologo
```

预期：仅缺 `PerformanceBatchLogWindow` 的编译错误。

- [ ] **Step 5: 提交（与 Task 7 合并提交，或在此暂不提交）**

本任务不单独提交，随 Task 7 一起提交。

---

### Task 7: 批处理日志窗口与工具栏联动测试

**Files:**
- Create: `QQCPA/Views/FinanceManagement/PerformanceBatchLogWindow.xaml`
- Create: `QQCPA/Views/FinanceManagement/PerformanceBatchLogWindow.xaml.cs`
- Test: `QQCPA.UITests/FinanceSummaryToolsTests.cs`
- Test: `QQCPA.UITests/PerformanceBatchLogWindowTests.cs`

**Interfaces:**
- Consumes: Task 4 的 `LoadBatches/LoadDetails/ExportBatchLog`
- Produces: `PerformanceBatchLogWindow(int? initialBatchId = null)`

- [ ] **Step 1: 写窗口 XAML**

`PerformanceBatchLogWindow.xaml`：

```xml
<Window x:Class="QQCPA.Views.FinanceManagement.PerformanceBatchLogWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:dx="http://schemas.devexpress.com/winfx/2008/xaml/core"
        xmlns:dxg="http://schemas.devexpress.com/winfx/2008/xaml/grid"
        Title="批处理日志" Width="1000" Height="650"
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
            <dx:SimpleButton x:Name="BtnDownload" Content="下载日志" Width="90" Height="26"
                             Margin="5,0,0,0" Click="BtnDownload_Click"/>
            <dx:SimpleButton x:Name="BtnClose" Content="关闭" Width="70" Height="26"
                             Margin="5,0,0,0" Click="BtnClose_Click"/>
        </StackPanel>

        <dxg:GridControl Grid.Row="1" x:Name="gridBatches" AutoPopulateColumns="False">
            <dxg:GridControl.View>
                <dxg:TableView AllowEditing="False" ShowGroupPanel="False" NavigationStyle="Row"
                               CurrentItemChanged="GridBatches_CurrentItemChanged"/>
            </dxg:GridControl.View>
            <dxg:GridControl.Columns>
                <dxg:GridColumn FieldName="BatchId" Header="批次" Width="60"/>
                <dxg:GridColumn FieldName="CreateTime" Header="时间" Width="140"/>
                <dxg:GridColumn FieldName="UserName" Header="操作人" Width="80"/>
                <dxg:GridColumn FieldName="FileName" Header="文件" Width="240"/>
                <dxg:GridColumn FieldName="TotalCount" Header="总数" Width="60"/>
                <dxg:GridColumn FieldName="SuccessCount" Header="成功" Width="60"/>
                <dxg:GridColumn FieldName="FailCount" Header="失败" Width="60"/>
            </dxg:GridControl.Columns>
        </dxg:GridControl>

        <TextBlock Grid.Row="2" Text="更新明细" FontWeight="Bold" Margin="0,6,0,3"/>

        <dxg:GridControl Grid.Row="3" x:Name="gridDetails" AutoPopulateColumns="False">
            <dxg:GridControl.View>
                <dxg:TableView AllowEditing="False" ShowGroupPanel="False" NavigationStyle="Row"/>
            </dxg:GridControl.View>
            <dxg:GridControl.Columns>
                <dxg:GridColumn FieldName="RowNo" Header="行号" Width="60"/>
                <dxg:GridColumn FieldName="ProjectId" Header="项目ID" Width="80"/>
                <dxg:GridColumn FieldName="ProjectNumber" Header="项目编号" Width="120"/>
                <dxg:GridColumn FieldName="ProjectName" Header="项目名称" Width="180"/>
                <dxg:GridColumn FieldName="OldText" Header="原绩效" Width="70"/>
                <dxg:GridColumn FieldName="NewText" Header="新绩效" Width="70"/>
                <dxg:GridColumn FieldName="ResultText" Header="结果" Width="60"/>
                <dxg:GridColumn FieldName="Message" Header="失败原因" Width="200"/>
            </dxg:GridControl.Columns>
        </dxg:GridControl>
    </Grid>
</Window>
```

- [ ] **Step 2: 写窗口 code-behind**

```csharp
using DevExpress.Xpf.Grid;
using Microsoft.Win32;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.FinanceManagement;

/// <summary>批处理日志：上方批次历史、下方选中批次明细，可下载明细 Excel。</summary>
public partial class PerformanceBatchLogWindow : Window
{
    public PerformanceBatchLogWindow() : this(null) { }

    public PerformanceBatchLogWindow(int? initialBatchId)
    {
        InitializeComponent();
        LoadBatches(initialBatchId);
    }

    public void LoadBatches(int? selectBatchId = null)
    {
        var batches = PerformanceBatchService.LoadBatches();
        gridBatches.ItemsSource = batches;

        var target = selectBatchId.HasValue
            ? batches.FirstOrDefault(b => b.BatchId == selectBatchId.Value)
            : batches.FirstOrDefault();
        if (target == null)
        {
            gridDetails.ItemsSource = null;
            return;
        }

        gridBatches.SelectedItem = target;
        gridDetails.ItemsSource = PerformanceBatchService.LoadDetails(target.BatchId);
    }

    private void GridBatches_CurrentItemChanged(object sender, CurrentItemChangedEventArgs e)
    {
        gridDetails.ItemsSource = e.NewItem is SysPerformanceBatchLog batch
            ? PerformanceBatchService.LoadDetails(batch.BatchId)
            : null;
    }

    public void DownloadLog()
    {
        var batch = gridBatches.SelectedItem as SysPerformanceBatchLog;
        if (batch == null)
        {
            MessageBox.Show("请先选择一个批次", "提示");
            return;
        }

        var dialog = new SaveFileDialog
        {
            Filter = "Excel Files (*.xlsx)|*.xlsx",
            FileName = $"绩效批处理日志_{batch.BatchId}_{batch.CreateTime:yyyyMMddHHmm}.xlsx"
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            PerformanceBatchService.ExportBatchLog(batch.BatchId, dialog.FileName);
            MessageBox.Show("导出成功", "提示");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导出失败：{ex.Message}", "提示");
        }
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e)
        => LoadBatches((gridBatches.SelectedItem as SysPerformanceBatchLog)?.BatchId);

    private void BtnDownload_Click(object sender, RoutedEventArgs e) => DownloadLog();

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    // ---- 直测钩子 ----
    public IEnumerable BatchItemsForTest => gridBatches.ItemsSource as IEnumerable;
    public IEnumerable DetailItemsForTest => gridDetails.ItemsSource as IEnumerable;
}
需要 `using System.Collections;`（上方已含）。
```

- [ ] **Step 3: 写工具栏联动测试**

`QQCPA.UITests/FinanceSummaryToolsTests.cs`：

```csharp
using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class FinanceSummaryToolsTests
{
    [Fact(DisplayName = "TC-PBATCH-UI-01 项目 tab 启用，合同 tab 禁用；管理员可见批处理按钮")]
    public void ToolbarButtons_FollowSelectedTab()
    {
        TestConfigBootstrap.Ensure();
        BackendSession.LoginAsTestUser();

        var observed = RunOnSta(() =>
        {
            var page = new FinanceSummaryPage();
            // 必须真正挂进窗口：TabItem 的 IsSelected 联动依赖 TabControl 生成容器。
            var window = new Window
            {
                Width = 1200, Height = 800, ShowActivated = false, Content = page
            };
            window.Show();
            page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            page.UpdateProjectToolsState();

            var initial = (export: page.PerformanceExportButtonForTest.IsEnabled,
                           importEnabled: page.PerformanceImportButtonForTest.IsEnabled,
                           importVisible: page.PerformanceImportButtonForTest.IsVisible,
                           logVisible: page.PerformanceLogButtonForTest.IsVisible);

            page.ContractTabForTest.IsSelected = true;
            page.UpdateProjectToolsState();
            var onContract = (export: page.PerformanceExportButtonForTest.IsEnabled,
                              import: page.PerformanceImportButtonForTest.IsEnabled,
                              log: page.PerformanceLogButtonForTest.IsEnabled);

            page.ProjectTabForTest.IsSelected = true;
            page.UpdateProjectToolsState();
            var back = (export: page.PerformanceExportButtonForTest.IsEnabled,
                        import: page.PerformanceImportButtonForTest.IsEnabled);

            window.Close();
            return (initial, onContract, back);
        });

        Assert.True(observed.initial.export);
        Assert.True(observed.initial.importVisible);
        Assert.True(observed.initial.logVisible);
        Assert.True(observed.initial.importEnabled);

        Assert.False(observed.onContract.export);
        Assert.False(observed.onContract.import);
        Assert.False(observed.onContract.log);

        Assert.True(observed.back.export);
        Assert.True(observed.back.import);
    }

    private static T RunOnSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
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
        if (error != null) throw new InvalidOperationException("STA 执行失败", error);
        return result;
    }
}
```

- [ ] **Step 4: 写窗口测试**

`QQCPA.UITests/PerformanceBatchLogWindowTests.cs`：

```csharp
using System;
using System.Linq;
using System.Threading;
using System.Windows.Threading;
using QQCPA.Services;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class PerformanceBatchLogWindowTests
{
    [Fact(DisplayName = "TC-PBATCH-UI-02 日志窗口加载批次与明细")]
    public void Window_LoadsBatchesAndDetails()
    {
        TestConfigBootstrap.Ensure();
        var batches = PerformanceBatchService.LoadBatches();
        var expectedDetails = batches.Count == 0
            ? 0
            : PerformanceBatchService.LoadDetails(batches[0].BatchId).Count;

        var observed = RunOnSta(() =>
        {
            var window = new PerformanceBatchLogWindow();
            var batchCount = window.BatchItemsForTest?.Cast<object>().Count() ?? 0;
            var detailCount = window.DetailItemsForTest?.Cast<object>().Count() ?? 0;
            window.Close();
            return (batchCount, detailCount);
        });

        Assert.Equal(batches.Count, observed.batchCount);
        Assert.Equal(expectedDetails, observed.detailCount);
    }

    private static T RunOnSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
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
        if (error != null) throw new InvalidOperationException("STA 执行失败", error);
        return result;
    }
}
```

- [ ] **Step 5: 构建并跑本特性全部测试**

```bash
dotnet build QQCPA.UITests/QQCPA.UITests.csproj -v q --nologo
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build \
  --filter "FullyQualifiedName~PerformanceBatch|FullyQualifiedName~ProFinanceKeywordSearch|FullyQualifiedName~FinanceSummaryTools" \
  -v q --nologo
```

预期：全部通过（约 8–10 个）。

- [ ] **Step 6: 回归既有财务总表测试**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build \
  --filter "FullyQualifiedName~ProFinanceDataSummary|FullyQualifiedName~ProFinanceSummary" \
  -v q --nologo
```

预期：既有测试仍通过。

- [ ] **Step 7: 提交**

```bash
git add QQCPA/Views/FinanceManagement/PerformanceBatchLogWindow.xaml \
  QQCPA/Views/FinanceManagement/PerformanceBatchLogWindow.xaml.cs \
  QQCPA/Views/FinanceManagement/FinanceSummaryPage.xaml \
  QQCPA/Views/FinanceManagement/FinanceSummaryPage.xaml.cs \
  QQCPA/Views/FinanceManagement/ProFinanceDataSummaryPage.xaml.cs \
  QQCPA.UITests/FinanceSummaryToolsTests.cs \
  QQCPA.UITests/PerformanceBatchLogWindowTests.cs
git commit -m "$(cat <<'EOF'
feat(finance): 批处理绩效导入、进度与日志窗口

Co-Authored-By: Claude Code <noreply@anthropic.com>
EOF
)"
```

---

### Task 8: 手工验收与文档收尾

**Files:**
- Modify: `docs/财务管理-测试计划与用例.md`（追加本特性用例）
- No production code changes.

- [ ] **Step 1: 启动后端（如未启动）**

```bash
dotnet run --project QQCPA.FileServer > .log-fileserver.out 2> .log-fileserver.err &
```

- [ ] **Step 2: 人工走查清单**

1. 以 `liujw/961217` 登录 → 财务管理 → 财务总表。
2. 项目 tab：展开搜索面板，关键字输入项目编号片段 → 查询 → 仅剩匹配行，底部合计变化；清空 → 查询 → 全量恢复。
3. 点「绩效导出」→ 保存 xlsx → 打开确认：绩效为 是/否 且可下拉修改；13 列齐全；项目ID 在最后一列。
4. 修改若干行绩效（是/否）→ 保存 → 点「批处理绩效导入」→ 选文件 → 观察进度条与当前项目文字 → 完成后弹出结果窗口。
5. 结果窗口核对成功/失败行与原因；点「下载日志」保存并打开。
6. 切到合同 tab：三个绩效按钮禁用（导入/日志仍可见但灰）。
7. 点「批处理日志」：历史列表含刚才批次，选中后明细正确；再下载一次日志。
8. 用一个非财务角色（无 `004001002`）登录：导入/日志按钮不显示。

- [ ] **Step 3: 追加测试用例文档**

在 `docs/财务管理-测试计划与用例.md` 末尾追加：

```markdown
## 项目财务总表：搜索与批处理绩效（2026-11-09）

- TC-PROFIN-SEARCH-01 关键字按项目编号/名称过滤，清空恢复，合计随结果刷新。
- TC-PBATCH-EXP-01 绩效导出 13 列、是/否文本、下拉校验、项目ID 列。
- TC-PBATCH-IMP-01 逐行继续：成功、无变化、非法值、项目不存在、文件内重复ID。
- TC-PBATCH-LOG-01 批次头/明细落库，历史查询与日志 Excel 导出。
- TC-PBATCH-PERM-01 未登录放行、超管放行、无权限拒绝。
- TC-PBATCH-UI-01 项目 tab 启用、合同 tab 禁用；管理员可见批处理按钮。
- TC-PBATCH-UI-02 日志窗口批次/明细加载。
```

- [ ] **Step 4: 提交**

```bash
git add docs/财务管理-测试计划与用例.md
git commit -m "$(cat <<'EOF'
docs(finance): 补充绩效批处理测试用例

Co-Authored-By: Claude Code <noreply@anthropic.com>
EOF
)"
```

---

## 完成标准

- Task 1–7 的测试全部通过，既有 `ProFinanceDataSummary*` 测试不回归。
- `database/performance-batch-log.sql` 已在本机库执行（module=1、grants=3）。
- 人工走查清单第 1–8 项通过。
- 工具栏三个新按钮、搜索框、导入进度、结果窗口、日志窗口均可在真实客户端中使用。
