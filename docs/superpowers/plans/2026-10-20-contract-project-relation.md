# 以项目为核心的合同关系改造 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把合同与项目的关系反转为“项目保存后自动创建合同；项目在流程中获得编号后自动生成合同编号；财务录入从合同页迁移到项目页”。

**Architecture:** 数据库新增 `ContractNumber` / `IsAutoCreated` 两列并回填历史编号；新增 `ProjectContractService`（自动建合同/同步/孤立删除）与 `ProjectNumberService`（调现有编号存储过程）；5 个共用财务 Tab UserControl 同时服务项目窗口（可编辑）与合同窗口（只读）。

**Tech Stack:** C# / .NET 9 WPF / DevExpress 26.1.4 / EF Core 9 / SQL Server / xUnit

**Spec:** `docs/superpowers/specs/2026-10-20-contract-project-relation-design.md`

## Global Constraints

- DevExpress 包版本保持 `26.1.4`，不要升级。
- 所有 `database/*.sql` 必须保存为 UTF-8 **带 BOM**；否则 `sqlcmd -i` 按 GBK 解码，中文注释会吞掉下一行。
- 全量构建前先停止 `QQCPA.FileServer`（它会锁定自身 exe）。
- 跑后端测试前确保没有 `QQCPA.exe` 在运行。
- 历史合同 `Contract_BaseInfo.IsAutoCreated = 0`：任何代码路径都不得自动修改、同步或删除。
- 合同编号生成后冻结：不随客户/机构改名重算。
- 项目页财务 Tab 复用合同权限码 `002002002`–`002002006`。
- 手动新增合同入口全部关闭。
- 所有 UI 文案使用简体中文。

---

## File Structure

| 文件 | 职责 |
|---|---|
| `database/contract-project-relation.sql` | 新增两列 + 回填历史合同编号 |
| `QQCPA/Models/ContractBaseInfo.cs` | 映射 `ContractNumber`，新增 `IsAutoCreated` |
| `QQCPA/Services/ProjectContractService.cs` | 自动建合同、单向同步、孤立合同删除 |
| `QQCPA/Services/ProjectNumberService.cs` | 项目/合同编号生成（调存储过程） |
| `QQCPA/Controls/Finance/ContractFinanceTabBase.cs` | 财务 Tab 公共依赖属性、权限、只读逻辑 |
| `QQCPA/Controls/Finance/FinanceTabRows.cs` | 应收/应付表格行视图模型 |
| `QQCPA/Controls/Finance/ReceiveableTabControl.xaml(.cs)` | 应收 Tab（可编辑） |
| `QQCPA/Controls/Finance/PayableTabControl.xaml(.cs)` | 应付 Tab（可编辑） |
| `QQCPA/Controls/Finance/HasReceivedTabControl.xaml(.cs)` | 已收 Tab（只读 + 新增已收） |
| `QQCPA/Controls/Finance/HasPayableTabControl.xaml(.cs)` | 已付 Tab（只读） |
| `QQCPA/Controls/Finance/InvoiceTabControl.xaml(.cs)` | 已开发票 Tab（只读） |
| `QQCPA/Views/CustomerManagement/ContractWindow.xaml(.cs)` | 5 个财务 Tab 改为只读共用控件；关闭新建模式 |
| `QQCPA/Views/CustomerManagement/ContractListPage.xaml(.cs)` | 关闭新增入口；列表改读存储编号 |
| `QQCPA/Views/CustomerManagement/CustomerWindow.xaml.cs` | 关闭客户窗口里的新增合同入口 |
| `QQCPA/Views/ProjectManagement/ProjectWindow.xaml(.cs)` | 合同只读显示、客户多选下拉、5 个财务 Tab、保存/删除联动 |
| `QQCPA/Views/ProjectManagement/FlowWindow.xaml.cs` | 流程节点触发编号生成 |
| `QQCPA/Helpers/ContractFilter.cs` | 关键字搜索改读 `c.ContractNumber` |
| `QQCPA/Views/FinanceManagement/ContractFinanceDataSummaryPage.xaml.cs` | 汇总 SQL 改读存储编号 |
| `QQCPA.UITests/ContractProjectSchemaTests.cs` | 列存在 + 回填一致性 |
| `QQCPA.UITests/ProjectContractServiceTests.cs` | 自动建合同/同步/删除 |
| `QQCPA.UITests/ProjectNumberServiceTests.cs` | 项目/合同编号生成 |
| `QQCPA.UITests/ContractListQueryTests.cs` | 列表改读存储编号 |
| `QQCPA.UITests/ContractSelectTests.cs` | 移除“选择合同”用例，保留显示串用例 |
| `QQCPA.UITests/ProjectWindowBasicInfoTests.cs` | 客户控件由 ListBox 改为 ComboBox |

---

### Task 1: 数据库列、历史回填与 EF 映射

**Files:**
- Create: `database/contract-project-relation.sql`
- Create: `QQCPA.UITests/ContractProjectSchemaTests.cs`
- Modify: `QQCPA/Models/ContractBaseInfo.cs`
- Modify: `QQCPA/Data/SageLightDbContext.cs`

**Interfaces:**
- Produces: `ContractBaseInfo.ContractNumber`（`string?`，映射列）、`ContractBaseInfo.IsAutoCreated`（`bool`）

- [ ] **Step 1: 写失败的 schema 测试**

创建 `QQCPA.UITests/ContractProjectSchemaTests.cs`：

```csharp
using System;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ContractProjectSchemaTests
{
    public ContractProjectSchemaTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-CPS-01 ContractNumber / IsAutoCreated 列存在")]
    public void Columns_Exist()
    {
        using var db = new SageLightDbContext();
        var conn = db.Database.GetDbConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT
  COL_LENGTH('dbo.Contract_BaseInfo','ContractNumber'),
  COL_LENGTH('dbo.Contract_BaseInfo','IsAutoCreated')";
        using var reader = cmd.ExecuteReader();
        Assert.True(reader.Read());
        Assert.False(reader.IsDBNull(0), "Contract_BaseInfo.ContractNumber 列不存在");
        Assert.False(reader.IsDBNull(1), "Contract_BaseInfo.IsAutoCreated 列不存在");
    }

    [Fact(DisplayName = "TC-CPS-02 历史合同编号已回填且与列表 SQL 语义全量一致")]
    public void Backfill_MatchesContractListSql_ForAllRows()
    {
        using var db = new SageLightDbContext();
        var conn = db.Database.GetDbConnection();
        conn.Open();

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT COUNT(*) FROM dbo.Contract_BaseInfo WHERE ContractNumber IS NOT NULL";
            var backfilled = Convert.ToInt32(cmd.ExecuteScalar());
            Assert.True(backfilled > 19000, $"回填行数过少，疑似未执行回填：{backfilled}");
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"
;WITH calc AS (
    SELECT c.ContractID, c.ContractNumber,
           CASE WHEN nr.Expression IS NULL THEN NULL
                ELSE REPLACE(REPLACE(REPLACE(nr.Expression,
                    '{CustomerName}', ISNULL(cust.Name, '')),
                    '{Annual}', ISNULL(c.Annual, '')),
                    '{SequenceNumber}', ISNULL(NULLIF(c.SequenceNumber, ''), ''))
           END AS Expected
    FROM dbo.Contract_BaseInfo c
    OUTER APPLY (
        SELECT TOP 1 pn.Expression
        FROM dbo.Contract_NumberRule pn
        INNER JOIN dbo.Sys_Institution si ON pn.InstitutionID = si.InstitutionID
        WHERE pn.Annual = c.Annual
          AND CHARINDEX(',' + CAST(pn.InstitutionID AS nvarchar(20)) + ',',
                        ',' + ISNULL(c.InstitutionID, '') + ',') > 0
    ) nr
    OUTER APPLY (
        SELECT TOP 1 co.Name
        FROM dbo.Cust_Organization co
        WHERE co.CustID IN (
            SELECT TRY_CAST(s.value AS int)
            FROM STRING_SPLIT(ISNULL(c.Customers, ''), ',') s)
    ) cust
    WHERE c.ContractNumber IS NOT NULL
)
SELECT COUNT(*)
FROM calc
WHERE ISNULL(ContractNumber, '') <> ISNULL(Expected, '')";
            var mismatches = Convert.ToInt32(cmd.ExecuteScalar());
            Assert.Equal(0, mismatches);
        }
    }
}
```

> 备注：此测试是“回填结果与迁移 SQL 一致”的验收检查，不是对旧标量函数 `F_GetContracttNumber` 的等价证明。后者在客户记录缺失时返回 NULL，而回填按列表 SQL 的 `ISNULL(cust.Name,'')` 语义生成可用编号（库中 5 条）。由于编号生成后冻结，未来客户改名后该全表比对会失败；届时把测试改为“抽样已冻结的合同与历史备份比对”，而不是重算期望值。

- [ ] **Step 2: 运行测试确认失败**

Run:

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ContractProjectSchemaTests" -v minimal
```

Expected: TC-CPS-01 FAIL（两列为 NULL / 列不存在）。

- [ ] **Step 3: 写迁移脚本**

创建 `database/contract-project-relation.sql`：

```sql
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF COL_LENGTH('dbo.Contract_BaseInfo', 'ContractNumber') IS NULL
    ALTER TABLE dbo.Contract_BaseInfo ADD ContractNumber nvarchar(200) NULL;

IF COL_LENGTH('dbo.Contract_BaseInfo', 'IsAutoCreated') IS NULL
    ALTER TABLE dbo.Contract_BaseInfo ADD IsAutoCreated bit NOT NULL
        CONSTRAINT DF_Contract_BaseInfo_IsAutoCreated DEFAULT(0);
GO
-- GO 是必需的：DDL 与引用新列的 UPDATE 必须在不同批编译，
-- 否则 SQL Server 在编译期就报“列名无效”，整批（含 ALTER）都不执行。
-- 事务在同一 sqlcmd 会话中跨批保持，直到下面的 COMMIT。

;WITH calc AS (
    SELECT c.ContractID,
           CASE WHEN nr.Expression IS NULL THEN NULL
                ELSE REPLACE(REPLACE(REPLACE(nr.Expression,
                    '{CustomerName}', ISNULL(cust.Name, '')),
                    '{Annual}', ISNULL(c.Annual, '')),
                    '{SequenceNumber}', ISNULL(NULLIF(c.SequenceNumber, ''), ''))
           END AS NewNumber
    FROM dbo.Contract_BaseInfo c
    OUTER APPLY (
        SELECT TOP 1 pn.Expression
        FROM dbo.Contract_NumberRule pn
        INNER JOIN dbo.Sys_Institution si ON pn.InstitutionID = si.InstitutionID
        WHERE pn.Annual = c.Annual
          AND CHARINDEX(',' + CAST(pn.InstitutionID AS nvarchar(20)) + ',',
                        ',' + ISNULL(c.InstitutionID, '') + ',') > 0
    ) nr
    OUTER APPLY (
        SELECT TOP 1 co.Name
        FROM dbo.Cust_Organization co
        WHERE co.CustID IN (
            SELECT TRY_CAST(s.value AS int)
            FROM STRING_SPLIT(ISNULL(c.Customers, ''), ',') s)
    ) cust
    -- 自动创建合同在编号流程生成前本就允许为 NULL；重跑脚本不能把它冻住。
    WHERE c.ContractNumber IS NULL
      AND c.IsAutoCreated = 0
)
UPDATE c
SET ContractNumber = calc.NewNumber
FROM dbo.Contract_BaseInfo c
INNER JOIN calc ON calc.ContractID = c.ContractID;

COMMIT TRANSACTION;
```

- [ ] **Step 4: 给脚本加 UTF-8 BOM 并执行**

```bash
printf '\xEF\xBB\xBF' > /tmp/qqcpa-migration.sql
cat database/contract-project-relation.sql >> /tmp/qqcpa-migration.sql
mv /tmp/qqcpa-migration.sql database/contract-project-relation.sql
head -c 3 database/contract-project-relation.sql | xxd
```

Expected: `efbbbf`。

执行前备份（可重复执行）：

```bash
"/c/Program Files/Microsoft SQL Server/Client SDK/ODBC/170/Tools/Binn/sqlcmd" \
  -S localhost -U sa -P '1qaz!QAZ' -d sagelightdb \
  -Q "IF OBJECT_ID('dbo.Contract_BaseInfo_bak_20261020') IS NULL SELECT * INTO dbo.Contract_BaseInfo_bak_20261020 FROM dbo.Contract_BaseInfo;"
```

执行迁移：

```bash
"/c/Program Files/Microsoft SQL Server/Client SDK/ODBC/170/Tools/Binn/sqlcmd" \
  -S localhost -U sa -P '1qaz!QAZ' -d sagelightdb \
  -i "C:\Work\Project\QQCPA\database\contract-project-relation.sql"
```

- [ ] **Step 5: 更新 EF 模型**

在 `QQCPA/Models/ContractBaseInfo.cs` 中，把现有的 `ContractNumber` 属性块（当前为 `[StringLength(150)] [NotMapped]`）**整体替换**为：

```csharp
    /// <summary>
    /// 完整合同编号（生成后冻结）。历史数据由 database/contract-project-relation.sql 回填。
    /// </summary>
    [StringLength(200)]
    public string ContractNumber { get; set; }

    /// <summary>
    /// 是否由项目自动创建。1 = 系统自动创建，0 = 历史/手工合同。
    /// </summary>
    public bool IsAutoCreated { get; set; }
```

在 `QQCPA/Data/SageLightDbContext.cs` 的 `ContractBaseInfo` 配置块内补充：

```csharp
            entity.Property(e => e.ContractNumber).HasComment("完整合同编号（生成后冻结）");
            entity.Property(e => e.IsAutoCreated).HasComment("是否由项目自动创建");
```

- [ ] **Step 6: 运行测试确认通过**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ContractProjectSchemaTests" -v minimal
```

Expected: 2 passed。

- [ ] **Step 7: 提交**

