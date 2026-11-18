# 用户日志（操作审计）实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在“系统管理”下提供“用户日志”页面，记录登录/退出与各页面数据的增删改摘要，排除群聊和文件管理，支持按用户和内容检索。

**Architecture:** 在 `SageLightDbContext.SaveChanges` 保存层统一抓取 Added/Modified/Deleted，按“模块 + 实体 + 操作”聚合写入 `Sys_UserLog`；登录/退出与少量绕过 EF 的写库点显式补日志；复用现有 `LogPage` 并新增 `008014` 菜单模块，默认仅 admin 可见。

**Tech Stack:** .NET 9 / WPF / EF Core 9 / SQL Server / DevExpress 26.1.4 / xUnit。

**Spec:** `docs/superpowers/specs/2026-11-17-user-audit-log-design.md`

## Global Constraints

- 目标框架 `net9.0-windows`，EF Core 9，DevExpress 必须保持 `26.1.4`（不要升级或改浮动版本）。
- 数据库为 DB-first，表结构变更只放 `database/*.sql`；脚本必须 UTF-8 with BOM、`SET NOCOUNT ON` / `SET XACT_ABORT ON`、事务、可重复执行。
- 日志字段上限：`WorkContent` + 新增 `ModuleName`；`WorkType`/`ModuleName` 各 50 字符，`WorkContent` 500 字符；超长必须截断。
- 日志只记增删改与登录/退出；不记查询/打开页面；不记登录失败。
- 排除：群聊（`ProjChatMessage`、`ProjGroupMember`、`ProjUploadTask`）、文件（`FileManagement`、`PersFileDictionary`、`SysFileDictionary` 的 `Folder` 行）、消息/已读、导入批次明细、系统/临时表；完整清单见 Spec §3。
- 权限沿用现有“模块→角色→用户”机制；不做用户级直接授权；`008014` 默认不插 `Sys_RoleModule`，仅 admin 直接可见。
- 日志写入的普通异常不得让业务保存失败；审计完整性与业务数据同事务（Spec §4 的事务取舍）。
- 所有新增用户可见文案用中文；日志内容示例必须与 Spec §2 一致。
- 测试使用 `TestConfigBootstrap.Ensure()`；测试引导默认关闭审计写入，日志专项用例在 `try/finally` 中临时开启。

## Review Focus

1. **事务回滚**：显式事务中保存后回滚，业务数据与审计日志必须一起消失（不能留下“改过”的假日志）——Task 3。
2. **日志写入失败隔离**：日志插入抛异常时，业务 `SaveChanges` 不得抛异常，日志实体必须 `Detached` 以免污染上下文——Task 3。
3. **排除与递归**：保存群聊/文件/`Sys_UserLog` 自身不得产生日志，也不得无限递归——Task 2、Task 3。
4. **权限绕过**：非 admin 且无 `008014` 权限时，菜单、系统管理概览卡片、直接构造的 `LogPage` 都不能读取日志——Task 5。
5. **无登录上下文**：`Session.CurrentUser == null` 时保存业务数据不得抛异常，也不得写日志——Task 3。

---

### Task 0: 建立功能分支

**Files:** 无代码改动。

- [ ] **Step 1: 确认工作区干净**

Run: `git status --short`
Expected: 无输出（当前分支 `feat/customer-window-project-tab` 工作区干净）。

- [ ] **Step 2: 创建并切换功能分支**

Run: `git switch -c feat/user-audit-log`
Expected: `Switched to a new branch 'feat/user-audit-log'`。

- [ ] **Step 3: 确认基线可构建**

Run: `dotnet build QQCPA.sln -c Debug`
Expected: `Build succeeded`。若失败，先按项目记忆检查 `QQCPA.exe` / `QQCPA.FileServer.exe` 是否在运行并关闭。

---

### Task 1: 表结构、模型与菜单数据

**Files:**
- Create: `database/user-audit-log.sql`
- Modify: `QQCPA/Models/SysUserLog.cs`
- Test: `QQCPA.UITests/UserAuditLogTests.cs`

**Interfaces:**
- Produces: `SysUserLog.ModuleName`（`string`，50 字符）、`SysUserLog.WorkContent`（`string`，500 字符）；`Sys_Module` 行 `008014`。

- [ ] **Step 1: 写失败的表结构测试**

