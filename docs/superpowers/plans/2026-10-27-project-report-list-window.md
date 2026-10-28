# 项目报告菜单、列表与报告窗口 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在项目管理下新增“项目报告”菜单与列表页，提供报告窗口（编辑 + 项目报告流程展示/操作），修复 ProjectWindow 报告 Tab 选中不回显，并让报告名称按“项目名称-服务子类”自动生成/回填。

**Architecture:** 数据层新增 `Proj_ReportInfo.ReportName` 与 keyless 列表查询实体；服务层新增 `ReportNameService`、`ReportInfoService`、`ReportFlowService`；UI 层新增 `ProjectReportListPage`（server mode）与 `ProjectReportWindow`（复用 `FlowWindow`/`FlowProgressBuilder`）；ProjectWindow 报告 Tab 改用 `FocusedRowChanged` 并复用 CRUD 服务。

**Tech Stack:** .NET 9 / WPF / DevExpress 26.1.4 / EF Core 9 / SQL Server 2022 / xUnit + FlaUI。

**Spec:** `docs/superpowers/specs/2026-10-27-project-report-list-window-design.md`

## Global Constraints

- 不要自动执行 `git commit` 或 `git push`；所有提交由用户确认后再做。
- `database/*.sql` 与临时 `.ps1` 必须为 UTF-8 **带 BOM**，否则 sqlcmd / PowerShell 5.1 会按 GBK 解码并静默吞行。
- DevExpress 版本必须保持 26.1.4（`QQCPA.csproj`），不要升级到 26.1.5。
- 报告列表约 24,198 行，必须使用 `EntityServerModeSource + FromSqlRaw`，不得一次性全量加载。
- 本机 UIA 无法注入合成鼠标/键盘，窗口级测试只能使用 UIA Pattern / 直接调用 WPF 事件；数据操作用 `BackendSession` 直测。
- UI 文案全部使用中文；报告名称分隔符固定为 `-`。
- 新菜单编码固定 `003007`，页面权限码固定 `003002002`。
- 不新增报告流程引擎；只复用 `FlowWindow`。
- 前置数据：`Flow_BaseInfo.FlowName = '项目报告流程'` 与表单类型 `项目报告流程表单`（ModuleID `003002002`）已存在；流程测试依赖这两个前置。

---

## File Structure

### 新增

| 文件 | 职责 |
|---|---|
| `database/proj-report-name.sql` | 加 `ReportName` 列、索引、存量回填 |
| `database/proj-report-menu.sql` | 新增 003007 菜单与角色权限 |
| `QQCPA/Models/ProjReportListRow.cs` | 列表查询 DTO（`[Keyless]`） |
| `QQCPA/Services/ReportNameService.cs` | 报告名称生成/重算 |
| `QQCPA/Services/ReportInfoService.cs` | 报告创建/保存/删除（共享 CRUD） |
| `QQCPA/Services/ReportFlowService.cs` | 报告流程状态/历史/状态同步 |
| `QQCPA/Views/ProjectManagement/ProjectReportListPage.xaml/.cs` | 项目报告列表页 |
| `QQCPA/Views/ProjectManagement/ProjectReportWindow.xaml/.cs` | 项目报告窗口 |
| `QQCPA.UITests/ReportNameServiceTests.cs` | 名称规则测试 |
| `QQCPA.UITests/ReportInfoServiceTests.cs` | 报告 CRUD 测试 |
| `QQCPA.UITests/ReportFlowServiceTests.cs` | 流程状态测试 |
| `QQCPA.UITests/ProjectReportListQueryTests.cs` | 列表 SQL 测试 |
| `QQCPA.UITests/ProjectWindowReportSelectionTests.cs` | 报告 Tab 选中回显测试 |

### 修改

| 文件 | 修改点 |
|---|---|
| `QQCPA/Models/ProjReportInfo.cs` | 新增 `ReportName` |
| `QQCPA/Data/SageLightDbContext.cs` | `ReportName` 最大长度、`ProjReportListRows` DbSet |
| `QQCPA/MainWindow.xaml.cs` | `ResolvePage` 增加 003007 映射 |
| `QQCPA/Views/ProjectManagement/ProjectWindow.xaml` | 报告网格事件改 `FocusedRowChanged` |
| `QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs` | 选中回显、CRUD 走服务、取消回滚、项目保存重算名称 |
| `QQCPA/Views/ProjectManagement/FlowWindow.xaml.cs` | `003002002` 状态同步 |

---

## Task 1: 数据库迁移与菜单数据

**Files:**
- Create: `database/proj-report-name.sql`
- Create: `database/proj-report-menu.sql`

**Interfaces:**
- Produces: `Proj_ReportInfo.ReportName nvarchar(200) NULL`；索引 `IX_Proj_ReportInfo_ProjectID`；`Sys_Module` 行 `003007`；`Sys_RoleModule` 的 003007 权限行。

- [ ] **Step 1: 写报告名称迁移脚本**

`database/proj-report-name.sql`：

```sql
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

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

COMMIT TRANSACTION;
```

- [ ] **Step 2: 写菜单与权限脚本**

`database/proj-report-menu.sql`：

```sql
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM dbo.Sys_Module WHERE ModuleID = '003007')
    INSERT INTO dbo.Sys_Module
        (ModuleID, ModuleName, ParentModuleID, NavigateUri, isListMenu, isPublic,
         Sort, IconUri, FilePath, isRemoteOpen, CreateTime, CreateUserID)
    VALUES
        ('003007', N'项目报告', '003', 'ProjectManagement/ProjectReportListPage.xaml',
         1, 0, 310, NULL, NULL, 0, GETDATE(), 211);

INSERT INTO dbo.Sys_RoleModule
    (RoleID, ModuleID, CanLook, CanCreate, CanModify, CanDelete, CanManage, CreateTime, CreateUserID)
SELECT rm.RoleID, '003007', rm.CanLook, rm.CanCreate, rm.CanModify, rm.CanDelete, rm.CanManage,
       GETDATE(), 211
FROM dbo.Sys_RoleModule rm
WHERE rm.ModuleID = '003002002'
  AND NOT EXISTS (SELECT 1 FROM dbo.Sys_RoleModule x
                  WHERE x.RoleID = rm.RoleID AND x.ModuleID = '003007');

COMMIT TRANSACTION;
```

- [ ] **Step 3: 转 UTF-8 BOM 并执行**

```powershell
foreach ($p in @('C:\Work\Project\QQCPA\database\proj-report-name.sql',
                 'C:\Work\Project\QQCPA\database\proj-report-menu.sql')) {
    $t = [IO.File]::ReadAllText($p, [Text.Encoding]::UTF8)
    [IO.File]::WriteAllText($p, $t, (New-Object Text.UTF8Encoding($true)))
}
```

```bash
SQLCMD="/c/Program Files/Microsoft SQL Server/Client SDK/ODBC/170/Tools/Binn/sqlcmd"
"$SQLCMD" -S localhost -U sa -P '<sa-password>' -d sagelightdb -C -b -i 'C:\Work\Project\QQCPA\database\proj-report-name.sql'
"$SQLCMD" -S localhost -U sa -P '<sa-password>' -d sagelightdb -C -b -i 'C:\Work\Project\QQCPA\database\proj-report-menu.sql'
```

- [ ] **Step 4: 验证**

```sql
SELECT COUNT(*) AS Total, COUNT(ReportName) AS Named FROM dbo.Proj_ReportInfo;
SELECT TOP 5 ReportID, ReportName FROM dbo.Proj_ReportInfo ORDER BY ReportID;
SELECT ModuleID, ModuleName, ParentModuleID, NavigateUri, isListMenu, Sort
FROM dbo.Sys_Module WHERE ModuleID = '003007';
SELECT COUNT(*) AS PermRows FROM dbo.Sys_RoleModule WHERE ModuleID = '003007';
```

预期：`Total = 24198`，`Named = 24198`；003007 菜单存在；权限行数量等于 003002002 的角色数。

---

## Task 2: ReportNameService 与模型字段

**Files:**
- Modify: `QQCPA/Models/ProjReportInfo.cs`
- Modify: `QQCPA/Data/SageLightDbContext.cs:732-741`
- Create: `QQCPA/Services/ReportNameService.cs`
- Test: `QQCPA.UITests/ReportNameServiceTests.cs`

**Interfaces:**
- Produces:
  - `ReportNameService.Build(string? projectName, string? subServiceName) -> string`
  - `ReportNameService.BuildForReport(SageLightDbContext db, ProjReportInfo report) -> string`
  - `ReportNameService.RefreshForReport(SageLightDbContext db, ProjReportInfo report) -> void`
  - `ReportNameService.RefreshForProject(SageLightDbContext db, int projectId) -> int`

- [ ] **Step 1: 写失败测试**

`QQCPA.UITests/ReportNameServiceTests.cs`：