```bash
git add database/contract-project-relation.sql QQCPA/Models/ContractBaseInfo.cs QQCPA/Data/SageLightDbContext.cs QQCPA.UITests/ContractProjectSchemaTests.cs
git commit -m "feat(contract): 新增合同编号/自动创建标识列并回填历史编号

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 2: ProjectContractService（自动建合同 / 同步 / 孤立删除）

**Files:**
- Create: `QQCPA/Services/ProjectContractService.cs`
- Create: `QQCPA.UITests/ProjectContractServiceTests.cs`

**Interfaces:**
- Produces:
  - `ContractBaseInfo? ProjectContractService.EnsureContractForProject(ProjBaseInfo project, SageLightDbContext db, int userId)`
  - `void ProjectContractService.SyncContractFromProject(ContractBaseInfo contract, ProjBaseInfo project)`
  - `bool ProjectContractService.TryDeleteOrphanAutoContract(int contractId, int excludeProjectId, SageLightDbContext db)`

- [ ] **Step 1: 写失败测试**

创建 `QQCPA.UITests/ProjectContractServiceTests.cs`：

```csharp
using System;
using System.Linq;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ProjectContractServiceTests : IDisposable
{
    private const string Prefix = "UITEST_PCS_";
    private readonly int _userId;

    public ProjectContractServiceTests()
    {
        TestConfigBootstrap.Ensure();
        BackendSession.LoginAsTestUser();
        _userId = Session.CurrentUser!.UserId;
        CleanupLeftovers();
    }

    private static ProjBaseInfo NewProject(string suffix, int contractId = 0) => new()
    {
        Name = Prefix + suffix,
        ContractId = contractId,
        ReferenceId = 1,
        InstitutionId = 1,
        ServiceTypeId = 1,
        Annual = "9999",
        Status = 0,
        CustomerIds = FirstCustomerId(),
        ServiceTargetIds = FirstCustomerId(),
        CreateTime = DateTime.Now,
        CreateUserId = Session.CurrentUser?.UserId
    };

    private static string FirstCustomerId()
    {
        using var db = new SageLightDbContext();
        return db.CustOrganizations.OrderBy(c => c.CustId)
            .Select(c => c.CustId).FirstOrDefault().ToString();
    }

    [Fact(DisplayName = "TC-PCS-01 新建项目自动创建镜像合同")]
    public void Ensure_NewProject_CreatesMirroredContract()
    {
        using var db = new SageLightDbContext();
        var project = NewProject(Guid.NewGuid().ToString("N")[..8]);
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();

        var contract = ProjectContractService.EnsureContractForProject(project, db, _userId);
        db.SaveChanges();

        Assert.NotNull(contract);
        Assert.Equal(contract!.ContractId, project.ContractId);
        Assert.True(contract.IsAutoCreated);
        Assert.Equal(project.Name, contract.Name);
        Assert.Equal(project.Annual, contract.Annual);
        Assert.Equal(project.InstitutionId.ToString(), contract.InstitutionId);
        Assert.Equal(project.CustomerIds, contract.Customers);
        Assert.Equal(project.ServiceTargetIds, contract.ServiceOrganization);
        Assert.Null(contract.ContractNumber);
    }

    [Fact(DisplayName = "TC-PCS-02 修改项目只同步自动合同")]
    public void Ensure_ExistingAutoContract_Syncs()
    {
        using var db = new SageLightDbContext();
        var project = NewProject(Guid.NewGuid().ToString("N")[..8]);
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        var contract = ProjectContractService.EnsureContractForProject(project, db, _userId)!;
        db.SaveChanges();

        project.Name = "同步后的名称";
        db.SaveChanges();
        ProjectContractService.EnsureContractForProject(project, db, _userId);
        db.SaveChanges();

        using var verify = new SageLightDbContext();
        Assert.Equal("同步后的名称",
            verify.ContractBaseInfos.Find(contract.ContractId)!.Name);
    }

    [Fact(DisplayName = "TC-PCS-03 历史合同不被项目修改同步")]
    public void Ensure_HistoricalContract_NotModified()
    {
        using var db = new SageLightDbContext();
        var historical = new ContractBaseInfo
        {
            Name = "历史合同",
            IsAutoCreated = false,
            InstitutionId = "1",
            Annual = "9999",
            Status = 0,
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.ContractBaseInfos.Add(historical);
        db.SaveChanges();

        var project = NewProject(Guid.NewGuid().ToString("N")[..8], historical.ContractId);
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();

        project.Name = "项目改名";
        db.SaveChanges();
        ProjectContractService.EnsureContractForProject(project, db, _userId);
        db.SaveChanges();

        using var verify = new SageLightDbContext();
        Assert.Equal("历史合同", verify.ContractBaseInfos.Find(historical.ContractId)!.Name);
    }

    [Fact(DisplayName = "TC-PCS-04 删除孤立自动合同；有财务数据时保留")]
    public void DeleteOrphanAutoContract_Rules()
    {
        using var db = new SageLightDbContext();
        var project = NewProject(Guid.NewGuid().ToString("N")[..8]);
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        var contract = ProjectContractService.EnsureContractForProject(project, db, _userId)!;
        db.SaveChanges();

        db.ContractReceiveables.Add(new ContractReceiveable
        {
            ContractId = contract.ContractId, Title = "应收", Amount = 1m, CreateTime = DateTime.Now
        });
        db.SaveChanges();
        Assert.False(ProjectContractService.TryDeleteOrphanAutoContract(
            contract.ContractId, project.ProjectId, db));

        db.ContractReceiveables.RemoveRange(
            db.ContractReceiveables.Where(r => r.ContractId == contract.ContractId));
        db.SaveChanges();

        Assert.True(ProjectContractService.TryDeleteOrphanAutoContract(
            contract.ContractId, project.ProjectId, db));
        Assert.Null(new SageLightDbContext().ContractBaseInfos.Find(contract.ContractId));
    }

    public void Dispose()
    {
        using var db = new SageLightDbContext();
        var projects = db.ProjBaseInfos.Where(p => p.Name.StartsWith(Prefix)).ToList();
        var contractIds = projects.Select(p => p.ContractId).Where(id => id > 0).Distinct().ToList();
        db.ProjBaseInfos.RemoveRange(projects);
        foreach (var id in contractIds)
        {
            var c = db.ContractBaseInfos.Find(id);
            if (c != null) db.ContractBaseInfos.Remove(c);
        }
        db.SaveChanges();
    }

    private static void CleanupLeftovers()
    {
        using var db = new SageLightDbContext();
        var projects = db.ProjBaseInfos.Where(p => p.Name.StartsWith(Prefix)).ToList();
        var contractIds = projects.Select(p => p.ContractId).Where(id => id > 0).Distinct().ToList();
        db.ProjBaseInfos.RemoveRange(projects);
        foreach (var id in contractIds)
        {
            var c = db.ContractBaseInfos.Find(id);
            if (c != null) db.ContractBaseInfos.Remove(c);
        }
        db.SaveChanges();
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectContractServiceTests" -v minimal
```

Expected: 编译失败，`ProjectContractService` 不存在。

- [ ] **Step 3: 实现服务**

创建 `QQCPA/Services/ProjectContractService.cs`：

```csharp
using System;
using System.Linq;
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Models;

namespace QQCPA.Services;

/// <summary>
/// 项目与自动合同的联动：创建、单向同步、孤立合同删除。
/// 历史合同（IsAutoCreated = false）永远不会被同步或自动删除。
/// </summary>
public static class ProjectContractService
{
    public static ContractBaseInfo? EnsureContractForProject(
        ProjBaseInfo project, SageLightDbContext db, int userId)
    {
        if (project == null) throw new ArgumentNullException(nameof(project));

        if (project.ContractId > 0)
        {
            var existing = db.ContractBaseInfos.Find(project.ContractId);
            if (existing != null)
            {
                if (existing.IsAutoCreated)
                    SyncContractFromProject(existing, project);
                return existing;
            }
            // 悬空引用：按未挂合同处理，继续创建。
        }

        var contract = new ContractBaseInfo
        {
            Name = project.Name,
            Annual = project.Annual,
            InstitutionId = project.InstitutionId.ToString(),
            Customers = project.CustomerIds,
            ServiceOrganization = project.ServiceTargetIds,
            ChannelId = project.ChannelId,
            SalesUserId = project.SalesUserId?.ToString(),
            BeginDate = project.BeginTime,
            EndDate = project.FinishTime ?? project.CompleteTime,
            Description = project.Description,
            Status = ResolveStatus("Latent", 206),
            IsAutoCreated = true,
            CreateTime = DateTime.Now,
            CreateUserId = userId > 0 ? userId : null
        };
        db.ContractBaseInfos.Add(contract);
        db.SaveChanges();
        project.ContractId = contract.ContractId;
        return contract;
    }

    public static void SyncContractFromProject(ContractBaseInfo contract, ProjBaseInfo project)
    {
        if (contract == null || project == null || !contract.IsAutoCreated) return;

        contract.Name = project.Name;
        contract.Annual = project.Annual;
        contract.InstitutionId = project.InstitutionId.ToString();
        contract.Customers = project.CustomerIds;
        contract.ServiceOrganization = project.ServiceTargetIds;
        contract.ChannelId = project.ChannelId;
        contract.SalesUserId = project.SalesUserId?.ToString();
        contract.BeginDate = project.BeginTime;
        contract.EndDate = project.FinishTime ?? project.CompleteTime;
        contract.Description = project.Description;
    }

    public static bool TryDeleteOrphanAutoContract(
        int contractId, int excludeProjectId, SageLightDbContext db)
    {
        if (contractId <= 0) return false;

        var contract = db.ContractBaseInfos.Find(contractId);
        if (contract == null || !contract.IsAutoCreated) return false;

        if (db.ProjBaseInfos.Any(p =>
                p.ContractId == contractId && p.ProjectId != excludeProjectId))
            return false;

        if (db.ContractReceiveables.Any(r => r.ContractId == contractId)) return false;
        if (db.ContractPayables.Any(p => p.ContractId == contractId)) return false;
        if (db.FinaHasReceiveds.Any(h => h.ContractId == contractId)) return false;
        if (db.FinaHasPayables.Any(h => h.ContractId == contractId)) return false;
        if (db.FinaInvoices.Any(i => i.ContractId == contractId)) return false;

        db.ContractBaseInfos.Remove(contract);
        db.SaveChanges();
        return true;
    }

    private static short ResolveStatus(string key, short fallback)
    {
        try
        {
            return DataConfigModel.Instance.ContractStatus.TryGetValue(key, out var value)
                ? value
                : fallback;
        }
        catch
        {
            return fallback;
        }
    }
}
```

- [ ] **Step 4: 运行测试确认通过**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectContractServiceTests" -v minimal
```

Expected: 4 passed。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/ProjectContractService.cs QQCPA.UITests/ProjectContractServiceTests.cs
git commit -m "feat(project): 新增项目自动创建/同步/删除合同服务

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 3: ProjectNumberService（项目编号 + 合同编号）

**Files:**
- Create: `QQCPA/Services/ProjectNumberService.cs`
- Create: `QQCPA.UITests/ProjectNumberServiceTests.cs`

**Interfaces:**
- Produces:
  - `NumberGenerationResult ProjectNumberService.GenerateForProject(int projectId)`
  - `NumberGenerationResult ProjectNumberService.GenerateForProjectByTransationGuid(string transationGuid)`
  - `NumberGenerationResult ProjectNumberService.GenerateContractNumber(int contractId)`
  - `NumberGenerationResult` 属性：`Success`、`ProjectNumber`、`ContractNumber`、`ErrorMessage`

- [ ] **Step 1: 写失败测试**

创建 `QQCPA.UITests/ProjectNumberServiceTests.cs`：

```csharp
using System;
using System.Linq;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ProjectNumberServiceTests : IDisposable
{
    private const string TempAnnual = "9999";
    private const string Prefix = "UITEST_PNS_";
    private readonly int _userId;

    public ProjectNumberServiceTests()
    {
        TestConfigBootstrap.Ensure();
        BackendSession.LoginAsTestUser();
        _userId = Session.CurrentUser!.UserId;
        Cleanup();
        SeedRules();
    }

    [Fact(DisplayName = "TC-PNS-01 流程编号生成写入项目与合同")]
    public void Generate_AssignsProjectAndContractNumbers()
    {
        using var db = new SageLightDbContext();
        var project = new ProjBaseInfo
        {
            Name = Prefix + Guid.NewGuid().ToString("N")[..8],
            ContractId = 0,
            ReferenceId = 1,
            InstitutionId = 1,
            ServiceTypeId = 1,
            Annual = TempAnnual,
            Status = 0,
            CustomerIds = FirstCustomerId(),
            ServiceTargetIds = FirstCustomerId(),
            TransationGuid = Guid.NewGuid().ToString().ToUpper(),
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        var contract = ProjectContractService.EnsureContractForProject(project, db, _userId)!;
        db.SaveChanges();

        var result = ProjectNumberService.GenerateForProject(project.ProjectId);

        Assert.True(result.Success, result.ErrorMessage);
        using var verify = new SageLightDbContext();
        var p = verify.ProjBaseInfos.Find(project.ProjectId)!;
        Assert.Equal("0001", p.SequenceNumber!.Trim());
        Assert.Contains("0001", p.ProjectNumber);

        var c = verify.ContractBaseInfos.Find(contract.ContractId)!;
        Assert.Equal("0001", c.SequenceNumber!.Trim());
        Assert.False(string.IsNullOrWhiteSpace(c.ContractNumber));
        Assert.Contains("0001", c.ContractNumber);
    }

    [Fact(DisplayName = "TC-PNS-02 重复生成幂等，不递增序号")]
    public void Generate_IsIdempotent()
    {
        using var db = new SageLightDbContext();
        var project = new ProjBaseInfo
        {
            Name = Prefix + Guid.NewGuid().ToString("N")[..8],
            ContractId = 0,
            ReferenceId = 1,
            InstitutionId = 1,
            ServiceTypeId = 1,
            Annual = TempAnnual,
            Status = 0,
            CustomerIds = FirstCustomerId(),
            ServiceTargetIds = FirstCustomerId(),
            TransationGuid = Guid.NewGuid().ToString().ToUpper(),
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        ProjectContractService.EnsureContractForProject(project, db, _userId);
        db.SaveChanges();

        var first = ProjectNumberService.GenerateForProject(project.ProjectId);
        var second = ProjectNumberService.GenerateForProject(project.ProjectId);

        Assert.True(first.Success, first.ErrorMessage);
        Assert.True(second.Success, second.ErrorMessage);
        using var verify = new SageLightDbContext();
        var p = verify.ProjBaseInfos.Find(project.ProjectId)!;
        Assert.Equal("0001", p.SequenceNumber!.Trim());
    }

    public void Dispose() => Cleanup();

    private void SeedRules()
    {
        using var db = new SageLightDbContext();
        db.Database.ExecuteSqlRaw(
            "DELETE FROM dbo.Proj_NumberRule WHERE Annual = {0}", TempAnnual);
        db.ProjNumberRules.Add(new ProjNumberRule
        {
            ReferenceId = 1,
            InstitutionId = 1,
            Annual = TempAnnual,
            ServiceTypeId = 1,
            MarkName = "T",
            DigitCapacity = 4,
            InitialNumber = 1,
            SequenceNumber = 0,
            ReserveNumber = "",
            Expression = "{Reference}{Institution}[{MarkName}][{Annual}]{SequenceNumber}"
        });
        db.SaveChanges();

        db.Database.ExecuteSqlRaw(
            "DELETE FROM dbo.Contract_NumberRule WHERE Annual = {0}", TempAnnual);
        db.Database.ExecuteSqlRaw(
            @"INSERT INTO dbo.Contract_NumberRule
              (InstitutionID, Annual, DigitCapacity, InitialNumber, SequenceNumber, ReserveNumber, Expression)
              VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6})",
            1, TempAnnual, 4, 1, 0, "", "{CustomerName}[{Annual}]{SequenceNumber}");
    }

    private static string FirstCustomerId()
    {
        using var db = new SageLightDbContext();
        return db.CustOrganizations.OrderBy(c => c.CustId)
            .Select(c => c.CustId).FirstOrDefault().ToString();
    }

    private static void Cleanup()
    {
        using var db = new SageLightDbContext();
        var projects = db.ProjBaseInfos.Where(p => p.Name.StartsWith(Prefix)).ToList();
        var contractIds = projects.Select(p => p.ContractId).Where(id => id > 0).Distinct().ToList();
        db.ProjBaseInfos.RemoveRange(projects);
        foreach (var id in contractIds)
        {
            var c = db.ContractBaseInfos.Find(id);
            if (c != null) db.ContractBaseInfos.Remove(c);
        }
        db.SaveChanges();

        db.Database.ExecuteSqlRaw(
            "DELETE FROM dbo.Proj_NumberRule WHERE Annual = {0}", TempAnnual);
        db.Database.ExecuteSqlRaw(
            "DELETE FROM dbo.Contract_NumberRule WHERE Annual = {0}", TempAnnual);
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectNumberServiceTests" -v minimal
```

Expected: 编译失败，`ProjectNumberService` 不存在。

- [ ] **Step 3: 实现服务**

创建 `QQCPA/Services/ProjectNumberService.cs`：

```csharp
using System;
using System.Data;
using System.Data.Common;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Models;

namespace QQCPA.Services;

/// <summary>编号生成结果。</summary>
public sealed class NumberGenerationResult
{
    public bool Success { get; private init; }
    public string? ProjectNumber { get; private init; }
    public string? ContractNumber { get; private init; }
    public string? ErrorMessage { get; private init; }

    public static NumberGenerationResult Ok(string? projectNumber, string? contractNumber) => new()
    {
        Success = true,
        ProjectNumber = projectNumber,
        ContractNumber = contractNumber
    };

    public static NumberGenerationResult Fail(string message, string? projectNumber = null) => new()
    {
        Success = false,
        ErrorMessage = message,
        ProjectNumber = projectNumber
    };
}

public static class ProjectNumberService
{
    public static NumberGenerationResult GenerateForProjectByTransationGuid(string transationGuid)
    {
        if (string.IsNullOrWhiteSpace(transationGuid))
            return NumberGenerationResult.Fail("项目流程标识为空，无法生成编号");

        using var db = new SageLightDbContext();
        var project = db.ProjBaseInfos.FirstOrDefault(p => p.TransationGuid == transationGuid);
        if (project == null)
            return NumberGenerationResult.Fail("未找到流程对应的项目");

        return GenerateForProject(project.ProjectId);
    }

    public static NumberGenerationResult GenerateForProject(int projectId)
    {
        using var db = new SageLightDbContext();
        var project = db.ProjBaseInfos.Find(projectId);
        if (project == null)
            return NumberGenerationResult.Fail("项目不存在");

        var projectNumber = project.ProjectNumber;

        if (string.IsNullOrWhiteSpace(project.SequenceNumber))
        {
            // spGenerateProjectNumber 用 IS NOT NULL 判断是否已生成，空串会被误判。
            if (project.SequenceNumber != null)
            {
                project.SequenceNumber = null;
                db.SaveChanges();
            }

            ExecuteNumberProc(db, "dbo.spGenerateProjectNumber",
                "@TransationGUID", project.TransationGuid);
            db.Entry(project).Reload();

            if (string.IsNullOrWhiteSpace(project.SequenceNumber))
                return NumberGenerationResult.Fail(
                    "未配置项目编号规则（Proj_NumberRule），项目编号未生成", projectNumber);

            projectNumber = project.ProjectNumber;
        }

        string? contractNumber = null;
        if (project.ContractId > 0)
        {
            var contractResult = GenerateContractNumber(project.ContractId);
            if (!contractResult.Success)
                return NumberGenerationResult.Fail(
                    contractResult.ErrorMessage ?? "合同编号生成失败", projectNumber);
            contractNumber = contractResult.ContractNumber;
        }

        return NumberGenerationResult.Ok(projectNumber, contractNumber);
    }

    public static NumberGenerationResult GenerateContractNumber(int contractId)
    {
        using var db = new SageLightDbContext();
        var contract = db.ContractBaseInfos.Find(contractId);
        if (contract == null)
            return NumberGenerationResult.Fail("合同不存在");

        if (!contract.IsAutoCreated)
            return NumberGenerationResult.Ok(null, contract.ContractNumber);

        if (!string.IsNullOrWhiteSpace(contract.ContractNumber))
            return NumberGenerationResult.Ok(null, contract.ContractNumber);

        if (!string.IsNullOrWhiteSpace(contract.SequenceNumber))
        {
            contract.ContractNumber = QueryContractNumber(db, contractId);
            db.SaveChanges();
            return NumberGenerationResult.Ok(null, contract.ContractNumber);
        }

        ExecuteNumberProc(db, "dbo.spGenerateContractNumber",
            "@ContractID", contractId);
        db.Entry(contract).Reload();

        if (string.IsNullOrWhiteSpace(contract.SequenceNumber))
            return NumberGenerationResult.Fail(
                "未配置合同编号规则（Contract_NumberRule），合同编号未生成");

        contract.ContractNumber = QueryContractNumber(db, contractId);
        var project = db.ProjBaseInfos.FirstOrDefault(p => p.ContractId == contractId);
        if (project != null)
            contract.Name = project.Name;
        contract.Status = ResolveStatus("Activity", 208);
        db.SaveChanges();

        return NumberGenerationResult.Ok(null, contract.ContractNumber);
    }

    private static void ExecuteNumberProc(
        SageLightDbContext db, string procName, string idParamName, object? idValue)
    {
        using var tx = db.Database.BeginTransaction(IsolationLevel.Serializable);
        var conn = db.Database.GetDbConnection();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = db.Database.CurrentTransaction!.GetDbTransaction();
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandText = procName;

        var id = cmd.CreateParameter();
        id.ParameterName = idParamName;
        id.Value = idValue ?? DBNull.Value;
        cmd.Parameters.Add(id);

        var ret = cmd.CreateParameter();
        ret.ParameterName = "@RETURN";
        ret.DbType = DbType.Int32;
        ret.Direction = ParameterDirection.Output;
        cmd.Parameters.Add(ret);

        cmd.ExecuteNonQuery();
        tx.Commit();
    }

    private static string? QueryContractNumber(SageLightDbContext db, int contractId)
    {
        var conn = db.Database.GetDbConnection();
        var shouldClose = conn.State != ConnectionState.Open;
        if (shouldClose) conn.Open();
        try
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT dbo.F_GetContracttNumber(@ContractID)";
            var p = cmd.CreateParameter();
            p.ParameterName = "@ContractID";
            p.Value = contractId;
            cmd.Parameters.Add(p);
            return cmd.ExecuteScalar() as string;
        }
        finally
        {
            if (shouldClose) conn.Close();
        }
    }

    private static short ResolveStatus(string key, short fallback)
    {
        try
        {
            return DataConfigModel.Instance.ContractStatus.TryGetValue(key, out var value)
                ? value
                : fallback;
        }
        catch
        {
            return fallback;
        }
    }
}
```

- [ ] **Step 4: 运行测试确认通过**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectNumberServiceTests" -v minimal
```

Expected: 2 passed。若失败，先检查 `Proj_NumberRule` / `Contract_NumberRule` 的临时规则是否被清理干净，再重跑。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/ProjectNumberService.cs QQCPA.UITests/ProjectNumberServiceTests.cs
git commit -m "feat(project): 流程编号生成服务（项目编号+合同编号）

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 4: FlowWindow 在 isCreateNumber 节点触发生成

**Files:**
- Modify: `QQCPA/Views/ProjectManagement/FlowWindow.xaml.cs`
- Modify: `QQCPA.UITests/ProjectNumberServiceTests.cs`

**Interfaces:**
- Consumes: `ProjectNumberService.GenerateForProjectByTransationGuid(string)`
- Produces: `public static bool FlowWindow.ShouldGenerateNumberForNode(FlowNode? node)`

- [ ] **Step 1: 写失败测试**

在 `QQCPA.UITests/ProjectNumberServiceTests.cs` 中追加：

```csharp
    [Fact(DisplayName = "TC-PNS-03 只有 isCreateNumber 节点触发生成")]
    public void ShouldGenerate_OnlyWhenNodeFlagSet()
    {
        Assert.True(QQCPA.Views.ProjectManagement.FlowWindow.ShouldGenerateNumberForNode(
            new FlowNode { IsCreateNumber = true }));
        Assert.False(QQCPA.Views.ProjectManagement.FlowWindow.ShouldGenerateNumberForNode(
            new FlowNode { IsCreateNumber = false }));
        Assert.False(QQCPA.Views.ProjectManagement.FlowWindow.ShouldGenerateNumberForNode(null));
    }
```

- [ ] **Step 2: 运行测试确认失败**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectNumberServiceTests" -v minimal
```

Expected: 编译失败，`ShouldGenerateNumberForNode` 不存在。

- [ ] **Step 3: 实现触发**

在 `QQCPA/Views/ProjectManagement/FlowWindow.xaml.cs`：

1. 文件顶部补 `using QQCPA.Services;`（若已有则跳过）。
2. 在 `ExecuteStart` 的 `SyncRecordStatus(...)` 与紧随其后的 `_db.SaveChanges();` 之后、`IsSuccessStart = true;` 之前加入：

```csharp
            GenerateNumbersIfNeeded(startNode);
```

3. 在 `ExecuteGoto` 中，把 `var nextNode = _db.FlowNodes.Find(nextNodeId.Value);` 移到 `if` 分支外声明：

```csharp
            FlowNode? enteredNode = null;
            if (nextNodeId.HasValue && nextNodeId.Value > 0)
            {
                currentTrans.IsCurrentDeal = false;

                enteredNode = _db.FlowNodes.Find(nextNodeId.Value);
                var newTrans = new FlowDealTransation
                {
                    TransationGuid = _transationGuid,
                    FlowId = currentTrans.FlowId,
                    NodeId = nextNodeId.Value,
                    PreviousTransationId = currentTrans.TransationId,
                    IsCurrentDeal = true,
                    DealFlag = 0,
                    DealUser = "",
                    ToDoUser = string.Join(",", GetNodeDealUserIds(enteredNode)),
                    CreateTime = DateTime.Now,
                    CreateUserId = Session.CurrentUser?.UserId
                };
                _db.FlowDealTransations.Add(newTrans);
            }
```

4. 在 `ExecuteGoto` 的 `SyncRecordStatus(...)` 与紧随其后的 `_db.SaveChanges();` 之后、`IsSuccessGoto = true;` 之前加入：

```csharp
            GenerateNumbersIfNeeded(enteredNode);
```

5. 在类内新增：

```csharp
    /// <summary>只有进入 isCreateNumber 节点的流转才生成编号。</summary>
    public static bool ShouldGenerateNumberForNode(FlowNode? node)
        => node?.IsCreateNumber == true;

    private void GenerateNumbersIfNeeded(FlowNode? node)
    {
        if (!ShouldGenerateNumberForNode(node)) return;

        var result = ProjectNumberService.GenerateForProjectByTransationGuid(_transationGuid);
        if (!result.Success && !string.IsNullOrWhiteSpace(result.ErrorMessage))
        {
            MessageBox.Show(result.ErrorMessage, "编号生成",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
```

- [ ] **Step 4: 运行测试确认通过**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectNumberServiceTests" -v minimal
```

Expected: 3 passed。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Views/ProjectManagement/FlowWindow.xaml.cs QQCPA.UITests/ProjectNumberServiceTests.cs
git commit -m "feat(project): 流程进入编号节点时自动生成项目/合同编号

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 5: 财务 Tab 公共基类与行模型

**Files:**
- Create: `QQCPA/Controls/Finance/ContractFinanceTabBase.cs`
- Create: `QQCPA/Controls/Finance/FinanceTabRows.cs`

**Interfaces:**
- Produces:
  - `ContractFinanceTabBase`：`ContractId`、`DefaultProjectId`、`IsReadOnly` 依赖属性；`Load()`、`HasUnsavedChanges`、`CancelEdit()`；受保护权限方法。
  - `ReceiveableRow`、`PayableRow` 视图模型。

- [ ] **Step 1: 写基类**

创建 `QQCPA/Controls/Finance/ContractFinanceTabBase.cs`：

```csharp
using System.Windows;
using System.Windows.Controls;
using QQCPA.Helpers;

namespace QQCPA.Controls.Finance;

/// <summary>
/// 财务 Tab 的公共基类：合同 ID、默认项目、只读模式、权限与编辑状态接口。
/// 不标 abstract，因为 WPF XAML 的根元素需要可实例化的类型。
/// </summary>
public class ContractFinanceTabBase : UserControl
{
    public static readonly DependencyProperty ContractIdProperty = DependencyProperty.Register(
        nameof(ContractId), typeof(int), typeof(ContractFinanceTabBase),
        new PropertyMetadata(0));

    public int ContractId
    {
        get => (int)GetValue(ContractIdProperty);
        set => SetValue(ContractIdProperty, value);
    }

    public static readonly DependencyProperty DefaultProjectIdProperty =
        DependencyProperty.Register(
            nameof(DefaultProjectId), typeof(int?), typeof(ContractFinanceTabBase),
            new PropertyMetadata(null));

    public int? DefaultProjectId
    {
        get => (int?)GetValue(DefaultProjectIdProperty);
        set => SetValue(DefaultProjectIdProperty, value);
    }

    public static readonly DependencyProperty IsReadOnlyProperty = DependencyProperty.Register(
        nameof(IsReadOnly), typeof(bool), typeof(ContractFinanceTabBase),
        new PropertyMetadata(false, OnIsReadOnlyChanged));

    public bool IsReadOnly
    {
        get => (bool)GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    private static void OnIsReadOnlyChanged(
        DependencyObject d, DependencyPropertyChangedEventArgs e)
        => (d as ContractFinanceTabBase)?.ApplyReadOnly((bool)e.NewValue);

    protected virtual void ApplyReadOnly(bool readOnly) { }

    public virtual void Load() { }

    public virtual bool HasUnsavedChanges => false;

    public virtual void CancelEdit() { }

    protected int CurrentUserId => Session.CurrentUser?.UserId ?? 0;

    protected bool PermissionBypassed => Session.CurrentUser == null;

    protected bool HasCreate(string moduleId)
        => PermissionBypassed || Session.CanCreate(moduleId);

    protected bool HasModify(string moduleId)
        => PermissionBypassed || Session.CanModify(moduleId);

    protected bool HasDelete(string moduleId)
        => PermissionBypassed || Session.CanDelete(moduleId);
}
```

- [ ] **Step 2: 写行模型**

创建 `QQCPA/Controls/Finance/FinanceTabRows.cs`：

```csharp
using System;
using QQCPA.Models;

namespace QQCPA.Controls.Finance;

public sealed class ReceiveableRow
{
    public ContractReceiveable Source { get; init; } = new();
    public string Title => Source.Title ?? "";
    public string ProjectDisplay { get; init; } = "";
    public decimal? Amount => Source.Amount;
    public DateTime? BeginTime => Source.BeginTime;
    public DateTime? EndTime => Source.EndTime;
    public string ReceiveableTypeDisplay { get; init; } = "";
    public string Description => Source.Description ?? "";
}

public sealed class PayableRow
{
    public ContractPayable Source { get; init; } = new();
    public string Title => Source.Title ?? "";
    public string ProjectDisplay { get; init; } = "";
    public decimal? Amount => Source.Amount;
    public string AccountPayableTypeDisplay { get; init; } = "";
    public string AccountPayableWayDisplay { get; init; } = "";
    public string Description => Source.Description ?? "";
}
```

- [ ] **Step 3: 构建确认编译**

```bash
dotnet build QQCPA/QQCPA.csproj -v minimal
```

Expected: 0 errors。

- [ ] **Step 4: 提交**

```bash
git add QQCPA/Controls/Finance/ContractFinanceTabBase.cs QQCPA/Controls/Finance/FinanceTabRows.cs
git commit -m "feat(finance): 财务 Tab 公共基类与行模型

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 6: ReceiveableTabControl（应收，可编辑）

**Files:**
- Create: `QQCPA/Controls/Finance/ReceiveableTabControl.xaml`
- Create: `QQCPA/Controls/Finance/ReceiveableTabControl.xaml.cs`

**Interfaces:**
- Consumes: `ContractFinanceService.ListReceiveables/SaveReceiveable/DeleteReceiveable/ValidateReceiveable`
- Produces: 可供两个窗口托管的应收 Tab 控件。

- [ ] **Step 1: 写 XAML**

创建 `QQCPA/Controls/Finance/ReceiveableTabControl.xaml`：

```xml
<finance:ContractFinanceTabBase
    x:Class="QQCPA.Controls.Finance.ReceiveableTabControl"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:dx="http://schemas.devexpress.com/winfx/2008/xaml/core"
    xmlns:dxe="http://schemas.devexpress.com/winfx/2008/xaml/editors"
    xmlns:dxg="http://schemas.devexpress.com/winfx/2008/xaml/grid"
    xmlns:finance="clr-namespace:QQCPA.Controls.Finance">
    <Grid>
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
        </Grid.RowDefinitions>

        <Border x:Name="ToolbarBorder" Grid.Row="0" Background="#FFF0F0F0"
                BorderBrush="#FFD0D0D0" BorderThickness="0,0,0,1" Padding="4,3">
            <StackPanel Orientation="Horizontal">
                <dx:SimpleButton x:Name="btnCreate" Content="新增" Width="72" Height="26"
                                 Margin="2,0" Click="BtnCreate_Click"/>
                <dx:SimpleButton x:Name="btnModify" Content="修改" Width="72" Height="26"
                                 Margin="2,0" Click="BtnModify_Click"/>
                <dx:SimpleButton x:Name="btnDelete" Content="删除" Width="72" Height="26"
                                 Margin="2,0" Click="BtnDelete_Click"/>
                <Separator Margin="6,2" Width="1" Background="#FFD0D0D0"/>
                <dx:SimpleButton x:Name="btnSave" Content="保存" Width="72" Height="26"
                                 Margin="2,0" IsEnabled="False" Click="BtnSave_Click"/>
                <dx:SimpleButton x:Name="btnCancel" Content="取消" Width="72" Height="26"
                                 Margin="2,0" IsEnabled="False" Click="BtnCancel_Click"/>
            </StackPanel>
        </Border>

        <dxg:GridControl x:Name="gridReceiveable" Grid.Row="1" Margin="5">
            <dxg:GridControl.View>
                <dxg:TableView ShowGroupPanel="False" AllowEditing="False"
                               NavigationStyle="Row" ShowIndicator="False"
                               FocusedRowChanged="Grid_FocusedRowChanged"/>
            </dxg:GridControl.View>
            <dxg:GridControl.Columns>
                <dxg:GridColumn FieldName="Title" Header="应收内容" Width="180"/>
                <dxg:GridColumn FieldName="ProjectDisplay" Header="项目" Width="180"/>
                <dxg:GridColumn FieldName="Amount" Header="金额" Width="120">
                    <dxg:GridColumn.EditSettings>
                        <dxe:TextEditSettings DisplayFormat="N2"/>
                    </dxg:GridColumn.EditSettings>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="BeginTime" Header="开始时间" Width="100">
                    <dxg:GridColumn.EditSettings>
                        <dxe:DateEditSettings DisplayFormat="yyyy-MM-dd"/>
                    </dxg:GridColumn.EditSettings>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="EndTime" Header="结束时间" Width="100">
                    <dxg:GridColumn.EditSettings>
                        <dxe:DateEditSettings DisplayFormat="yyyy-MM-dd"/>
                    </dxg:GridColumn.EditSettings>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="ReceiveableTypeDisplay" Header="收款类型" Width="100"/>
                <dxg:GridColumn FieldName="Description" Header="说明" Width="200"/>
            </dxg:GridControl.Columns>
        </dxg:GridControl>

        <Grid x:Name="EditForm" Grid.Row="2" Margin="10,6">
            <Grid.RowDefinitions>
                <RowDefinition Height="Auto"/><RowDefinition Height="Auto"/>
                <RowDefinition Height="Auto"/><RowDefinition Height="Auto"/>
            </Grid.RowDefinitions>
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="80"/><ColumnDefinition Width="*"/>
                <ColumnDefinition Width="80"/><ColumnDefinition Width="*"/>
            </Grid.ColumnDefinitions>

            <TextBlock Grid.Row="0" Grid.Column="0" Text="*应收内容"
                       VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:TextEdit Grid.Row="0" Grid.Column="1" x:Name="txtTitle"
                          Height="26" Margin="4,4" IsEnabled="False"/>

            <TextBlock Grid.Row="0" Grid.Column="2" Text="*项目"
                       VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <Grid Grid.Row="0" Grid.Column="3" Margin="4,4">
                <dxe:TextEdit x:Name="txtProjectName" Height="26" IsEnabled="False"/>
                <dx:SimpleButton x:Name="btnSelectProject" Width="24" Height="24"
                                 HorizontalAlignment="Right" IsEnabled="False"
                                 Click="BtnSelectProject_Click"/>
            </Grid>

            <TextBlock Grid.Row="1" Grid.Column="0" Text="*金额"
                       VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:TextEdit Grid.Row="1" Grid.Column="1" x:Name="txtAmount"
                          Height="26" Margin="4,4" IsEnabled="False"/>

            <TextBlock Grid.Row="1" Grid.Column="2" Text="收款类型"
                       VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:ComboBoxEdit Grid.Row="1" Grid.Column="3" x:Name="cmbType"
                              Height="26" Margin="4,4" IsTextEditable="False" IsEnabled="False"/>

            <TextBlock Grid.Row="2" Grid.Column="0" Text="开始时间"
                       VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:DateEdit Grid.Row="2" Grid.Column="1" x:Name="datBegin"
                          Height="26" Margin="4,4" AllowNullInput="True" IsEnabled="False"/>

            <TextBlock Grid.Row="2" Grid.Column="2" Text="结束时间"
                       VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:DateEdit Grid.Row="2" Grid.Column="3" x:Name="datEnd"
                          Height="26" Margin="4,4" AllowNullInput="True" IsEnabled="False"/>

            <TextBlock Grid.Row="3" Grid.Column="0" Text="说明"
                       VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:TextEdit Grid.Row="3" Grid.Column="1" Grid.ColumnSpan="3" x:Name="txtDescription"
                          Height="26" Margin="4,4" IsEnabled="False"/>
        </Grid>
    </Grid>
</finance:ContractFinanceTabBase>
```

- [ ] **Step 2: 写代码**

创建 `QQCPA/Controls/Finance/ReceiveableTabControl.xaml.cs`：

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DevExpress.Xpf.Core;
using DevExpress.Xpf.Editors;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.CustomerManagement;

namespace QQCPA.Controls.Finance;

public partial class ReceiveableTabControl : ContractFinanceTabBase
{
    private const string ModuleId = "002002002";

    private bool _editing;
    private bool _isNew;
    private int _editId;
    private int? _projectId;
    private List<SysDictionary> _types = new();
    private bool _dictionariesLoaded;

    public ReceiveableTabControl()
    {
        InitializeComponent();
        ApplyToolbarIcons();
        ApplyPermissions();
        SetFormEnabled(false);
    }

    public override bool HasUnsavedChanges => _editing;

    public override void CancelEdit()
    {
        _editing = false;
        SetFormEnabled(false);
        ClearForm();
        SetToolbarState();
    }

    public override void Load()
    {
        if (ContractId <= 0)
        {
            gridReceiveable.ItemsSource = null;
            return;
        }

        EnsureDictionaries();
        var list = ContractFinanceService.ListReceiveables(ContractId);
        var projects = LoadProjectDisplayMap();
        var types = _types.ToDictionary(d => d.DictionaryId, d => d.Name ?? "");

        gridReceiveable.ItemsSource = list.Select(r => new ReceiveableRow
        {
            Source = r,
            ProjectDisplay = r.ProjectId is int pid && projects.TryGetValue(pid, out var pn) ? pn : "",
            ReceiveableTypeDisplay = r.ReceiveableType is short t && types.TryGetValue(t, out var tn)
                ? tn
                : r.ReceiveableType?.ToString() ?? ""
        }).ToList();

        if (!_editing) ClearForm();
        SetToolbarState();
    }

    protected override void ApplyReadOnly(bool readOnly)
    {
        if (!IsInitialized) return;
        ToolbarBorder.Visibility = readOnly ? Visibility.Collapsed : Visibility.Visible;
        EditForm.Visibility = readOnly ? Visibility.Collapsed : Visibility.Visible;
        if (readOnly) CancelEdit();
    }

    private void EnsureDictionaries()
    {
        if (_dictionariesLoaded) return;
        using var db = new SageLightDbContext();
        _types = db.SysDictionaries
            .Where(d => d.TableName == "Fina_RealCollection" && d.Type == "RealCollectionType")
            .OrderBy(d => d.Sort)
            .ToList();
        cmbType.ItemsSource = _types;
        cmbType.DisplayMember = "Name";
        _dictionariesLoaded = true;
    }

    private void ApplyPermissions()
    {
        btnCreate.Visibility = HasCreate(ModuleId) ? Visibility.Visible : Visibility.Collapsed;
        btnModify.Visibility = HasModify(ModuleId) ? Visibility.Visible : Visibility.Collapsed;
        btnDelete.Visibility = HasDelete(ModuleId) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetToolbarState()
    {
        var hasRow = gridReceiveable.GetFocusedRow() is ReceiveableRow;
        btnCreate.IsEnabled = !_editing;
        btnModify.IsEnabled = !_editing && hasRow;
        btnDelete.IsEnabled = !_editing && hasRow;
        btnSave.IsEnabled = _editing;
        btnCancel.IsEnabled = _editing;
    }

    private void SetFormEnabled(bool enabled)
    {
        txtTitle.IsEnabled = enabled;
        txtAmount.IsEnabled = enabled;
        btnSelectProject.IsEnabled = enabled;
        cmbType.IsEnabled = enabled;
        datBegin.IsEnabled = enabled;
        datEnd.IsEnabled = enabled;
        txtDescription.IsEnabled = enabled;
    }

    private void ClearForm()
    {
        txtTitle.Text = "";
        txtAmount.Text = "";
        cmbType.SelectedItem = null;
        datBegin.EditValue = null;
        datEnd.EditValue = null;
        txtDescription.Text = "";

        _projectId = DefaultProjectId;
        txtProjectName.Text = ProjectNameOf(_projectId);
    }

    private void FillForm(ContractReceiveable source)
    {
        txtTitle.Text = source.Title ?? "";
        txtAmount.Text = source.Amount?.ToString("0.##") ?? "";
        cmbType.SelectedItem = source.ReceiveableType is short t
            ? _types.FirstOrDefault(d => d.DictionaryId == t)
            : null;
        datBegin.EditValue = source.BeginTime;
        datEnd.EditValue = source.EndTime;
        txtDescription.Text = source.Description ?? "";
        _projectId = source.ProjectId;
        txtProjectName.Text = ProjectNameOf(_projectId);
    }

    private void Grid_FocusedRowChanged(
        object sender, DevExpress.Xpf.Grid.FocusedRowChangedEventArgs e)
    {
        if (!_editing && gridReceiveable.GetFocusedRow() is ReceiveableRow row)
            FillForm(row.Source);
        SetToolbarState();
    }

    private void BtnCreate_Click(object sender, RoutedEventArgs e)
    {
        if (ContractId <= 0)
        {
            MessageBox.Show("请先保存项目/合同", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _editing = true;
        _isNew = true;
        _editId = 0;
        ClearForm();
        SetFormEnabled(true);
        SetToolbarState();
    }

    private void BtnModify_Click(object sender, RoutedEventArgs e)
    {
        if (gridReceiveable.GetFocusedRow() is not ReceiveableRow row)
        {
            MessageBox.Show("请先选择一条应收信息", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _editing = true;
        _isNew = false;
        _editId = row.Source.ReceiveableId;
        FillForm(row.Source);
        SetFormEnabled(true);
        SetToolbarState();
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        decimal? amount = decimal.TryParse(txtAmount.Text, out var parsed) ? parsed : null;
        var error = ContractFinanceService.ValidateReceiveable(
            txtTitle.Text, amount, _projectId);
        if (error != null)
        {
            MessageBox.Show(error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            var item = new ContractReceiveable
            {
                ReceiveableId = _isNew ? 0 : _editId,
                ContractId = ContractId,
                Title = txtTitle.Text.Trim(),
                ProjectId = _projectId,
                Amount = amount,
                BeginTime = datBegin.EditValue as DateTime?,
                EndTime = datEnd.EditValue as DateTime?,
                ReceiveableType = (short?)(cmbType.SelectedItem as SysDictionary)?.DictionaryId,
                Description = txtDescription.Text?.Trim()
            };
            ContractFinanceService.SaveReceiveable(item, CurrentUserId);

            _editing = false;
            SetFormEnabled(false);
            Load();
            MessageBox.Show("保存成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"保存失败：{ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (gridReceiveable.GetFocusedRow() is not ReceiveableRow row)
        {
            MessageBox.Show("请先选择一条应收信息", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var confirm = MessageBox.Show($"确定要删除应收信息「{row.Title}」吗？",
            "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        var error = ContractFinanceService.DeleteReceiveable(row.Source.ReceiveableId);
        if (error != null)
        {
            MessageBox.Show(error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Load();
        MessageBox.Show("删除成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => CancelEdit();

    private void BtnSelectProject_Click(object sender, RoutedEventArgs e)
    {
        var win = new SelectionWindow("选择项目", LoadProjectSelectionItems(),
            preselectedId: _projectId?.ToString());
        if (win.ShowDialog() == true && win.SelectedItem != null)
        {
            _projectId = int.Parse(win.SelectedItem.Id);
            txtProjectName.Text = win.SelectedItem.Name;
        }
    }

    private List<SelectionItem> LoadProjectSelectionItems()
    {
        using var db = new SageLightDbContext();
        return db.ProjBaseInfos
            .Where(p => p.ContractId == ContractId)
            .OrderBy(p => p.Name)
            .ToList()
            .Select(p => new SelectionItem(
                p.ProjectId.ToString(),
                string.IsNullOrWhiteSpace(p.ProjectNumber)
                    ? p.Name ?? ""
                    : $"{p.ProjectNumber} {p.Name}".Trim()))
            .ToList();
    }

    private Dictionary<int, string> LoadProjectDisplayMap()
    {
        using var db = new SageLightDbContext();
        return db.ProjBaseInfos
            .Where(p => p.ContractId == ContractId)
            .Select(p => new { p.ProjectId, p.ProjectNumber, p.Name })
            .ToList()
            .ToDictionary(
                p => p.ProjectId,
                p => string.IsNullOrWhiteSpace(p.ProjectNumber)
                    ? p.Name ?? ""
                    : $"{p.ProjectNumber} {p.Name}".Trim());
    }

    private string ProjectNameOf(int? projectId)
    {
        if (projectId == null) return "";
        using var db = new SageLightDbContext();
        var p = db.ProjBaseInfos.Find(projectId.Value);
        if (p == null) return "";
        return string.IsNullOrWhiteSpace(p.ProjectNumber)
            ? p.Name ?? ""
            : $"{p.ProjectNumber} {p.Name}".Trim();
    }

    private void ApplyToolbarIcons()
    {
        btnCreate.Glyph = LoadIcon("svgimages/xaf/action_new.svg");
        btnModify.Glyph = LoadIcon("svgimages/xaf/action_edit.svg");
        btnDelete.Glyph = LoadIcon("svgimages/xaf/action_delete.svg");
        btnSave.Glyph = LoadIcon("svgimages/xaf/action_save.svg");
        btnCancel.Glyph = LoadIcon("svgimages/xaf/action_cancel.svg");
        btnSelectProject.Glyph = LoadIcon("svgimages/xaf/action_search.svg");

        foreach (var btn in new[] { btnCreate, btnModify, btnDelete, btnSave, btnCancel })
        {
            btn.GlyphWidth = 16;
            btn.GlyphHeight = 16;
        }
        btnSelectProject.GlyphWidth = 14;
        btnSelectProject.GlyphHeight = 14;
    }

    private static ImageSource LoadIcon(string resourcePath)
        => new DXImageExtension(resourcePath).ProvideValue(null) as ImageSource
           ?? throw new InvalidOperationException($"内置 SVG 图标不存在：{resourcePath}");
}
```

- [ ] **Step 3: 构建确认编译**

```bash
dotnet build QQCPA/QQCPA.csproj -v minimal
```

Expected: 0 errors。

- [ ] **Step 4: 提交**

```bash
git add QQCPA/Controls/Finance/ReceiveableTabControl.xaml QQCPA/Controls/Finance/ReceiveableTabControl.xaml.cs
git commit -m "feat(finance): 抽取应收 Tab 共用控件

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 7: PayableTabControl（应付，可编辑）

**Files:**
- Create: `QQCPA/Controls/Finance/PayableTabControl.xaml`
- Create: `QQCPA/Controls/Finance/PayableTabControl.xaml.cs`

**Interfaces:**
- Consumes: `ContractFinanceService.ListPayables/SavePayable/DeletePayable/ValidatePayable`
- Produces: 可供两个窗口托管的应付 Tab 控件。

- [ ] **Step 1: 写 XAML**

创建 `QQCPA/Controls/Finance/PayableTabControl.xaml`：

```xml
<finance:ContractFinanceTabBase
    x:Class="QQCPA.Controls.Finance.PayableTabControl"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:dx="http://schemas.devexpress.com/winfx/2008/xaml/core"
    xmlns:dxe="http://schemas.devexpress.com/winfx/2008/xaml/editors"
    xmlns:dxg="http://schemas.devexpress.com/winfx/2008/xaml/grid"
    xmlns:finance="clr-namespace:QQCPA.Controls.Finance">
    <Grid>
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
        </Grid.RowDefinitions>

        <Border x:Name="ToolbarBorder" Grid.Row="0" Background="#FFF0F0F0"
                BorderBrush="#FFD0D0D0" BorderThickness="0,0,0,1" Padding="4,3">
            <StackPanel Orientation="Horizontal">
                <dx:SimpleButton x:Name="btnCreate" Content="新增" Width="72" Height="26"
                                 Margin="2,0" Click="BtnCreate_Click"/>
                <dx:SimpleButton x:Name="btnModify" Content="修改" Width="72" Height="26"
                                 Margin="2,0" Click="BtnModify_Click"/>
                <dx:SimpleButton x:Name="btnDelete" Content="删除" Width="72" Height="26"
                                 Margin="2,0" Click="BtnDelete_Click"/>
                <Separator Margin="6,2" Width="1" Background="#FFD0D0D0"/>
                <dx:SimpleButton x:Name="btnSave" Content="保存" Width="72" Height="26"
                                 Margin="2,0" IsEnabled="False" Click="BtnSave_Click"/>
                <dx:SimpleButton x:Name="btnCancel" Content="取消" Width="72" Height="26"
                                 Margin="2,0" IsEnabled="False" Click="BtnCancel_Click"/>
            </StackPanel>
        </Border>

        <dxg:GridControl x:Name="gridPayable" Grid.Row="1" Margin="5">
            <dxg:GridControl.View>
                <dxg:TableView ShowGroupPanel="False" AllowEditing="False"
                               NavigationStyle="Row" ShowIndicator="False"
                               FocusedRowChanged="Grid_FocusedRowChanged"/>
            </dxg:GridControl.View>
            <dxg:GridControl.Columns>
                <dxg:GridColumn FieldName="Title" Header="应付内容" Width="180"/>
                <dxg:GridColumn FieldName="ProjectDisplay" Header="项目" Width="180"/>
                <dxg:GridColumn FieldName="Amount" Header="金额" Width="120">
                    <dxg:GridColumn.EditSettings>
                        <dxe:TextEditSettings DisplayFormat="N2"/>
                    </dxg:GridColumn.EditSettings>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="AccountPayableTypeDisplay" Header="付款类型" Width="110"/>
                <dxg:GridColumn FieldName="AccountPayableWayDisplay" Header="付款方式" Width="100"/>
                <dxg:GridColumn FieldName="Description" Header="说明" Width="200"/>
            </dxg:GridControl.Columns>
        </dxg:GridControl>

        <Grid x:Name="EditForm" Grid.Row="2" Margin="10,6">
            <Grid.RowDefinitions>
                <RowDefinition Height="Auto"/><RowDefinition Height="Auto"/>
                <RowDefinition Height="Auto"/>
            </Grid.RowDefinitions>
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="80"/><ColumnDefinition Width="*"/>
                <ColumnDefinition Width="80"/><ColumnDefinition Width="*"/>
            </Grid.ColumnDefinitions>

            <TextBlock Grid.Row="0" Grid.Column="0" Text="*应付内容"
                       VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:TextEdit Grid.Row="0" Grid.Column="1" x:Name="txtTitle"
                          Height="26" Margin="4,4" IsEnabled="False"/>

            <TextBlock Grid.Row="0" Grid.Column="2" Text="项目"
                       VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <Grid Grid.Row="0" Grid.Column="3" Margin="4,4">
                <dxe:TextEdit x:Name="txtProjectName" Height="26" IsEnabled="False"/>
                <dx:SimpleButton x:Name="btnSelectProject" Width="24" Height="24"
                                 HorizontalAlignment="Right" IsEnabled="False"
                                 Click="BtnSelectProject_Click"/>
            </Grid>

            <TextBlock Grid.Row="1" Grid.Column="0" Text="*金额"
                       VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:TextEdit Grid.Row="1" Grid.Column="1" x:Name="txtAmount"
                          Height="26" Margin="4,4" IsEnabled="False"/>

            <TextBlock Grid.Row="1" Grid.Column="2" Text="付款类型"
                       VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:ComboBoxEdit Grid.Row="1" Grid.Column="3" x:Name="cmbType"
                              Height="26" Margin="4,4" IsTextEditable="False" IsEnabled="False"/>

            <TextBlock Grid.Row="2" Grid.Column="0" Text="付款方式"
                       VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:ComboBoxEdit Grid.Row="2" Grid.Column="1" x:Name="cmbWay"
                              Height="26" Margin="4,4" IsTextEditable="False" IsEnabled="False"/>

            <TextBlock Grid.Row="2" Grid.Column="2" Text="说明"
                       VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:TextEdit Grid.Row="2" Grid.Column="3" x:Name="txtDescription"
                          Height="26" Margin="4,4" IsEnabled="False"/>
        </Grid>
    </Grid>
</finance:ContractFinanceTabBase>
```

- [ ] **Step 2: 写代码**

创建 `QQCPA/Controls/Finance/PayableTabControl.xaml.cs`：

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.CustomerManagement;

namespace QQCPA.Controls.Finance;

public partial class PayableTabControl : ContractFinanceTabBase
{
    private const string ModuleId = "002002003";

    private bool _editing;
    private bool _isNew;
    private int _editId;
    private int? _projectId;
    private List<SysDictionary> _types = new();
    private List<SysDictionary> _ways = new();
    private bool _dictionariesLoaded;

    public PayableTabControl()
    {
        InitializeComponent();
        ApplyToolbarIcons();
        ApplyPermissions();
        SetFormEnabled(false);
    }

    public override bool HasUnsavedChanges => _editing;

    public override void CancelEdit()
    {
        _editing = false;
        SetFormEnabled(false);
        ClearForm();
        SetToolbarState();
    }

    public override void Load()
    {
        if (ContractId <= 0)
        {
            gridPayable.ItemsSource = null;
            return;
        }

        EnsureDictionaries();
        var list = ContractFinanceService.ListPayables(ContractId);
        var projects = LoadProjectDisplayMap();
        var types = _types.ToDictionary(d => d.DictionaryId, d => d.Name ?? "");
        var ways = _ways.ToDictionary(d => d.DictionaryId, d => d.Name ?? "");

        gridPayable.ItemsSource = list.Select(p => new PayableRow
        {
            Source = p,
            ProjectDisplay = p.ProjectId is int pid && projects.TryGetValue(pid, out var pn) ? pn : "",
            AccountPayableTypeDisplay = p.AccountPayableType is short t && types.TryGetValue(t, out var tn)
                ? tn
                : p.AccountPayableType?.ToString() ?? "",
            AccountPayableWayDisplay = p.AccountPayableWay is short w && ways.TryGetValue(w, out var wn)
                ? wn
                : p.AccountPayableWay?.ToString() ?? ""
        }).ToList();

        if (!_editing) ClearForm();
        SetToolbarState();
    }

    protected override void ApplyReadOnly(bool readOnly)
    {
        if (!IsInitialized) return;
        ToolbarBorder.Visibility = readOnly ? Visibility.Collapsed : Visibility.Visible;
        EditForm.Visibility = readOnly ? Visibility.Collapsed : Visibility.Visible;
        if (readOnly) CancelEdit();
    }

    private void EnsureDictionaries()
    {
        if (_dictionariesLoaded) return;
        using var db = new SageLightDbContext();
        _types = db.SysDictionaries
            .Where(d => d.TableName == "Fina_HasPayableType" && d.Type == "HasPayableType")
            .OrderBy(d => d.Sort).ToList();
        _ways = db.SysDictionaries
            .Where(d => d.TableName == "Fina_RealCollection" && d.Type == "RealCollectionType")
            .OrderBy(d => d.Sort).ToList();
        cmbType.ItemsSource = _types;
        cmbType.DisplayMember = "Name";
        cmbWay.ItemsSource = _ways;
        cmbWay.DisplayMember = "Name";
        _dictionariesLoaded = true;
    }

    private void ApplyPermissions()
    {
        btnCreate.Visibility = HasCreate(ModuleId) ? Visibility.Visible : Visibility.Collapsed;
        btnModify.Visibility = HasModify(ModuleId) ? Visibility.Visible : Visibility.Collapsed;
        btnDelete.Visibility = HasDelete(ModuleId) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetToolbarState()
    {
        var hasRow = gridPayable.GetFocusedRow() is PayableRow;
        btnCreate.IsEnabled = !_editing;
        btnModify.IsEnabled = !_editing && hasRow;
        btnDelete.IsEnabled = !_editing && hasRow;
        btnSave.IsEnabled = _editing;
        btnCancel.IsEnabled = _editing;
    }

    private void SetFormEnabled(bool enabled)
    {
        txtTitle.IsEnabled = enabled;
        txtAmount.IsEnabled = enabled;
        btnSelectProject.IsEnabled = enabled;
        cmbType.IsEnabled = enabled;
        cmbWay.IsEnabled = enabled;
        txtDescription.IsEnabled = enabled;
    }

    private void ClearForm()
    {
        txtTitle.Text = "";
        txtAmount.Text = "";
        cmbType.SelectedItem = null;
        cmbWay.SelectedItem = null;
        txtDescription.Text = "";
        _projectId = DefaultProjectId;
        txtProjectName.Text = ProjectNameOf(_projectId);
    }

    private void FillForm(ContractPayable source)
    {
        txtTitle.Text = source.Title ?? "";
        txtAmount.Text = source.Amount?.ToString("0.##") ?? "";
        cmbType.SelectedItem = source.AccountPayableType is short t
            ? _types.FirstOrDefault(d => d.DictionaryId == t)
            : null;
        cmbWay.SelectedItem = source.AccountPayableWay is short w
            ? _ways.FirstOrDefault(d => d.DictionaryId == w)
            : null;
        txtDescription.Text = source.Description ?? "";
        _projectId = source.ProjectId;
        txtProjectName.Text = ProjectNameOf(_projectId);
    }

    private void Grid_FocusedRowChanged(
        object sender, DevExpress.Xpf.Grid.FocusedRowChangedEventArgs e)
    {
        if (!_editing && gridPayable.GetFocusedRow() is PayableRow row)
            FillForm(row.Source);
        SetToolbarState();
    }

    private void BtnCreate_Click(object sender, RoutedEventArgs e)
    {
        if (ContractId <= 0)
        {
            MessageBox.Show("请先保存项目/合同", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _editing = true;
        _isNew = true;
        _editId = 0;
        ClearForm();
        SetFormEnabled(true);
        SetToolbarState();
    }

    private void BtnModify_Click(object sender, RoutedEventArgs e)
    {
        if (gridPayable.GetFocusedRow() is not PayableRow row)
        {
            MessageBox.Show("请先选择一条应付信息", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _editing = true;
        _isNew = false;
        _editId = row.Source.PayableId;
        FillForm(row.Source);
        SetFormEnabled(true);
        SetToolbarState();
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        decimal? amount = decimal.TryParse(txtAmount.Text, out var parsed) ? parsed : null;
        var error = ContractFinanceService.ValidatePayable(txtTitle.Text, amount);
        if (error != null)
        {
            MessageBox.Show(error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            var item = new ContractPayable
            {
                PayableId = _isNew ? 0 : _editId,
                ContractId = ContractId,
                Title = txtTitle.Text.Trim(),
                ProjectId = _projectId,
                Amount = amount,
                AccountPayableType = (short?)(cmbType.SelectedItem as SysDictionary)?.DictionaryId,
                AccountPayableWay = (short?)(cmbWay.SelectedItem as SysDictionary)?.DictionaryId,
                Description = txtDescription.Text?.Trim()
            };
            ContractFinanceService.SavePayable(item, CurrentUserId);

            _editing = false;
            SetFormEnabled(false);
            Load();
            MessageBox.Show("保存成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"保存失败：{ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (gridPayable.GetFocusedRow() is not PayableRow row)
        {
            MessageBox.Show("请先选择一条应付信息", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var confirm = MessageBox.Show($"确定要删除应付信息「{row.Title}」吗？",
            "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        var error = ContractFinanceService.DeletePayable(row.Source.PayableId);
        if (error != null)
        {
            MessageBox.Show(error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Load();
        MessageBox.Show("删除成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => CancelEdit();

    private void BtnSelectProject_Click(object sender, RoutedEventArgs e)
    {
        var win = new SelectionWindow("选择项目", LoadProjectSelectionItems(),
            preselectedId: _projectId?.ToString());
        if (win.ShowDialog() == true && win.SelectedItem != null)
        {
            _projectId = int.Parse(win.SelectedItem.Id);
            txtProjectName.Text = win.SelectedItem.Name;
        }
    }

    private List<SelectionItem> LoadProjectSelectionItems()
    {
        using var db = new SageLightDbContext();
        return db.ProjBaseInfos
            .Where(p => p.ContractId == ContractId)
            .OrderBy(p => p.Name)
            .ToList()
            .Select(p => new SelectionItem(
                p.ProjectId.ToString(),
                string.IsNullOrWhiteSpace(p.ProjectNumber)
                    ? p.Name ?? ""
                    : $"{p.ProjectNumber} {p.Name}".Trim()))
            .ToList();
    }

    private Dictionary<int, string> LoadProjectDisplayMap()
    {
        using var db = new SageLightDbContext();
        return db.ProjBaseInfos
            .Where(p => p.ContractId == ContractId)
            .Select(p => new { p.ProjectId, p.ProjectNumber, p.Name })
            .ToList()
            .ToDictionary(
                p => p.ProjectId,
                p => string.IsNullOrWhiteSpace(p.ProjectNumber)
                    ? p.Name ?? ""
                    : $"{p.ProjectNumber} {p.Name}".Trim());
    }

    private string ProjectNameOf(int? projectId)
    {
        if (projectId == null) return "";
        using var db = new SageLightDbContext();
        var p = db.ProjBaseInfos.Find(projectId.Value);
        if (p == null) return "";
        return string.IsNullOrWhiteSpace(p.ProjectNumber)
            ? p.Name ?? ""
            : $"{p.ProjectNumber} {p.Name}".Trim();
    }

    private void ApplyToolbarIcons()
    {
        btnCreate.Glyph = LoadIcon("svgimages/xaf/action_new.svg");
        btnModify.Glyph = LoadIcon("svgimages/xaf/action_edit.svg");
        btnDelete.Glyph = LoadIcon("svgimages/xaf/action_delete.svg");
        btnSave.Glyph = LoadIcon("svgimages/xaf/action_save.svg");
        btnCancel.Glyph = LoadIcon("svgimages/xaf/action_cancel.svg");
        btnSelectProject.Glyph = LoadIcon("svgimages/xaf/action_search.svg");

        foreach (var btn in new[] { btnCreate, btnModify, btnDelete, btnSave, btnCancel })
        {
            btn.GlyphWidth = 16;
            btn.GlyphHeight = 16;
        }
        btnSelectProject.GlyphWidth = 14;
        btnSelectProject.GlyphHeight = 14;
    }

    private static System.Windows.Media.ImageSource LoadIcon(string resourcePath)
        => new DXImageExtension(resourcePath).ProvideValue(null)
           as System.Windows.Media.ImageSource
           ?? throw new InvalidOperationException($"内置 SVG 图标不存在：{resourcePath}");
}
```

- [ ] **Step 3: 构建确认编译**

```bash
dotnet build QQCPA/QQCPA.csproj -v minimal
```

Expected: 0 errors。

- [ ] **Step 4: 提交**

```bash
git add QQCPA/Controls/Finance/PayableTabControl.xaml QQCPA/Controls/Finance/PayableTabControl.xaml.cs
git commit -m "feat(finance): 抽取应付 Tab 共用控件

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 8: 三个只读财务 Tab 控件

**Files:**
- Create: `QQCPA/Controls/Finance/HasReceivedTabControl.xaml`
- Create: `QQCPA/Controls/Finance/HasReceivedTabControl.xaml.cs`
- Create: `QQCPA/Controls/Finance/HasPayableTabControl.xaml`
- Create: `QQCPA/Controls/Finance/HasPayableTabControl.xaml.cs`
- Create: `QQCPA/Controls/Finance/InvoiceTabControl.xaml`
- Create: `QQCPA/Controls/Finance/InvoiceTabControl.xaml.cs`

**Interfaces:**
- Consumes: `SageLightDbContext`、`RealCollectionInfoWindow`
- Produces: 三个只读控件；`HasReceivedTabControl` 在非只读时显示“新增已收”。

- [ ] **Step 1: 已收控件 XAML**

创建 `QQCPA/Controls/Finance/HasReceivedTabControl.xaml`：

```xml
<finance:ContractFinanceTabBase
    x:Class="QQCPA.Controls.Finance.HasReceivedTabControl"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:dx="http://schemas.devexpress.com/winfx/2008/xaml/core"
    xmlns:dxe="http://schemas.devexpress.com/winfx/2008/xaml/editors"
    xmlns:dxg="http://schemas.devexpress.com/winfx/2008/xaml/grid"
    xmlns:finance="clr-namespace:QQCPA.Controls.Finance">
    <Grid>
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
        </Grid.RowDefinitions>

        <Border x:Name="ToolbarBorder" Grid.Row="0" Background="#FFF0F0F0"
                BorderBrush="#FFD0D0D0" BorderThickness="0,0,0,1" Padding="4,3">
            <StackPanel Orientation="Horizontal">
                <dx:SimpleButton x:Name="btnCreate" Content="新增已收" Width="96"
                                 Height="26" Margin="2,0" Click="BtnCreate_Click"/>
            </StackPanel>
        </Border>

        <dxg:GridControl x:Name="gridHasReceived" Grid.Row="1" Margin="5">
            <dxg:GridControl.View>
                <dxg:TableView ShowGroupPanel="False" AllowEditing="False"
                               NavigationStyle="Row" ShowIndicator="False"/>
            </dxg:GridControl.View>
            <dxg:GridControl.Columns>
                <dxg:GridColumn FieldName="Title" Header="已收内容" Width="180"/>
                <dxg:GridColumn FieldName="Amount" Header="金额" Width="120">
                    <dxg:GridColumn.EditSettings>
                        <dxe:TextEditSettings DisplayFormat="N2"/>
                    </dxg:GridColumn.EditSettings>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="ProjectId" Header="项目" Width="80"/>
                <dxg:GridColumn FieldName="PaymentsReceivedDate" Header="收款日期" Width="100">
                    <dxg:GridColumn.EditSettings>
                        <dxe:DateEditSettings DisplayFormat="yyyy-MM-dd"/>
                    </dxg:GridColumn.EditSettings>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="Description" Header="说明" Width="200"/>
            </dxg:GridControl.Columns>
        </dxg:GridControl>
    </Grid>
</finance:ContractFinanceTabBase>
```

- [ ] **Step 2: 已收控件代码**

创建 `QQCPA/Controls/Finance/HasReceivedTabControl.xaml.cs`：

```csharp
using System;
using System.Linq;
using System.Windows;
using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Views.FinanceManagement;

namespace QQCPA.Controls.Finance;

public partial class HasReceivedTabControl : ContractFinanceTabBase
{
    public HasReceivedTabControl()
    {
        InitializeComponent();
        btnCreate.Glyph = new DXImageExtension("svgimages/xaf/action_new.svg")
            .ProvideValue(null) as System.Windows.Media.ImageSource;
        btnCreate.GlyphWidth = 16;
        btnCreate.GlyphHeight = 16;
        ApplyPermission();
    }

    public override void Load()
    {
        if (ContractId <= 0)
        {
            gridHasReceived.ItemsSource = null;
            return;
        }

        using var db = new SageLightDbContext();
        gridHasReceived.ItemsSource = db.FinaHasReceiveds
            .Where(h => h.ContractId == ContractId)
            .OrderByDescending(h => h.PaymentsReceivedDate)
            .ToList();
    }

    protected override void ApplyReadOnly(bool readOnly)
    {
        if (!IsInitialized) return;
        ToolbarBorder.Visibility = readOnly ? Visibility.Collapsed : Visibility.Visible;
        ApplyPermission();
    }

    private void ApplyPermission()
    {
        var canCreate = PermissionBypassed || Session.CanCreate("004002001");
        btnCreate.Visibility = canCreate ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BtnCreate_Click(object sender, RoutedEventArgs e)
    {
        if (ContractId <= 0)
        {
            MessageBox.Show("请先保存项目/合同", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var window = new RealCollectionInfoWindow(
            moduleCode: "004002", contractId: ContractId)
        {
            Owner = Window.GetWindow(this)
        };
        if (window.ShowDialog() == true)
            Load();
    }
}
```

- [ ] **Step 3: 已付控件 XAML**

创建 `QQCPA/Controls/Finance/HasPayableTabControl.xaml`：

```xml
<finance:ContractFinanceTabBase
    x:Class="QQCPA.Controls.Finance.HasPayableTabControl"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:dxe="http://schemas.devexpress.com/winfx/2008/xaml/editors"
    xmlns:dxg="http://schemas.devexpress.com/winfx/2008/xaml/grid"
    xmlns:finance="clr-namespace:QQCPA.Controls.Finance">
    <dxg:GridControl x:Name="gridHasPayable" Margin="5">
        <dxg:GridControl.View>
            <dxg:TableView ShowGroupPanel="False" AllowEditing="False"
                           NavigationStyle="Row" ShowIndicator="False"/>
        </dxg:GridControl.View>
        <dxg:GridControl.Columns>
            <dxg:GridColumn FieldName="Title" Header="已付内容" Width="180"/>
            <dxg:GridColumn FieldName="Amount" Header="金额" Width="120">
                <dxg:GridColumn.EditSettings>
                    <dxe:TextEditSettings DisplayFormat="N2"/>
                </dxg:GridColumn.EditSettings>
            </dxg:GridColumn>
            <dxg:GridColumn FieldName="ProjectId" Header="项目" Width="80"/>
            <dxg:GridColumn FieldName="HasPayableType" Header="付款类型" Width="80"/>
            <dxg:GridColumn FieldName="Description" Header="说明" Width="200"/>
        </dxg:GridControl.Columns>
    </dxg:GridControl>
</finance:ContractFinanceTabBase>
```

- [ ] **Step 4: 已付控件代码**

创建 `QQCPA/Controls/Finance/HasPayableTabControl.xaml.cs`：

```csharp
using System.Linq;
using QQCPA.Data;

namespace QQCPA.Controls.Finance;

public partial class HasPayableTabControl : ContractFinanceTabBase
{
    public HasPayableTabControl() => InitializeComponent();

    public override void Load()
    {
        if (ContractId <= 0)
        {
            gridHasPayable.ItemsSource = null;
            return;
        }

        using var db = new SageLightDbContext();
        gridHasPayable.ItemsSource = db.FinaHasPayables
            .Where(h => h.ContractId == ContractId)
            .OrderByDescending(h => h.CreateTime)
            .ToList();
    }
}
```

- [ ] **Step 5: 发票控件 XAML**

创建 `QQCPA/Controls/Finance/InvoiceTabControl.xaml`：

```xml
<finance:ContractFinanceTabBase
    x:Class="QQCPA.Controls.Finance.InvoiceTabControl"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:dxe="http://schemas.devexpress.com/winfx/2008/xaml/editors"
    xmlns:dxg="http://schemas.devexpress.com/winfx/2008/xaml/grid"
    xmlns:finance="clr-namespace:QQCPA.Controls.Finance">
    <dxg:GridControl x:Name="gridInvoice" Margin="5">
        <dxg:GridControl.View>
            <dxg:TableView ShowGroupPanel="False" AllowEditing="False"
                           NavigationStyle="Row" ShowIndicator="False"/>
        </dxg:GridControl.View>
        <dxg:GridControl.Columns>
            <dxg:GridColumn FieldName="Title" Header="发票项目" Width="180"/>
            <dxg:GridColumn FieldName="Amount" Header="金额" Width="120">
                <dxg:GridColumn.EditSettings>
                    <dxe:TextEditSettings DisplayFormat="N2"/>
                </dxg:GridColumn.EditSettings>
            </dxg:GridColumn>
            <dxg:GridColumn FieldName="InstitutionId" Header="收款机构" Width="80"/>
            <dxg:GridColumn FieldName="InvoicingUser" Header="申请人员" Width="80"/>
            <dxg:GridColumn FieldName="Status" Header="状态" Width="60"/>
            <dxg:GridColumn FieldName="InvoiceNumber" Header="发票号" Width="120"/>
            <dxg:GridColumn FieldName="InvoiceCode" Header="发票代码" Width="100"/>
        </dxg:GridControl.Columns>
    </dxg:GridControl>
</finance:ContractFinanceTabBase>
```

- [ ] **Step 6: 发票控件代码**

创建 `QQCPA/Controls/Finance/InvoiceTabControl.xaml.cs`：

```csharp
using System.Linq;
using QQCPA.Data;

namespace QQCPA.Controls.Finance;

public partial class InvoiceTabControl : ContractFinanceTabBase
{
    public InvoiceTabControl() => InitializeComponent();

    public override void Load()
    {
        if (ContractId <= 0)
        {
            gridInvoice.ItemsSource = null;
            return;
        }

        using var db = new SageLightDbContext();
        gridInvoice.ItemsSource = db.FinaInvoices
            .Where(i => i.ContractId == ContractId)
            .OrderByDescending(i => i.CreateTime)
            .ToList();
    }
}
```

- [ ] **Step 7: 构建确认编译**

```bash
dotnet build QQCPA/QQCPA.csproj -v minimal
```

Expected: 0 errors。

- [ ] **Step 8: 提交**

```bash
git add QQCPA/Controls/Finance/HasReceivedTabControl.xaml QQCPA/Controls/Finance/HasReceivedTabControl.xaml.cs QQCPA/Controls/Finance/HasPayableTabControl.xaml QQCPA/Controls/Finance/HasPayableTabControl.xaml.cs QQCPA/Controls/Finance/InvoiceTabControl.xaml QQCPA/Controls/Finance/InvoiceTabControl.xaml.cs
git commit -m "feat(finance): 抽取已收/已付/发票只读 Tab 控件

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 9: ContractWindow 改为只读共用控件

**Files:**
- Modify: `QQCPA/Views/CustomerManagement/ContractWindow.xaml`
- Modify: `QQCPA/Views/CustomerManagement/ContractWindow.xaml.cs`

**Interfaces:**
- Consumes: `ReceiveableTabControl`、`PayableTabControl`、`HasReceivedTabControl`、`HasPayableTabControl`、`InvoiceTabControl`
- Produces: `ContractWindow(ContractBaseInfo item, string moduleCode = "")`（不再支持新建）

- [ ] **Step 1: 改 XAML**

1. 在根元素增加命名空间：

```xml
    xmlns:finance="clr-namespace:QQCPA.Controls.Finance"
```

2. 把 `tabReceiveable`、`tabPayable`、`tabHasReceived`、`tabHasPayable`、`tabInvoice` 的**内部内容**全部替换为：

```xml
            <TabItem x:Name="tabReceiveable" Header="应收信息" IsEnabled="False">
                <finance:ReceiveableTabControl x:Name="receiveableTab" IsReadOnly="True"/>
            </TabItem>

            <TabItem x:Name="tabPayable" Header="应付信息" IsEnabled="False">
                <finance:PayableTabControl x:Name="payableTab" IsReadOnly="True"/>
            </TabItem>

            <TabItem x:Name="tabHasReceived" Header="已收信息" IsEnabled="False">
                <finance:HasReceivedTabControl x:Name="hasReceivedTab" IsReadOnly="True"/>
            </TabItem>

            <TabItem x:Name="tabHasPayable" Header="已付信息" IsEnabled="False">
                <finance:HasPayableTabControl x:Name="hasPayableTab" IsReadOnly="True"/>
            </TabItem>

            <TabItem x:Name="tabInvoice" Header="已开发票" IsEnabled="False">
                <finance:InvoiceTabControl x:Name="invoiceTab" IsReadOnly="True"/>
            </TabItem>
```

3. 在顶部工具栏的 `StackPanel` 末尾加入自动合同提示（不要放进 `ScrollViewer`，那里只能有一个子元素）：

```xml
                <TextBlock x:Name="AutoCreatedHint"
                           Text="该合同由项目自动创建，请在项目中修改。"
                           Foreground="#FF8A6D00" VerticalAlignment="Center"
                           Margin="12,0,0,0" Visibility="Collapsed"/>
```

4. 删除顶部工具栏的新增按钮：

```xml
                <dx:SimpleButton x:Name="BtnToolbarCreate" ... />
```

5. 删除 `BtnHasReceivedCreate` 及相关的应收/应付工具条、表单（这些已迁入共用控件）。保留 `gridProjects`/`tabProjects`。

- [ ] **Step 2: 改代码**

在 `ContractWindow.xaml.cs` 中：

1. 构造函数改为必须传入实体：

```csharp
    public ContractWindow(ContractBaseInfo item, string moduleCode = "")
    {
        if (item == null) throw new ArgumentNullException(nameof(item));

        InitializeComponent();
        _editItem = item;
        _contractId = item.ContractId;
        _contractModuleCode = ResolveContractModuleCode();

        ApplyToolbarIcons();
        LoadComboBoxData();

        Title = string.IsNullOrWhiteSpace(item.ContractNumber)
            ? item.Name ?? "合同编辑"
            : $"{item.Name}（{item.ContractNumber}）";

        FillFormFields(item);
        EnableDataTabs(true);
        filePanel.Bind(item.ContractId, "/Customer/Contract");
        BindFinanceTabs();

        if (item.IsAutoCreated)
        {
            AutoCreatedHint.Visibility = Visibility.Visible;
            SetFormEnabled(false);
        }

        ApplyPermissions();
        SetToolbarState();
    }

    private void BindFinanceTabs()
    {
        receiveableTab.ContractId = _contractId;
        payableTab.ContractId = _contractId;
        hasReceivedTab.ContractId = _contractId;
        hasPayableTab.ContractId = _contractId;
        invoiceTab.ContractId = _contractId;
    }
```

2. 删除新建分支与所有应收/应付 CRUD 成员。具体删除：
   - 字段：`_recEditing`、`_recIsNew`、`_recEditId`、`_recProjectId`、`_payEditing`、`_payIsNew`、`_payEditId`、`_payProjectId`、`_receiveableTypes`、`_payableTypes`。
   - 方法：`ToolbarCreate_Click`、`LoadFinanceDictionaries`、`SetReceiveableToolbarState`、`SetPayableToolbarState`、`SetReceiveableFormEnabled`、`SetPayableFormEnabled`、`SetEditingFormsDisabled`、`GridReceiveable_FocusedRowChanged`、`GridPayable_FocusedRowChanged`、`FillReceiveableForm`、`ClearReceiveableForm`、`FillPayableForm`、`ClearPayableForm`、`LoadProjectDisplayMap`、`LoadReceiveable`、`LoadPayable`、`LoadHasReceived`、`LoadHasPayable`、`LoadInvoice`、`BtnHasReceivedCreate_Click`、`BtnRec*`、`BtnPay*` 全部事件，以及嵌套类 `ReceiveableRow`/`PayableRow`。
   - `ApplyToolbarIcons` 中删除已删按钮的图标行（保留主工具栏的修改/删除/保存/取消）。
   - `ApplyPermissions` 中删除应收/应付按钮权限行、`BtnToolbarCreate.Tag` 与所有 `BtnToolbarCreate` 引用，保留 Tab 可见性与基本信息修改/删除权限。
   - `SetFormEnabled` 中删除应收/应付字段。

3. `ToolbarModify_Click` 增加自动合同拦截：

```csharp
    private void ToolbarModify_Click(object sender, RoutedEventArgs e)
    {
        if (_contractId <= 0) return;
        if (_editItem?.IsAutoCreated == true)
        {
            MessageBox.Show("该合同由项目自动创建，请在项目中修改。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        SetFormEnabled(true);
        _isEditing = true;
        SetToolbarState();
    }
```

4. `ToolbarSave_Click` 只保留修改分支：

```csharp
    private void ToolbarSave_Click(object sender, RoutedEventArgs e)
    {
        if (_contractId <= 0) return;
        if (string.IsNullOrWhiteSpace(_selectedInstitutionIds))
        {
            MessageBox.Show("请选择机构", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            var c = _db.ContractBaseInfos.Find(_contractId);
            if (c != null)
            {
                ApplyFormToEntity(c);
                _db.SaveChanges();
            }

            _isEditing = false;
            _hasSavedChanges = true;
            SetFormEnabled(false);
            SetToolbarState();
            MessageBox.Show("保存成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"保存失败：{ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
```

5. `TabControl_SelectionChanged` 改为：

```csharp
    private void TabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // InitializeComponent 解析首个 Tab 时会同步触发本事件，此时后面的控件还没建出来。
        if (!IsInitialized || _suppressTabGuard) return;

        var target = e.AddedItems.Count > 0 ? e.AddedItems[0] as TabItem : null;

        if (_isEditing || receiveableTab.HasUnsavedChanges || payableTab.HasUnsavedChanges)
        {
            var result = MessageBox.Show("当前有未保存的修改，是否放弃？", "提示",
                MessageBoxButton.OKCancel, MessageBoxImage.Warning);
            if (result != MessageBoxResult.OK)
            {
                var previous = e.RemovedItems.Count > 0 ? e.RemovedItems[0] as TabItem : null;
                _suppressTabGuard = true;
                (previous ?? tabBaseInfo).IsSelected = true;
                _suppressTabGuard = false;
                return;
            }

            if (_isEditing) ToolbarCancel_Click(sender, e);
            if (receiveableTab.HasUnsavedChanges) receiveableTab.CancelEdit();
            if (payableTab.HasUnsavedChanges) payableTab.CancelEdit();
        }

        if (_contractId <= 0 || target == null) return;
        if (target == tabReceiveable) receiveableTab.Load();
        else if (target == tabPayable) payableTab.Load();
        else if (target == tabHasReceived) hasReceivedTab.Load();
        else if (target == tabHasPayable) hasPayableTab.Load();
        else if (target == tabInvoice) invoiceTab.Load();
        else if (target == tabProjects) LoadProjects();
    }
```

6. `OnClosing` 改为：

```csharp
    protected override void OnClosing(CancelEventArgs e)
    {
        if (_isEditing || receiveableTab.HasUnsavedChanges || payableTab.HasUnsavedChanges)
        {
            var result = MessageBox.Show("当前有未保存的修改，确定关闭吗？", "提示",
                MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
        }

        base.OnClosing(e);
    }
```

7. `SetToolbarState` 中删除 `BtnToolbarCreate` 引用；自动合同时隐藏修改：

```csharp
    private void SetToolbarState()
    {
        BtnToolbarModify.Visibility =
            (_editItem?.IsAutoCreated == true || !HasPermission("BtnToolbarModify"))
                ? Visibility.Collapsed
                : Visibility.Visible;
        BtnToolbarDelete.Visibility =
            HasPermission("BtnToolbarDelete") ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarSave.Visibility =
            HasPermission("BtnToolbarSave") ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarCancel.Visibility =
            HasPermission("BtnToolbarCancel") ? Visibility.Visible : Visibility.Collapsed;

        BtnToolbarModify.IsEnabled = !_isEditing && _contractId > 0;
        BtnToolbarDelete.IsEnabled = !_isEditing && _contractId > 0;
        BtnToolbarSave.IsEnabled = _isEditing;
        BtnToolbarCancel.IsEnabled = _isEditing;
    }
```

- [ ] **Step 3: 更新调用方**

- `ContractListPage.xaml.cs` 删除 `BtnAdd_Click` 方法。
- `ContractListPage.xaml` 删除工具栏“新增”按钮。
- `CustomerWindow.xaml.cs` 删除 `CreateContract()` 方法；`ToolbarCreate_Click` 的 `case "ContractTabItem"` 改为提示：

```csharp
            case "ContractTabItem":
                MessageBox.Show("合同由项目自动创建，请到项目管理中新增项目。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                break;
```

  `ApplyPermissions` 中删除 `canCreateContract` 及其在 `BtnToolbarCreate.Tag` 中的引用。
- 其余 `new ContractWindow(entity)` 调用保持不变。

- [ ] **Step 4: 构建确认编译**

```bash
dotnet build QQCPA/QQCPA.csproj -v minimal
```

Expected: 0 errors。若提示 `BtnRec*`/`BtnPay*` 未定义，说明 XAML 中还有残留控件，回到 Step 1 清理干净。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Views/CustomerManagement/ContractWindow.xaml QQCPA/Views/CustomerManagement/ContractWindow.xaml.cs QQCPA/Views/CustomerManagement/ContractListPage.xaml QQCPA/Views/CustomerManagement/ContractListPage.xaml.cs QQCPA/Views/CustomerManagement/CustomerWindow.xaml.cs
git commit -m "refactor(contract): 合同页财务 Tab 改为只读共用控件并关闭手动新增

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 10: ProjectWindow 合同显示、客户多选下拉与财务 Tab

**Files:**
- Modify: `QQCPA/Views/ProjectManagement/ProjectWindow.xaml`
- Modify: `QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs`
- Modify: `QQCPA.UITests/ProjectWindowBasicInfoTests.cs`
- Modify: `QQCPA.UITests/ContractSelectTests.cs`

**Interfaces:**
- Consumes: `ProjectContractService`、5 个财务 Tab 控件
- Produces: 项目保存自动建合同；项目页可录入财务数据。

- [ ] **Step 1: 改 XAML**

1. 根元素增加命名空间：

```xml
    xmlns:finance="clr-namespace:QQCPA.Controls.Finance"
```

2. 合同行删除 `ModifyContractButton`：

```xml
                                <Grid Grid.Row="0" Grid.Column="1" Margin="0,2">
                                    <Grid.ColumnDefinitions>
                                        <ColumnDefinition Width="*"/>
                                        <ColumnDefinition Width="Auto"/>
                                    </Grid.ColumnDefinitions>
                                    <dxe:TextEdit Grid.Column="0" x:Name="ContractTextBox"
                                                  IsReadOnly="True" Height="26"/>
                                    <dx:SimpleButton Grid.Column="1" x:Name="ViewContractButton"
                                                     Content="..." Width="26" Height="26"
                                                     Margin="2,0,0,0" Click="ViewContractButton_Click"
                                                     ToolTip="查看合同"/>
                                </Grid>
```

3. 客户字段替换：

```xml
                                <TextBlock Grid.Row="1" Grid.Column="0" Text="客    户"
                                           VerticalAlignment="Center" FontSize="13"/>
                                <dxe:ComboBoxEdit Grid.Row="1" Grid.Column="1" x:Name="CustomerComboBox"
                                                  Height="26" Margin="0,2"
                                                  DisplayMember="Name" ValueMember="CustId"
                                                  IsTextEditable="True" ImmediatePopup="True">
                                    <dxe:ComboBoxEdit.StyleSettings>
                                        <dxe:CheckedComboBoxStyleSettings/>
                                    </dxe:ComboBoxEdit.StyleSettings>
                                </dxe:ComboBoxEdit>
```

4. 在“基本信息”Tab 之后插入 5 个财务 Tab：

```xml
            <dx:DXTabItem Header="应收信息" x:Name="tabReceiveable">
                <finance:ReceiveableTabControl x:Name="receiveableTab"/>
            </dx:DXTabItem>
            <dx:DXTabItem Header="应付信息" x:Name="tabPayable">
                <finance:PayableTabControl x:Name="payableTab"/>
            </dx:DXTabItem>
            <dx:DXTabItem Header="已收信息" x:Name="tabHasReceived">
                <finance:HasReceivedTabControl x:Name="hasReceivedTab"/>
            </dx:DXTabItem>
            <dx:DXTabItem Header="已付信息" x:Name="tabHasPayable">
                <finance:HasPayableTabControl x:Name="hasPayableTab"/>
            </dx:DXTabItem>
            <dx:DXTabItem Header="已开发票" x:Name="tabInvoice">
                <finance:InvoiceTabControl x:Name="invoiceTab"/>
            </dx:DXTabItem>
```

- [ ] **Step 2: 改代码 — 合同显示与客户控件**

在 `ProjectWindow.xaml.cs`：

1. `LoadLookupData` 中把 `CustomerComboBox.ItemsSource = _customers;`。
2. `BindCustomerList()` 改为 `BindCustomerCombo()`：

```csharp
    private void BindCustomerCombo()
    {
        CustomerComboBox.SelectedItems.Clear();
        if (string.IsNullOrEmpty(_project.CustomerIds)) return;

        foreach (var raw in _project.CustomerIds.Split(
                     new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(raw.Trim(), out var id))
            {
                var cust = _customers.FirstOrDefault(c => c.CustId == id);
                if (cust != null) CustomerComboBox.SelectedItems.Add(cust);
            }
        }
    }
```

3. `BuildCustomerIds()` 改为：

```csharp
    /// <summary>兼容 SelectedItems 里放的是实体还是 ValueMember 值。</summary>
    private static int? CustIdOf(object? item)
    {
        if (item is CustOrganization c) return c.CustId;
        if (item is int i) return i;
        return int.TryParse(item?.ToString(), out var v) ? v : null;
    }

    private void BuildCustomerIds()
    {
        var ids = CustomerComboBox.SelectedItems
            .Select(CustIdOf)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .ToList();

        // 历史数据里可能有已删除客户的 ID：未被控件解析的 ID 原样保留，避免保存时丢数据。
        var original = (_project.CustomerIds ?? "")
            .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToList();
        var unresolved = original
            .Where(s => int.TryParse(s, out var id) && _customers.All(c => c.CustId != id))
            .ToList();

        _project.CustomerIds = string.Join(",",
            ids.Select(id => id.ToString()).Concat(unresolved).Distinct());
    }

    /// <summary>项目渠道/业务人员为空时，用第一个选中客户的渠道/业务员兜底
    /// （等价老系统从客户建合同的行为）。</summary>
    private void ApplyCustomerDefaults()
    {
        var firstId = CustomerComboBox.SelectedItems
            .Select(CustIdOf)
            .FirstOrDefault(id => id.HasValue);
        if (firstId == null) return;

        var first = _customers.FirstOrDefault(c => c.CustId == firstId.Value);
        if (first == null) return;

        if (_project.ChannelId == null && first.Channel.HasValue)
            _project.ChannelId = first.Channel;

        if (_project.SalesUserId == null && int.TryParse(first.Sales, out var sales))
            _project.SalesUserId = sales;
    }

    /// <summary>新项目名称为空时按老系统规则生成：客户名 + 年度 + 服务类型名。</summary>
    private string BuildProjectName()
    {
        var firstId = CustomerComboBox.SelectedItems
            .Select(CustIdOf)
            .FirstOrDefault(id => id.HasValue);
        var first = firstId is int id
            ? _customers.FirstOrDefault(c => c.CustId == id)
            : null;

        var annual = AnnualComboBox.EditValue as string;
        var serviceType = (ServiceTypeComboBox.SelectedItem as SysFileDictionary)?.Name;
        var name = BuildProjectName(first?.Name, annual, serviceType);
        return string.IsNullOrWhiteSpace(name) ? "未命名项目" : name;
    }

    private static string BuildProjectName(
        string? customerName, string? annual, string? serviceTypeName)
        => (customerName ?? "") + (annual ?? "") + (serviceTypeName ?? "");

    /// <summary>直测缝：纯字符串拼接，不依赖控件。</summary>
    public static string BuildProjectNameForTest(
        string? customerName, string? annual, string? serviceTypeName)
        => BuildProjectName(customerName, annual, serviceTypeName);
```

并在 `ReadFormIntoProject` 的 `BuildCustomerIds();` 之后追加 `ApplyCustomerDefaults();`。

4. `BindForm` 中：
   - 调用 `BindCustomerCombo()` 替换 `BindCustomerList()`。
   - 把“从合同填充客户/服务对象”的两段改为只在项目字段为空时兜底：

```csharp
                if (string.IsNullOrEmpty(_project.CustomerIds)
                    && !string.IsNullOrEmpty(contract.Customers))
                {
                    _project.CustomerIds = contract.Customers;
                }
                if (string.IsNullOrEmpty(_project.ServiceTargetIds)
                    && !string.IsNullOrEmpty(contract.ServiceOrganization))
                {
                    _project.ServiceTargetIds = contract.ServiceOrganization;
                }
```

   - 合同显示改为：

```csharp
            var contract = _contracts.FirstOrDefault(c => c.ContractId == _project.ContractId);
            if (contract != null)
            {
                ContractTextBox.Text = FormatContractDisplay(contract);
                ContractTextBox.Tag = contract.ContractId;
            }
            else if (_project.ContractId > 0)
            {
                ContractTextBox.Text = _project.ContractId.ToString();
                ContractTextBox.Tag = _project.ContractId;
            }
            else if (_isNew)
            {
                ContractTextBox.Text = "保存后自动创建合同";
                ContractTextBox.Tag = null;
            }
```

5. `FormatContractDisplay`：

```csharp
    private static string FormatContractDisplay(ContractBaseInfo contract)
    {
        var name = contract.Name ?? string.Empty;
        var number = contract.ContractNumber ?? string.Empty;

        if (string.IsNullOrEmpty(name) && string.IsNullOrEmpty(number))
            return $"（无名称合同 #{contract.ContractId}）";
        if (string.IsNullOrEmpty(number))
            return contract.IsAutoCreated ? $"{name}（编号待生成）" : name;
        if (string.IsNullOrEmpty(name))
            return $"({number})";
        return $"{name}({number})";
    }
```

6. 删除 `SelectContract()`、`BuildContractSelectionItems()`、`ModifyContractButton_Click`，以及 `SetFormEnabled`/`ApplyStatusBasedFieldPermissions`/`ReadFormIntoProject` 中对 `ModifyContractButton` 的引用。

7. `ClearForm()` 中 `CustomerListBox.ItemsSource = null;` 改为 `CustomerComboBox.SelectedItems.Clear();`。

8. `CustomerListBox_MouseDoubleClick` 整个删除。

9. `SetFormEnabled` 中 `CustomerListBox.IsEnabled = enabled;` 改为 `CustomerComboBox.IsEnabled = enabled;`。

- [ ] **Step 3: 改代码 — 财务 Tab 与保存/删除**

1. 在 `Window_Loaded` 末尾调用 `BindFinanceTabs()`（新建态设置 ContractId=0；已有项目设置实际 ID）。
2. 新增：

```csharp
    private void BindFinanceTabs()
    {
        var contractId = _project?.ContractId ?? 0;
        receiveableTab.ContractId = contractId;
        payableTab.ContractId = contractId;
        hasReceivedTab.ContractId = contractId;
        hasPayableTab.ContractId = contractId;
        invoiceTab.ContractId = contractId;

        var projectId = _project?.ProjectId is int id && id > 0 ? (int?)id : null;
        receiveableTab.DefaultProjectId = projectId;
        payableTab.DefaultProjectId = projectId;
    }
```

3. `ProjectTabControl_SelectionChanged` 增加：

```csharp
            if (selectedTab == tabReceiveable) receiveableTab.Load();
            else if (selectedTab == tabPayable) payableTab.Load();
            else if (selectedTab == tabHasReceived) hasReceivedTab.Load();
            else if (selectedTab == tabHasPayable) hasPayableTab.Load();
            else if (selectedTab == tabInvoice) invoiceTab.Load();
```

4. `SaveProject` 改为（新增/修改都在事务内完成）：

```csharp
    private void SaveProject()
    {
        if (_project == null) return;

        try
        {
            ReadFormIntoProject();

            // 新项目没有名称输入框；按老系统 SetProjectName 规则补一个。
            if (string.IsNullOrWhiteSpace(_project.Name))
                _project.Name = BuildProjectName();

            using var tx = _db.Database.BeginTransaction();

            ProjBaseInfo target;
            if (_isNew || _project.ProjectId == 0)
            {
                _project.TransationGuid = Guid.NewGuid().ToString().ToUpper();
                _project.CreateTime = DateTime.Now;
                _project.BeginTime = DateTime.Now;
                _project.Status = 0;
                _db.ProjBaseInfos.Add(_project);
                _db.SaveChanges();
                target = _project;
            }
            else
            {
                var existing = _db.ProjBaseInfos.Find(_project.ProjectId)
                    ?? throw new InvalidOperationException("项目不存在");
                CopyEditableFields(existing);
                _db.SaveChanges();
                target = existing;
            }

            var userId = Session.CurrentUser?.UserId ?? 0;
            ProjectContractService.EnsureContractForProject(target, _db, userId);
            _db.SaveChanges();
            tx.Commit();

            _project.ContractId = target.ContractId;

            // 新合同创建后，重新加载合同缓存，否则合同显示会退回 ContractId。
            _contracts = _db.ContractBaseInfos.OrderBy(c => c.Name).ToList();

            _hasSavedChanges = true;
            _isNew = false;
            _isEditing = false;
            SetReadOnlyMode();
            EnableOtherTabs();
            BindFinanceTabs();
            BindForm();
            SetToolbarState();
            UpdateTitle();

            MessageBox.Show("保存成功！可继续录入财务数据。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"保存失败: {ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
```

5. `BtnDelete_Click` 改为：

```csharp
    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null || _project.ProjectId == 0)
        {
            MessageBox.Show("当前项目尚未保存，无法删除。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var result = MessageBox.Show($"确认删除项目 \"{_project.Name}\"？", "确认删除",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        // 删除本就要丢弃财务 Tab 里未保存的编辑；先取消，避免 OnClosing 在删除已提交后
        // 再次提示，甚至取消关闭把窗口留在已删除的数据上。
        receiveableTab.CancelEdit();
        payableTab.CancelEdit();

        try
        {
            using var tx = _db.Database.BeginTransaction();
            var project = _db.ProjBaseInfos.Find(_project.ProjectId);
            if (project != null)
            {
                var contractId = project.ContractId;
                _db.ProjBaseInfos.Remove(project);
                _db.SaveChanges();
                ProjectContractService.TryDeleteOrphanAutoContract(
                    contractId, project.ProjectId, _db);
            }
            tx.Commit();

            _deleteSucceeded = true;
            // 设置 DialogResult 即关闭对话框（无需再 Close()）。
            DialogResult = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"删除失败: {ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
```

6. `BtnCreate_Click` 末尾追加：

```csharp
        BindFinanceTabs();
```

7. `RefreshProjectFromDb()` 中在 `_project = fresh;` 之后加：

```csharp
                _contracts = _db.ContractBaseInfos.OrderBy(c => c.Name).ToList();
```

否则流程生成合同编号后，合同缓存里的 `ContractNumber` 仍是旧值，合同行不会刷新。

8. 在字段区新增 `private bool _hasSavedChanges;` 与 `private bool _deleteSucceeded;`，并新增 `OnClosing`：

```csharp
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_deleteSucceeded
            && (receiveableTab.HasUnsavedChanges || payableTab.HasUnsavedChanges))
        {
            var result = MessageBox.Show("财务 Tab 有未保存的修改，确定关闭吗？",
                "提示", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
        }

        // 保存成功后窗口保持打开；关闭时把「已保存」回传给列表页。
        // 删除分支已在提交后设置过 DialogResult，不重复设置。
        if (!_deleteSucceeded && _hasSavedChanges)
            DialogResult = true;

        base.OnClosing(e);
    }
```

- [ ] **Step 4: 更新测试**

1. `QQCPA.UITests/ProjectWindowBasicInfoTests.cs`：
   - `EditableControls` 中 `"CustomerListBox"` 改为 `"CustomerComboBox"`。
   - `neverLocked` 中 `"CustomerListBox"` 改为 `"CustomerComboBox"`。
   - 追加：

```csharp
    [Fact(DisplayName = "TC-PWBASIC-03 项目名称按客户+年度+服务类型生成")]
    public void BuildProjectName_ComposesCustomerAnnualAndServiceType()
    {
        Assert.Equal("北京全企2026审计",
            ProjectWindow.BuildProjectNameForTest("北京全企", "2026", "审计"));
        Assert.Equal("2026审计",
            ProjectWindow.BuildProjectNameForTest(null, "2026", "审计"));
    }
```

2. `QQCPA.UITests/ContractSelectTests.cs`：
   - 删除 `TC-CONTRACTSEL-02` 整个用例（`SelectContract` 已移除）。
   - `TC-CONTRACTSEL-01` 保留，并在方法末尾追加：

```csharp
        Assert.Equal("审计业务约定书（编号待生成）",
            ProjectWindow.FormatContractDisplayForTest(
                new ContractBaseInfo { ContractId = 9, Name = "审计业务约定书", IsAutoCreated = true }));
```

- [ ] **Step 5: 运行相关测试**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectWindowBasicInfoTests|FullyQualifiedName~ContractSelectTests" -v minimal
```

Expected: 全部通过。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Views/ProjectManagement/ProjectWindow.xaml QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs QQCPA.UITests/ProjectWindowBasicInfoTests.cs QQCPA.UITests/ContractSelectTests.cs
git commit -m "feat(project): 项目页合同只读显示、客户多选下拉与财务 Tab

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 11: 合同列表/汇总 SQL 改读存储编号

**Files:**
- Modify: `QQCPA/Views/CustomerManagement/ContractListPage.xaml.cs`
- Modify: `QQCPA/Helpers/ContractFilter.cs`
- Modify: `QQCPA/Views/FinanceManagement/ContractFinanceDataSummaryPage.xaml.cs`
- Modify: `QQCPA.UITests/ContractListQueryTests.cs`

**Interfaces:**
- Consumes: `Contract_BaseInfo.ContractNumber`
- Produces: 列表/汇总不再实时计算编号。

- [ ] **Step 1: 写失败断言**

在 `QQCPA.UITests/ContractListQueryTests.cs` 的 `TC_CONFLT_01` 中，`Assert.NotNull(hit);` 之后加入：

```csharp
        Assert.Equal("CNT-" + _name, hit!.ContractNumber);
```

- [ ] **Step 2: 运行测试确认失败**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ContractListQueryTests" -v minimal
```

Expected: TC-CONFLT-01 FAIL（当前 SQL 仍在按规则计算编号）。

- [ ] **Step 3: 改 ContractListPage SQL**

在 `ContractListPage.BaseSql` 中：

- 把 `ISNULL(cn.ContractNumber, '') AS ContractNumber` 改为 `ISNULL(c.ContractNumber, '') AS ContractNumber`；
- 把 `NameWithNumber` 改为 `ISNULL(c.Name, '') + ' (' + ISNULL(c.ContractNumber, '') + ')' AS NameWithNumber`；
- 删除 `nr`、`cust1`、`cn` 三个 `OUTER APPLY` 块（只服务于编号计算）。

同时更新文件头注释：编号直接读 `Contract_BaseInfo.ContractNumber`，不再实时计算。

- [ ] **Step 4: 改 ContractFilter**

`BuildKeywordWhere` 返回：

```csharp
        return $" AND (c.Name like '%{kw}%' OR c.ContractNumber like '%{kw}%')";
```

- [ ] **Step 5: 改 ContractFinanceDataSummaryPage SQL**

在 `BaseSql` 中：

- 把 42–45 行的编号计算替换为 `ISNULL(c.ContractNumber, '') AS ContractNumber,`；
- 删除 `nr` 与 `cust` 两个 `OUTER APPLY` 块。

- [ ] **Step 6: 运行测试确认通过**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ContractListQueryTests|FullyQualifiedName~ContractListPagePerformanceTests" -v minimal
```

Expected: 全部通过。

- [ ] **Step 7: 提交**

```bash
git add QQCPA/Views/CustomerManagement/ContractListPage.xaml.cs QQCPA/Helpers/ContractFilter.cs QQCPA/Views/FinanceManagement/ContractFinanceDataSummaryPage.xaml.cs QQCPA.UITests/ContractListQueryTests.cs
git commit -m "perf(contract): 合同列表/汇总改读存储合同编号

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 12: 全量构建、测试与手动验证

**Files:**
- Modify: `docs/superpowers/specs/2026-10-20-contract-project-relation-design.md`（仅当实现中发现偏差时更新）

- [ ] **Step 1: 停止 FileServer**

```bash
# 查看是否在运行
tasklist | grep -i QQCPA.FileServer || true
# 若在运行，结束它（PID 从上一行取）
# taskkill //PID <pid> //F
```

- [ ] **Step 2: 全量构建**

```bash
dotnet build QQCPA.sln -v minimal
```

Expected: 0 errors。

- [ ] **Step 3: 确认没有 QQCPA.exe**

```bash
tasklist | grep -i "QQCPA.exe" || true
```

若在运行，先关闭。

- [ ] **Step 4: 运行后端测试**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj -v minimal
```

Expected: 全部通过。已知与本次无关的历史失败（如 DevExpress 试用弹窗）若出现，记录实际输出，不得声称通过。

- [ ] **Step 5: 启动 FileServer（手动测试）**

自动化验证（构建/测试）结束后，由控制方重新启动后端，供手动测试使用：

```bash
cd /c/Work/Project/QQCPA/QQCPA.FileServer/bin/Debug/net9.0
./QQCPA.FileServer.exe
```

- [ ] **Step 6: 手动验证清单**（由用户执行，子代理只报告自动化验证结果）

用 `liujw/961217` 登录，逐项确认：

1. 新建项目，不选合同 → 保存后合同自动创建；项目页合同行显示 `项目名称（编号待生成）`。
2. 客户字段为多选下拉，勾选两个客户后保存、重开项目回显正确。
3. 项目页“应收信息/应付信息”可新增、修改、删除；“已收信息”可新增已收；“已付信息/已开发票”只读。
4. 打开同一合同 → 合同页 5 个财务 Tab 能看到项目页录入的数据，且没有新增/修改/删除按钮。
5. 自动合同在合同页基本信息只读，提示“该合同由项目自动创建，请在项目中修改”。
6. 历史合同在合同页基本信息仍可修改，财务 Tab 只读。
7. 启动项目流程并流转到 `isCreateNumber` 节点 → 项目编号与合同编号生成；项目窗摘要栏显示项目编号，合同行显示编号。
8. 打开一个与其他项目共享合同的历史项目 → 财务 Tab 显示合同口径数据。
9. 删除一个只有自动合同、无财务数据的项目 → 合同一并删除；删除有财务数据的项目 → 合同保留。
10. 合同列表页与客户窗口不再有“新增合同”入口。

- [ ] **Step 7: 提交收尾**

只提交本次改造的设计与计划文档，不要把既有的 `.claude/settings.local.json` 等无关改动带进来：

```bash
git add docs/superpowers/specs/2026-10-20-contract-project-relation-design.md \
        docs/superpowers/plans/2026-10-20-contract-project-relation.md
git commit -m "docs: 合同项目关系改造设计与实施计划

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Self-Review

**Spec coverage:**
- 新增两列 + 回填 + 冻结：Task 1。
- 自动建合同 / 字段镜像 / 单向同步 / 孤立删除：Task 2。
- 项目/合同编号生成与流程触发：Task 3、Task 4。
- 5 个共用财务 Tab 控件：Task 5–8。
- ContractWindow 只读、关闭手动新增：Task 9。
- ProjectWindow 合同显示、客户多选下拉、财务 Tab、保存/删除联动、项目名称生成：Task 10。
- 列表/汇总改读存储编号：Task 11。
- 历史数据影响与验证：Task 12 + 手动清单。
- 权限复用：Task 6–8 的 `ModuleId` 常量。
- 测试计划：Task 1–4、10、11 的测试 + Task 12 全量/手动。

**Placeholder scan:** 未使用 TBD/TODO；所有代码步骤均带实际代码。

**Type consistency:**
- `EnsureContractForProject(ProjBaseInfo, SageLightDbContext, int)` 在 Task 2 定义，Task 3/10 调用一致。
- `TryDeleteOrphanAutoContract(int, int, SageLightDbContext)` 在 Task 2 定义，Task 10 调用一致。
- `GenerateForProjectByTransationGuid(string)` 在 Task 3 定义，Task 4 调用一致。
- `FlowWindow.ShouldGenerateNumberForNode(FlowNode?)` 在 Task 4 定义并测试。
- 控件依赖属性 `ContractId` / `DefaultProjectId` / `IsReadOnly` 在 Task 5 定义，Task 9/10 使用一致。