在 `QQCPA.UITests/UserAuditLogTests.cs` 新建测试类：

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class UserAuditLogTests : IDisposable
{
    private const string Prefix = "UITEST_AUDIT_";
    private readonly ITestOutputHelper _out;

    public UserAuditLogTests(ITestOutputHelper output)
    {
        _out = output;
        TestConfigBootstrap.Ensure();
    }

    [Fact(DisplayName = "TC-AUDIT-SCHEMA-01 用户日志表结构与菜单数据")]
    public void TC_AUDIT_SCHEMA_01()
    {
        using var db = new SageLightDbContext();

        var moduleColumn = db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS Value FROM INFORMATION_SCHEMA.COLUMNS " +
            "WHERE TABLE_NAME = 'Sys_UserLog' AND COLUMN_NAME = 'ModuleName'").Single();
        Assert.Equal(1, moduleColumn);

        var contentLength = db.Database.SqlQueryRaw<int>(
            "SELECT CHARACTER_MAXIMUM_LENGTH AS Value FROM INFORMATION_SCHEMA.COLUMNS " +
            "WHERE TABLE_NAME = 'Sys_UserLog' AND COLUMN_NAME = 'WorkContent'").Single();
        Assert.Equal(500, contentLength);

        var menu = db.SysModules.AsNoTracking().FirstOrDefault(m => m.ModuleId == "008014");
        Assert.NotNull(menu);
        Assert.Equal("用户日志", menu!.ModuleName);
        Assert.Equal("008", menu.ParentModuleId);
        Assert.Equal("SystemManagement/LogPage.xaml", menu.NavigateUri);
        Assert.True(menu.IsListMenu);
        Assert.Equal((short?)1014, menu.Sort);
        Assert.False(db.SysRoleModules.AsNoTracking().Any(rm => rm.ModuleId == "008014"),
            "008014 默认不授权给任何角色，仅 admin 可见");
    }

    public void Dispose()
    {
        using var db = new SageLightDbContext();
        db.SysUserLogs.RemoveRange(db.SysUserLogs.Where(l => l.WorkContent != null && l.WorkContent.Contains(Prefix)));
        db.SaveChanges();
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~UserAuditLogTests.TC_AUDIT_SCHEMA_01" -c Debug`
Expected: FAIL（`ModuleName` 列计数为 0 或 `menu` 为 null）。

- [ ] **Step 3: 创建数据库脚本**

创建 `database/user-audit-log.sql`（首字节必须是 UTF-8 BOM）：

```sql
﻿SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

IF COL_LENGTH('dbo.Sys_UserLog', 'ModuleName') IS NULL
    ALTER TABLE dbo.Sys_UserLog ADD ModuleName NVARCHAR(50) NULL;

IF EXISTS (SELECT 1 FROM sys.columns
           WHERE object_id = OBJECT_ID('dbo.Sys_UserLog')
             AND name = 'WorkContent'
             AND max_length < 1000)
    ALTER TABLE dbo.Sys_UserLog ALTER COLUMN WorkContent NVARCHAR(500) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE object_id = OBJECT_ID('dbo.Sys_UserLog')
                 AND name = 'IX_Sys_UserLog_CreateTime')
    CREATE NONCLUSTERED INDEX IX_Sys_UserLog_CreateTime
        ON dbo.Sys_UserLog(CreateTime DESC)
        INCLUDE (UserID, WorkType, ModuleName);

IF NOT EXISTS (SELECT 1 FROM dbo.Sys_Module WHERE ModuleID = '008014')
    INSERT INTO dbo.Sys_Module
        (ModuleID, ModuleName, ParentModuleID, NavigateUri, isListMenu, isPublic,
         Sort, IconUri, FilePath, isRemoteOpen, CreateTime, CreateUserID)
    VALUES
        ('008014', N'用户日志', '008', 'SystemManagement/LogPage.xaml',
         1, 0, 1014, N'Documents.png', NULL, 0, GETDATE(), 211);

UPDATE dbo.Sys_UserLog SET WorkType = N'登录' WHERE WorkType = 'Login';
UPDATE dbo.Sys_UserLog SET WorkType = N'退出' WHERE WorkType = 'Logout';
UPDATE dbo.Sys_UserLog
   SET ModuleName = N'系统登录'
 WHERE ModuleName IS NULL AND WorkType IN (N'登录', N'退出');

COMMIT TRANSACTION;
```

- [ ] **Step 4: 确认脚本带 BOM**

Run: `head -c 3 database/user-audit-log.sql | od -An -tx1`
Expected: `ef bb bf`。若不是，执行：

```bash
powershell -NoProfile -Command "$p='database/user-audit-log.sql'; $c=[IO.File]::ReadAllText($p); [IO.File]::WriteAllText($p,$c,[Text.UTF8Encoding]::new($true))"
```

- [ ] **Step 5: 更新 EF 模型**

在 `QQCPA/Models/SysUserLog.cs` 的 `WorkType` 后新增：

```csharp
[StringLength(50)]
public string ModuleName { get; set; }
```

把 `WorkContent` 的 `[StringLength(100)]` 改为 `[StringLength(500)]`。

- [ ] **Step 6: 执行脚本**

Run: `sqlcmd -S localhost -U sa -P '1qaz!QAZ' -d sagelightdb -C -b -i database/user-audit-log.sql`
Expected: 无错误，退出码 0。

- [ ] **Step 7: 运行测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~UserAuditLogTests.TC_AUDIT_SCHEMA_01" -c Debug`
Expected: PASS。

- [ ] **Step 8: 提交**

```bash
git add database/user-audit-log.sql QQCPA/Models/SysUserLog.cs QQCPA.UITests/UserAuditLogTests.cs docs/superpowers/specs/2026-11-17-user-audit-log-design.md docs/superpowers/plans/2026-11-17-user-audit-log.md
git commit -m "feat(audit): add user log schema and menu module"
```

---

### Task 2: 审计核心构建器（目录、摘要、排除、脱敏、聚合）

**Files:**
- Create: `QQCPA/Services/UserAuditLogService.cs`
- Test: `QQCPA.UITests/UserAuditLogTests.cs`

**Interfaces:**
- Produces:
  - `public static class UserAuditLogService`
  - `public static bool Enabled { get; set; }`
  - `public static IDisposable Suppress()`
  - `public static List<SysUserLog> BuildLogs(SageLightDbContext db)`

**行为要求：**
- `BuildLogs` 只构建、不保存；`Enabled == false`、抑制深度 > 0、`Session.CurrentUser == null` 时返回空列表。
- 实体目录、排除名单、展示字段、字段中文名、敏感字段、截断规则严格按 Spec §2–§3。
- 聚合键为 `(ModuleName, EntityName, WorkType)`；单条格式 `新增 客户：名称=张三`；多条格式 `新增 实收款项 2 条：…`。
- 修改只列最多 3 个实际变化字段；跳过 `CreateTime/CreateUserId/ModifyTime/ModifyUserId/UpdateTime/UpdateUserId/IsOnline/UserGuid/TransationGuid`，以及 `byte[]` 等二进制属性（如 `UserAvatar`）。
- 敏感字段（`EncryptPassword`，或名称含 `Password/Pwd/Token/Secret`）只输出“密码已修改”，绝不输出值。

- [ ] **Step 1: 写失败的核心构建器测试**

在 `UserAuditLogTests.cs` 中追加以下测试（每条用 `try/finally` 还原 `Enabled`，测试数据用 `Prefix`）。

先把测试类改成“每个用例默认关闭审计、用例内按需打开、`Dispose` 恢复并清理”：

```csharp
private readonly bool _originalEnabled;

public UserAuditLogTests(ITestOutputHelper output)
{
    _out = output;
    TestConfigBootstrap.Ensure();
    _originalEnabled = UserAuditLogService.Enabled;
    UserAuditLogService.Enabled = false; // 用例内再 LoginForAudit() 打开
}

private SysUser LoginForAudit()
{
    var user = BackendSession.LoginAsTestUser();
    Session.CurrentUser = user;
    UserAuditLogService.Enabled = true;
    return user;
}

[Fact(DisplayName = "TC-AUDIT-BUILD-01 新增客户生成中文摘要")]
public void TC_AUDIT_BUILD_01()
{
    LoginForAudit();
    var name = Prefix + "客户" + Guid.NewGuid().ToString("N")[..4];
    using var db = new SageLightDbContext();
    db.CustOrganizations.Add(new CustOrganization { Name = name });

    var logs = UserAuditLogService.BuildLogs(db);

    Assert.Single(logs);
    Assert.Equal("客户信息", logs[0].ModuleName);
    Assert.Equal("新增", logs[0].WorkType);
    Assert.Contains("客户", logs[0].WorkContent);
    Assert.Contains(name, logs[0].WorkContent);
}

[Fact(DisplayName = "TC-AUDIT-BUILD-02 修改客户输出字段旧值→新值")]
public void TC_AUDIT_BUILD_02()
{
    LoginForAudit();
    var oldName = Prefix + "旧" + Guid.NewGuid().ToString("N")[..4];
    var newName = Prefix + "新" + Guid.NewGuid().ToString("N")[..4];
    using var db = new SageLightDbContext();
    var entity = new CustOrganization { Name = oldName };
    db.CustOrganizations.Add(entity);
    UserAuditLogService.Enabled = false;
    db.SaveChanges();
    UserAuditLogService.Enabled = true;

    var tracked = db.CustOrganizations.Find(entity.CustId)!;
    tracked.Name = newName;
    var logs = UserAuditLogService.BuildLogs(db);

    Assert.Single(logs);
    Assert.Equal("修改", logs[0].WorkType);
    Assert.Contains("名称", logs[0].WorkContent);
    Assert.Contains($"{oldName}→{newName}", logs[0].WorkContent);
}

[Fact(DisplayName = "TC-AUDIT-BUILD-03 删除客户生成删除摘要")]
public void TC_AUDIT_BUILD_03()
{
    LoginForAudit();
    var name = Prefix + "删" + Guid.NewGuid().ToString("N")[..4];
    using var db = new SageLightDbContext();
    var entity = new CustOrganization { Name = name };
    db.CustOrganizations.Add(entity);
    UserAuditLogService.Enabled = false;
    db.SaveChanges();
    UserAuditLogService.Enabled = true;

    var tracked = db.CustOrganizations.Find(entity.CustId)!;
    db.CustOrganizations.Remove(tracked);
    var logs = UserAuditLogService.BuildLogs(db);

    Assert.Single(logs);
    Assert.Equal("删除", logs[0].WorkType);
    Assert.Contains(name, logs[0].WorkContent);
}

[Fact(DisplayName = "TC-AUDIT-BUILD-04 群聊与文件记录被排除")]
public void TC_AUDIT_BUILD_04()
{
    LoginForAudit();
    using var db = new SageLightDbContext();
    db.FileManagements.Add(new FileManagement
    {
        Name = Prefix + "文件", CreateTime = DateTime.Now, CreateUserId = 1
    });
    db.ProjChatMessages.Add(new ProjChatMessage { MessageContent = Prefix + "消息" });

    var logs = UserAuditLogService.BuildLogs(db);

    Assert.Empty(logs);
}

[Fact(DisplayName = "TC-AUDIT-BUILD-05 文件字典只记业务服务类型")]
public void TC_AUDIT_BUILD_05()
{
    LoginForAudit();
    using var db = new SageLightDbContext();
    db.SysFileDictionaries.AddRange(
        new SysFileDictionary { Name = Prefix + "服务", FileType = "ServiceSystem", ParentId = 0 },
        new SysFileDictionary { Name = Prefix + "目录", FileType = "Folder", ParentId = 0 });

    var logs = UserAuditLogService.BuildLogs(db);

    Assert.Single(logs);
    Assert.Equal("服务类型管理", logs[0].ModuleName);
    Assert.Contains("服务", logs[0].WorkContent);
}

[Fact(DisplayName = "TC-AUDIT-BUILD-06 密码只记已修改不记值")]
public void TC_AUDIT_BUILD_06()
{
    LoginForAudit();
    var login = Prefix + "u" + Guid.NewGuid().ToString("N")[..6];
    using var db = new SageLightDbContext();
    var user = new SysUser
    {
        LoginName = login, Name = Prefix + "用户", EncryptPassword = "old", Status = 1,
        UserGuid = Guid.NewGuid().ToString()
    };
    db.SysUsers.Add(user);
    UserAuditLogService.Enabled = false;
    db.SaveChanges();
    UserAuditLogService.Enabled = true;

    var tracked = db.SysUsers.Find(user.UserId)!;
    tracked.EncryptPassword = "new-secret-value";
    var logs = UserAuditLogService.BuildLogs(db);

    Assert.Single(logs);
    Assert.Contains("密码已修改", logs[0].WorkContent);
    Assert.DoesNotContain("new-secret-value", logs[0].WorkContent);
}

[Fact(DisplayName = "TC-AUDIT-BUILD-07 同类多条合并为一条")]
public void TC_AUDIT_BUILD_07()
{
    LoginForAudit();
    using var db = new SageLightDbContext();
    db.CustOrganizations.AddRange(
        new CustOrganization { Name = Prefix + "甲" + Guid.NewGuid().ToString("N")[..4] },
        new CustOrganization { Name = Prefix + "乙" + Guid.NewGuid().ToString("N")[..4] });

    var logs = UserAuditLogService.BuildLogs(db);

    Assert.Single(logs);
    Assert.Contains("2 条", logs[0].WorkContent);
}

public void Dispose()
{
    UserAuditLogService.Enabled = false;
    using var db = new SageLightDbContext();
    db.SysUserLogs.RemoveRange(db.SysUserLogs.Where(l => l.WorkContent != null && l.WorkContent.Contains(Prefix)));
    using (UserAuditLogService.Suppress())
    {
        db.CustOrganizations.RemoveRange(db.CustOrganizations.Where(c => c.Name.StartsWith(Prefix)));
        db.SysUsers.RemoveRange(db.SysUsers.Where(u => u.LoginName.StartsWith(Prefix)));
        db.FileManagements.RemoveRange(db.FileManagements.Where(f => f.Name.StartsWith(Prefix)));
        db.ProjChatMessages.RemoveRange(db.ProjChatMessages.Where(m => m.MessageContent.StartsWith(Prefix)));
        db.SysFileDictionaries.RemoveRange(db.SysFileDictionaries.Where(f => f.Name.StartsWith(Prefix)));
        db.SaveChanges();
    }
    UserAuditLogService.Enabled = _originalEnabled;
}
```

所有测试内的业务清理保存也要用 `using (UserAuditLogService.Suppress()) { ... }` 包住，避免清理动作本身产生审计日志。

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~UserAuditLogTests.TC_AUDIT_BUILD" -c Debug`
Expected: FAIL（`UserAuditLogService` 不存在）。

- [ ] **Step 3: 实现 `UserAuditLogService` 的构建部分**

在 `QQCPA/Services/UserAuditLogService.cs` 实现：

```csharp
public static class UserAuditLogService
{
    public static bool Enabled { get; set; } = true;

    private static readonly AsyncLocal<int> SuppressDepth = new();

    private sealed class SuppressScope : IDisposable
    {
        private bool _disposed;
        public SuppressScope() => SuppressDepth.Value++;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            SuppressDepth.Value--;
        }
    }

    public static IDisposable Suppress() => new SuppressScope();

    public static List<SysUserLog> BuildLogs(SageLightDbContext db) { /* 见下 */ }
}
```

Task 2 就把 `Suppress()` 实现完；Task 3 只增加 `WriteLogs`/`WriteExplicit` 与 `SageLightDbContext` 覆写。

要点：
- 用 `db.ChangeTracker.Entries()` 抓取 `EntityState.Added/Modified/Deleted`。
- 先查排除名单，再查 `EntityMeta` 目录（Spec §3 的表）；未命中回退 `("系统数据", type.Name)`。
- `SysFileDictionary` 的 `Include` 谓词只接受 `FileType == "ServiceSystem"`。
- `Modified` 且没有任何非系统字段变化 → 跳过。
- 展示字段候选顺序：`Name, ProjectName, ContractName, CustomerName, Title, LoginName, InvoiceNumber, Number, Code, AccountName, Description`；访问前先用 `entry.Metadata.FindProperty(name) != null` 判断实体上是否存在该属性；都没有则用主键。
- 字段中文名起始映射：`Name=名称, Title=标题, Status=状态, Amount=金额, Description=说明, Sort=排序, ParentId=上级ID, BeginTime=开始时间, EndTime=结束时间, CompleteTime=完成时间, LoginName=登录名, Phone=电话, CellPhone=手机, Email=邮箱, Remark=备注, IsPerformance=绩效, IsHaveSun=有子节点`。
- 值格式：`DateTime → yyyy-MM-dd HH:mm`，`bool → 是/否`，`null → (空)`，单值截断 30 字符。
- 整条内容截断 500 字符。

同时修改 `QQCPA.UITests/TestConfigBootstrap.Ensure()`：在注入连接串后加 `QQCPA.Services.UserAuditLogService.Enabled = false;`，让全量测试默认不写审计日志；日志专项用例自行在 `try/finally` 中打开并还原。

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~UserAuditLogTests.TC_AUDIT_BUILD" -c Debug`
Expected: 7 个用例全部 PASS。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/UserAuditLogService.cs QQCPA.UITests/UserAuditLogTests.cs
git commit -m "feat(audit): build readable audit summaries from EF change tracker"
```

---

### Task 3: SaveChanges 拦截、总开关、抑制作用域与显式写入

**Files:**
- Modify: `QQCPA/Data/SageLightDbContext.cs`（在 `OnConfiguring` 之前，约第 179 行插入）
- Modify: `QQCPA/Services/UserAuditLogService.cs`
- Test: `QQCPA.UITests/UserAuditLogTests.cs`

**Interfaces:**
- Produces:
  - `public static void WriteLogs(SageLightDbContext db, IReadOnlyList<SysUserLog> logs, Func<int> save)`
  - `public static void WriteExplicit(string moduleName, string operation, string entityName, string content)`
  - `SageLightDbContext` 覆写 `SaveChanges(bool)`、`SaveChanges()`、`SaveChangesAsync(bool, CancellationToken)`、`SaveChangesAsync(CancellationToken)`。

- [ ] **Step 1: 写失败的拦截测试**

在 `UserAuditLogTests.cs` 追加：

```csharp
[Fact(DisplayName = "TC-AUDIT-SAVE-01 SaveChanges 写入审计行")]
public void TC_AUDIT_SAVE_01()
{
    var user = LoginForAudit();
    var name = Prefix + "保存" + Guid.NewGuid().ToString("N")[..4];
    try
    {
        using var db = new SageLightDbContext();
        db.CustOrganizations.Add(new CustOrganization { Name = name });
        db.SaveChanges();
        using var verify = new SageLightDbContext();
        var log = verify.SysUserLogs.AsNoTracking()
            .Where(l => l.WorkContent != null && l.WorkContent.Contains(name))
            .OrderByDescending(l => l.UserLogId).FirstOrDefault();
        Assert.NotNull(log);
        Assert.Equal("客户信息", log!.ModuleName);
        Assert.Equal(user.UserId, log.UserId);
    }
    finally
    {
        using var cleanup = new SageLightDbContext();
        using (UserAuditLogService.Suppress())
        {
            cleanup.CustOrganizations.RemoveRange(cleanup.CustOrganizations.Where(c => c.Name.StartsWith(Prefix)));
            cleanup.SaveChanges();
        }
    }
}

[Fact(DisplayName = "TC-AUDIT-SAVE-02 事务回滚不留日志")]
public void TC_AUDIT_SAVE_02()
{
    LoginForAudit();
    var name = Prefix + "回滚" + Guid.NewGuid().ToString("N")[..4];
    using (var db = new SageLightDbContext())
    using (var tx = db.Database.BeginTransaction())
    {
        db.CustOrganizations.Add(new CustOrganization { Name = name });
        db.SaveChanges();
        tx.Rollback();
    }
    using var verify = new SageLightDbContext();
    Assert.False(verify.CustOrganizations.Any(c => c.Name == name));
    Assert.False(verify.SysUserLogs.Any(l => l.WorkContent != null && l.WorkContent.Contains(name)));
}

[Fact(DisplayName = "TC-AUDIT-SAVE-03 无登录用户不写日志且不抛异常")]
public void TC_AUDIT_SAVE_03()
{
    var saved = Session.CurrentUser;
    try
    {
        UserAuditLogService.Enabled = true; // 确保走的是“无用户”分支，而不是总开关关闭
        Session.CurrentUser = null;
        var name = Prefix + "匿名" + Guid.NewGuid().ToString("N")[..4];
        using var db = new SageLightDbContext();
        db.CustOrganizations.Add(new CustOrganization { Name = name });
        var ex = Record.Exception(() => db.SaveChanges());
        Assert.Null(ex);
        Assert.False(db.SysUserLogs.AsNoTracking()
            .Any(l => l.WorkContent != null && l.WorkContent.Contains(name)));
        using (UserAuditLogService.Suppress())
        {
            db.CustOrganizations.RemoveRange(db.CustOrganizations.Where(c => c.Name == name));
            db.SaveChanges();
        }
    }
    finally { Session.CurrentUser = saved; }
}

[Fact(DisplayName = "TC-AUDIT-SAVE-04 抑制作用域关闭自动日志")]
public void TC_AUDIT_SAVE_04()
{
    LoginForAudit();
    var a = Prefix + "抑制" + Guid.NewGuid().ToString("N")[..4];
    var b = Prefix + "恢复" + Guid.NewGuid().ToString("N")[..4];
    using var db = new SageLightDbContext();
    using (UserAuditLogService.Suppress())
    {
        db.CustOrganizations.Add(new CustOrganization { Name = a });
        db.SaveChanges();
    }
    db.CustOrganizations.Add(new CustOrganization { Name = b });
    db.SaveChanges();

    Assert.False(db.SysUserLogs.AsNoTracking().Any(l => l.WorkContent!.Contains(a)));
    Assert.True(db.SysUserLogs.AsNoTracking().Any(l => l.WorkContent!.Contains(b)));

    using (UserAuditLogService.Suppress())
    {
        db.CustOrganizations.RemoveRange(db.CustOrganizations.Where(c => c.Name == a || c.Name == b));
        db.SaveChanges();
    }
}

[Fact(DisplayName = "TC-AUDIT-SAVE-05 日志写入失败不影响业务")]
public void TC_AUDIT_SAVE_05()
{
    LoginForAudit();
    using var db = new SageLightDbContext();
    var logs = new List<SysUserLog>
    {
        new() { ModuleName = "客户信息", WorkType = "新增", WorkContent = "测试", CreateTime = DateTime.Now }
    };
    var ex = Record.Exception(() =>
        UserAuditLogService.WriteLogs(db, logs, () => throw new InvalidOperationException("boom")));
    Assert.Null(ex);
    Assert.All(logs, l => Assert.Equal(EntityState.Detached, db.Entry(l).State));
}

[Fact(DisplayName = "TC-AUDIT-SAVE-06 显式写入落库并截断")]
public void TC_AUDIT_SAVE_06()
{
    var user = LoginForAudit();
    var marker = Prefix + "显式" + Guid.NewGuid().ToString("N")[..4];
    var content = marker + new string('长', 600);
    UserAuditLogService.WriteExplicit("项目信息", "删除", "项目", content);

    using var db = new SageLightDbContext();
    var log = db.SysUserLogs.AsNoTracking()
        .Where(l => l.WorkContent != null && l.WorkContent.Contains(marker))
        .OrderByDescending(l => l.UserLogId).FirstOrDefault();
    Assert.NotNull(log);
    Assert.Equal("删除", log!.WorkType);
    Assert.Equal("项目信息", log.ModuleName);
    Assert.Equal(user.UserId, log.CreateUserId);
    Assert.True(log.WorkContent!.Length <= 500);
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~UserAuditLogTests.TC_AUDIT_SAVE" -c Debug`
Expected: FAIL（未拦截、`WriteLogs`/`WriteExplicit` 不存在）。

- [ ] **Step 3: 实现 `WriteLogs` / `WriteExplicit`**

在 `UserAuditLogService.cs` 追加：

```csharp
public static void WriteLogs(SageLightDbContext db, IReadOnlyList<SysUserLog> logs, Func<int> save)
{
    if (logs.Count == 0) return;
    try
    {
        db.SysUserLogs.AddRange(logs);
        save();
    }
    catch
    {
        foreach (var log in logs) db.Entry(log).State = EntityState.Detached;
    }
}

public static void WriteExplicit(string moduleName, string operation, string entityName, string content)
{
    if (!Enabled || Session.CurrentUser == null) return;
    try
    {
        using var db = new SageLightDbContext();
        db.SysUserLogs.Add(new SysUserLog
        {
            UserId = Session.CurrentUser.UserId,
            ModuleName = Truncate(moduleName, 50),
            WorkType = Truncate(operation, 50),
            WorkContent = Truncate($"{operation} {entityName}：{content}", 500),
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser.UserId
        });
        db.SaveChanges();
    }
    catch
    {
        // 显式审计日志失败不得影响已提交的业务操作
    }
}
```

`Suppress()` 使用 `AsyncLocal<int>` 递增/递减；`BuildLogs` 在 `!Enabled || SuppressDepth.Value > 0 || Session.CurrentUser == null` 时返回空列表。`WriteExplicit` **不**检查抑制深度（它是在抑制域内主动写汇总的入口）。

- [ ] **Step 4: 在 `SageLightDbContext` 增加四个覆写**

在 `OnConfiguring` 之前插入：

```csharp
public override int SaveChanges(bool acceptAllChangesOnSuccess)
{
    var logs = UserAuditLogService.BuildLogs(this);
    var result = base.SaveChanges(acceptAllChangesOnSuccess);
    UserAuditLogService.WriteLogs(this, logs, () => base.SaveChanges(true));
    return result;
}

public override int SaveChanges() => SaveChanges(true);

public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
{
    var logs = UserAuditLogService.BuildLogs(this);
    var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    UserAuditLogService.WriteLogs(this, logs, () => base.SaveChanges(true));
    return result;
}

public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    => SaveChangesAsync(true, cancellationToken);
```

**注意：** `WriteLogs` 的 `save` 委托必须调用 `base.SaveChanges`，不能调用 `this.SaveChanges`，否则递归。`SysUserLog` 在排除名单中，日志写入本身不会再产生日志。`SageLightDbContext.cs` 需要补 `using System.Threading;`、`using System.Threading.Tasks;`、`using QQCPA.Services;`；`UserAuditLogService.cs` 需要 `using System.Threading;`（`AsyncLocal`）和 `using Microsoft.EntityFrameworkCore;`（`EntityState`）。

- [ ] **Step 5: 运行测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~UserAuditLogTests.TC_AUDIT_SAVE" -c Debug`
Expected: 6 个用例全部 PASS。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Data/SageLightDbContext.cs QQCPA/Services/UserAuditLogService.cs QQCPA.UITests/UserAuditLogTests.cs
git commit -m "feat(audit): intercept EF saves and write audit rows"
```

---

### Task 4: 登录/退出中文日志与查询服务

**Files:**
- Modify: `QQCPA/Services/AuthService.cs`
- Create: `QQCPA/Services/UserLogQueryService.cs`
- Test: `QQCPA.UITests/UserAuditLogTests.cs`

**Interfaces:**
- Produces:
  - `public sealed class UserLogFilter { int? UserId; string ModuleName; string WorkType; string Keyword; DateTime? From; DateTime? To; }`
  - `public static class UserLogQueryService`
  - `public static List<SysUserLog> Load(SageLightDbContext db, UserLogFilter filter, int take = 2000)`
  - `public static string NormalizeWorkType(string workType)`
  - `public static string NormalizeModuleName(string moduleName, string workType)`

- [ ] **Step 1: 写失败的登录/查询测试**

追加测试：

```csharp
[Fact(DisplayName = "TC-AUDIT-LOGIN-01 登录写中文日志")]
public void TC_AUDIT_LOGIN_01()
{
    UserAuditLogService.Enabled = true;
    using var db = new SageLightDbContext();
    var auth = new AuthService(db);
    var user = auth.Login(TestConfig.LoginName, TestConfig.Password);
    Assert.NotNull(user);

    using var verify = new SageLightDbContext();
    var log = verify.SysUserLogs.AsNoTracking()
        .OrderByDescending(l => l.UserLogId).First();
    Assert.Equal("登录", log.WorkType);
    Assert.Equal("系统登录", log.ModuleName);
    Assert.Contains(TestConfig.LoginName, log.WorkContent);

    verify.SysUserLogs.Remove(log); // 清理本次登录日志，避免污染真实数据
    verify.SaveChanges();
}

[Fact(DisplayName = "TC-AUDIT-QUERY-01 按用户与内容过滤")]
public void TC_AUDIT_QUERY_01()
{
    var user = LoginForAudit();
    var marker = Prefix + "查询" + Guid.NewGuid().ToString("N")[..4];
    using var db = new SageLightDbContext();
    db.SysUserLogs.Add(new SysUserLog
    {
        UserId = user.UserId, ModuleName = "客户信息", WorkType = "新增",
        WorkContent = marker, CreateTime = DateTime.Now, CreateUserId = user.UserId
    });
    db.SaveChanges();

    var rows = UserLogQueryService.Load(db, new UserLogFilter
    {
        UserId = user.UserId, Keyword = marker,
        From = DateTime.Today.AddDays(-1), To = DateTime.Today.AddDays(1)
    });
    Assert.Single(rows);
    Assert.Equal(marker, rows[0].WorkContent);
}

[Fact(DisplayName = "TC-AUDIT-QUERY-02 存量 Login/Logout 归一化")]
public void TC_AUDIT_QUERY_02()
{
    var user = LoginForAudit();
    var marker = Prefix + "存量" + Guid.NewGuid().ToString("N")[..4];
    using var db = new SageLightDbContext();
    db.SysUserLogs.Add(new SysUserLog
    {
        UserId = user.UserId, ModuleName = null, WorkType = "Login",
        WorkContent = marker, CreateTime = DateTime.Now, CreateUserId = user.UserId
    });
    db.SaveChanges();

    var rows = UserLogQueryService.Load(db, new UserLogFilter
    {
        UserId = user.UserId, WorkType = "登录", Keyword = marker
    });
    Assert.Single(rows);
    Assert.Equal("登录", UserLogQueryService.NormalizeWorkType(rows[0].WorkType));
    Assert.Equal("系统登录", UserLogQueryService.NormalizeModuleName(rows[0].ModuleName, rows[0].WorkType));
}

[Fact(DisplayName = "TC-AUDIT-QUERY-03 同分钟按 UserLogID 倒序")]
public void TC_AUDIT_QUERY_03()
{
    var user = LoginForAudit();
    var marker = Prefix + "排序" + Guid.NewGuid().ToString("N")[..4];
    var time = DateTime.Now;
    using var db = new SageLightDbContext();
    db.SysUserLogs.AddRange(
        new SysUserLog { UserId = user.UserId, WorkType = "新增", WorkContent = marker + "1", CreateTime = time },
        new SysUserLog { UserId = user.UserId, WorkType = "新增", WorkContent = marker + "2", CreateTime = time });
    db.SaveChanges();

    var rows = UserLogQueryService.Load(db, new UserLogFilter { UserId = user.UserId, Keyword = marker });
    Assert.Equal(2, rows.Count);
    Assert.True(rows[0].UserLogId > rows[1].UserLogId);
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~UserAuditLogTests.TC_AUDIT_LOGIN|FullyQualifiedName~UserAuditLogTests.TC_AUDIT_QUERY" -c Debug`
Expected: FAIL（登录仍是 `Login`；`UserLogQueryService` 不存在）。

- [ ] **Step 3: 修改 `AuthService.LogOperation`**

改为使用中文操作类型与模块名：

```csharp
public SysUser? Login(...) { ... LogOperation("登录", $"用户 {user.Name}（{loginName}）登录系统"); return user; }
public void Logout() { var u = Session.CurrentUser; LogOperation("退出", $"用户 {u?.Name}（{u?.LoginName}）退出系统"); Session.Clear(); }

private void LogOperation(string operation, string detail)
{
    if (!UserAuditLogService.Enabled || Session.CurrentUser == null) return;
    var log = new SysUserLog
    {
        UserId = Session.CurrentUser.UserId,
        ModuleName = "系统登录",
        WorkType = operation,
        WorkContent = detail,
        CreateTime = DateTime.Now,
        CreateUserId = Session.CurrentUser.UserId
    };
    try
    {
        _db.SysUserLogs.Add(log);
        _db.SaveChanges();
    }
    catch
    {
        // 登录/退出日志失败不得阻断登录流程；避免脏跟踪影响后续保存
        _db.Entry(log).State = EntityState.Detached;
    }
}
```

`Login` 中当前是先 `LogOperation("Login", ...)`；改为 `LogOperation("登录", ...)`，并放在 `Session.CurrentUser` 设置之后（现状已如此）。

- [ ] **Step 4: 实现 `UserLogQueryService`**

```csharp
public static List<SysUserLog> Load(SageLightDbContext db, UserLogFilter filter, int take = 2000)
{
    var q = db.SysUserLogs.AsNoTracking().AsQueryable();
    if (filter.UserId is int uid) q = q.Where(l => l.UserId == uid);
    if (!string.IsNullOrWhiteSpace(filter.ModuleName))
    {
        var m = filter.ModuleName.Trim();
        q = m == "系统登录"
            ? q.Where(l => l.ModuleName == "系统登录" ||
                           (l.ModuleName == null && (l.WorkType == "Login" || l.WorkType == "Logout")))
            : q.Where(l => l.ModuleName == m);
    }
    if (!string.IsNullOrWhiteSpace(filter.WorkType))
    {
        var wt = filter.WorkType.Trim();
        q = wt switch
        {
            "登录" => q.Where(l => l.WorkType == "登录" || l.WorkType == "Login"),
            "退出" => q.Where(l => l.WorkType == "退出" || l.WorkType == "Logout"),
            _ => q.Where(l => l.WorkType == wt)
        };
    }
    if (!string.IsNullOrWhiteSpace(filter.Keyword))
    {
        var kw = filter.Keyword.Trim();
        q = q.Where(l => l.WorkContent != null && l.WorkContent.Contains(kw));
    }
    if (filter.From is DateTime from) q = q.Where(l => l.CreateTime >= from);
    if (filter.To is DateTime to) q = q.Where(l => l.CreateTime < to.AddDays(1));

    return q.OrderByDescending(l => l.CreateTime)
            .ThenByDescending(l => l.UserLogId)
            .Take(take)
            .ToList();
}

public static string NormalizeWorkType(string workType) => workType switch
{
    "Login" => "登录",
    "Logout" => "退出",
    _ => workType
};

public static string NormalizeModuleName(string moduleName, string workType) =>
    string.IsNullOrEmpty(moduleName) && (workType == "Login" || workType == "Logout" || workType == "登录" || workType == "退出")
        ? "系统登录"
        : moduleName;
```

- [ ] **Step 5: 运行测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~UserAuditLogTests.TC_AUDIT_LOGIN|FullyQualifiedName~UserAuditLogTests.TC_AUDIT_QUERY" -c Debug`
Expected: 4 个用例全部 PASS。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Services/AuthService.cs QQCPA/Services/UserLogQueryService.cs QQCPA.UITests/UserAuditLogTests.cs
git commit -m "feat(audit): log login/logout in Chinese and add query service"
```

---

### Task 5: 权限判定、概览卡片与页面闸门

**Files:**
- Create: `QQCPA/Helpers/UserLogAccess.cs`
- Modify: `QQCPA/Views/SystemManagement/OverviewPage.xaml`
- Modify: `QQCPA/Views/SystemManagement/OverviewPage.xaml.cs`
- Modify: `QQCPA/Views/SystemManagement/LogPage.xaml.cs`
- Test: `QQCPA.UITests/UserAuditLogTests.cs`

**Interfaces:**
- Produces:
  - `public static class UserLogAccess`
  - `public const string ModuleId = "008014"`
  - `public static bool CanView { get; }`

- [ ] **Step 1: 写失败的权限测试**

```csharp
[Fact(DisplayName = "TC-AUDIT-ACCESS-01 admin 或已授权角色可见")]
public void TC_AUDIT_ACCESS_01()
{
    var originalUser = Session.CurrentUser;
    var originalModules = Session.ModulePermissions;
    try
    {
        Session.CurrentUser = new SysUser { UserId = 999, LoginName = "admin", Name = "管理员" };
        Assert.True(UserLogAccess.CanView);

        Session.CurrentUser = new SysUser { UserId = 1000, LoginName = "liujw", Name = "李剑" };
        Session.ModulePermissions = new List<SysModule>
            { new() { ModuleId = UserLogAccess.ModuleId, ModuleName = "用户日志" } };
        Assert.True(UserLogAccess.CanView);
    }
    finally
    {
        Session.CurrentUser = originalUser;
        Session.ModulePermissions = originalModules;
    }
}

[Fact(DisplayName = "TC-AUDIT-ACCESS-02 未授权非 admin 不可见")]
public void TC_AUDIT_ACCESS_02()
{
    var originalUser = Session.CurrentUser;
    var originalModules = Session.ModulePermissions;
    try
    {
        Session.CurrentUser = new SysUser { UserId = 1000, LoginName = "liujw", Name = "李剑" };
        Session.ModulePermissions = new List<SysModule>();
        Assert.False(UserLogAccess.CanView);
    }
    finally
    {
        Session.CurrentUser = originalUser;
        Session.ModulePermissions = originalModules;
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~UserAuditLogTests.TC_AUDIT_ACCESS" -c Debug`
Expected: FAIL（`UserLogAccess` 不存在）。

- [ ] **Step 3: 实现 `UserLogAccess`**

```csharp
namespace QQCPA.Helpers;

public static class UserLogAccess
{
    public const string ModuleId = "008014";

    public static bool CanView =>
        Session.CurrentUser?.LoginName == "admin" || Session.HasPermission(ModuleId);
}
```

- [ ] **Step 4: 概览卡片加闸门**

在 `OverviewPage.xaml` 的根 `<UserControl ...>` 上加 `Loaded="Page_Loaded"`（若已有 Loaded 则合并）。在 `OverviewPage.xaml.cs` 加：

```csharp
private void Page_Loaded(object sender, RoutedEventArgs e)
{
    BtnLog.Visibility = UserLogAccess.CanView ? Visibility.Visible : Visibility.Collapsed;
}
```

同时把卡片文字 `系统日志` 改为 `用户日志`，`BtnLog_Click` 的标题改为 `用户日志`。

- [ ] **Step 5: `LogPage` 加页面闸门**

在 `LogPage.xaml.cs` 的 `Page_Loaded` 开头加：

```csharp
if (!UserLogAccess.CanView)
{
    gridControl.Visibility = Visibility.Collapsed;
    DataCountText.Text = "无权限查看用户日志";
    return;
}
```

- [ ] **Step 6: 运行测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~UserAuditLogTests.TC_AUDIT_ACCESS" -c Debug`
Expected: 2 个用例 PASS。

- [ ] **Step 7: 提交**

```bash
git add QQCPA/Helpers/UserLogAccess.cs QQCPA/Views/SystemManagement/OverviewPage.xaml QQCPA/Views/SystemManagement/OverviewPage.xaml.cs QQCPA/Views/SystemManagement/LogPage.xaml.cs QQCPA.UITests/UserAuditLogTests.cs
git commit -m "feat(audit): gate user log menu card and page by 008014 permission"
```

---

### Task 6: 用户日志页面列、筛选与导出

**Files:**
- Modify: `QQCPA/Views/SystemManagement/LogPage.xaml`
- Modify: `QQCPA/Views/SystemManagement/LogPage.xaml.cs`
- Test: `QQCPA.UITests/GridExportHelperTests.cs`

**Interfaces:**
- Consumes: `UserLogQueryService.Load`、`UserLogQueryService.NormalizeWorkType/NormalizeModuleName`（Task 4）。

- [ ] **Step 1: 更新失败的列测试**

把 `QQCPA.UITests/GridExportHelperTests.cs` 的 `LogPage_View_ExposesColumns` 末尾断言改为：

```csharp
Assert.Equal(5, headers.Count);
Assert.Equal(new[] { "时间", "用户", "功能模块", "操作", "操作内容" }, headers);
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~GridExportHelperTests.LogPage_View_ExposesColumns" -c Debug`
Expected: FAIL（当前仍是 7 列且表头为旧名称）。

- [ ] **Step 3: 改造 `LogPage.xaml` 筛选栏**

保留工具栏（查询/重置/刷新/导出）。筛选栏改为：

```xml
<TextBlock Text="用户:" .../>
<dxe:ComboBoxEdit x:Name="CmbUser" Width="140" DisplayMember="Name" ValueMember="UserId" IsTextEditable="False"/>
<TextBlock Text="操作:" .../>
<dxe:ComboBoxEdit x:Name="CmbWorkType" Width="100" IsTextEditable="False"/>
<TextBlock Text="模块:" .../>
<dxe:ComboBoxEdit x:Name="CmbModule" Width="140" IsTextEditable="False"/>
<TextBlock Text="内容:" .../>
<dxe:TextEdit x:Name="TxtKeyword" Width="180"/>
<TextBlock Text="日期范围:" .../>
<dxe:DateEdit x:Name="DtFrom" Width="110"/>
<TextBlock Text="至" .../>
<dxe:DateEdit x:Name="DtTo" Width="110"/>
<TextBlock x:Name="DataCountText" .../>
```

- [ ] **Step 4: 改造 `LogPage.xaml` 列**

把列定义替换为：

```xml
<dxg:GridColumn FieldName="CreateTime" Header="时间" Width="140">
    <dxg:GridColumn.EditSettings>
        <dxe:DateEditSettings DisplayFormat="g"/>
    </dxg:GridColumn.EditSettings>
</dxg:GridColumn>
<dxg:GridColumn FieldName="UserName" Header="用户" Width="110"/>
<dxg:GridColumn FieldName="ModuleName" Header="功能模块" Width="130"/>
<dxg:GridColumn FieldName="WorkType" Header="操作" Width="80"/>
<dxg:GridColumn FieldName="WorkContent" Header="操作内容" Width="520"/>
```

删除 `UserLogId`、`BeginTime`、`EndTime` 三列。

- [ ] **Step 5: 改造 `LogPage.xaml.cs`**

- `Page_Loaded`：保留 Task 5 的权限闸门；加载用户下拉（`<全部用户>` + `SysUsers`）；操作/模块下拉用统一的选项对象：

```csharp
private sealed class ComboOption
{
    public string Value { get; set; }
    public string Text { get; set; }
}

CmbWorkType.DisplayMember = "Text";
CmbWorkType.ValueMember = "Value";
CmbWorkType.ItemsSource = new[]
{
    new ComboOption { Value = "", Text = "全部" },
    new ComboOption { Value = "登录", Text = "登录" },
    new ComboOption { Value = "退出", Text = "退出" },
    new ComboOption { Value = "新增", Text = "新增" },
    new ComboOption { Value = "修改", Text = "修改" },
    new ComboOption { Value = "删除", Text = "删除" }
};
CmbWorkType.EditValue = "";

CmbModule.DisplayMember = "Text";
CmbModule.ValueMember = "Value";
var modules = _db.SysUserLogs.AsNoTracking()
    .Where(l => l.ModuleName != null && l.ModuleName != "")
    .Select(l => l.ModuleName).Distinct().OrderBy(m => m).ToList();
CmbModule.ItemsSource = new[] { new ComboOption { Value = "", Text = "全部模块" } }
    .Concat(modules.Select(m => new ComboOption { Value = m, Text = m })).ToList();
CmbModule.EditValue = "";
```

日期默认近 30 天；调用 `LoadData()`。
- `LoadData()`：

```csharp
var filter = new UserLogFilter
{
    UserId = CmbUser.EditValue is int uid && uid != 0 ? uid : null,
    WorkType = CmbWorkType.EditValue as string,
    ModuleName = CmbModule.EditValue as string,
    Keyword = TxtKeyword.Text,
    From = DtFrom.EditValue as DateTime?,
    To = DtTo.EditValue as DateTime?
};
var list = UserLogQueryService.Load(_db, filter)
    .Select(l => new LogViewModel
    {
        UserLogId = l.UserLogId,
        UserId = l.UserId,
        UserName = _userMap.TryGetValue(l.UserId, out var n) ? n : "#" + l.UserId,
        ModuleName = UserLogQueryService.NormalizeModuleName(l.ModuleName, l.WorkType) ?? "",
        WorkType = UserLogQueryService.NormalizeWorkType(l.WorkType) ?? "",
        WorkContent = l.WorkContent,
        CreateTime = l.CreateTime
    }).ToList();
gridControl.ItemsSource = list;
DataCountText.Text = $"共 {list.Count} 条（最多 2000 条）";
```

- `ResetButton_Click`：恢复用户 0、操作/模块空、关键字空、日期近 30 天。
- `ExportButton_Click`：文件名改为 `用户日志_{DateTime.Now:yyyyMMddHHmmss}.xlsx`。
- 删除 `LogViewModel` 中不再使用的 `BeginTime/EndTime`，新增 `ModuleName`。

- [ ] **Step 6: 运行测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~GridExportHelperTests.LogPage_View_ExposesColumns" -c Debug`
Expected: PASS。

- [ ] **Step 7: 提交**

```bash
git add QQCPA/Views/SystemManagement/LogPage.xaml QQCPA/Views/SystemManagement/LogPage.xaml.cs QQCPA.UITests/GridExportHelperTests.cs
git commit -m "feat(audit): show module/action/content columns and filters on user log page"
```

---

### Task 7: 软删除显示为“删除”

**Files:**
- Modify: `QQCPA/Views/SystemManagement/UserPage.xaml.cs`（`DeleteButton_Click`，约第 186–203 行）
- Modify: `QQCPA/Views/CustomerManagement/CustomerWindow.xaml.cs`（`DeleteBaseInfo`，约第 647–663 行）
- Test: `QQCPA.UITests/UserAuditLogTests.cs`

**Interfaces:**
- Consumes: `UserAuditLogService.Suppress()`、`UserAuditLogService.WriteExplicit`（Task 3）。

- [ ] **Step 1: 写失败的软删除日志测试**

```csharp
[Fact(DisplayName = "TC-AUDIT-SOFT-01 用户软删除记删除日志")]
public void TC_AUDIT_SOFT_01()
{
    LoginForAudit();
    var login = Prefix + "del" + Guid.NewGuid().ToString("N")[..6];
    var name = Prefix + "离职用户";
    using var db = new SageLightDbContext();
    var user = new SysUser
    {
        LoginName = login, Name = name, Status = 1, EncryptPassword = "x",
        UserGuid = Guid.NewGuid().ToString()
    };
    db.SysUsers.Add(user);
    UserAuditLogService.Enabled = false;
    db.SaveChanges();
    UserAuditLogService.Enabled = true;

    using (UserAuditLogService.Suppress())
    {
        var tracked = db.SysUsers.Find(user.UserId)!;
        tracked.Status = 0;
        db.SaveChanges();
    }
    UserAuditLogService.WriteExplicit("用户管理", "删除", "用户", $"{name}（标记为离职）");

    var log = db.SysUserLogs.AsNoTracking()
        .Where(l => l.WorkContent != null && l.WorkContent.Contains(name))
        .OrderByDescending(l => l.UserLogId).FirstOrDefault();
    Assert.NotNull(log);
    Assert.Equal("删除", log!.WorkType);
    Assert.Contains("标记为离职", log.WorkContent);

    using (UserAuditLogService.Suppress())
    {
        db.SysUsers.RemoveRange(db.SysUsers.Where(u => u.LoginName.StartsWith(Prefix)));
        db.SaveChanges();
    }
}

[Fact(DisplayName = "TC-AUDIT-SOFT-02 客户软删除记删除日志")]
public void TC_AUDIT_SOFT_02()
{
    LoginForAudit();
    var name = Prefix + "终止客户";
    using var db = new SageLightDbContext();
    var customer = new CustOrganization { Name = name };
    db.CustOrganizations.Add(customer);
    UserAuditLogService.Enabled = false;
    db.SaveChanges();
    UserAuditLogService.Enabled = true;

    using (UserAuditLogService.Suppress())
    {
        var tracked = db.CustOrganizations.Find(customer.CustId)!;
        tracked.Status = 0;
        db.SaveChanges();
    }
    UserAuditLogService.WriteExplicit("客户信息", "删除", "客户", $"{name}（标记为终止）");

    var log = db.SysUserLogs.AsNoTracking()
        .Where(l => l.WorkContent != null && l.WorkContent.Contains(name))
        .OrderByDescending(l => l.UserLogId).FirstOrDefault();
    Assert.NotNull(log);
    Assert.Equal("删除", log!.WorkType);

    using (UserAuditLogService.Suppress())
    {
        db.CustOrganizations.RemoveRange(db.CustOrganizations.Where(c => c.Name.StartsWith(Prefix)));
        db.SaveChanges();
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~UserAuditLogTests.TC_AUDIT_SOFT" -c Debug`
Expected: FAIL（没有“删除”日志，或日志内容为“修改 状态”）。

- [ ] **Step 3: 修改 `UserPage.DeleteButton_Click`**

把 `user.Status = 0; _db.SaveChanges();` 包进抑制域，并在保存后写显式日志：

```csharp
if (user != null)
{
    using (UserAuditLogService.Suppress())
    {
        user.Status = 0; // 离职
        _db.SaveChanges();
    }
    UserAuditLogService.WriteExplicit("用户管理", "删除", "用户", $"{vm.Name}（标记为离职）");
    LoadData();
}
```

- [ ] **Step 4: 修改 `CustomerWindow.DeleteBaseInfo`**

```csharp
var entity = _db.CustOrganizations.Find(_editItem.CustId);
if (entity != null)
{
    using (UserAuditLogService.Suppress())
    {
        entity.Status = 0; // Abort status
        _db.SaveChanges();
    }
    UserAuditLogService.WriteExplicit("客户信息", "删除", "客户", $"{entity.Name}（标记为终止）");
}
```

- [ ] **Step 5: 运行测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~UserAuditLogTests.TC_AUDIT_SOFT" -c Debug`
Expected: 2 个用例 PASS。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Views/SystemManagement/UserPage.xaml.cs QQCPA/Views/CustomerManagement/CustomerWindow.xaml.cs QQCPA.UITests/UserAuditLogTests.cs
git commit -m "feat(audit): report soft deletes as delete actions"
```

---

### Task 8: 绕过 EF 的写库点补日志

**Files:**
- Modify: `QQCPA/Views/ProjectManagement/ProjectListPage.xaml.cs`（`DeleteProjects`，约第 855–890 行）
- Modify: `QQCPA/Views/FinanceManagement/ProFinanceDataSummaryPage.xaml.cs`（`SavePerformanceBatchToDb` 约第 42–55 行、`PerformanceCheckBox_Click` 约第 304–325 行）
- Modify: `QQCPA/Services/PerformanceBatchService.cs`（`RunImport`，约第 442–454 行）
- Test: `QQCPA.UITests/ProFinancePerformanceCheckboxTests.cs`
- Test: `QQCPA.UITests/PerformanceBatchLogTests.cs`

**Interfaces:**
- Consumes: `UserAuditLogService.WriteExplicit`（Task 3）。

- [ ] **Step 1: 写失败的绩效写入日志测试**

在 `ProFinancePerformanceCheckboxTests.SavePerformanceBatch_WritesToDb` 中，开启审计并断言：

```csharp
var originalUser = Session.CurrentUser;
var originalEnabled = UserAuditLogService.Enabled;
try
{
    Session.CurrentUser = BackendSession.LoginAsTestUser();
    UserAuditLogService.Enabled = true;
    ProFinanceDataSummaryPage.SavePerformanceBatch(new[] { a.Id, b.Id }, true);
    Assert.True(ReadDbPerformance(a.Id));
    Assert.True(ReadDbPerformance(b.Id));

    using var db = new SageLightDbContext();
    var log = db.SysUserLogs.AsNoTracking()
        .Where(l => l.ModuleName == "财务总表" && l.WorkType == "修改" &&
                    l.WorkContent != null && l.WorkContent.Contains("项目绩效"))
        .OrderByDescending(l => l.UserLogId).FirstOrDefault();
    Assert.NotNull(log);
    Assert.Contains("2 个项目", log!.WorkContent);
}
finally
{
    Session.CurrentUser = originalUser;
    UserAuditLogService.Enabled = originalEnabled;
}
```

`finally` 中删除测试项目的清理动作也要在 `UserAuditLogService.Suppress()` 内执行（或先把 `Enabled` 置回 `false`），避免清理本身写审计日志。

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProFinancePerformanceCheckboxTests.SavePerformanceBatch_WritesToDb" -c Debug`
Expected: FAIL（没有审计日志）。

- [ ] **Step 3: 在 `SavePerformanceBatchToDb` 补日志**

在 `transaction.Commit();` 之后：

```csharp
UserAuditLogService.WriteExplicit("财务总表", "修改", "项目绩效",
    $"{projectIds.Count} 个项目，绩效={(value ? "是" : "否")}");
```

- [ ] **Step 4: 在 `PerformanceCheckBox_Click` 补日志**

在 `ExecuteUpdate` 成功之后：

```csharp
UserAuditLogService.WriteExplicit("财务总表", "修改", "项目绩效",
    $"项目ID={row.ProjectId}，绩效={(row.IsPerformance ? "是" : "否")}");
```

- [ ] **Step 5: 在 `PerformanceBatchService.RunImport` 补日志**

`SaveBatch` 成功返回 `batchId` 后、`return` 之前：

```csharp
UserAuditLogService.WriteExplicit("人员管理", "修改", "项目绩效",
    $"导入成功 {result.Success} 个项目（共 {result.Total} 行）");
```

- [ ] **Step 6: 为 `RunImport` 增加日志断言**

在 `PerformanceBatchLogTests.RunImport_PersistsBatch_AndExportsLog` 中开启审计、设置 `Session.CurrentUser`，并在导入成功后断言存在一条 `ModuleName=="人员管理"`、`WorkContent` 含 `导入成功` 的日志；`finally` 还原会话与开关并删除本用例产生的日志。

- [ ] **Step 7: 在 `ProjectListPage.DeleteProjects` 补日志**

在 `tx.Commit();` 之后、`LoadData();` 之前：

```csharp
UserAuditLogService.WriteExplicit("项目信息", "删除", "项目",
    $"{names}（{targets.Count} 个）");
```

`names` 已在方法开头计算，直接复用。

- [ ] **Step 8: 运行测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProFinancePerformanceCheckboxTests.SavePerformanceBatch_WritesToDb|FullyQualifiedName~PerformanceBatchLogTests.RunImport_PersistsBatch_AndExportsLog" -c Debug`
Expected: PASS。

- [ ] **Step 9: 提交**

```bash
git add QQCPA/Views/ProjectManagement/ProjectListPage.xaml.cs QQCPA/Views/FinanceManagement/ProFinanceDataSummaryPage.xaml.cs QQCPA/Services/PerformanceBatchService.cs QQCPA.UITests/ProFinancePerformanceCheckboxTests.cs QQCPA.UITests/PerformanceBatchLogTests.cs
git commit -m "feat(audit): log project batch delete and performance changes"
```

---

### Task 9: 实收/实付导入汇总日志

**Files:**
- Modify: `QQCPA/Services/RealCollectionImportService.cs`（`Commit`，约第 563–586 行）
- Modify: `QQCPA/Services/RealPayableImportService.cs`（`Commit`，约第 632–655 行）
- Test: `QQCPA.UITests/RealCollectionImportTests.cs`
- Test: `QQCPA.UITests/RealPayableImportTests.cs`

**Interfaces:**
- Consumes: `UserAuditLogService.Suppress()`、`WriteExplicit`（Task 3）。

- [ ] **Step 1: 写失败的导入汇总测试**

在 `RealCollectionImportTests.Commit_WritesMasterAndDetails`（提交写入主表与明细）中，开启审计并设置 `Session.CurrentUser`，调用 `Commit` 后断言：

```csharp
using var db = new SageLightDbContext();
var log = db.SysUserLogs.AsNoTracking()
    .Where(l => l.ModuleName == "收款管理" && l.WorkType == "新增" &&
                l.WorkContent != null && l.WorkContent.Contains("导入成功"))
    .OrderByDescending(l => l.UserLogId).FirstOrDefault();
Assert.NotNull(log);
Assert.Contains("组", log!.WorkContent);
```

在 `RealPayableImportTests.Commit_WritesMasterAndDetails` 中同样断言 `ModuleName=="付款管理"`。测试结束还原 `Session.CurrentUser`/`UserAuditLogService.Enabled`，并删除本用例新增的审计日志；`finally` 中的业务清理（`CleanupByTitlePrefix`）要先关闭审计或包在 `Suppress()` 内，避免清理本身写日志。

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImportTests.Commit_WritesMasterAndDetails|FullyQualifiedName~RealPayableImportTests.Commit_WritesMasterAndDetails" -c Debug`
Expected: FAIL（没有导入汇总日志）。

- [ ] **Step 3: 修改 `RealCollectionImportService.Commit`**

在 `foreach` 前开启抑制作用域：

```csharp
using var auditScope = UserAuditLogService.Suppress();
foreach (var group in preview.Groups) { ... }
```

循环结束、`progress?.Report(...)` 之后：

```csharp
var success = rows.Count(r => r.IsSuccess);
if (success > 0)
    UserAuditLogService.WriteExplicit("收款管理", "新增", "实收款项",
        $"导入成功 {success} 组（共 {total} 组）");
```

- [ ] **Step 4: 修改 `RealPayableImportService.Commit`**

同构修改，模块 `付款管理`、实体 `实付款项`：

```csharp
using var auditScope = UserAuditLogService.Suppress();
...
var success = rows.Count(r => r.IsSuccess);
if (success > 0)
    UserAuditLogService.WriteExplicit("付款管理", "新增", "实付款项",
        $"导入成功 {success} 组（共 {total} 组）");
```

- [ ] **Step 5: 运行测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~RealCollectionImportTests.Commit_WritesMasterAndDetails|FullyQualifiedName~RealPayableImportTests.Commit_WritesMasterAndDetails" -c Debug`
Expected: PASS。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Services/RealCollectionImportService.cs QQCPA/Services/RealPayableImportService.cs QQCPA.UITests/RealCollectionImportTests.cs QQCPA.UITests/RealPayableImportTests.cs
git commit -m "feat(audit): summarize collection and payable imports in one log row"
```

---

### Task 10: 全量验证与手工检查

**Files:** 无代码改动；只跑验证。

- [ ] **Step 1: 构建**

Run: `dotnet build QQCPA.sln -c Debug`
Expected: `Build succeeded`，无 DX1000/DX1001 试用告警。

- [ ] **Step 2: 运行审计专项测试**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~UserAuditLogTests" -c Debug`
Expected: 全部 PASS。

- [ ] **Step 3: 运行受影响的既有测试**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~SystemMgmtCrudTests|FullyQualifiedName~GridExportHelperTests|FullyQualifiedName~ProFinancePerformanceCheckboxTests|FullyQualifiedName~PerformanceBatchLogTests|FullyQualifiedName~RealCollectionImportTests|FullyQualifiedName~RealPayableImportTests" -c Debug`
Expected: 全部 PASS。

- [ ] **Step 4: 运行全量测试**

前置：关闭 `QQCPA.exe`；如跑聊天相关用例，先启动 `QQCPA.FileServer.exe`（应用不会自动拉起）。
Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj -c Debug`
Expected: 无新增失败（允许项目已知的 6 条基线失败；不得出现本次改动相关的新失败）。

- [ ] **Step 5: 手工检查（管理员）**

1. 以 admin 登录（或临时在“权限管理”给测试账号的角色勾选 008014），左侧“系统管理”下出现“用户日志”。
2. 打开页面，列顺序为：时间、用户、功能模块、操作、操作内容。
3. 在客户信息新增/修改/删除一个测试客户，回到用户日志：能看到三条记录，模块为“客户信息”，操作分别为新增/修改/删除，内容含名称。
4. 修改一个用户密码：日志只显示“密码已修改”，不含密码值。
5. 在知识库上传/删除文件、在项目群聊发消息：用户日志不新增对应记录。
6. 用非 admin 且未授权 008014 的账号登录：菜单无“用户日志”，系统管理概览也无该卡片。
7. 在“权限管理”给该角色勾选“用户日志”后重新登录：菜单与卡片出现。
8. 实收导入成功后：日志只有一条“导入成功 N 组”，不是每组一条。

- [ ] **Step 6: 提交验证记录（可选）**

若项目惯例要求，更新 `docs/系统管理-测试报告.md` 记录本次验证结果；否则跳过。

---

## Self-Review

- **Spec coverage:** 表结构/模型（Task 1）、自动摘要/排除/脱敏/聚合（Task 2）、拦截/开关/抑制/显式写入（Task 3）、登录/存量归一化（Task 4）、权限与菜单（Task 5）、页面列/筛选/导出（Task 6）、软删除（Task 7）、绕过 EF 的写库点（Task 8）、导入汇总（Task 9）、验证（Task 10）。无遗漏。
- **Step scan:** 每个任务都有失败测试 → 失败验证 → 最小实现 → 通过验证 → 提交；测试步骤包含名称、断言与测试数据前缀；实现步骤只给签名/关键行为，不复述完整函数体。
- **Type consistency:** `UserAuditLogService.BuildLogs/WriteLogs/WriteExplicit/Suppress/Enabled`、`UserLogFilter`、`UserLogQueryService.Load/NormalizeWorkType/NormalizeModuleName`、`UserLogAccess.CanView/ModuleId` 在各任务中名称与签名一致。
- **Review Focus:** 事务回滚（Task 3 Step 1 TC-AUDIT-SAVE-02）、日志失败隔离（TC-AUDIT-SAVE-05）、排除与递归（TC-AUDIT-BUILD-04、TC-AUDIT-SAVE 覆盖）、权限绕过（TC-AUDIT-ACCESS-01/02）、无登录上下文（TC-AUDIT-SAVE-03）均有对应测试。
- **Proportion:** 计划以任务和测试断言为主，未逐行转写实现代码。