```csharp
using System;
using System.Linq;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ReportNameServiceTests
{
    [Theory]
    [InlineData("北京全企2026审计", "年报审计", "北京全企2026审计-年报审计")]
    [InlineData("北京全企2026审计", null, "北京全企2026审计")]
    [InlineData(null, "年报审计", "年报审计")]
    [InlineData("", "", "")]
    public void Build_CombinesProjectAndSubService(string? project, string? sub, string expected)
    {
        Assert.Equal(expected, ReportNameService.Build(project, sub));
    }

    [Fact(DisplayName = "TC-RPTNAME-01 报告子类为空时回退项目子服务类型")]
    public void RefreshForReport_FallsBackToProjectSubService()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0, reportId = 0;
        try
        {
            string expected;
            using (var db = new SageLightDbContext())
            {
                var sub = db.SysFileDictionaries.AsNoTracking()
                    .Where(d => d.FileType == "ServiceSystem" && d.ParentId != null)
                    .OrderBy(d => d.FileDictionaryId)
                    .First();
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_报告名称_" + Guid.NewGuid().ToString("N")[..8],
                    InstitutionId = 1,
                    ReferenceId = 1,
                    Annual = "2026",
                    ServiceTypeId = sub.ParentId!.Value,
                    SubServiceTypeId = sub.FileDictionaryId,
                    CreateTime = DateTime.Now,
                    Status = 0
                };
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                var report = new ProjReportInfo
                {
                    ProjectId = projectId,
                    CreateTime = DateTime.Now
                };
                db.ProjReportInfos.Add(report);
                db.SaveChanges();
                reportId = report.ReportId;

                expected = project.Name + "-" + sub.Name;
                ReportNameService.RefreshForReport(db, report);
                db.SaveChanges();
            }

            using (var db = new SageLightDbContext())
            {
                Assert.Equal(expected, db.ProjReportInfos.Find(reportId)!.ReportName);
            }
        }
        finally
        {
            using var db = new SageLightDbContext();
            var r = db.ProjReportInfos.Find(reportId);
            if (r != null) db.ProjReportInfos.Remove(r);
            var p = db.ProjBaseInfos.Find(projectId);
            if (p != null) db.ProjBaseInfos.Remove(p);
            db.SaveChanges();
        }
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ReportNameServiceTests" --no-restore
```

预期：编译失败/测试失败，`ReportNameService` 与 `ReportName` 不存在。

- [ ] **Step 3: 加模型字段与映射**

`QQCPA/Models/ProjReportInfo.cs` 在 `SunServiceTypeId` 后加：

```csharp
    /// <summary>报告名称：项目名称 + "-" + 服务子类名称。</summary>
    [StringLength(200)]
    public string ReportName { get; set; }
```

`QQCPA/Data/SageLightDbContext.cs` 的 `ProjReportInfo` 配置块内加：

```csharp
            entity.Property(e => e.ReportName).HasMaxLength(200);
```

- [ ] **Step 4: 实现服务**

`QQCPA/Services/ReportNameService.cs`：

```csharp
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Linq;

namespace QQCPA.Services;

/// <summary>报告名称生成：项目名称 + "-" + 服务子类名称。</summary>
public static class ReportNameService
{
    public const int MaxLength = 200;

    public static string Build(string? projectName, string? subServiceName)
    {
        var project = (projectName ?? string.Empty).Trim();
        var sub = (subServiceName ?? string.Empty).Trim();
        if (project.Length == 0) return sub;
        if (sub.Length == 0) return project;
        var name = project + "-" + sub;
        return name.Length <= MaxLength ? name : name[..MaxLength];
    }

    public static string BuildForReport(SageLightDbContext db, ProjReportInfo report)
    {
        var project = db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ProjectId == report.ProjectId)
            .Select(p => new { p.Name, p.SubServiceTypeId })
            .FirstOrDefault();

        var subId = report.SunServiceTypeId ?? project?.SubServiceTypeId;
        var subName = subId.HasValue
            ? db.SysFileDictionaries.AsNoTracking()
                .Where(d => d.FileDictionaryId == subId.Value)
                .Select(d => d.Name)
                .FirstOrDefault()
            : null;

        return Build(project?.Name, subName);
    }

    public static void RefreshForReport(SageLightDbContext db, ProjReportInfo report)
    {
        report.ReportName = BuildForReport(db, report);
    }

    public static int RefreshForProject(SageLightDbContext db, int projectId)
    {
        var reports = db.ProjReportInfos.Where(r => r.ProjectId == projectId).ToList();
        foreach (var report in reports)
            report.ReportName = BuildForReport(db, report);
        return reports.Count;
    }
}
```

- [ ] **Step 5: 运行测试确认通过**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ReportNameServiceTests" --no-restore
```

预期：全部通过。

---

## Task 3: ReportInfoService（共享报告 CRUD）

**Files:**
- Create: `QQCPA/Services/ReportInfoService.cs`
- Test: `QQCPA.UITests/ReportInfoServiceTests.cs`

**Interfaces:**
- Produces:
  - `ReportInfoService.Create(SageLightDbContext db, int projectId, int? userId) -> ProjReportInfo`
  - `ReportInfoService.Save(SageLightDbContext db, ProjReportInfo report, ReportInfoInput input) -> void`
  - `ReportInfoService.HasSignRecords(SageLightDbContext db, int reportId) -> bool`
  - `ReportInfoService.Delete(SageLightDbContext db, int reportId) -> bool`
  - `ReportInfoInput` 属性：`ServiceCompanyId, SunReportNumber, SunServiceTypeId, ReportNum, ReportType, AccountantLeader, PreventMark, TakenPerson, TakenType, ReportTime, BeginTime, EndTime`

- [ ] **Step 1: 写失败测试**

`QQCPA.UITests/ReportInfoServiceTests.cs`：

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
public sealed class ReportInfoServiceTests
{
    [Fact(DisplayName = "TC-RPTCRUD-01 新增报告写入未启动状态与流程GUID")]
    public void Create_SetsNotStartAndGuid()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0, reportId = 0;
        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = TestProject(db);
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                var report = ReportInfoService.Create(db, projectId, BackendSession.LoginAsTestUser().UserId);
                reportId = report.ReportId;
                Assert.Equal((short)90, report.Status);
                Assert.False(string.IsNullOrWhiteSpace(report.TransationGuid));
                Assert.Equal(project.Name, report.ReportName);
            }
        }
        finally { Cleanup(reportId, projectId); }
    }

    [Fact(DisplayName = "TC-RPTCRUD-02 保存报告重算名称；有修改记录时拒绝删除")]
    public void Save_RecalculatesName_AndDeleteProtectsSignRecords()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0, reportId = 0;
        try
        {
            using (var db = new SageLightDbContext())
            {
                var sub = db.SysFileDictionaries.AsNoTracking()
                    .First(d => d.FileType == "ServiceSystem" && d.ParentId != null);
                var project = TestProject(db);
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                var report = ReportInfoService.Create(db, projectId, 211);
                reportId = report.ReportId;

                ReportInfoService.Save(db, report, new ReportInfoInput
                {
                    SunReportNumber = "UITEST-SUB-01",
                    SunServiceTypeId = sub.FileDictionaryId,
                    ReportNum = 3,
                    PreventMark = "UITEST-FM-01"
                });

                Assert.Equal(project.Name + "-" + sub.Name, report.ReportName);
                Assert.Equal(3, report.ReportNum);

                db.ProjSignReports.Add(new ProjSignReport
                {
                    ReportId = reportId,
                    Title = "UITEST_修改",
                    CreateTime = DateTime.Now
                });
                db.SaveChanges();
                Assert.True(ReportInfoService.HasSignRecords(db, reportId));
                Assert.False(ReportInfoService.Delete(db, reportId));
            }
        }
        finally { Cleanup(reportId, projectId); }
    }

    private static ProjBaseInfo TestProject(SageLightDbContext db) => new()
    {
        Name = "UITEST_报告CRUD_" + Guid.NewGuid().ToString("N")[..8],
        InstitutionId = 1,
        ReferenceId = 1,
        Annual = "2026",
        ServiceTypeId = db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileType == "ServiceSystem" && d.Level == 2)
            .Select(d => d.FileDictionaryId).First(),
        CreateTime = DateTime.Now,
        Status = 0
    };

    private static void Cleanup(int reportId, int projectId)
    {
        using var db = new SageLightDbContext();
        foreach (var s in db.ProjSignReports.Where(s => s.ReportId == reportId).ToList())
            db.ProjSignReports.Remove(s);
        var r = db.ProjReportInfos.Find(reportId);
        if (r != null) db.ProjReportInfos.Remove(r);
        var p = db.ProjBaseInfos.Find(projectId);
        if (p != null) db.ProjBaseInfos.Remove(p);
        db.SaveChanges();
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ReportInfoServiceTests" --no-restore
```

- [ ] **Step 3: 实现服务**

`QQCPA/Services/ReportInfoService.cs`：

```csharp
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Linq;

namespace QQCPA.Services;

public sealed class ReportInfoInput
{
    public int? ServiceCompanyId { get; set; }
    public string SunReportNumber { get; set; }
    public int? SunServiceTypeId { get; set; }
    public int? ReportNum { get; set; }
    public short? ReportType { get; set; }
    public string AccountantLeader { get; set; }
    public string PreventMark { get; set; }
    public string TakenPerson { get; set; }
    public short? TakenType { get; set; }
    public DateTime? ReportTime { get; set; }
    public DateTime? BeginTime { get; set; }
    public DateTime? EndTime { get; set; }
}

/// <summary>报告主表 CRUD（ProjectWindow 与新报告窗口共用）。</summary>
public static class ReportInfoService
{
    public const short NotStartStatus = 90;

    public static ProjReportInfo Create(SageLightDbContext db, int projectId, int? userId)
    {
        var report = new ProjReportInfo
        {
            ProjectId = projectId,
            CreateTime = DateTime.Now,
            CreateUserId = userId,
            Status = NotStartStatus,
            TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant()
        };
        db.ProjReportInfos.Add(report);
        db.SaveChanges();
        ReportNameService.RefreshForReport(db, report);
        db.SaveChanges();
        return report;
    }

    public static void Save(SageLightDbContext db, ProjReportInfo report, ReportInfoInput input)
    {
        report.ServiceCampanyId = input.ServiceCompanyId;
        report.SunReportNumber = input.SunReportNumber;
        report.SunServiceTypeId = input.SunServiceTypeId;
        report.ReportNum = input.ReportNum;
        report.ReportType = input.ReportType;
        report.AccountantLeader = input.AccountantLeader;
        report.PreventMark = input.PreventMark;
        report.TakenPerson = input.TakenPerson;
        report.TakenType = input.TakenType;
        report.ReportTime = input.ReportTime;
        report.BeginTime = input.BeginTime;
        report.EndTime = input.EndTime;
        ReportNameService.RefreshForReport(db, report);
        db.SaveChanges();
    }

    public static bool HasSignRecords(SageLightDbContext db, int reportId)
        => db.ProjSignReports.Any(s => s.ReportId == reportId);

    public static bool Delete(SageLightDbContext db, int reportId)
    {
        if (HasSignRecords(db, reportId)) return false;
        var report = db.ProjReportInfos.Find(reportId);
        if (report == null) return false;
        db.ProjReportInfos.Remove(report);
        db.SaveChanges();
        return true;
    }
}
```

