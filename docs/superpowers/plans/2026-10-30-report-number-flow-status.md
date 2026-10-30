# 报告唯一编号与流程状态展示 — 实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 为报告/修改记录引入唯一编号，并在项目报告页与修改历史页展示报告流程、修改流程的当前节点与状态，同时修复 FlowWindow 启动流程的报错。

**Architecture:** 数据库加列 + 一次性回填脚本；编号生成集中在 `ReportNumberService`；文件夹命名统一走 `ReportFolderNaming`（新记录用编号、历史记录保留旧名）；流程状态汇总由 `ReportFlowService` 批量查询后拼装，UI 只做绑定。

**Tech Stack:** .NET 9 / WPF / DevExpress 26.1.4 / EF Core / SQL Server (sagelightdb) / xUnit + FlaUI 测试项目 QQCPA.UITests。

**Spec:** `docs/superpowers/specs/2026-10-30-report-number-flow-status-design.md`

## Global Constraints

- DevExpress 包版本必须是 26.1.4，不得浮动到 26.1.5。
- 跑测试前不能有 QQCPA.exe 在运行（会锁 `QQCPA.exe` 导致构建失败）；FileServer 可在运行。
- 文件夹相关测试需要 FileServer 在 `localhost:5000` 运行（当前已在跑）。
- 所有 `.sql` 脚本必须以 **UTF-8 BOM** 保存（sqlcmd 否则按 GBK 解码，中文注释会吞掉下一行）。
- 报告编号生成后不可变；历史文件夹名不得改动。
- 新编号格式：报告 `{项目名称}{服务子类}{0001}`；修改 `{报告编号}-修01`。
- 报告/修改文件夹在 Windows 下单段名最长 255，截断上限取 200 字符并保留末尾序号。

---

### Task 1: 数据库列、回填脚本与模型属性

**Files:**
- Create: `database/proj-report-number.sql`
- Modify: `QQCPA/Models/ProjReportInfo.cs`（在 `TransationGuid` 之后追加）
- Modify: `QQCPA/Models/ProjSignReport.cs`（在 `TransationGuid` 之后追加）
- Test: `QQCPA.UITests/ReportNumberSchemaTests.cs`

**Interfaces:**
- Produces: `ProjReportInfo.ReportNumber` / `ReportFolderName`（`string`），
  `ProjSignReport.ModifyNumber` / `ModifyFolderName`（`string`）。

- [ ] **Step 1: 写迁移脚本**

`database/proj-report-number.sql`（文件名必须以 BOM 保存，中文注释才不会被 GBK 解码吞行）：

```sql
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

IF COL_LENGTH('dbo.Proj_ReportInfo', 'ReportNumber') IS NULL
    ALTER TABLE dbo.Proj_ReportInfo ADD ReportNumber nvarchar(300) NULL;
IF COL_LENGTH('dbo.Proj_ReportInfo', 'ReportFolderName') IS NULL
    ALTER TABLE dbo.Proj_ReportInfo ADD ReportFolderName nvarchar(300) NULL;
IF COL_LENGTH('dbo.Proj_SignReport', 'ModifyNumber') IS NULL
    ALTER TABLE dbo.Proj_SignReport ADD ModifyNumber nvarchar(300) NULL;
IF COL_LENGTH('dbo.Proj_SignReport', 'ModifyFolderName') IS NULL
    ALTER TABLE dbo.Proj_SignReport ADD ModifyFolderName nvarchar(300) NULL;

COMMIT TRANSACTION;
GO

-- 历史报告编号回填：按 项目+服务子类 分组，组内按 ReportID 升序；序号接在已有序号之后。
BEGIN TRANSACTION;

;WITH base AS (
    SELECT r.ProjectID,
           ISNULL(r.SunServiceTypeID, p.SubServiceTypeID) AS SubId,
           MAX(TRY_CAST(RIGHT(r.ReportNumber, 4) AS int)) AS MaxSeq
    FROM dbo.Proj_ReportInfo r
    JOIN dbo.Proj_BaseInfo p ON p.ProjectID = r.ProjectID
    WHERE r.ReportNumber IS NOT NULL
    GROUP BY r.ProjectID, ISNULL(r.SunServiceTypeID, p.SubServiceTypeID)
), todo AS (
    SELECT r.ReportID,
           r.ProjectID,
           ISNULL(r.SunServiceTypeID, p.SubServiceTypeID) AS SubId,
           LTRIM(RTRIM(ISNULL(p.Name, ''))) + LTRIM(RTRIM(ISNULL(sub.Name, ''))) AS Prefix,
           ROW_NUMBER() OVER (
               PARTITION BY r.ProjectID, ISNULL(r.SunServiceTypeID, p.SubServiceTypeID)
               ORDER BY r.ReportID) AS Rn
    FROM dbo.Proj_ReportInfo r
    JOIN dbo.Proj_BaseInfo p ON p.ProjectID = r.ProjectID
    LEFT JOIN dbo.Sys_FileDictionary sub
           ON sub.FileDictionaryID = ISNULL(r.SunServiceTypeID, p.SubServiceTypeID)
    WHERE r.ReportNumber IS NULL
)
UPDATE r
SET ReportNumber = t.Prefix + RIGHT('0000' + CAST(ISNULL(b.MaxSeq, 0) + t.Rn AS varchar(10)), 4),
    ReportFolderName = N'报告信息 # ' + CAST(r.ReportID AS nvarchar(20))
FROM dbo.Proj_ReportInfo r
JOIN todo t ON t.ReportID = r.ReportID
LEFT JOIN base b ON b.ProjectID = t.ProjectID AND b.SubId = t.SubId;

COMMIT TRANSACTION;
GO

-- 历史修改编号回填：报告编号 + -修NN，按 SignReportID 升序；文件夹名钉成旧名。
BEGIN TRANSACTION;

;WITH base AS (
    SELECT s.ReportID,
           MAX(TRY_CAST(RIGHT(s.ModifyNumber, 2) AS int)) AS MaxSeq
    FROM dbo.Proj_SignReport s
    WHERE s.ModifyNumber IS NOT NULL
    GROUP BY s.ReportID
), todo AS (
    SELECT s.SignReportID,
           s.ReportID,
           ROW_NUMBER() OVER (PARTITION BY s.ReportID ORDER BY s.SignReportID) AS Rn
    FROM dbo.Proj_SignReport s
    WHERE s.ModifyNumber IS NULL
)
UPDATE s
SET ModifyNumber = r.ReportNumber + N'-修'
        + RIGHT('00' + CAST(ISNULL(b.MaxSeq, 0) + t.Rn AS varchar(10)), 2),
    ModifyFolderName = N'报告修改 # ' + CAST(s.SignReportID AS nvarchar(20))
FROM dbo.Proj_SignReport s
JOIN todo t ON t.SignReportID = s.SignReportID
JOIN dbo.Proj_ReportInfo r ON r.ReportID = s.ReportID
LEFT JOIN base b ON b.ReportID = t.ReportID
WHERE r.ReportNumber IS NOT NULL;

COMMIT TRANSACTION;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'UX_Proj_ReportInfo_ReportNumber'
                 AND object_id = OBJECT_ID('dbo.Proj_ReportInfo'))
    CREATE UNIQUE NONCLUSTERED INDEX UX_Proj_ReportInfo_ReportNumber
        ON dbo.Proj_ReportInfo(ReportNumber)
        WHERE ReportNumber IS NOT NULL;
GO
```

保存后强制写入 BOM：

```bash
powershell -NoProfile -Command "$p='C:\Work\Project\QQCPA\database\proj-report-number.sql'; $c=[IO.File]::ReadAllText($p,[Text.Encoding]::UTF8); [IO.File]::WriteAllText($p,$c,[Text.UTF8Encoding]::new($true))"
```

- [ ] **Step 2: 加模型属性**

`ProjReportInfo.cs`：

```csharp
    /// <summary>报告唯一编号：项目名称 + 服务子类 + 四位序号。生成后不可变。</summary>
    [StringLength(300)]
    public string ReportNumber { get; set; }

    /// <summary>FileServer 上的报告文件夹名（不含“历史文件/”）。历史数据为旧名。</summary>
    [StringLength(300)]
    public string ReportFolderName { get; set; }
```

`ProjSignReport.cs`：

```csharp
    /// <summary>修改编号：报告编号 + "-修NN"。</summary>
    [StringLength(300)]
    public string ModifyNumber { get; set; }

    /// <summary>FileServer 上的修改文件夹名（不含“历史文件/”）。历史数据为旧名。</summary>
    [StringLength(300)]
    public string ModifyFolderName { get; set; }
```

- [ ] **Step 3: 写失败的 schema 测试**

`QQCPA.UITests/ReportNumberSchemaTests.cs`：