- [ ] **Step 4: 运行测试确认通过**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ReportInfoServiceTests" --no-restore
```

---

## Task 4: 列表查询 DTO、列表页与菜单映射

**Files:**
- Create: `QQCPA/Models/ProjReportListRow.cs`
- Modify: `QQCPA/Data/SageLightDbContext.cs`（DbSet）
- Create: `QQCPA/Views/ProjectManagement/ProjectReportListPage.xaml`
- Create: `QQCPA/Views/ProjectManagement/ProjectReportListPage.xaml.cs`
- Modify: `QQCPA/MainWindow.xaml.cs:325-329`
- Test: `QQCPA.UITests/ProjectReportListQueryTests.cs`

**Interfaces:**
- Produces:
  - `ProjectReportListPage.ReportModuleCode = "003002002"`
  - `ProjectReportListPage.BaseSql`
  - `ProjReportListRow`：`ReportId, ReportName, ProjectName, SunReportNumber, SunServiceTypeName, ReportNum, ReportTypeName, PreventMark, AccountantLeaderName, TakenTypeName, ProjectNumber, CustomerName`

- [ ] **Step 1: 写失败测试**

`QQCPA.UITests/ProjectReportListQueryTests.cs`：

```csharp
using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ProjectReportListQueryTests
{
    [Fact(DisplayName = "TC-RPTLIST-01 列表 SQL 映射报告名称/项目/客户/签字人")]
    public void BaseSql_MapsAllColumns()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0, reportId = 0;
        try
        {
            using (var db = new SageLightDbContext())
            {
                var sub = db.SysFileDictionaries.AsNoTracking()
                    .First(d => d.FileType == "ServiceSystem" && d.ParentId != null);
                var customer = db.CustOrganizations.AsNoTracking().First();
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_报告列表_" + Guid.NewGuid().ToString("N")[..8],
                    InstitutionId = 1,
                    ReferenceId = 1,
                    Annual = "2026",
                    ServiceTypeId = sub.ParentId!.Value,
                    SubServiceTypeId = sub.FileDictionaryId,
                    CustomerIds = customer.CustId.ToString(),
                    ProjectNumber = "UITEST-PN-01",
                    CreateTime = DateTime.Now,
                    Status = 0
                };
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                var report = ReportInfoService.Create(db, projectId, 211);
                reportId = report.ReportId;
                ReportInfoService.Save(db, report, new ReportInfoInput
                {
                    SunReportNumber = "UITEST-SUB-02",
                    SunServiceTypeId = sub.FileDictionaryId,
                    ReportNum = 2,
                    PreventMark = "UITEST-FM-02",
                    AccountantLeader = "211"
                });
            }

            using (var db = new SageLightDbContext())
            {
                var row = db.ProjectReportListRows
                    .FromSqlRaw(ProjectReportListPage.BaseSql + " WHERE r.ReportID = {0}", reportId)
                    .AsNoTracking().First();
                Assert.StartsWith("UITEST_报告列表_", row.ProjectName);
                Assert.Equal("UITEST-SUB-02", row.SunReportNumber);
                Assert.Equal(2, row.ReportNum);
                Assert.Equal("UITEST-FM-02", row.PreventMark);
                Assert.Equal("UITEST-PN-01", row.ProjectNumber);
                Assert.False(string.IsNullOrWhiteSpace(row.CustomerName));
                Assert.Contains("刘建伟", row.AccountantLeaderName);
                Assert.Contains("-", row.ReportName);
            }
        }
        finally
        {
            using var db = new SageLightDbContext();
            var r = db.ProjReportInfos.Find(reportId);
            if (r != null) db.ProjReportInfos.Remove(r);
            var p = db.ProjBaseInfos.Find(projectId);
            if (p != null) db.ProjBaseInfos.Remove(p);
            db.SaveChanges();
        }
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectReportListQueryTests" --no-restore
```

- [ ] **Step 3: 加 keyless DTO 与 DbSet**

`QQCPA/Models/ProjReportListRow.cs`：

```csharp
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Keyless]
public class ProjReportListRow
{
    public int ReportId { get; set; }
    public string ReportName { get; set; }
    public string ProjectName { get; set; }
    public string SunReportNumber { get; set; }
    public string SunServiceTypeName { get; set; }
    public int ReportNum { get; set; }
    public string ReportTypeName { get; set; }
    public string PreventMark { get; set; }
    public string AccountantLeaderName { get; set; }
    public string TakenTypeName { get; set; }
    public string ProjectNumber { get; set; }
    public string CustomerName { get; set; }
}
```

`SageLightDbContext.cs` 在 `ContractListRows` 附近加入：

```csharp
    public virtual DbSet<ProjReportListRow> ProjectReportListRows { get; set; }
```

- [ ] **Step 4: 实现列表页**

`QQCPA/Views/ProjectManagement/ProjectReportListPage.xaml`：

```xml
<UserControl x:Class="QQCPA.Views.ProjectManagement.ProjectReportListPage"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             xmlns:dx="http://schemas.devexpress.com/winfx/2008/xaml/core"
             xmlns:dxg="http://schemas.devexpress.com/winfx/2008/xaml/grid"
             xmlns:dxe="http://schemas.devexpress.com/winfx/2008/xaml/editors"
             Loaded="Page_Loaded" Unloaded="Page_Unloaded">
    <Grid Margin="10">
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
        </Grid.RowDefinitions>

        <Border Grid.Row="0" Background="#FFF0F0F0" BorderBrush="#FFD0D0D0"
                BorderThickness="0,0,0,1" Padding="5">
            <StackPanel Orientation="Horizontal">
                <dx:SimpleButton x:Name="RefreshButton" Content="刷新" Width="80" Height="26"
                                 Click="RefreshButton_Click"/>
                <TextBlock x:Name="TxtRecordCount" VerticalAlignment="Center"
                           Margin="15,0,0,0" Foreground="#555"/>
            </StackPanel>
        </Border>

        <dxg:GridControl Grid.Row="1" x:Name="gridControl"
                         AutomationProperties.AutomationId="ProjectReportGrid"
                         Margin="0,5,0,0">
            <dxg:GridControl.Columns>
                <dxg:GridColumn FieldName="ReportName" Header="报告名称" Width="260">
                    <dxg:GridColumn.CellTemplate>
                        <DataTemplate>
                            <TextBlock Text="{Binding RowData.Row.ReportName}"
                                       Foreground="#FF1285C3" Cursor="Hand"
                                       TextTrimming="CharacterEllipsis"
                                       VerticalAlignment="Center" Margin="5,0"
                                       MouseLeftButtonUp="ReportName_Click"/>
                        </DataTemplate>
                    </dxg:GridColumn.CellTemplate>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="ProjectName" Header="项目名称" Width="200"/>
                <dxg:GridColumn FieldName="SunReportNumber" Header="子编号" Width="110"/>
                <dxg:GridColumn FieldName="SunServiceTypeName" Header="服务子类" Width="120"/>
                <dxg:GridColumn FieldName="ReportNum" Header="报告份数" Width="80"/>
                <dxg:GridColumn FieldName="ReportTypeName" Header="报告形式" Width="100"/>
                <dxg:GridColumn FieldName="PreventMark" Header="防伪编号" Width="120"/>
                <dxg:GridColumn FieldName="AccountantLeaderName" Header="签字人" Width="120"/>
                <dxg:GridColumn FieldName="TakenTypeName" Header="领取方式" Width="100"/>
                <dxg:GridColumn FieldName="ProjectNumber" Header="编号" Width="140"/>
                <dxg:GridColumn FieldName="CustomerName" Header="客户名称" Width="180"/>
            </dxg:GridControl.Columns>
            <dxg:GridControl.View>
                <dxg:TableView x:Name="gridView" AutoWidth="False"
                               ShowGroupPanel="False" AllowEditing="False"
                               NavigationStyle="Row"
                               FocusedRowChanged="GridView_FocusedRowChanged"/>
            </dxg:GridControl.View>
        </dxg:GridControl>
    </Grid>
</UserControl>
```

`QQCPA/Views/ProjectManagement/ProjectReportListPage.xaml.cs`：

```csharp
using DevExpress.Data.Linq;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.ProjectManagement;

public partial class ProjectReportListPage : UserControl
{
    public const string ReportModuleCode = "003002002";

    public const string BaseSql = @"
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
) cust";

    private EntityServerModeSource? _serverSource;
    private SageLightDbContext? _queryDbContext;

    public ProjectReportListPage()
    {
        InitializeComponent();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        if (_serverSource == null) InitializeServerMode();
    }

    private void Page_Unloaded(object sender, RoutedEventArgs e) => DisposeServerMode();

    private void InitializeServerMode()
    {
        DisposeServerMode();
        _queryDbContext = new SageLightDbContext();
        var queryable = _queryDbContext.ProjectReportListRows.FromSqlRaw(BaseSql);
        _serverSource = new EntityServerModeSource
        {
            ElementType = typeof(ProjReportListRow),
            KeyExpression = nameof(ProjReportListRow.ReportId),
            DefaultSorting = nameof(ProjReportListRow.ReportId) + " DESC",
            QueryableSource = queryable
        };
        gridControl.ItemsSource = _serverSource;
    }

    private void DisposeServerMode()
    {
        _serverSource?.Dispose();
        _queryDbContext?.Dispose();
        _serverSource = null;
        _queryDbContext = null;
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e) => InitializeServerMode();

    private void GridView_FocusedRowChanged(object sender, FocusedRowChangedEventArgs e)
    {
        TxtRecordCount.Text = $"共 {gridControl.VisibleRowCount} 条记录";
    }

    private void ReportName_Click(object sender, MouseButtonEventArgs e) => OpenReport();

    private void OpenReport()
    {
        if (gridControl.GetFocusedRow() is not ProjReportListRow row) return;
        var win = new ProjectReportWindow(row.ReportId)
        {
            Owner = Window.GetWindow(this)
        };
        win.ShowDialog();
        if (win.HasSavedChanges) InitializeServerMode();
    }
}
```

- [ ] **Step 4b: 先建最小 ProjectReportWindow 占位（保证 Task 4 可独立编译）**

Task 6 会把它替换为完整实现。先创建：

`QQCPA/Views/ProjectManagement/ProjectReportWindow.xaml`：

```xml
<dx:DXWindow x:Class="QQCPA.Views.ProjectManagement.ProjectReportWindow"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             xmlns:dx="http://schemas.devexpress.com/winfx/2008/xaml/core"
             Title="项目报告" Width="800" Height="500"
             WindowStartupLocation="CenterOwner">
    <Grid/>
</dx:DXWindow>
```

`QQCPA/Views/ProjectManagement/ProjectReportWindow.xaml.cs`：

```csharp
using DevExpress.Xpf.Core;

namespace QQCPA.Views.ProjectManagement;

public partial class ProjectReportWindow : DXWindow
{
    public bool HasSavedChanges { get; private set; }

    public ProjectReportWindow(int reportId)
    {
        InitializeComponent();
    }
}
```

- [ ] **Step 5: 加菜单映射**

`QQCPA/MainWindow.xaml.cs` 的项目管理分支（约 325-329 行）加：

```csharp
                "ProjectManagement/ProjectReportListPage" =>
                    new QQCPA.Views.ProjectManagement.ProjectReportListPage(),
```

- [ ] **Step 6: 运行查询测试并构建**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectReportListQueryTests" --no-restore
dotnet build QQCPA/QQCPA.csproj --no-restore
```

预期：测试通过，构建成功。`ProjectReportWindow` 尚未创建时，Step 4 的列表页会编译失败；Task 6 完成后再回来构建。若按顺序执行，可先建一个空的 `ProjectReportWindow` 占位类，Task 6 再补全（见 Task 6 Step 1）。

---

## Task 5: ReportFlowService 与 FlowWindow 状态同步

**Files:**
- Create: `QQCPA/Services/ReportFlowService.cs`
- Modify: `QQCPA/Views/ProjectManagement/FlowWindow.xaml.cs:676-690`
- Test: `QQCPA.UITests/ReportFlowServiceTests.cs`

**Interfaces:**
- Produces:
  - `ReportFlowService.ModuleId = "003002002"`
  - `ReportFlowService.Load(SageLightDbContext db, ProjReportInfo report) -> ReportFlowState`
  - `ReportFlowService.EnsureGuid(SageLightDbContext db, ProjReportInfo report) -> string`
  - `ReportFlowService.IsCurrentHandler(ReportFlowState state, int? userId) -> bool`
  - `ReportFlowService.ApplyStatus(SageLightDbContext db, string transationGuid, short? status) -> void`

- [ ] **Step 1: 写失败测试**

`QQCPA.UITests/ReportFlowServiceTests.cs`：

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
public sealed class ReportFlowServiceTests
{
    [Fact(DisplayName = "TC-RPTFLOW-01 无流程记录返回历史状态；有记录返回进度与当前处理人")]
    public void Load_ReportsState()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0, reportId = 0, transationId = 0;
        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_报告流程_" + Guid.NewGuid().ToString("N")[..8],
                    InstitutionId = 1,
                    ReferenceId = 1,
                    Annual = "2026",
                    ServiceTypeId = 5,
                    CreateTime = DateTime.Now,
                    Status = 0
                };
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                var report = ReportInfoService.Create(db, projectId, 211);
                reportId = report.ReportId;

                // 历史数据：无 GUID；启动前 EnsureGuid 补 GUID。
                report.TransationGuid = null;
                db.SaveChanges();
                var historical = ReportFlowService.Load(db, report);
                Assert.False(historical.HasGuid);
                ReportFlowService.EnsureGuid(db, report);
                Assert.False(string.IsNullOrWhiteSpace(report.TransationGuid));

                var noFlow = ReportFlowService.Load(db, report);
                Assert.True(noFlow.HasGuid);
                Assert.False(noFlow.HasRecords);

                var flow = db.FlowBaseInfos.AsNoTracking()
                    .First(f => f.FlowName == "项目报告流程");
                var start = db.FlowNodes.AsNoTracking()
                    .First(n => n.FlowId == flow.FlowId && n.IsStartNode);

                var trans = new FlowDealTransation
                {
                    TransationGuid = report.TransationGuid,
                    FlowId = flow.FlowId,
                    NodeId = start.NodeId,
                    IsCurrentDeal = true,
                    ToDoUser = "211",
                    CreateTime = DateTime.Now,
                    CreateUserId = 211
                };
                db.FlowDealTransations.Add(trans);
                db.SaveChanges();
                transationId = trans.TransationId;

                var state = ReportFlowService.Load(db, report);
                Assert.True(state.HasRecords);
                Assert.True(state.HasCurrent);
                Assert.True(state.Progress.Count >= 4);
                Assert.Equal("报告发起", state.CurrentNodeName);
                Assert.True(ReportFlowService.IsCurrentHandler(state, 211));
                Assert.False(ReportFlowService.IsCurrentHandler(state, 999));

                ReportFlowService.ApplyStatus(db, report.TransationGuid, 93);
                db.SaveChanges();
                Assert.Equal((short)93, db.ProjReportInfos.Find(reportId)!.Status);
            }
        }
        finally
        {
            using var db = new SageLightDbContext();
            var t = db.FlowDealTransations.Find(transationId);
            if (t != null) db.FlowDealTransations.Remove(t);
            var r = db.ProjReportInfos.Find(reportId);
            if (r != null) db.ProjReportInfos.Remove(r);
            var p = db.ProjBaseInfos.Find(projectId);
            if (p != null) db.ProjBaseInfos.Remove(p);
            db.SaveChanges();
        }
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ReportFlowServiceTests" --no-restore
```

- [ ] **Step 3: 实现服务**

`QQCPA/Services/ReportFlowService.cs`：

```csharp
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using System;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

public sealed class ReportFlowState
{
    public bool HasGuid { get; init; }
    public bool HasRecords { get; init; }
    public bool HasCurrent { get; init; }
    public int? FlowId { get; init; }
    public int? CurrentNodeId { get; init; }
    public string CurrentNodeName { get; init; } = "";
    public string CurrentToDoUser { get; init; } = "";
    public IReadOnlyList<FlowNodeItem> Progress { get; init; } = Array.Empty<FlowNodeItem>();
    public IReadOnlyList<ReportFlowHistoryItem> HistoryItems { get; init; } = Array.Empty<ReportFlowHistoryItem>();
}

public sealed class ReportFlowHistoryItem
{
    public string NodeName { get; set; } = "";
    public string DealUser { get; set; } = "";
    public string CompleteTimeText { get; set; } = "";
    public string Opinion { get; set; } = "";
}

/// <summary>报告主表（Proj_ReportInfo）的项目报告流程。</summary>
public static class ReportFlowService
{
    public const string ModuleId = "003002002";

    public static ReportFlowState Load(SageLightDbContext db, ProjReportInfo report)
    {
        var guid = report.TransationGuid;
        if (string.IsNullOrWhiteSpace(guid))
            return new ReportFlowState { HasGuid = false };

        var history = db.FlowDealTransations.AsNoTracking()
            .Where(t => t.TransationGuid == guid)
            .OrderBy(t => t.CreateTime).ThenBy(t => t.TransationId)
            .ToList();
        if (history.Count == 0)
            return new ReportFlowState { HasGuid = true, HasRecords = false };

        var flowId = history.First().FlowId;
        var templateNodes = flowId == null
            ? new List<FlowNode>()
            : db.FlowNodes.AsNoTracking().Where(n => n.FlowId == flowId.Value).ToList();
        var progress = FlowProgressBuilder.Build(history, templateNodes);
        var current = history.FirstOrDefault(t => t.IsCurrentDeal);
        var nodeNames = templateNodes.ToDictionary(n => n.NodeId, n => n.NodeName);
        var users = db.SysUsers.AsNoTracking().ToDictionary(u => u.UserId, u => u.Name);

        var historyItems = history.Select(t =>
        {
            var nodeName = t.NodeId is int nid && nodeNames.TryGetValue(nid, out var nn)
                ? nn : $"节点{t.NodeId}";
            var opinion = db.FlowOpinions.AsNoTracking()
                .Where(o => o.TransationId == t.TransationId)
                .Select(o => o.Opinion)
                .FirstOrDefault() ?? "";
            return new ReportFlowHistoryItem
            {
                NodeName = nodeName,
                DealUser = ResolveUserNames(t.DealUser, users),
                CompleteTimeText = t.CompleteTime?.ToString("yyyy-MM-dd HH:mm") ?? "",
                Opinion = opinion
            };
        }).ToList();

        var currentNodeName = current?.NodeId is int cnid && nodeNames.TryGetValue(cnid, out var cnn)
            ? cnn : "";

        return new ReportFlowState
        {
            HasGuid = true,
            HasRecords = true,
            HasCurrent = current != null,
            FlowId = flowId,
            CurrentNodeId = current?.NodeId,
            CurrentNodeName = currentNodeName,
            CurrentToDoUser = current?.ToDoUser ?? "",
            Progress = progress,
            HistoryItems = historyItems
        };
    }

    public static string EnsureGuid(SageLightDbContext db, ProjReportInfo report)
    {
        if (!string.IsNullOrWhiteSpace(report.TransationGuid))
            return report.TransationGuid;
        report.TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant();
        db.SaveChanges();
        return report.TransationGuid;
    }