```csharp
using System;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ReportNumberSchemaTests
{
    public ReportNumberSchemaTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-RPTNUM-S01 编号列存在")]
    public void Columns_Exist()
    {
        using var db = new SageLightDbContext();
        var conn = db.Database.GetDbConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT
  COL_LENGTH('dbo.Proj_ReportInfo','ReportNumber'),
  COL_LENGTH('dbo.Proj_ReportInfo','ReportFolderName'),
  COL_LENGTH('dbo.Proj_SignReport','ModifyNumber'),
  COL_LENGTH('dbo.Proj_SignReport','ModifyFolderName')";
        using var reader = cmd.ExecuteReader();
        Assert.True(reader.Read());
        for (var i = 0; i < 4; i++)
            Assert.False(reader.IsDBNull(i), $"第 {i + 1} 个编号列不存在");
    }

    [Fact(DisplayName = "TC-RPTNUM-S02 历史报告/修改编号已回填")]
    public void Historical_Rows_Backfilled()
    {
        using var db = new SageLightDbContext();
        var conn = db.Database.GetDbConnection();
        conn.Open();

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT COUNT(*) FROM dbo.Proj_ReportInfo WHERE ReportNumber IS NULL";
            var missing = Convert.ToInt32(cmd.ExecuteScalar());
            Assert.True(missing == 0, $"仍有 {missing} 份报告没有编号");
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"SELECT COUNT(*) FROM dbo.Proj_SignReport s
                                JOIN dbo.Proj_ReportInfo r ON r.ReportID = s.ReportID
                                WHERE r.ReportNumber IS NOT NULL AND s.ModifyNumber IS NULL";
            var missing = Convert.ToInt32(cmd.ExecuteScalar());
            Assert.True(missing == 0, $"仍有 {missing} 条修改记录没有编号");
        }
    }

    [Fact(DisplayName = "TC-RPTNUM-S03 报告编号全库唯一")]
    public void ReportNumber_Unique()
    {
        using var db = new SageLightDbContext();
        var conn = db.Database.GetDbConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"SELECT COUNT(*) FROM (
            SELECT ReportNumber FROM dbo.Proj_ReportInfo
            WHERE ReportNumber IS NOT NULL
            GROUP BY ReportNumber HAVING COUNT(*) > 1) x";
        Assert.Equal(0, Convert.ToInt32(cmd.ExecuteScalar()));
    }
}
```

- [ ] **Step 4: 运行测试确认失败（列不存在）**

Run:
```bash
cd C:/Work/Project/QQCPA/QQCPA.UITests && dotnet test --filter "FullyQualifiedName~ReportNumberSchemaTests" --nologo -v q
```
Expected: FAIL（`ReportNumber` 列不存在）。

- [ ] **Step 5: 执行迁移脚本（两遍验证幂等）**

```bash
cd C:/Work/Project/QQCPA && sqlcmd -S localhost -U sa -P '1qaz!QAZ' -d sagelightdb -C -b -i database/proj-report-number.sql && sqlcmd -S localhost -U sa -P '1qaz!QAZ' -d sagelightdb -C -b -i database/proj-report-number.sql
```

- [ ] **Step 6: 运行测试确认通过**

Run: `dotnet test --filter "FullyQualifiedName~ReportNumberSchemaTests" --nologo -v q`
Expected: PASS（3 个用例）。

- [ ] **Step 7: 提交**

```bash
git add database/proj-report-number.sql QQCPA/Models/ProjReportInfo.cs QQCPA/Models/ProjSignReport.cs QQCPA.UITests/ReportNumberSchemaTests.cs
git commit -m "feat(report): 报告/修改编号列与历史回填"
```

---

### Task 2: 编号生成服务

**Files:**
- Create: `QQCPA/Services/ReportNumberService.cs`
- Test: `QQCPA.UITests/ReportNumberServiceTests.cs`

**Interfaces:**
- Produces:
  - `ReportNumberService.BuildReportNumber(string? projectName, string? subServiceName, int sequence) → string`
  - `ReportNumberService.BuildModifyNumber(string reportNumber, int sequence) → string`
  - `ReportNumberService.TruncateFolderName(string name, int max = 200) → string`
  - `ReportNumberService.EnsureReportNumber(SageLightDbContext db, ProjReportInfo report) → string?`
  - `ReportNumberService.NextModifyNumber(SageLightDbContext db, ProjReportInfo report) → string?`

- [ ] **Step 1: 写失败的测试**

`QQCPA.UITests/ReportNumberServiceTests.cs`：

```csharp
using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ReportNumberServiceTests
{
    public ReportNumberServiceTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-RPTNUM-01 报告编号格式 = 项目名称+服务子类+四位序号")]
    public void BuildReportNumber_Format()
    {
        Assert.Equal("苏伊士环境科技(北京)有限公司2026审计审计0001",
            ReportNumberService.BuildReportNumber(
                "苏伊士环境科技(北京)有限公司2026审计", "审计", 1));
        Assert.Equal("甲乙丙工程咨询0007",
            ReportNumberService.BuildReportNumber("甲乙丙", "工程咨询", 7));
        Assert.Equal("40000", ReportNumberService.BuildReportNumber(null, null, 0));
    }

    [Fact(DisplayName = "TC-RPTNUM-02 修改编号格式 = 报告编号-修NN")]
    public void BuildModifyNumber_Format()
    {
        Assert.Equal("甲乙丙工程咨询0007-修01",
            ReportNumberService.BuildModifyNumber("甲乙丙工程咨询0007", 1));
        Assert.Equal("甲乙丙工程咨询0007-修12",
            ReportNumberService.BuildModifyNumber("甲乙丙工程咨询0007", 12));
    }

    [Fact(DisplayName = "TC-RPTNUM-03 超长文件夹名截断且保留序号")]
    public void TruncateFolderName_KeepsSuffix()
    {
        var number = new string('项', 260) + "0001";
        var truncated = ReportNumberService.TruncateFolderName(number);
        Assert.Equal(200, truncated.Length);
        Assert.EndsWith("0001", truncated);
    }

    [Fact(DisplayName = "TC-RPTNUM-04 同项目同子类序号递增，不同子类互不影响，生成后不变")]
    public void EnsureReportNumber_SequencePerProjectAndSubService()
    {
        int projectId = 0;
        try
        {
            using var db = new SageLightDbContext();
            var project = new ProjBaseInfo
            {
                Name = "UITEST_编号_" + Guid.NewGuid().ToString("N")[..6],
                InstitutionId = 1,
                ReferenceId = 1,
                Annual = "2026",
                ServiceTypeId = 5,
                SubServiceTypeId = 3001,
                CreateTime = DateTime.Now,
                Status = 90
            };
            db.ProjBaseInfos.Add(project);
            db.SaveChanges();
            projectId = project.ProjectId;

            var a = ReportInfoService.Create(db, projectId, 211);
            a.SunServiceTypeId = 3001;
            var numA = ReportNumberService.EnsureReportNumber(db, a);

            var b = ReportInfoService.Create(db, projectId, 211);
            b.SunServiceTypeId = 3001;
            var numB = ReportNumberService.EnsureReportNumber(db, b);

            var c = ReportInfoService.Create(db, projectId, 211);
            c.SunServiceTypeId = 3002;
            var numC = ReportNumberService.EnsureReportNumber(db, c);

            Assert.EndsWith("0001", numA);
            Assert.EndsWith("0002", numB);
            Assert.EndsWith("0001", numC);
            Assert.NotEqual(numA, numB);

            // 改名/改子类后编号不变
            a.SunServiceTypeId = 3002;
            Assert.Equal(numA, ReportNumberService.EnsureReportNumber(db, a));
        }
        finally
        {
            CleanupProject(projectId);
        }
    }

    [Fact(DisplayName = "TC-RPTNUM-05 修改编号按报告内递增")]
    public void NextModifyNumber_SequencePerReport()
    {
        int projectId = 0;
        try
        {
            using var db = new SageLightDbContext();
            var project = new ProjBaseInfo
            {
                Name = "UITEST_修改编号_" + Guid.NewGuid().ToString("N")[..6],
                InstitutionId = 1, ReferenceId = 1, Annual = "2026",
                ServiceTypeId = 5, SubServiceTypeId = 3001,
                CreateTime = DateTime.Now, Status = 90
            };
            db.ProjBaseInfos.Add(project);
            db.SaveChanges();
            projectId = project.ProjectId;

            var report = ReportInfoService.Create(db, projectId, 211);
            report.SunServiceTypeId = 3001;
            var reportNumber = ReportNumberService.EnsureReportNumber(db, report);
            Assert.NotNull(reportNumber);

            Assert.Equal(reportNumber + "-修01", ReportNumberService.NextModifyNumber(db, report));
            db.ProjSignReports.Add(new ProjSignReport
            {
                ReportId = report.ReportId, Title = "第一次修改",
                ModifyNumber = reportNumber + "-修01", CreateTime = DateTime.Now
            });
            db.SaveChanges();
            Assert.Equal(reportNumber + "-修02", ReportNumberService.NextModifyNumber(db, report));
        }
        finally
        {
            CleanupProject(projectId);
        }
    }

    private static void CleanupProject(int projectId)
    {
        if (projectId == 0) return;
        using var db = new SageLightDbContext();
        var reportIds = db.ProjReportInfos.Where(r => r.ProjectId == projectId)
            .Select(r => r.ReportId).ToList();
        db.ProjSignReports.Where(s => reportIds.Contains(s.ReportId)).ExecuteDelete();
        db.ProjReportInfos.Where(r => r.ProjectId == projectId).ExecuteDelete();
        db.ProjBaseInfos.Where(p => p.ProjectId == projectId).ExecuteDelete();
    }
}
```

> 备注：`SubServiceTypeId` 若 `ProjBaseInfo` 无此属性，改用报告中 `SunServiceTypeId` 设值即可，不依赖项目字段。

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test --filter "FullyQualifiedName~ReportNumberServiceTests" --nologo -v q`
Expected: FAIL（找不到 `ReportNumberService`）。

- [ ] **Step 3: 实现服务**

`QQCPA/Services/ReportNumberService.cs`：

```csharp
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace QQCPA.Services;