    public static bool IsCurrentHandler(ReportFlowState state, int? userId)
    {
        if (userId == null || !state.HasCurrent) return false;
        return state.CurrentToDoUser
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Any(x => int.TryParse(x.Trim(), out var id) && id == userId.Value);
    }

    public static void ApplyStatus(SageLightDbContext db, string transationGuid, short? status)
    {
        if (string.IsNullOrWhiteSpace(transationGuid) || status == null) return;
        var report = db.ProjReportInfos.FirstOrDefault(r => r.TransationGuid == transationGuid);
        if (report != null) report.Status = status;
    }

    private static string ResolveUserNames(string csv, IReadOnlyDictionary<int, string> users)
    {
        if (string.IsNullOrWhiteSpace(csv)) return "";
        return string.Join(",", csv
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => int.TryParse(x.Trim(), out var id) && users.TryGetValue(id, out var name)
                ? name : x.Trim())
            .Where(x => x.Length > 0));
    }
}
```

- [ ] **Step 4: FlowWindow 增加 003002002 状态同步**

`QQCPA/Views/ProjectManagement/FlowWindow.xaml.cs` 的 `SyncRecordStatus` switch（约 676-690 行）加：

```csharp
            case "003002002": // 项目报告
                ReportFlowService.ApplyStatus(_db, transationGuid, status);
                break;
```

- [ ] **Step 5: 运行测试**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ReportFlowServiceTests" --no-restore
```

---

## Task 6: ProjectReportWindow

**Files:**
- Create: `QQCPA/Views/ProjectManagement/ProjectReportWindow.xaml`
- Create: `QQCPA/Views/ProjectManagement/ProjectReportWindow.xaml.cs`
- Test: 手工界面验证（窗口内 MessageBox / DevExpress 模态不适合作自动化）

**Interfaces:**
- Consumes: `ReportInfoService`, `ReportNameService`, `ReportFlowService`, `SelectionWindow`, `FlowWindow`
- Produces: `ProjectReportWindow(int reportId)`、`HasSavedChanges { get; }`

- [ ] **Step 1: 写窗口 XAML（覆盖 Task 4 Step 4b 的占位文件）**

`QQCPA/Views/ProjectManagement/ProjectReportWindow.xaml`：

```xml
<dx:DXWindow x:Class="QQCPA.Views.ProjectManagement.ProjectReportWindow"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             xmlns:dx="http://schemas.devexpress.com/winfx/2008/xaml/core"
             xmlns:dxe="http://schemas.devexpress.com/winfx/2008/xaml/editors"
             xmlns:dxg="http://schemas.devexpress.com/winfx/2008/xaml/grid"
             Title="项目报告" Width="1040" Height="780"
             WindowStartupLocation="CenterOwner">
    <Grid Margin="10">
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
        </Grid.RowDefinitions>

        <!-- 报告表单 -->
        <Border Grid.Row="0" Background="White" BorderBrush="#FFD0D0D0"
                BorderThickness="1" CornerRadius="2" Padding="10">
            <Grid>
                <Grid.ColumnDefinitions>
                    <ColumnDefinition Width="80"/>
                    <ColumnDefinition Width="*"/>
                    <ColumnDefinition Width="20"/>
                    <ColumnDefinition Width="80"/>
                    <ColumnDefinition Width="*"/>
                </Grid.ColumnDefinitions>
                <Grid.RowDefinitions>
                    <RowDefinition Height="32"/>
                    <RowDefinition Height="32"/>
                    <RowDefinition Height="32"/>
                    <RowDefinition Height="32"/>
                    <RowDefinition Height="32"/>
                    <RowDefinition Height="32"/>
                    <RowDefinition Height="32"/>
                    <RowDefinition Height="32"/>
                </Grid.RowDefinitions>

                <TextBlock Grid.Row="0" Grid.Column="0" Text="报告名称" VerticalAlignment="Center"/>
                <dxe:TextEdit Grid.Row="0" Grid.Column="1" x:Name="ReportNameTextBox" IsReadOnly="True" Height="26"/>
                <TextBlock Grid.Row="0" Grid.Column="3" Text="项目名称" VerticalAlignment="Center"/>
                <dxe:TextEdit Grid.Row="0" Grid.Column="4" x:Name="ProjectNameTextBox" IsReadOnly="True" Height="26"/>

                <TextBlock Grid.Row="1" Grid.Column="0" Text="服务单位" VerticalAlignment="Center"/>
                <Grid Grid.Row="1" Grid.Column="1">
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="*"/>
                        <ColumnDefinition Width="Auto"/>
                    </Grid.ColumnDefinitions>
                    <dxe:TextEdit Grid.Column="0" x:Name="ReportServiceCompanyTextBox" IsReadOnly="True" Height="26"/>
                    <dx:SimpleButton Grid.Column="1" x:Name="SelectReportServiceBtn" Content="+"
                                     Width="26" Height="26" Margin="2,0,0,0"
                                     Click="SelectReportServiceBtn_Click"/>
                </Grid>
                <TextBlock Grid.Row="1" Grid.Column="3" Text="子编号" VerticalAlignment="Center"/>
                <dxe:TextEdit Grid.Row="1" Grid.Column="4" x:Name="ReportSubNumberTextBox" Height="26"/>

                <TextBlock Grid.Row="2" Grid.Column="0" Text="服务子类" VerticalAlignment="Center"/>
                <dxe:ComboBoxEdit Grid.Row="2" Grid.Column="1" x:Name="ReportSubServiceComboBox"
                                  DisplayMember="Name" ValueMember="FileDictionaryId"
                                  Height="26" IsTextEditable="False"/>
                <TextBlock Grid.Row="2" Grid.Column="3" Text="报告份数" VerticalAlignment="Center"/>
                <dxe:TextEdit Grid.Row="2" Grid.Column="4" x:Name="ReportNumTextBox" Height="26"/>

                <TextBlock Grid.Row="3" Grid.Column="0" Text="报告形式" VerticalAlignment="Center"/>
                <dxe:ComboBoxEdit Grid.Row="3" Grid.Column="1" x:Name="ReportTypeComboBox"
                                  DisplayMember="Name" ValueMember="ProjectDictionaryId"
                                  Height="26" IsTextEditable="False"/>
                <TextBlock Grid.Row="3" Grid.Column="3" Text="防伪编号" VerticalAlignment="Center"/>
                <dxe:TextEdit Grid.Row="3" Grid.Column="4" x:Name="ReportPreventMarkTextBox" Height="26"/>

                <TextBlock Grid.Row="4" Grid.Column="0" Text="签字人" VerticalAlignment="Center"/>
                <Grid Grid.Row="4" Grid.Column="1">
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="*"/>
                        <ColumnDefinition Width="Auto"/>
                    </Grid.ColumnDefinitions>
                    <dxe:TextEdit Grid.Column="0" x:Name="ReportSignTextBox" IsReadOnly="True" Height="26"/>
                    <dx:SimpleButton Grid.Column="1" x:Name="SelectReportSignBtn" Content="+"
                                     Width="26" Height="26" Margin="2,0,0,0"
                                     Click="SelectReportSignBtn_Click"/>
                </Grid>
                <TextBlock Grid.Row="4" Grid.Column="3" Text="领取人" VerticalAlignment="Center"/>
                <dxe:TextEdit Grid.Row="4" Grid.Column="4" x:Name="ReportTakenPersonTextBox" Height="26"/>

                <TextBlock Grid.Row="5" Grid.Column="0" Text="领取方式" VerticalAlignment="Center"/>
                <dxe:ComboBoxEdit Grid.Row="5" Grid.Column="1" x:Name="ReportPickupTypeComboBox"
                                  DisplayMember="Name" ValueMember="ProjectDictionaryId"
                                  Height="26" IsTextEditable="False"/>
                <TextBlock Grid.Row="5" Grid.Column="3" Text="结束日期" VerticalAlignment="Center"/>
                <dxe:DateEdit Grid.Row="5" Grid.Column="4" x:Name="ReportEndTimePicker" Height="26"/>

                <TextBlock Grid.Row="6" Grid.Column="0" Text="报告日期" VerticalAlignment="Center"/>
                <dxe:DateEdit Grid.Row="6" Grid.Column="1" x:Name="ReportTimePicker" Height="26"/>
                <TextBlock Grid.Row="6" Grid.Column="3" Text="开始日期" VerticalAlignment="Center"/>
                <dxe:DateEdit Grid.Row="6" Grid.Column="4" x:Name="ReportBeginTimePicker" Height="26"/>

                <TextBlock Grid.Row="7" Grid.Column="0" Text="编号" VerticalAlignment="Center"/>
                <dxe:TextEdit Grid.Row="7" Grid.Column="1" x:Name="ReportProjectNumberTextBox"
                              IsReadOnly="True" Height="26"/>
            </Grid>
        </Border>

        <!-- 保存按钮 -->
        <StackPanel Grid.Row="1" Orientation="Horizontal" HorizontalAlignment="Right" Margin="0,8">
            <dx:SimpleButton x:Name="SaveButton" Content="保存" Width="90" Height="28"
                             Click="SaveButton_Click"/>
        </StackPanel>

        <!-- 流程状态 -->
        <Border Grid.Row="2" Background="#FAFCFE" BorderBrush="#FFE0E0E0"
                BorderThickness="0,1,0,1" Padding="8">
            <DockPanel>
                <StackPanel DockPanel.Dock="Right" Orientation="Horizontal">
                    <dx:SimpleButton x:Name="StartFlowButton" Content="启动流程" Width="90" Height="26"
                                     Margin="5,0" Click="StartFlowButton_Click"/>
                    <dx:SimpleButton x:Name="GotoFlowButton" Content="流转" Width="70" Height="26"
                                     Margin="5,0" Click="GotoFlowButton_Click"/>
                </StackPanel>
                <TextBlock x:Name="FlowStateText" VerticalAlignment="Center" Foreground="#555"/>
            </DockPanel>
        </Border>

        <!-- 流程进度 -->
        <Border Grid.Row="3" Background="White" BorderBrush="#FFE0E0E0"
                BorderThickness="0,0,0,1" Padding="8,6" MinHeight="60">
            <ScrollViewer HorizontalScrollBarVisibility="Auto" VerticalScrollBarVisibility="Disabled">
                <ItemsControl x:Name="FlowProgressItems">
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
                                        x:Name="NodeBorder" Cursor="Hand"
                                        ToolTip="{Binding ToolTipText}">
                                    <StackPanel>
                                        <TextBlock Text="{Binding NodeName}" FontSize="12"
                                                   FontWeight="SemiBold" Foreground="White"
                                                   HorizontalAlignment="Center" x:Name="NodeNameText"/>
                                        <TextBlock Text="{Binding StatusText}" FontSize="10"
                                                   Foreground="#E0E0E0" HorizontalAlignment="Center"
                                                   x:Name="NodeStatusText"/>
                                        <TextBlock Text="{Binding CompleteTimeText}" FontSize="10"
                                                   Foreground="#E0E0E0" HorizontalAlignment="Center"
                                                   x:Name="NodeTimeText"/>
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
                                    <Setter TargetName="NodeTimeText" Property="Foreground" Value="#FF757575"/>
                                </DataTrigger>
                            </DataTemplate.Triggers>
                        </DataTemplate>
                    </ItemsControl.ItemTemplate>
                </ItemsControl>
            </ScrollViewer>
        </Border>

        <!-- 流程历史 -->
        <dxg:GridControl Grid.Row="4" x:Name="FlowHistoryGrid" Margin="0,5,0,0">
            <dxg:GridControl.Columns>
                <dxg:GridColumn FieldName="NodeName" Header="节点" Width="140"/>
                <dxg:GridColumn FieldName="DealUser" Header="处理人" Width="140"/>
                <dxg:GridColumn FieldName="CompleteTimeText" Header="完成时间" Width="160"/>
                <dxg:GridColumn FieldName="Opinion" Header="处理意见" Width="360"/>
            </dxg:GridControl.Columns>
            <dxg:GridControl.View>
                <dxg:TableView AutoWidth="False" ShowGroupPanel="False"
                               AllowEditing="False" NavigationStyle="Row"/>
            </dxg:GridControl.View>
        </dxg:GridControl>
    </Grid>
</dx:DXWindow>
```

- [ ] **Step 2: 写窗口代码**

`QQCPA/Views/ProjectManagement/ProjectReportWindow.xaml.cs`：

```csharp
using DevExpress.Xpf.Core;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.CustomerManagement;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.ProjectManagement;

public partial class ProjectReportWindow : DXWindow
{
    public const string ReportModuleCode = "003002002";

    private readonly SageLightDbContext _db = new();
    private readonly int _reportId;
    private ProjReportInfo _report = null!;
    private ProjBaseInfo _project = null!;
    private List<SysFileDictionary> _subServiceTypes = new();
    private List<SysProjectDictionary> _reportTypes = new();
    private List<SysProjectDictionary> _pickupTypes = new();
    private List<SysUser> _users = new();
    private Dictionary<int, string> _customerNames = new();

    public bool HasSavedChanges { get; private set; }

    public ProjectReportWindow(int reportId)
    {
        InitializeComponent();
        _reportId = reportId;
        Loaded += (s, e) => ReloadAll();
    }

    private bool IsSuperUser => ProjectFilePermission.IsSuperUser(_db);
    private bool IsProjectChangeUser => ProjectFilePermission.IsProjectChangeUser(_db);

    private bool CanModify =>
        !Session.IsLoggedIn || IsSuperUser || Session.CanModify(ReportModuleCode);

    private void ReloadAll()
    {
        _report = _db.ProjReportInfos.AsNoTracking().FirstOrDefault(r => r.ReportId == _reportId)!;
        if (_report == null)
        {
            MessageBox.Show("报告已不存在，请刷新列表。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            Close();
            return;
        }
        _project = _db.ProjBaseInfos.AsNoTracking()
            .FirstOrDefault(p => p.ProjectId == _report.ProjectId)!;
        if (_project == null)
        {
            MessageBox.Show("项目已不存在，无法打开报告。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            Close();
            return;
        }

        var level2Ids = _db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileType == "ServiceSystem" && d.Level == 2)
            .Select(d => d.FileDictionaryId)
            .ToList();
        _subServiceTypes = _db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileType == "ServiceSystem"
                        && d.ParentId != null && level2Ids.Contains(d.ParentId.Value))
            .OrderBy(d => d.Sort)
            .ToList();
        _reportTypes = _db.SysProjectDictionaries.AsNoTracking()
            .Where(d => d.ProjectDictionary == "ReportType").OrderBy(d => d.Sort).ToList();
        _pickupTypes = _db.SysProjectDictionaries.AsNoTracking()
            .Where(d => d.ProjectDictionary == "TakenType").OrderBy(d => d.Sort).ToList();
        _users = _db.SysUsers.AsNoTracking().OrderBy(u => u.Name).ToList();
        _customerNames = _db.CustOrganizations.AsNoTracking()
            .ToDictionary(c => c.CustId, c => c.Name);

        Title = $"项目报告 - {_report.ReportName}";
        BindForm();
        ApplyPermissions();
        LoadFlow();
    }

    private void BindForm()
    {
        ReportNameTextBox.Text = _report.ReportName ?? "";
        ProjectNameTextBox.Text = _project.Name ?? "";
        ReportProjectNumberTextBox.Text = _project.ProjectNumber ?? "";

        ReportServiceCompanyTextBox.Text = _report.ServiceCampanyId is int cid
            && _customerNames.TryGetValue(cid, out var company) ? company : "";
        ReportServiceCompanyTextBox.Tag = _report.ServiceCampanyId;

        ReportSubNumberTextBox.Text = _report.SunReportNumber ?? "";
        ReportSubServiceComboBox.ItemsSource = FilteredSubServices();
        ReportSubServiceComboBox.EditValue = _report.SunServiceTypeId;
        ReportNumTextBox.Text = (_report.ReportNum ?? 0).ToString();
        ReportTypeComboBox.ItemsSource = _reportTypes;
        ReportTypeComboBox.EditValue = _report.ReportType;
        ReportPreventMarkTextBox.Text = _report.PreventMark ?? "";

        var leaderIds = (_report.AccountantLeader ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
        var userMap = _users.ToDictionary(u => u.UserId, u => u.Name);
        ReportSignTextBox.Tag = _report.AccountantLeader;
        ReportSignTextBox.Text = string.Join(", ",
            leaderIds.Select(x => int.TryParse(x, out var id) && userMap.TryGetValue(id, out var n)
                ? n : x));

        ReportTakenPersonTextBox.Text = _report.TakenPerson ?? "";
        ReportPickupTypeComboBox.ItemsSource = _pickupTypes;
        ReportPickupTypeComboBox.EditValue = _report.TakenType;
        ReportEndTimePicker.EditValue = _report.EndTime;
        ReportTimePicker.EditValue = _report.ReportTime;
        ReportBeginTimePicker.EditValue = _report.BeginTime;
    }

    private List<SysFileDictionary> FilteredSubServices()
    {
        var children = _subServiceTypes.Where(d => d.ParentId == _project.ServiceTypeId).ToList();
        return children.Count > 0 ? children : _subServiceTypes;
    }

    private void ApplyPermissions()
    {
        var editable = CanModify;
        ReportSubNumberTextBox.IsReadOnly = !editable;
        ReportSubServiceComboBox.IsEnabled = editable;
        ReportNumTextBox.IsReadOnly = !editable;
        ReportTypeComboBox.IsEnabled = editable;
        ReportPreventMarkTextBox.IsReadOnly = !editable;
        ReportTakenPersonTextBox.IsReadOnly = !editable;
        ReportPickupTypeComboBox.IsEnabled = editable;
        ReportEndTimePicker.IsReadOnly = !editable;
        ReportTimePicker.IsReadOnly = !editable;
        ReportBeginTimePicker.IsReadOnly = !editable;
        SelectReportServiceBtn.IsEnabled = editable;
        SelectReportSignBtn.IsEnabled = editable;
        SaveButton.IsEnabled = editable;

        if (editable)
        {
            bool Locked(string field) =>
                ReportPermission.IsFieldLockedAtComplete(_project.Status, IsProjectChangeUser, field);
            ReportSubNumberTextBox.IsReadOnly = Locked("SunReportNumber");
            ReportSubServiceComboBox.IsEnabled = !Locked("SunServiceTypeId");
            ReportNumTextBox.IsReadOnly = Locked("ReportNum");
            ReportTypeComboBox.IsEnabled = !Locked("ReportType");
            SelectReportServiceBtn.IsEnabled = !Locked("ServiceCampanyId");
            SelectReportSignBtn.IsEnabled = !Locked("AccountantLeader");
            ReportTimePicker.IsReadOnly = Locked("ReportTime");
            ReportBeginTimePicker.IsReadOnly = Locked("BeginTime");
            ReportEndTimePicker.IsReadOnly = Locked("EndTime");
            ReportTakenPersonTextBox.IsReadOnly = Locked("TakenPerson");
            ReportPickupTypeComboBox.IsEnabled = !Locked("TakenType");
            ReportPreventMarkTextBox.IsReadOnly = Locked("PreventMark");
        }
    }

    private void SelectReportServiceBtn_Click(object sender, RoutedEventArgs e)
    {
        var items = _customerNames.Select(kv => new SelectionItem(kv.Key.ToString(), kv.Value)).ToList();
        var preId = ReportServiceCompanyTextBox.Tag?.ToString();
        var win = new SelectionWindow("选择服务单位", items, preId) { Owner = this };
        if (win.ShowDialog() == true && win.SelectedItem != null
            && int.TryParse(win.SelectedItem.Id, out var custId))
        {
            ReportServiceCompanyTextBox.Text = win.SelectedItem.Name;
            ReportServiceCompanyTextBox.Tag = custId;
        }
    }

    private void SelectReportSignBtn_Click(object sender, RoutedEventArgs e)
    {
        var items = _users.Select(u => new SelectionItem(u.UserId.ToString(), u.Name)).ToList();
        var pre = (ReportSignTextBox.Tag as string ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries);
        var win = new SelectionWindow("选择签字人", items, multiSelect: true, pre) { Owner = this };
        if (win.ShowDialog() == true)
        {
            ReportSignTextBox.Tag = string.Join(",", win.SelectedItems.Select(i => i.Id));
            ReportSignTextBox.Text = string.Join(", ", win.SelectedItems.Select(i => i.Name));
        }
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanModify) return;
        if (!TrySaveReport()) return;
        LoadFlow();
        MessageBox.Show("保存成功。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private bool TrySaveReport()
    {
        var text = ReportNumTextBox.Text?.Trim() ?? "";
        int? reportNum = null;
        if (text.Length > 0)
        {
            if (!int.TryParse(text, out var parsed) || parsed < 0)
            {
                MessageBox.Show("报告份数必须是非负整数。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            reportNum = parsed;
        }

        var tracked = _db.ProjReportInfos.Find(_reportId);
        if (tracked == null) return false;
        ReportInfoService.Save(_db, tracked, new ReportInfoInput
        {
            ServiceCompanyId = ReportServiceCompanyTextBox.Tag as int?,
            SunReportNumber = ReportSubNumberTextBox.Text,
            SunServiceTypeId = ReportSubServiceComboBox.EditValue as int?,
            ReportNum = reportNum,
            ReportType = ReportTypeComboBox.EditValue as short?,
            AccountantLeader = ReportSignTextBox.Tag as string,
            PreventMark = ReportPreventMarkTextBox.Text,
            TakenPerson = ReportTakenPersonTextBox.Text,
            TakenType = ReportPickupTypeComboBox.EditValue as short?,
            ReportTime = ReportTimePicker.EditValue as DateTime?,
            BeginTime = ReportBeginTimePicker.EditValue as DateTime?,
            EndTime = ReportEndTimePicker.EditValue as DateTime?
        });

        HasSavedChanges = true;
        _report = _db.ProjReportInfos.AsNoTracking().First(r => r.ReportId == _reportId);
        Title = $"项目报告 - {_report.ReportName}";
        ReportNameTextBox.Text = _report.ReportName ?? "";
        return true;
    }

    private void LoadFlow()
    {
        var state = ReportFlowService.Load(_db, _report);
        FlowProgressItems.ItemsSource = state.Progress;
        FlowHistoryGrid.ItemsSource = state.HistoryItems;

        if (!state.HasRecords)
        {
            // 无 GUID = 老系统遗留、从未分配流程实例；有 GUID 无记录 = 已建流程实例但未启动。
            FlowStateText.Text = state.HasGuid ? "流程未启动" : "历史数据，无流程信息";
            StartFlowButton.Visibility = CanModify ? Visibility.Visible : Visibility.Collapsed;
            StartFlowButton.IsEnabled = CanModify;
            GotoFlowButton.Visibility = Visibility.Collapsed;
            return;
        }

        FlowStateText.Text = state.HasCurrent
            ? $"当前节点：{state.CurrentNodeName}    待处理人：{ResolveTodoNames(state.CurrentToDoUser)}"
            : "流程已结束";
        StartFlowButton.Visibility = Visibility.Collapsed;
        GotoFlowButton.Visibility =
            state.HasCurrent && ReportFlowService.IsCurrentHandler(state, Session.CurrentUser?.UserId)
                ? Visibility.Visible : Visibility.Collapsed;
        GotoFlowButton.IsEnabled = GotoFlowButton.Visibility == Visibility.Visible;
    }

    private string ResolveTodoNames(string csv)
    {
        if (string.IsNullOrWhiteSpace(csv)) return "";
        var users = _users.ToDictionary(u => u.UserId, u => u.Name);
        return string.Join(",", csv.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => int.TryParse(x.Trim(), out var id) && users.TryGetValue(id, out var n)
                ? n : x.Trim()));
    }

    private void StartFlowButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanModify) return;

        // 先确认状态重置，再保存/补 GUID；用户选“否”时不能留下任何写库副作用。
        if (_report.Status != null && _report.Status != ReportInfoService.NotStartStatus)
        {
            var result = MessageBox.Show(
                "该报告已有状态但无流程记录，启动流程会把状态重置为“进行”。是否继续？",
                "确认启动", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;
        }

        if (!TrySaveReport()) return;
        var guid = ReportFlowService.EnsureGuid(_db, _report);

        var win = new FlowWindow(ReportFlowService.ModuleId, isStart: true, guid,
            _project.ServiceTypeId)
        {
            Owner = this
        };
        win.ShowDialog();
        if (win.IsSuccessStart)
        {
            HasSavedChanges = true;
            ReloadAll();
        }
    }

    private void GotoFlowButton_Click(object sender, RoutedEventArgs e)
    {
        // 流转权限由节点的 ToDoUser（角色授权）决定；报告字段能否保存另由 CanModify 决定。
        if (CanModify && !TrySaveReport()) return;
        var state = ReportFlowService.Load(_db, _report);
        if (!ReportFlowService.IsCurrentHandler(state, Session.CurrentUser?.UserId))
        {
            MessageBox.Show("当前用户不是该流程的待处理人。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var win = new FlowWindow(ReportFlowService.ModuleId, isStart: false,
            _report.TransationGuid, _project.ServiceTypeId)
        {
            Owner = this
        };
        win.ShowDialog();
        if (win.IsSuccessGoto || win.IsSuccessBack)
        {
            HasSavedChanges = true;
            ReloadAll();
        }
    }
}
```