/// <summary>报告唯一编号与修改编号的生成。
/// 报告：项目名称 + 服务子类名称 + 四位序号（按项目+子类分别递增）。
/// 修改：报告编号 + "-修" + 两位序号（按报告内递增）。生成后不再重算。</summary>
public static class ReportNumberService
{
    public const int MaxFolderNameLength = 200;

    public static string BuildReportNumber(string? projectName, string? subServiceName, int sequence)
        => (projectName ?? "").Trim() + (subServiceName ?? "").Trim() + sequence.ToString("0000");

    public static string BuildModifyNumber(string reportNumber, int sequence)
        => $"{reportNumber}-修{sequence:00}";

    /// <summary>Windows 单段文件名上限 255；截断前面部分并保留末尾序号。</summary>
    public static string TruncateFolderName(string name, int max = MaxFolderNameLength)
    {
        if (string.IsNullOrEmpty(name) || name.Length <= max) return name ?? "";
        var match = Regex.Match(name, @"(\d{4}(?:-修\d{2})?)$");
        var suffix = match.Success ? match.Groups[1].Value : "";
        if (suffix.Length == 0) return name[..max];
        var head = name[..^suffix.Length];
        var keep = Math.Max(0, max - suffix.Length);
        return (head.Length > keep ? head[..keep] : head) + suffix;
    }

    /// <summary>报告没有编号时生成并保存；已有编号直接返回（不可变）。</summary>
    public static string? EnsureReportNumber(SageLightDbContext db, ProjReportInfo report)
    {
        if (report == null) return null;
        if (!string.IsNullOrWhiteSpace(report.ReportNumber)) return report.ReportNumber;

        var project = db.ProjBaseInfos.AsNoTracking()
            .FirstOrDefault(p => p.ProjectId == report.ProjectId);
        if (project == null) return null;

        var subId = report.SunServiceTypeId ?? project.SubServiceTypeId;
        var subName = subId.HasValue
            ? db.SysFileDictionaries.AsNoTracking()
                .Where(d => d.FileDictionaryId == subId.Value)
                .Select(d => d.Name).FirstOrDefault()
            : null;

        var prefix = (project.Name ?? "").Trim() + (subName ?? "").Trim();
        var existing = db.ProjReportInfos.AsNoTracking()
            .Where(r => r.ProjectId == report.ProjectId && r.ReportNumber != null)
            .Select(r => r.ReportNumber)
            .ToList();
        var maxSeq = existing
            .Where(n => n.StartsWith(prefix, StringComparison.Ordinal))
            .Select(n => ParseTail(n, 4))
            .DefaultIfEmpty(0)
            .Max();

        var number = BuildReportNumber(project.Name, subName, maxSeq + 1);
        var folderName = TruncateFolderName(number);

        report.ReportNumber = number;
        if (string.IsNullOrWhiteSpace(report.ReportFolderName))
            report.ReportFolderName = folderName;

        var tracked = db.ProjReportInfos.Find(report.ReportId);
        if (tracked != null && !ReferenceEquals(tracked, report))
        {
            tracked.ReportNumber = report.ReportNumber;
            if (string.IsNullOrWhiteSpace(tracked.ReportFolderName))
                tracked.ReportFolderName = report.ReportFolderName;
        }
        db.SaveChanges();
        return number;
    }

    /// <summary>该报告的下一个修改编号；确保报告先有编号。</summary>
    public static string? NextModifyNumber(SageLightDbContext db, ProjReportInfo report)
    {
        var reportNumber = EnsureReportNumber(db, report);
        if (string.IsNullOrWhiteSpace(reportNumber)) return null;

        var existing = db.ProjSignReports.AsNoTracking()
            .Where(s => s.ReportId == report.ReportId && s.ModifyNumber != null)
            .Select(s => s.ModifyNumber)
            .ToList();
        var prefix = reportNumber + "-修";
        var maxSeq = existing
            .Where(n => n.StartsWith(prefix, StringComparison.Ordinal))
            .Select(n => ParseTail(n, 2))
            .DefaultIfEmpty(0)
            .Max();
        return BuildModifyNumber(reportNumber, maxSeq + 1);
    }

    private static int ParseTail(string value, int digits)
    {
        if (value.Length < digits) return 0;
        return int.TryParse(value[^digits..], out var seq) ? seq : 0;
    }
}
```

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test --filter "FullyQualifiedName~ReportNumberServiceTests" --nologo -v q`
Expected: PASS（5 个用例）。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/ReportNumberService.cs QQCPA.UITests/ReportNumberServiceTests.cs
git commit -m "feat(report): 报告与修改编号生成服务"
```

---

### Task 3: 文件夹命名服务与调用点切换

**Files:**
- Create: `QQCPA/Services/ReportFolderNaming.cs`
- Modify: `QQCPA/Services/ReportFolderService.cs`
- Modify: `QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs`（两处路径）
- Modify: `QQCPA/Views/ProjectManagement/ProjectReportWindow.xaml.cs`（`ScopeRoot`）
- Modify: `QQCPA/Views/ProjectManagement/ReportHistoryWindow.xaml.cs`（打开修改文件夹）
- Modify: `QQCPA/Controls/ProjectFilePanel.xaml.cs`（已知文件夹集合判定）
- Test: `QQCPA.UITests/ReportFolderNamingTests.cs`

**Interfaces:**
- Consumes: `ProjectFileLayout.HistoryRoot`、`ReportCategoryPrefix`、`ReportModCategoryPrefix`。
- Produces:
  - `ReportFolderNaming.ReportFolder(ProjReportInfo) → string`
  - `ReportFolderNaming.ReportFolderName(ProjReportInfo) → string`
  - `ReportFolderNaming.ModFolder(ProjSignReport) → string`
  - `ReportFolderNaming.ModFolderName(ProjSignReport) → string`
  - `ReportFolderNaming.LoadFolderPaths(SageLightDbContext, int projectId) → HashSet<string>`
  - `ProjectFilePanel.IsReportFolderPath(string? prefix, IReadOnlyCollection<string> knownPaths) → bool`

- [ ] **Step 1: 写失败的测试**

`QQCPA.UITests/ReportFolderNamingTests.cs`：

```csharp
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

public sealed class ReportFolderNamingTests
{
    [Fact(DisplayName = "TC-RPTNUM-F01 有编号记录用编号名")]
    public void NewRecord_UsesNumber()
    {
        var report = new ProjReportInfo
        {
            ReportId = 123, ReportNumber = "项目A审计0001", ReportFolderName = "项目A审计0001"
        };
        var sign = new ProjSignReport
        {
            SignReportId = 456, ModifyNumber = "项目A审计0001-修01",
            ModifyFolderName = "项目A审计0001-修01"
        };

        Assert.Equal("历史文件/项目A审计0001", ReportFolderNaming.ReportFolder(report));
        Assert.Equal("历史文件/项目A审计0001-修01", ReportFolderNaming.ModFolder(sign));
    }

    [Fact(DisplayName = "TC-RPTNUM-F02 无文件夹名的历史记录回退旧名")]
    public void LegacyRecord_FallsBackToId()
    {
        var report = new ProjReportInfo { ReportId = 123 };
        var sign = new ProjSignReport { SignReportId = 456 };

        Assert.Equal("历史文件/报告信息 # 123", ReportFolderNaming.ReportFolder(report));
        Assert.Equal("历史文件/报告修改 # 456", ReportFolderNaming.ModFolder(sign));
    }