- [ ] **Step 3: 构建**

```bash
dotnet build QQCPA/QQCPA.csproj --no-restore
```

预期：构建成功。

- [ ] **Step 4: 手工验证窗口**

启动 `QQCPA.exe`，以 `liujw/961217` 登录，进入 项目管理 → 项目报告，双击任一行：
- 窗口标题为 `项目报告 - <报告名称>`。
- 报告字段正确回显。
- 有流程记录时显示进度与历史；无记录时显示“历史数据，无流程信息”和“启动流程”。

---

## Task 7: 修复 ProjectWindow 报告 Tab 选中回显并对齐老系统

**Files:**
- Modify: `QQCPA/Views/ProjectManagement/ProjectWindow.xaml:408-437`
- Modify: `QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs:1748-1870, 1872-1956, 2061-2212`
- Test: `QQCPA.UITests/ProjectWindowReportSelectionTests.cs`

**Interfaces:**
- Consumes: `ReportInfoService`, `ReportNameService`
- Produces: 选中行回显、CRUD 行为与老系统一致。

- [ ] **Step 1: 写失败测试**

`QQCPA.UITests/ProjectWindowReportSelectionTests.cs`：

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DevExpress.Xpf.Core;
using DevExpress.Xpf.Editors;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ProjectWindowReportSelectionTests
{
    [Fact(DisplayName = "TC-PWREPORT-03 聚焦报告行后底部表单回显该行")]
    public void FocusedReportRow_BindsForm()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0;
        var reportIds = new List<int>();
        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_报告回显_" + Guid.NewGuid().ToString("N")[..8],
                    InstitutionId = 1,
                    ReferenceId = 1,
                    Annual = "2026",
                    ServiceTypeId = 5,
                    CreateTime = DateTime.Now,
                    Status = 90
                };
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                // 两条报告：LoadReports 会先绑定第一条，随后把焦点移到第二条，
                // 这样断言第二条即可证明 FocusedRowChanged 真的触发了。
                foreach (var (sub, num, mark) in new[]
                         {
                             ("UITEST-SUB-03A", 7, "UITEST-FM-03A"),
                             ("UITEST-SUB-03B", 9, "UITEST-FM-03B")
                         })
                {
                    var report = new ProjReportInfo
                    {
                        ProjectId = projectId,
                        SunReportNumber = sub,
                        ReportNum = num,
                        PreventMark = mark,
                        CreateTime = DateTime.Now
                    };
                    db.ProjReportInfos.Add(report);
                    db.SaveChanges();
                    reportIds.Add(report.ReportId);
                }
            }

            var state = RunOnSta(() =>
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
                    var rows = (System.Collections.IList)grid.ItemsSource;
                    var index = rows.Cast<ReportRow>().ToList()
                        .FindIndex(r => r.ReportId == reportIds[1]);
                    Assert.True(index >= 0, "第二条报告行未加载");

                    var view = (TableView)window.FindName("ReportGridView");
                    view.FocusedRowHandle = index;
                    window.UpdateLayout();

                    return (
                        SubNumber: ((TextEdit)window.FindName("ReportSubNumberTextBox")).Text,
                        ReportNum: ((TextEdit)window.FindName("ReportNumTextBox")).Text,
                        PreventMark: ((TextEdit)window.FindName("ReportPreventMarkTextBox")).Text);
                }
                finally
                {
                    window.Close();
                }
            });

            Assert.Equal("UITEST-SUB-03B", state.SubNumber);
            Assert.Equal("9", state.ReportNum);
            Assert.Equal("UITEST-FM-03B", state.PreventMark);
        }
        finally
        {
            using var db = new SageLightDbContext();
            foreach (var id in reportIds)
            {
                var r = db.ProjReportInfos.Find(id);
                if (r != null) db.ProjReportInfos.Remove(r);
            }
            var p = db.ProjBaseInfos.Find(projectId);
            if (p != null) db.ProjBaseInfos.Remove(p);
            db.SaveChanges();
        }
    }

    private static T RunOnSta<T>(Func<T> action)
    {
        Exception? error = null;
        T result = default!;
        using var done = new System.Threading.ManualResetEventSlim(false);
        var thread = new System.Threading.Thread(() =>
        {
            try
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                System.Threading.SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(dispatcher));
                result = action();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.Start();
        Assert.True(done.Wait(TimeSpan.FromSeconds(180)), "STA 测试超时");
        if (error != null) throw error;
        return result;
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectWindowReportSelectionTests" --no-restore
```

预期：失败，`ReportSubNumberTextBox.Text` 为空，因为 SelectionChanged 不触发。

- [ ] **Step 3: 修 XAML 事件**

`ProjectWindow.xaml`：
- 删除 `ReportGrid` 上的 `SelectionChanged="ReportGrid_SelectionChanged"`。
- 在 `ReportGridView` 上加 `FocusedRowChanged="ReportGrid_FocusedRowChanged"`。

修改后：

```xml
                    <dxg:GridControl Grid.Row="1" x:Name="ReportGrid" Margin="0,5"
                                     MouseDoubleClick="ReportGrid_MouseDoubleClick">
                        ...
                        <dxg:GridControl.View>
                            <dxg:TableView x:Name="ReportGridView"
                                           AutoWidth="False"
                                           ShowGroupPanel="False"
                                           AllowEditing="False"
                                           NavigationStyle="Row"
                                           FocusedRowChanged="ReportGrid_FocusedRowChanged"/>
                        </dxg:GridControl.View>
                    </dxg:GridControl>
```

- [ ] **Step 4: 替换选中处理**

`ProjectWindow.xaml.cs` 把 `ReportGrid_SelectionChanged` 替换为：

```csharp
    private void ReportGrid_FocusedRowChanged(object sender, DevExpress.Xpf.Grid.FocusedRowChangedEventArgs e)
    {
        _selectedReport = ReportGrid.GetFocusedRow() as ReportRow;
        if (_selectedReport != null)
            BindReportEditForm(_selectedReport);
        else
            ClearReportEditForm();
        SetReportFormEnabled(_isEditing || _isEditingReport);
    }
```

- [ ] **Step 5: LoadReports 保持选中**

在 `LoadReports` 开头记录：

```csharp
        var keepReportId = _selectedReport?.ReportId;
```

在 `ReportGrid.ItemsSource = _reports;` 之后追加：

```csharp
        var keep = keepReportId.HasValue
            ? _reports.FirstOrDefault(r => r.ReportId == keepReportId.Value)
            : null;
        keep ??= _reports.FirstOrDefault();
        if (keep != null)
        {
            _selectedReport = keep;
            BindReportEditForm(keep);
            ReportGridView.FocusedRowHandle = _reports.IndexOf(keep);
        }
        else
        {
            _selectedReport = null;
            ClearReportEditForm();
        }
```

- [ ] **Step 6: Add/Save/Delete 走共享服务并补默认值**

`AddReportBtn_Click` 中原本的 `new ProjReportInfo { ... } + Add + SaveChanges` 替换为：

```csharp
            var newReport = ReportInfoService.Create(_db, _project.ProjectId, Session.CurrentUser?.UserId);
            _newlyCreatedReportId = newReport.ReportId;
            LoadReports();
```

`SaveCurrentReportAsync` 中从 `var report = _db.ProjReportInfos.Find(...)` 到 `_db.SaveChanges();` 的字段赋值段替换为：

```csharp
            var report = _db.ProjReportInfos.Find(_selectedReport.ReportId);
            if (report == null) return false;
            ReportInfoService.Save(_db, report, new ReportInfoInput
            {
                ServiceCompanyId = ReportServiceCompanyTextBox.Tag as int?,
                SunReportNumber = ReportSubNumberTextBox.Text,
                SunServiceTypeId = ReportSubServiceComboBox.EditValue as int?,
                ReportNum = reportNum,
                ReportType = ReportTypeComboBox.EditValue as short?,
                AccountantLeader = ReportSignTextBox.Tag as string,
                PreventMark = ReportPreventMarkTextBox.Text,
                TakenPerson = ReportTakenPersonTextBox.Text,
                TakenType = ReportPickupTypeComboBox.EditValue as short?,
                ReportTime = ReportTimePicker.EditValue as DateTime?,
                BeginTime = ReportBeginTimePicker.EditValue as DateTime?,
                EndTime = ReportEndTimePicker.EditValue as DateTime?
            });
```

`DeleteReportBtn_Click` 中：

```csharp
        if (ReportInfoService.HasSignRecords(_db, row.ReportId))
        {
            MessageBox.Show("报告中有修改记录，不能被删除。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
```

删除时：

```csharp
            if (ReportInfoService.Delete(_db, row.ReportId))
            {
                _reports.Remove(row);
                _newlyCreatedReportId = null;
                LoadReports();
                SetReportFormEnabled(_isEditing || _isEditingReport);
            }
```

- [ ] **Step 7: 取消时回滚未保存的新报告**

`BtnCancel_Click` 的报告编辑分支改为：

```csharp
        if (_isEditingReport && !_isEditing)
        {
            if (_newlyCreatedReportId.HasValue)
            {
                ReportInfoService.Delete(_db, _newlyCreatedReportId.Value);
                _newlyCreatedReportId = null;
            }
            _isEditingReport = false;
            LoadReports();
            SetReportFormEnabled(false);
            SetToolbarState();
            return;
        }
```

- [ ] **Step 8: 运行测试**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectWindowReportSelectionTests" --no-restore
```

预期：通过。

---

## Task 8: 项目保存联动 + 端到端验证

**Files:**
- Modify: `QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs:1177-1240`（`SaveProject`）
- Test: 手工 + 现有测试回归

**Interfaces:**
- Consumes: `ReportNameService.RefreshForProject`

- [ ] **Step 1: 项目保存后重算报告名称**

在 `SaveProject` 的 `ProjectContractService.EnsureContractForProject(target, _db, userId); _db.SaveChanges();` 之后、`tx.Commit();` 之前加入：

```csharp
            ReportNameService.RefreshForProject(_db, target.ProjectId);
            _db.SaveChanges();
```

- [ ] **Step 2: 跑相关测试**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ReportNameServiceTests|FullyQualifiedName~ReportInfoServiceTests|FullyQualifiedName~ReportFlowServiceTests|FullyQualifiedName~ProjectReportListQueryTests|FullyQualifiedName~ProjectWindowReportSelectionTests|FullyQualifiedName~ProjectWindowReportPermissionTests|FullyQualifiedName~FlowProgressBuilderTests" --no-restore
```

预期：全部通过。

- [ ] **Step 3: 启动应用做端到端界面验证**

```bash
# 先确认没有 QQCPA.exe 在运行
powershell -NoProfile -Command "Get-Process QQCPA -ErrorAction SilentlyContinue | Stop-Process -Force"
# 启动应用（路径按本机 bin 实际位置）
powershell -NoProfile -Command "Start-Process 'C:\Work\Project\QQCPA\QQCPA\bin\Debug\net9.0-windows\QQCPA.exe'"
```

以 `liujw/961217` 登录，逐项验证：

1. 左侧 项目管理 → 项目报告：菜单存在，列表 11 列有数据。
2. 点击任一“报告名称”：窗口打开，标题含报告名称，字段回显。
3. 找一条历史无流程报告：窗口显示“历史数据，无流程信息”，点“启动流程”后进度显示“报告发起”，报告状态变为 92。
4. 当前用户为 211 时，“流转”可用；流转到“报告审核”后状态变为 93。
5. 回到 项目信息 → 打开项目 → 报告信息 Tab：
   - 点击报告行，底部表单回显。
   - 点顶部“修改”，字段可编辑；改子编号/份数，点“保存报告”，DB 值更新，报告名称重算。
   - 点“添加报告”，再点顶部“取消”，刷新后不残留空报告。
   - 点报告 Tab 内的“删除报告”删除一条无修改记录的报告成功；有修改记录的报告被拒绝。
6. 截图留档：菜单/列表、报告窗口（有流程/无流程）、报告 Tab 回显。

- [ ] **Step 4: 清理验证数据**

界面验证若创建了临时项目/报告，按 `UITEST_` 前缀清理：

```sql
DELETE o FROM dbo.Flow_Opinion o
JOIN dbo.Flow_DealTransation t ON t.TransationID = o.TransationID
WHERE t.TransationGUID IN
      (SELECT TransationGUID FROM dbo.Proj_ReportInfo WHERE SunReportNumber LIKE 'UITEST-%');

DELETE t FROM dbo.Flow_DealTransation t
WHERE t.TransationGUID IN
      (SELECT TransationGUID FROM dbo.Proj_ReportInfo WHERE SunReportNumber LIKE 'UITEST-%');

DELETE s FROM dbo.Proj_SignReport s
JOIN dbo.Proj_ReportInfo r ON r.ReportID = s.ReportID
WHERE r.SunReportNumber LIKE 'UITEST-%';

DELETE FROM dbo.Proj_ReportInfo WHERE SunReportNumber LIKE 'UITEST-%';
DELETE FROM dbo.Proj_BaseInfo WHERE Name LIKE 'UITEST_%';
```

（先删意见/流程记录/修改记录，再删报告/项目。）

---

## Self-Review

- **Spec coverage**：菜单/列表/窗口/流程/名称/报告 Tab 修复/老系统对齐均有对应任务。
- **Placeholder scan**：无 TBD/TODO；所有代码步骤含实际代码。
- **Type consistency**：
  - `ReportInfoService.NotStartStatus` 在 Task 3 定义，Task 6 使用。
  - `ReportFlowService.ModuleId` 在 Task 5 定义，Task 6 使用。
  - `ProjectReportListPage.BaseSql` 在 Task 4 定义，Task 4 测试使用。
  - `ReportInfoInput` 属性在 Task 3 定义，Task 6/7 使用。