    [Fact(DisplayName = "TC-RPTNUM-F03 已知文件夹判定兼容新旧命名")]
    public void FilePanel_RecognizesNewAndLegacy()
    {
        var known = new[] { "历史文件/项目A审计0001", "历史文件/项目A审计0001-修01" };
        Assert.True(ProjectFilePanel.IsReportFolderPath("历史文件/报告信息 # 1", known));
        Assert.True(ProjectFilePanel.IsReportFolderPath("历史文件/项目A审计0001", known));
        Assert.True(ProjectFilePanel.IsReportFolderPath("历史文件/项目A审计0001/子目录", known));
        Assert.False(ProjectFilePanel.IsReportFolderPath("历史文件/随便一个目录", known));
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test --filter "FullyQualifiedName~ReportFolderNamingTests" --nologo -v q`
Expected: FAIL（`ReportFolderNaming` 不存在）。

- [ ] **Step 3: 实现命名服务**

`QQCPA/Services/ReportFolderNaming.cs`：

```csharp
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

/// <summary>报告/修改文件夹路径解析：优先用记录上钉死的文件夹名（新记录=编号），
/// 历史记录没有文件夹名时回退到迁移落点的旧名。</summary>
public static class ReportFolderNaming
{
    public static string ReportFolderName(ProjReportInfo report) =>
        string.IsNullOrWhiteSpace(report?.ReportFolderName)
            ? $"{ProjectFileLayout.ReportCategoryPrefix}{report!.ReportId}"
            : report.ReportFolderName;

    public static string ReportFolder(ProjReportInfo report) =>
        $"{ProjectFileLayout.HistoryRoot}/{ReportFolderName(report)}";

    public static string ModFolderName(ProjSignReport sign) =>
        string.IsNullOrWhiteSpace(sign?.ModifyFolderName)
            ? $"{ProjectFileLayout.ReportModCategoryPrefix}{sign!.SignReportId}"
            : sign.ModifyFolderName;

    public static string ModFolder(ProjSignReport sign) =>
        $"{ProjectFileLayout.HistoryRoot}/{ModFolderName(sign)}";

    /// <summary>本项目全部报告/修改文件夹路径（含旧名），供文件面板判定群成员上传权限。</summary>
    public static HashSet<string> LoadFolderPaths(SageLightDbContext db, int projectId)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (projectId <= 0) return set;

        var reports = db.ProjReportInfos.AsNoTracking()
            .Where(r => r.ProjectId == projectId)
            .Select(r => new { r.ReportId, r.ReportFolderName })
            .ToList();
        foreach (var r in reports)
            set.Add($"{ProjectFileLayout.HistoryRoot}/"
                    + (string.IsNullOrWhiteSpace(r.ReportFolderName)
                        ? $"{ProjectFileLayout.ReportCategoryPrefix}{r.ReportId}"
                        : r.ReportFolderName));

        var signs = (from s in db.ProjSignReports.AsNoTracking()
                     join r in db.ProjReportInfos.AsNoTracking() on s.ReportId equals r.ReportId
                     where r.ProjectId == projectId
                     select new { s.SignReportId, s.ModifyFolderName }).ToList();
        foreach (var s in signs)
            set.Add($"{ProjectFileLayout.HistoryRoot}/"
                    + (string.IsNullOrWhiteSpace(s.ModifyFolderName)
                        ? $"{ProjectFileLayout.ReportModCategoryPrefix}{s.SignReportId}"
                        : s.ModifyFolderName));
        return set;
    }
}
```

- [ ] **Step 4: 切换 `ReportFolderService` 与调用点**

`ReportFolderService.EnsureReportFolderAsync`：

```csharp
var relative = ReportFolderNaming.ReportFolder(report);
// ...
var folderName = ReportFolderNaming.ReportFolderName(report);
```

`EnsureModificationFolderAsync`：

```csharp
var relative = ReportFolderNaming.ModFolder(sign);
// ...
var folderName = ReportFolderNaming.ModFolderName(sign);
```

调用点替换（传实体，不再传 ID）：

- `ProjectWindow.xaml.cs:2125` → `ProjectFileLayout.ReportFolder(report.ReportId)` 改为 `ReportFolderNaming.ReportFolder(report)`
- `ProjectReportWindow.xaml.cs:133` → `ReportFolderNaming.ReportFolder(_report)`
- `ReportHistoryWindow.xaml.cs:136` → `ReportFolderNaming.ModFolder(sign)`

- [ ] **Step 5: 文件面板识别新命名**

`ProjectFilePanel.xaml.cs`：

```csharp
    private HashSet<string> _reportFolderPaths = new(StringComparer.OrdinalIgnoreCase);

    private bool IsReportFolderPathInstance(string? prefix)
    {
        var p = (prefix ?? "").Replace('\\', '/').Trim('/');
        if (IsReportFolderPath(p)) return true;
        foreach (var known in _reportFolderPaths)
            if (p.Equals(known, StringComparison.OrdinalIgnoreCase)
                || p.StartsWith(known + "/", StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    public static bool IsReportFolderPath(string? prefix, IReadOnlyCollection<string> knownPaths)
    {
        var p = (prefix ?? "").Replace('\\', '/').Trim('/');
        return IsReportFolderPath(p)
            || knownPaths.Any(k => p.Equals(k, StringComparison.OrdinalIgnoreCase)
                                   || p.StartsWith(k + "/", StringComparison.OrdinalIgnoreCase));
    }
```

`CanUploadHereInstance` 改为使用 `IsReportFolderPathInstance(CurrentPrefix)`。

在 `LoadAsync` 中（`_projectId` 赋值之后）加载集合：

```csharp
        try
        {
            using var db = new SageLightDbContext();
            _reportFolderPaths = ReportFolderNaming.LoadFolderPaths(db, _projectId);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"加载报告文件夹名失败: {ex.Message}");
            _reportFolderPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
```

- [ ] **Step 6: 运行命名测试与文件夹集成测试**

Run:
```bash
dotnet test --filter "FullyQualifiedName~ReportFolderNamingTests|FullyQualifiedName~ReportFolderServiceTests|FullyQualifiedName~FilePanelTests" --nologo -v q
```
Expected: PASS。（`ReportFolderServiceTests` 里的测试对象没有编号，会走旧名回退，仍然通过。）

- [ ] **Step 7: 提交**

```bash
git add QQCPA/Services/ReportFolderNaming.cs QQCPA/Services/ReportFolderService.cs \
        QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs \
        QQCPA/Views/ProjectManagement/ProjectReportWindow.xaml.cs \
        QQCPA/Views/ProjectManagement/ReportHistoryWindow.xaml.cs \
        QQCPA/Controls/ProjectFilePanel.xaml.cs QQCPA.UITests/ReportFolderNamingTests.cs
git commit -m "feat(report): 文件夹命名改用报告/修改编号并兼容历史旧名"
```

---

### Task 4: 保存报告/新建修改记录时生成编号

**Files:**
- Modify: `QQCPA/Services/ReportInfoService.cs:46-62`
- Modify: `QQCPA/Services/ReportModificationService.cs:108-144`
- Test: `QQCPA.UITests/ReportInfoServiceTests.cs`（追加用例）
- Test: `QQCPA.UITests/ReportModificationServiceTests.cs`（追加用例）

**Interfaces:**
- Consumes: `ReportNumberService.EnsureReportNumber` / `NextModifyNumber`。
- Produces: 保存后的报告必有 `ReportNumber`；新建修改记录必有 `ModifyNumber` 与 `ModifyFolderName`。

- [ ] **Step 1: 写失败的测试（报告保存后编号存在）**

在 `ReportInfoServiceTests.cs` 追加：

```csharp
    [Fact(DisplayName = "TC-RPTINFO-NUM-01 保存报告后自动生成编号且再保存不变")]
    public void Save_AssignsImmutableReportNumber()
    {
        int projectId = 0;
        try
        {
            using var db = new SageLightDbContext();
            var project = new ProjBaseInfo
            {
                Name = "UITEST_报告保存_" + System.Guid.NewGuid().ToString("N")[..6],
                InstitutionId = 1, ReferenceId = 1, Annual = "2026",
                ServiceTypeId = 5, CreateTime = System.DateTime.Now, Status = 90
            };
            db.ProjBaseInfos.Add(project);
            db.SaveChanges();
            projectId = project.ProjectId;

            var report = ReportInfoService.Create(db, projectId, 211);
            ReportInfoService.Save(db, report, new ReportInfoInput
            {
                SunServiceTypeId = 3001, SunReportNumber = "主报告"
            });
            Assert.False(string.IsNullOrWhiteSpace(report.ReportNumber));
            Assert.EndsWith("0001", report.ReportNumber);
            Assert.False(string.IsNullOrWhiteSpace(report.ReportFolderName));

            var first = report.ReportNumber;
            ReportInfoService.Save(db, report, new ReportInfoInput
            {
                SunServiceTypeId = 3001, SunReportNumber = "主报告"
            });
            Assert.Equal(first, report.ReportNumber);
        }
        finally
        {
            if (projectId > 0)
            {
                using var db = new SageLightDbContext();
                var ids = db.ProjReportInfos.Where(r => r.ProjectId == projectId).Select(r => r.ReportId).ToList();
                db.ProjSignReports.Where(s => ids.Contains(s.ReportId)).ExecuteDelete();
                db.ProjReportInfos.Where(r => r.ProjectId == projectId).ExecuteDelete();
                db.ProjBaseInfos.Where(p => p.ProjectId == projectId).ExecuteDelete();
            }
        }
    }
```

- [ ] **Step 2: 写失败的测试（修改记录编号）**

在 `ReportModificationServiceTests.cs` 追加：

```csharp
    [Fact(DisplayName = "TC-RPTMOD-NUM-01 新建修改记录自动生成编号与文件夹名")]
    public void Create_AssignsModifyNumber()
    {
        int projectId = 0;
        try
        {
            using var db = new SageLightDbContext();
            var project = new ProjBaseInfo
            {
                Name = "UITEST_修改编号_" + System.Guid.NewGuid().ToString("N")[..6],
                InstitutionId = 1, ReferenceId = 1, Annual = "2026",
                ServiceTypeId = 5, CreateTime = System.DateTime.Now, Status = 90
            };
            db.ProjBaseInfos.Add(project);
            db.SaveChanges();
            projectId = project.ProjectId;

            var report = ReportInfoService.Create(db, projectId, 211);
            ReportInfoService.Save(db, report, new ReportInfoInput
            {
                SunServiceTypeId = 3001, SunReportNumber = "主报告"
            });

            var svc = new ReportModificationService(db,
                folders: new ReportFolderService(new StubFiles(), new StubChat()));
            var sign = svc.Create(report, "补充材料", System.DateTime.Now, "", false);

            Assert.Equal(report.ReportNumber + "-修01", sign.ModifyNumber);
            Assert.Equal(sign.ModifyNumber, sign.ModifyFolderName);

            var second = svc.Create(report, "再次补充", System.DateTime.Now, "", false);
            Assert.Equal(report.ReportNumber + "-修02", second.ModifyNumber);
        }
        finally
        {
            if (projectId > 0)
            {
                using var db = new SageLightDbContext();
                var ids = db.ProjReportInfos.Where(r => r.ProjectId == projectId).Select(r => r.ReportId).ToList();
                db.ProjSignReports.Where(s => ids.Contains(s.ReportId)).ExecuteDelete();
                db.ProjReportInfos.Where(r => r.ProjectId == projectId).ExecuteDelete();
                db.ProjBaseInfos.Where(p => p.ProjectId == projectId).ExecuteDelete();
            }
        }
    }
```

Stub 依赖见该文件已有 `StubFiles`/`StubChat`；若没有，直接用 `Create`（不落文件夹）即可：
`var sign = new ReportModificationService(db).Create(...)`。

- [ ] **Step 3: 运行测试确认失败**

Run: `dotnet test --filter "FullyQualifiedName~ReportInfoServiceTests|FullyQualifiedName~ReportModificationServiceTests" --nologo -v q`
Expected: FAIL（编号为空）。

- [ ] **Step 4: 接入编号生成**

`ReportInfoService.Save` 末尾（`RefreshForReport` 之前或之后均可）：

```csharp
        ReportNameService.RefreshForReport(db, report);
        ReportNumberService.EnsureReportNumber(db, report);
        db.SaveChanges();
```

`ReportModificationService.Create`（`_db.ProjSignReports.Add(sign);` 之前）：

```csharp
        var modifyNumber = ReportNumberService.NextModifyNumber(_db, report);
        var sign = new ProjSignReport
        {
            ReportId = report.ReportId,
            Title = normalizedTitle,
            SignTime = signTime ?? DateTime.Now,
            Opinion = opinion,
            IsReceiveReport = isReceive,
            Status = notStart,
            ModifyNumber = modifyNumber,
            ModifyFolderName = string.IsNullOrWhiteSpace(modifyNumber)
                ? null
                : ReportNumberService.TruncateFolderName(modifyNumber),
            TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant(),
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser?.UserId
        };
```

- [ ] **Step 5: 运行测试确认通过**

Run: `dotnet test --filter "FullyQualifiedName~ReportInfoServiceTests|FullyQualifiedName~ReportModificationServiceTests" --nologo -v q`
Expected: PASS。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Services/ReportInfoService.cs QQCPA/Services/ReportModificationService.cs QQCPA.UITests/ReportInfoServiceTests.cs QQCPA.UITests/ReportModificationServiceTests.cs
git commit -m "feat(report): 保存报告与新建修改记录时生成编号"
```

---

### Task 5: 修复 FlowWindow 启动流程外键报错

**Files:**
- Modify: `QQCPA/Views/ProjectManagement/FlowWindow.xaml.cs:389-408`
- Test: `QQCPA.UITests/ReportFlowWindowStartTests.cs`（追加带意见的用例）

**Interfaces:**
- Produces: `ExecuteStart` 在填写处理意见时也能成功。

- [ ] **Step 1: 写失败的测试**

在 `ReportFlowWindowStartTests.cs` 追加：

```csharp
    [Fact(DisplayName = "TC-RPTSTART-02 启动流程时填写处理意见不得触发外键错误")]
    public void StartWithOpinion_Succeeds()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0, reportId = 0;
        string guid = "";

        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_流程意见_" + Guid.NewGuid().ToString("N")[..8],
                    InstitutionId = 1, ReferenceId = 1, Annual = "2026",
                    ServiceTypeId = 5, CreateTime = DateTime.Now, Status = 90
                };
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                var report = ReportInfoService.Create(db, projectId, 211);
                reportId = report.ReportId;
                report.TransationGuid = null;
                db.SaveChanges();
                guid = ReportFlowService.EnsureGuid(db, report);
            }

            RunOnSta(() =>
            {
                var win = new FlowWindow(ReportFlowService.ModuleId, true, guid, 5);
                try
                {
                    win.Show();
                    var combo = (ComboBoxEdit)win.FindName("FlowComboBox");
                    var opinion = (TextEdit)win.FindName("OpinionText");
                    var confirm = (UIElement)win.FindName("ConfirmButton");
                    PumpUntil(() => Items<FlowBaseInfo>(combo).Count > 0, TimeSpan.FromSeconds(15));
                    var flow = Items<FlowBaseInfo>(combo).First(f => f.FlowName == ReportFlowName);
                    combo.SelectedItem = flow;
                    combo.EditValue = flow.FlowId;
                    opinion.Text = "启动意见";
                    win.UpdateLayout();

                    string? error;
                    using (var watcher = new DialogWatcher())
                    {
                        confirm.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                        error = watcher.Text;
                    }
                    Assert.True(win.IsSuccessStart, $"带意见启动失败：{error ?? "无弹窗"}");
                }
                finally { try { win.Close(); } catch { } }
            });
        }
        finally { Cleanup(guid, reportId, projectId); }
    }
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test --filter "FullyQualifiedName~StartWithOpinion" --nologo -v q`
Expected: FAIL，错误文本含 `FK_Flow_Opinion_Flow_DealTransation`。

- [ ] **Step 3: 修复**

`ExecuteStart` 中把意见行改用导航属性关联新流程行，EF 会自动先插主表：

```csharp
            _db.FlowDealTransations.Add(transation);

            var opinion = OpinionText.Text?.Trim();
            if (!string.IsNullOrEmpty(opinion))
            {
                _db.FlowOpinions.Add(new FlowOpinion
                {
                    Transation = transation,   // 不能用 TransationId：此时主键还是 0
                    Opinion = opinion,
                    CreateTime = DateTime.Now,
                    UserId = Session.CurrentUser?.UserId
                });
            }

            _db.SaveChanges();
```

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test --filter "FullyQualifiedName~ReportFlowWindowStartTests" --nologo -v q`
Expected: PASS（2 个用例）。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Views/ProjectManagement/FlowWindow.xaml.cs QQCPA.UITests/ReportFlowWindowStartTests.cs
git commit -m "fix(flow): 启动流程带处理意见时先落流程记录再写意见"
```

---

### Task 6: 流程状态汇总服务

**Files:**
- Modify: `QQCPA/Services/ReportFlowService.cs`
- Test: `QQCPA.UITests/ReportFlowSummaryTests.cs`

**Interfaces:**
- Produces:
  - `ReportFlowService.ModificationModuleId = "003002003"`
  - `ReportFlowService.LoadByGuid(SageLightDbContext db, string? guid, string moduleId) → ReportFlowState`
  - `ReportFlowService.LoadProjectSummaries(SageLightDbContext db, int projectId) → IReadOnlyList<ReportFlowSummaryRow>`
  - `ReportFlowSummaryRow { ReportId, ReportFlowText, ModificationFlowText, Signs }`
  - `SignFlowRow { SignReportId, ModifyNumber, StatusText, CurrentNodeName, SummaryText }`
  - `ReportFlowService.BuildFlowText(bool hasGuid, bool hasRecords, bool hasCurrent, string? statusName, string? nodeName) → string`（纯函数）

- [ ] **Step 1: 写失败的纯函数测试**

`QQCPA.UITests/ReportFlowSummaryTests.cs`：

```csharp
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

public sealed class ReportFlowSummaryTests
{
    [Fact(DisplayName = "TC-RPTFLOW-SUM-01 各类流程状态文本")]
    public void FlowText_Cases()
    {
        Assert.Equal("历史数据", ReportFlowService.BuildFlowText(false, false, false, null, null));
        Assert.Equal("未启动", ReportFlowService.BuildFlowText(true, false, false, null, null));
        Assert.Equal("进行 · 报告发起", ReportFlowService.BuildFlowText(true, true, true, "进行", "报告发起"));
        Assert.Equal("已结束", ReportFlowService.BuildFlowText(true, true, false, "完成", "报告归档"));
    }

    [Fact(DisplayName = "TC-RPTFLOW-SUM-02 修改汇总文本最多两项 + 省略")]
    public void ModifySummary_Cases()
    {
        var signs = new[]
        {
            new SignFlowRow { SignReportId = 1, StatusText = "完成", CurrentNodeName = "修改报告归档", SummaryText = "1:完成 · 修改报告归档" },
            new SignFlowRow { SignReportId = 2, StatusText = "进行", CurrentNodeName = "修改审核", SummaryText = "2:进行 · 修改审核" },
            new SignFlowRow { SignReportId = 3, StatusText = "未启动", CurrentNodeName = "", SummaryText = "3:未启动" }
        };
        Assert.Equal("1:完成 · 修改报告归档；2:进行 · 修改审核；…等3次",
            ReportFlowService.BuildModificationSummary(signs));
        Assert.Equal("", ReportFlowService.BuildModificationSummary(System.Array.Empty<SignFlowRow>()));
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test --filter "FullyQualifiedName~ReportFlowSummaryTests" --nologo -v q`
Expected: FAIL（方法不存在）。

- [ ] **Step 3: 实现服务**

在 `ReportFlowService.cs` 追加：

```csharp
    public const string ModificationModuleId = "003002003";

    public sealed class ReportFlowSummaryRow
    {
        public int ReportId { get; init; }
        public string ReportFlowText { get; init; } = "";
        public string ModificationFlowText { get; init; } = "";
        public IReadOnlyList<SignFlowRow> Signs { get; init; } = Array.Empty<SignFlowRow>();
    }

    public sealed class SignFlowRow
    {
        public int SignReportId { get; init; }
        public string ModifyNumber { get; init; } = "";
        public string StatusText { get; init; } = "";
        public string CurrentNodeName { get; init; } = "";
        public string SummaryText { get; init; } = "";
    }

    /// <summary>流程状态文本：历史数据 / 未启动 / “状态 · 节点” / 已结束。</summary>
    public static string BuildFlowText(bool hasGuid, bool hasRecords, bool hasCurrent,
        string? statusName, string? nodeName)
    {
        if (!hasGuid) return "历史数据";
        if (!hasRecords) return "未启动";
        if (!hasCurrent) return "已结束";
        var status = string.IsNullOrWhiteSpace(statusName) ? "" : statusName!.Trim();
        var node = string.IsNullOrWhiteSpace(nodeName) ? "" : nodeName!.Trim();
        if (status.Length == 0) return node;
        if (node.Length == 0) return status;
        return $"{status} · {node}";
    }

    /// <summary>修改汇总：最多展示两项，其后追加“…等N次”。</summary>
    public static string BuildModificationSummary(IReadOnlyList<SignFlowRow> signs)
    {
        if (signs == null || signs.Count == 0) return "";
        var shown = signs.Take(2).Select(s => s.SummaryText);
        var text = string.Join("；", shown);
        return signs.Count > 2 ? $"{text}；…等{signs.Count}次" : text;
    }

    /// <summary>按 GUID + 模块号加载流程状态（修改记录复用）。</summary>
    public static ReportFlowState LoadByGuid(SageLightDbContext db, string? guid, string moduleId)
    {
        if (string.IsNullOrWhiteSpace(guid))
            return new ReportFlowState { HasGuid = false, Progress = Array.Empty<FlowNodeItem>() };

        var flowIds = db.FlowBaseInfos.AsNoTracking()
            .Where(f => f.FormType.ModuleId == moduleId)
            .Select(f => f.FlowId).ToList();
        var history = db.FlowDealTransations.AsNoTracking()
            .Where(t => t.TransationGuid == guid
                        && t.FlowId.HasValue && flowIds.Contains(t.FlowId.Value))
            .OrderBy(t => t.CreateTime).ThenBy(t => t.TransationId)
            .ToList();
        if (history.Count == 0)
            return new ReportFlowState { HasGuid = true, HasRecords = false, Progress = Array.Empty<FlowNodeItem>() };

        var flowId = history.First().FlowId;
        var templateNodes = flowId == null
            ? new List<FlowNode>()
            : db.FlowNodes.AsNoTracking().Where(n => n.FlowId == flowId.Value).ToList();
        var current = history.FirstOrDefault(t => t.IsCurrentDeal);
        var nodeNames = templateNodes.ToDictionary(n => n.NodeId, n => n.NodeName);
        var nodeStatuses = templateNodes.ToDictionary(n => n.NodeId, n => n.Status);
        var statusNames = db.SysProjectDictionaries.AsNoTracking()
            .Where(d => d.ProjectDictionary == "Status")
            .ToDictionary(d => d.ProjectDictionaryId, d => d.Name);

        var currentNodeName = current?.NodeId is int cnid && nodeNames.TryGetValue(cnid, out var cnn) ? cnn : "";
        string? statusName = null;
        if (current?.NodeId is int sid && nodeStatuses.TryGetValue(sid, out var st) && st.HasValue
            && statusNames.TryGetValue(st.Value, out var sn))
            statusName = sn;

        return new ReportFlowState
        {
            HasGuid = true,
            HasRecords = true,
            HasCurrent = current != null,
            FlowId = flowId,
            CurrentNodeId = current?.NodeId,
            CurrentNodeName = currentNodeName,
            CurrentStatusName = statusName ?? "",
            CurrentToDoUser = current?.ToDoUser ?? "",
            Progress = FlowProgressBuilder.Build(history, templateNodes)
        };
    }

    /// <summary>项目内全部报告/修改记录的流程状态，一次性批量查询。</summary>
    public static IReadOnlyList<ReportFlowSummaryRow> LoadProjectSummaries(
        SageLightDbContext db, int projectId)
    {
        if (projectId <= 0) return Array.Empty<ReportFlowSummaryRow>();

        var reports = db.ProjReportInfos.AsNoTracking()
            .Where(r => r.ProjectId == projectId)
            .Select(r => new { r.ReportId, r.TransationGuid })
            .ToList();
        var signs = (from s in db.ProjSignReports.AsNoTracking()
                     join r in db.ProjReportInfos.AsNoTracking() on s.ReportId equals r.ReportId
                     where r.ProjectId == projectId
                     orderby s.SignReportId
                     select new { s.SignReportId, s.ReportId, s.TransationGuid, s.ModifyNumber })
                    .ToList();

        var reportFlowIds = db.FlowBaseInfos.AsNoTracking()
            .Where(f => f.FormType.ModuleId == ModuleId).Select(f => f.FlowId).ToList();
        var modFlowIds = db.FlowBaseInfos.AsNoTracking()
            .Where(f => f.FormType.ModuleId == ModificationModuleId).Select(f => f.FlowId).ToList();

        var guids = reports.Select(r => r.TransationGuid)
            .Concat(signs.Select(s => s.TransationGuid))
            .Where(g => !string.IsNullOrWhiteSpace(g))
            .Distinct().ToList();

        var transactions = db.FlowDealTransations.AsNoTracking()
            .Where(t => t.TransationGuid != null && guids.Contains(t.TransationGuid))
            .ToList();
        var flowIds = reportFlowIds.Concat(modFlowIds).Distinct().ToList();
        var nodes = db.FlowNodes.AsNoTracking()
            .Where(n => flowIds.Contains(n.FlowId))
            .ToList();
        var nodeById = nodes.ToDictionary(n => n.NodeId);
        var statusNames = db.SysProjectDictionaries.AsNoTracking()
            .Where(d => d.ProjectDictionary == "Status")
            .ToDictionary(d => d.ProjectDictionaryId, d => d.Name);

        string TextFor(string? guid, List<int> allowedFlowIds)
        {
            if (string.IsNullOrWhiteSpace(guid)) return BuildFlowText(false, false, false, null, null);
            var history = transactions
                .Where(t => t.TransationGuid == guid && t.FlowId.HasValue
                            && allowedFlowIds.Contains(t.FlowId.Value))
                .OrderBy(t => t.CreateTime).ThenBy(t => t.TransationId)
                .ToList();
            if (history.Count == 0) return BuildFlowText(true, false, false, null, null);
            var current = history.FirstOrDefault(t => t.IsCurrentDeal);
            var nodeName = current?.NodeId is int nid && nodeById.TryGetValue(nid, out var node)
                ? node.NodeName : "";
            string? statusName = null;
            if (current?.NodeId is int cid && nodeById.TryGetValue(cid, out var cn)
                && cn.Status.HasValue && statusNames.TryGetValue(cn.Status.Value, out var sn))
                statusName = sn;
            return BuildFlowText(true, true, current != null, statusName, nodeName);
        }

        var result = new List<ReportFlowSummaryRow>();
        foreach (var report in reports)
        {
            var signRows = signs.Where(s => s.ReportId == report.ReportId).Select((s, index) =>
            {
                var text = TextFor(s.TransationGuid, modFlowIds);
                return new SignFlowRow
                {
                    SignReportId = s.SignReportId,
                    ModifyNumber = s.ModifyNumber ?? "",
                    StatusText = text,
                    CurrentNodeName = NodeNameFor(s.TransationGuid, modFlowIds),
                    SummaryText = $"{index + 1}:{text}"
                };
            }).ToList();

            result.Add(new ReportFlowSummaryRow
            {
                ReportId = report.ReportId,
                ReportFlowText = TextFor(report.TransationGuid, reportFlowIds),
                ModificationFlowText = BuildModificationSummary(signRows),
                Signs = signRows
            });
        }
        return result;

        string NodeNameFor(string? guid, List<int> allowedFlowIds)
        {
            if (string.IsNullOrWhiteSpace(guid)) return "";
            var current = transactions
                .Where(t => t.TransationGuid == guid && t.IsCurrentDeal && t.FlowId.HasValue
                            && allowedFlowIds.Contains(t.FlowId.Value))
                .OrderByDescending(t => t.TransationId)
                .FirstOrDefault();
            return current?.NodeId is int nid && nodeById.TryGetValue(nid, out var node)
                ? node.NodeName : "";
        }
    }
```

`ReportFlowState` 增加属性：

```csharp
    public string CurrentStatusName { get; init; } = "";
```

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test --filter "FullyQualifiedName~ReportFlowSummaryTests" --nologo -v q`
Expected: PASS。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/ReportFlowService.cs QQCPA.UITests/ReportFlowSummaryTests.cs
git commit -m "feat(report): 批量汇总报告与修改流程状态"
```

---

### Task 7: 项目窗口「报告信息」Tab

**Files:**
- Modify: `QQCPA/Views/ProjectManagement/ProjectWindow.xaml:408-534`
- Modify: `QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs`（`ReportRow`、`LoadReports`、`ReportGrid_FocusedRowChanged`、`BindReportEditForm`、`ClearReportEditForm`）
- Test: `QQCPA.UITests/ProjectWindowReportSelectionTests.cs`（追加用例）

**Interfaces:**
- Consumes: `ReportFlowService.LoadProjectSummaries`、`ReportFolderNaming.ReportFolder`。
- Produces: `ReportRow` 新增 `ReportNumber` / `ReportFlowText` / `ModificationFlowText`；`ReportFlowProgressItems.ItemsSource`。

- [ ] **Step 1: 改 XAML**

报告 Tab 的 Grid 行定义增加一行进度条（原 Row1=Grid、Row2=表单）：

```xml
                    <Grid.RowDefinitions>
                        <RowDefinition Height="Auto"/>
                        <RowDefinition Height="*"/>
                        <RowDefinition Height="Auto"/>
                        <RowDefinition Height="Auto"/>
                    </Grid.RowDefinitions>
```

Grid 列追加（放在「修改」列之后）：

```xml
                            <dxg:GridColumn FieldName="ReportNumber" Header="报告编号" Width="220"/>
                            <dxg:GridColumn FieldName="ReportFlowText" Header="报告流程状态" Width="140"/>
                            <dxg:GridColumn FieldName="ModificationFlowText" Header="修改流程" Width="260"/>
```

在 `</dxg:GridControl>` 之后、表单 Border 之前插入进度条（样式与 ProjectReportWindow 一致）：

```xml
                    <Border Grid.Row="2" Background="White" BorderBrush="#FFE0E0E0"
                            BorderThickness="0,1,0,1" Padding="8,6" MinHeight="60">
                        <ScrollViewer HorizontalScrollBarVisibility="Auto"
                                      VerticalScrollBarVisibility="Disabled">
                            <ItemsControl x:Name="ReportFlowProgressItems">
                                <ItemsControl.ItemsPanel>
                                    <ItemsPanelTemplate>
                                        <StackPanel Orientation="Horizontal"/>
                                    </ItemsPanelTemplate>
                                </ItemsControl.ItemsPanel>
                                <ItemsControl.ItemTemplate>
                                    <DataTemplate>
                                        <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                                            <TextBlock Text="→" FontSize="16" Foreground="#CCC"
                                                       VerticalAlignment="Center" Margin="3,0" x:Name="ArrowText"/>
                                            <Border CornerRadius="6" Padding="10,4" MinWidth="80"
                                                    x:Name="NodeBorder" ToolTip="{Binding ToolTipText}">
                                                <StackPanel>
                                                    <TextBlock Text="{Binding NodeName}" FontSize="12"
                                                               FontWeight="SemiBold" Foreground="White"
                                                               HorizontalAlignment="Center" x:Name="NodeNameText"/>
                                                    <TextBlock Text="{Binding StatusText}" FontSize="10"
                                                               Foreground="#E0E0E0" HorizontalAlignment="Center"
                                                               x:Name="NodeStatusText"/>
                                                </StackPanel>
                                            </Border>
                                        </StackPanel>
                                        <DataTemplate.Triggers>
                                            <DataTrigger Binding="{Binding IsFirst}" Value="True">
                                                <Setter TargetName="ArrowText" Property="Visibility" Value="Collapsed"/>
                                            </DataTrigger>
                                            <DataTrigger Binding="{Binding IsCurrent}" Value="True">
                                                <Setter TargetName="NodeBorder" Property="Background" Value="#FF0072C6"/>
                                            </DataTrigger>
                                            <DataTrigger Binding="{Binding IsCompleted}" Value="True">
                                                <Setter TargetName="NodeBorder" Property="Background" Value="#FF4CAF50"/>
                                            </DataTrigger>
                                            <DataTrigger Binding="{Binding IsPending}" Value="True">
                                                <Setter TargetName="NodeBorder" Property="Background" Value="#FFBDBDBD"/>
                                                <Setter TargetName="NodeNameText" Property="Foreground" Value="#FF666666"/>
                                                <Setter TargetName="NodeStatusText" Property="Foreground" Value="#FF757575"/>
                                            </DataTrigger>
                                        </DataTemplate.Triggers>
                                    </DataTemplate>
                                </ItemsControl.ItemTemplate>
                            </ItemsControl>
                        </ScrollViewer>
                    </Border>
```

表单 Border 的 `Grid.Row="2"` 改为 `Grid.Row="3"`；表单 RowDefinitions 增加一行（8 行），并在 Row 7 增加：

```xml
                            <TextBlock Grid.Row="7" Grid.Column="0" Text="报告编号" VerticalAlignment="Center" FontSize="13"/>
                            <dxe:TextEdit Grid.Row="7" Grid.Column="1" x:Name="ReportNumberTextBox"
                                          IsReadOnly="True" Height="26"/>
```

- [ ] **Step 2: Code-behind 追加行字段与汇总**

`ReportRow` 增加：

```csharp
    public string ReportNumber { get; set; } = "";
    public string ReportFlowText { get; set; } = "";
    public string ModificationFlowText { get; set; } = "";
```

`LoadReports` 中先取汇总：

```csharp
            var summaries = ReportFlowService.LoadProjectSummaries(_db, _project.ProjectId)
                .ToDictionary(s => s.ReportId);
```

构造 `ReportRow` 时：

```csharp
                    ReportNumber = r.ReportNumber ?? "",
                    ReportFlowText = summaries.TryGetValue(r.ReportId, out var sum)
                        ? sum.ReportFlowText : "",
                    ModificationFlowText = summaries.TryGetValue(r.ReportId, out var sum2)
                        ? sum2.ModificationFlowText : "",
```

- [ ] **Step 3: 选中报告刷新进度条**

`ReportGrid_FocusedRowChanged` 末尾调用 `LoadReportFlowProgress()`；`LoadReports` 恢复选中行后也调用。

```csharp
    private void LoadReportFlowProgress()
    {
        if (_selectedReport == null || _project?.ProjectId == 0)
        {
            ReportFlowProgressItems.ItemsSource = null;
            return;
        }
        try
        {
            var report = _db.ProjReportInfos.AsNoTracking()
                .FirstOrDefault(r => r.ReportId == _selectedReport.ReportId);
            ReportFlowProgressItems.ItemsSource = report == null
                ? null
                : ReportFlowService.Load(_db, report).Progress;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"加载报告流程进度失败: {ex.Message}");
            ReportFlowProgressItems.ItemsSource = null;
        }
    }
```

`BindReportEditForm` 增加：

```csharp
        ReportNumberTextBox.Text = row.ReportNumber;
```

`ClearReportEditForm` 增加 `ReportNumberTextBox.Text = "";`，并调用 `LoadReportFlowProgress()`（此时 `_selectedReport == null` 会清空）。

- [ ] **Step 4: 写/改测试**

`ProjectWindowReportSelectionTests.cs` 追加（沿用该文件 `RunOnSta` 与建项目的既有写法）：

```csharp
    [Fact(DisplayName = "TC-PWREPORT-04 报告行带编号与流程状态，选中行显示进度节点")]
    public void ReportRow_HasNumberAndFlowText_AndProgress()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0;
        int reportId = 0;
        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_报告编号行_" + Guid.NewGuid().ToString("N")[..8],
                    InstitutionId = 1, ReferenceId = 1, Annual = "2026",
                    ServiceTypeId = 5, CreateTime = DateTime.Now, Status = 90
                };
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                var report = ReportInfoService.Create(db, projectId, 211);
                ReportInfoService.Save(db, report, new ReportInfoInput
                {
                    SunServiceTypeId = 3001, SunReportNumber = "UITEST-SUB-04"
                });
                reportId = report.ReportId;
            }

            var result = RunOnSta(() =>
            {
                using var db = new SageLightDbContext();
                var project = db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == projectId);
                var window = new ProjectWindow(project);
                window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                try
                {
                    var tabs = (DXTabControl)window.FindName("ProjectTabControl");
                    tabs.SelectedItem = tabs.Items.OfType<DXTabItem>()
                        .First(t => t.Header?.ToString() == "报告信息");
                    var grid = (GridControl)window.FindName("ReportGrid");
                    var row = ((System.Collections.IList)grid.ItemsSource).Cast<ReportRow>()
                        .First(r => r.ReportId == reportId);
                    var progress = (ItemsControl)window.FindName("ReportFlowProgressItems");
                    var numberBox = (TextEdit)window.FindName("ReportNumberTextBox");
                    return (Row: row, ProgressCount: progress.Items.Count,
                            NumberText: numberBox.Text);
                }
                finally { window.Close(); }
            });

            Assert.False(string.IsNullOrWhiteSpace(result.Row.ReportNumber));
            Assert.EndsWith("0001", result.Row.ReportNumber);
            Assert.Equal("未启动", result.Row.ReportFlowText);
            Assert.Equal(result.Row.ReportNumber, result.NumberText);
            Assert.True(result.ProgressCount >= 1, "选中报告后进度条没有节点");
        }
        finally
        {
            if (projectId > 0)
            {
                using var db = new SageLightDbContext();
                var ids = db.ProjReportInfos.Where(r => r.ProjectId == projectId)
                    .Select(r => r.ReportId).ToList();
                db.ProjSignReports.Where(s => ids.Contains(s.ReportId)).ExecuteDelete();
                db.ProjReportInfos.Where(r => r.ProjectId == projectId).ExecuteDelete();
                db.ProjBaseInfos.Where(p => p.ProjectId == projectId).ExecuteDelete();
            }
        }
    }
```

- [ ] **Step 5: 运行测试与构建**

Run:
```bash
cd C:/Work/Project/QQCPA && dotnet build QQCPA/QQCPA.csproj -v q --nologo && cd QQCPA.UITests && dotnet test --filter "FullyQualifiedName~ProjectWindowReportSelectionTests" --nologo -v q
```
Expected: 构建通过，测试 PASS。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Views/ProjectManagement/ProjectWindow.xaml QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs QQCPA.UITests/ProjectWindowReportSelectionTests.cs
git commit -m "feat(report): 报告信息页编号、流程状态列与节点进度条"
```

---

### Task 8: 修改历史窗口展示修改编号与当前节点

**Files:**
- Modify: `QQCPA/Services/ReportModificationService.cs`（`ReportModificationRow`、`Load`）
- Modify: `QQCPA/Views/ProjectManagement/ReportHistoryWindow.xaml`
- Test: `QQCPA.UITests/ReportHistoryWindowTests.cs`（追加用例）

**Interfaces:**
- Produces: `ReportModificationRow.ModifyNumber`、`.CurrentNodeName`。

- [ ] **Step 1: 写失败的测试**

在 `ReportHistoryWindowTests.cs` 追加：

```csharp
    [Fact(DisplayName = "TC-RPTHIST-03 修改记录行包含修改编号与当前节点")]
    public void Load_ReturnsModifyNumber_AndCurrentNode()
    {
        var user = BackendSession.LoginAsTestUser();
        var report = CreateTempReport(user.UserId);
        string signGuid = "";
        string expectedNodeName = "";
        try
        {
            ProjSignReport sign;
            using (var db = new SageLightDbContext())
            {
                sign = new ReportModificationService(db).Create(
                    report, "补充说明", DateTime.Now, "", false);
                signGuid = sign.TransationGuid;

                var modifyFlowId = db.FlowBaseInfos.AsNoTracking()
                    .Where(f => f.FormType.ModuleId == ReportFlowService.ModificationModuleId)
                    .Select(f => f.FlowId).First();
                var node = db.FlowNodes.AsNoTracking()
                    .First(n => n.FlowId == modifyFlowId && !n.IsStartNode);
                expectedNodeName = node.NodeName;
                db.FlowDealTransations.Add(new FlowDealTransation
                {
                    TransationGuid = signGuid,
                    FlowId = modifyFlowId,
                    NodeId = node.NodeId,
                    IsCurrentDeal = true,
                    DealFlag = 0,
                    DealUser = "",
                    ToDoUser = "255",
                    CreateTime = DateTime.Now
                });
                db.SaveChanges();
            }

            using (var db = new SageLightDbContext())
            {
                var rows = new ReportModificationService(db).Load(report.ReportId);
                Assert.Single(rows);
                Assert.False(string.IsNullOrWhiteSpace(rows[0].ModifyNumber));
                Assert.Equal(expectedNodeName, rows[0].CurrentNodeName);
            }
        }
        finally
        {
            using var db = new SageLightDbContext();
            if (!string.IsNullOrWhiteSpace(signGuid))
                db.FlowDealTransations.Where(t => t.TransationGuid == signGuid).ExecuteDelete();
            Cleanup(report.ReportId);
        }
    }
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test --filter "FullyQualifiedName~ReportHistoryWindowTests" --nologo -v q`
Expected: 编译失败（属性不存在）。

- [ ] **Step 3: 扩展行 DTO 与 Load**

`ReportModificationRow` 增加：

```csharp
    public string ModifyNumber { get; init; } = "";
    public string CurrentNodeName { get; init; } = "";
```

`Load` 里取汇总：

```csharp
        var summaries = ReportFlowService.LoadProjectSummaries(_db, reportProjectId)
            .SelectMany(x => x.Signs)
            .ToDictionary(x => x.SignReportId);
```

其中 `reportProjectId` 先查一次：

```csharp
        var projectId = _db.ProjReportInfos.AsNoTracking()
            .Where(r => r.ReportId == reportId)
            .Select(r => r.ProjectId)
            .FirstOrDefault();
```

构造行时：

```csharp
            ModifyNumber = s.ModifyNumber ?? "",
            CurrentNodeName = summaries.TryGetValue(s.SignReportId, out var sum)
                ? sum.CurrentNodeName : "",
```

- [ ] **Step 4: XAML 加列**

`ReportHistoryWindow.xaml`：

```xml
                <dxg:GridColumn FieldName="ModifyNumber" Header="修改编号" Width="220"/>
                <dxg:GridColumn FieldName="Title" Header="修改原因" Width="180"/>
                ...
                <dxg:GridColumn FieldName="CurrentNodeName" Header="当前节点" Width="110"/>
                <dxg:GridColumn FieldName="StatusName" Header="状态" Width="80"/>
```

- [ ] **Step 5: 运行测试确认通过**

Run: `dotnet test --filter "FullyQualifiedName~ReportHistoryWindowTests|FullyQualifiedName~ReportModificationServiceTests" --nologo -v q`
Expected: PASS。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Services/ReportModificationService.cs QQCPA/Views/ProjectManagement/ReportHistoryWindow.xaml QQCPA.UITests/ReportHistoryWindowTests.cs
git commit -m "feat(report): 修改历史列表展示修改编号与当前节点"
```

---

### Task 9: 项目报告窗口展示报告编号

**Files:**
- Modify: `QQCPA/Views/ProjectManagement/ProjectReportWindow.xaml`（表单行）
- Modify: `QQCPA/Views/ProjectManagement/ProjectReportWindow.xaml.cs`（加载/保存后刷新）

**Interfaces:**
- Consumes: `_report.ReportNumber`。

- [ ] **Step 1: XAML 增加只读字段**

表单 Grid 行定义从 8 行增至 9 行，追加：

```xml
                <TextBlock Grid.Row="8" Grid.Column="0" Text="报告编号" VerticalAlignment="Center"/>
                <dxe:TextEdit Grid.Row="8" Grid.Column="1" x:Name="ReportNumberTextBox"
                              IsReadOnly="True" Height="26"/>
```

- [ ] **Step 2: Code-behind 赋值**

加载报告处（`ReportNameTextBox.Text = _report.ReportName ?? "";` 附近）：

```csharp
        ReportNumberTextBox.Text = _report.ReportNumber ?? "";
```

`ReloadAll()` 里若重新读取 `_report`，同步刷新该字段。

- [ ] **Step 3: 构建验证**

Run: `cd C:/Work/Project/QQCPA && dotnet build QQCPA/QQCPA.csproj -v q --nologo`
Expected: 0 错误。

- [ ] **Step 4: 提交**

```bash
git add QQCPA/Views/ProjectManagement/ProjectReportWindow.xaml QQCPA/Views/ProjectManagement/ProjectReportWindow.xaml.cs
git commit -m "feat(report): 项目报告窗口展示报告编号"
```

---

### Task 10: 全量回归与手动验证

**Files:** 无代码改动（只跑验证）。

- [ ] **Step 1: 确认环境**

```bash
tasklist | grep -i qqcpa        # 必须为空（QQCPA.exe 运行会锁构建）
curl -s http://localhost:5000/healthz   # 应为 {"status":"ok"}
```

- [ ] **Step 2: 构建整个解决方案**

Run: `cd C:/Work/Project/QQCPA && dotnet build QQCPA.sln -v q --nologo`
Expected: 0 错误。

- [ ] **Step 3: 跑报告相关测试集**

Run:
```bash
cd QQCPA.UITests && dotnet test --filter "FullyQualifiedName~Report|FullyQualifiedName~ProjectReport|FullyQualifiedName~ProjectWindowReport" --nologo -v q
```
Expected: 全部 PASS（除既有已知失败项外；若有失败，逐条确认是否本次引入）。

- [ ] **Step 4: 手动验证（启动 QQCPA.exe）**

在项目「苏伊士环境科技(北京)有限公司2026审计」中：

1. 打开报告信息 Tab：列表应显示报告编号、报告流程状态、修改流程汇总；选中行下方出现流程节点条。
2. 双击报告打开项目报告窗口：应看到报告编号；点「启动流程」并填写处理意见 → 不再报外键错误，启动成功后进度条跳到「进行 · 报告发起」。
3. 打开修改历史：显示修改编号与当前节点；新建一条修改记录 → 自动建 `历史文件/{修改编号}` 目录并群聊通知，名称是编号。
4. 打开报告文件夹：新报告在 `历史文件/{报告编号}`；历史报告仍在 `历史文件/报告信息 # {ID}`。

- [ ] **Step 5: 提交收尾**

若手动验证有修正，按对应任务补测试后提交；否则无需额外提交。

---

## Self-Review 记录

- Spec 覆盖：编号规则（Task 1/2/4）、历史回填（Task 1）、流程节点展示（Task 6/7）、列表列（Task 7/8）、FlowWindow 修复（Task 5）、文件夹命名（Task 3/4）、项目报告窗口编号（Task 9）。
- 类型核对：`ReportFolderNaming.ReportFolder/ModFolder` 在 Task 3 定义并在 Task 3/7 使用；`ReportFlowService.SignFlowRow` 在 Task 6 定义、Task 8 使用。
- 注意：Task 4 测试里的 `SubServiceTypeId` 若 `ProjBaseInfo` 模型没有该属性，请只设置报告上的 `SunServiceTypeId`（测试以报告字段为准）。
