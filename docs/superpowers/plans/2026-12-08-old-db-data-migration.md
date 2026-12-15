# 老库新增数据迁移 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 删除本机 SageLightDB 的 106 条测试合同与 106 条测试项目，把 OldSageLightDB 新增的 12 客户、20 合同、21 项目及其财务/报告关联数据转换迁入本机，再同步到 152.136.255.177 的 sagelightdb 并清掉远程测试合同。

**Architecture:** 本机在同一 SQL Server 实例内跨库 `INSERT … SELECT`，单事务完成删除与插入；远程没有老库，由 PowerShell 从本机读取迁移后的精确行，生成 UTF-8 BOM 的幂等 INSERT 脚本，经 Posh-SSH 上传后用服务器上的 `sqlcmd -i` 执行。所有破坏性操作前先做表级备份，全部校验通过才算完成。

**Tech Stack:** SQL Server（本机 + 远程）、sqlcmd、PowerShell 5.1 + Posh-SSH 4.0、System.Data.SqlClient。

**Spec:** `docs/superpowers/specs/2026-12-08-old-db-data-migration-design.md`

## Global Constraints

- 选行口径只有一种：按主键“老库有、本机没有”（`NOT EXISTS`），禁止按名称、时间或 `CREATE_TIME >` 过滤。
- 显式 ID 必须保留：身份列插入前 `SET IDENTITY_INSERT dbo.<表> ON`，插入后 `OFF`；禁止让数据库重新生成 ID。
- 插入项目前必须 `DISABLE TRIGGER InsertProjectName ON dbo.Proj_BaseInfo`，否则 `ProjectNumber` 被 `F_GetProjectNumber` 覆盖；插入实收/实付前禁用 `InsertRealCollection` / `InsertRealPayable`。
- 转换值固定：`ContractNumber = Name`、`IsAutoCreated = 0`、`SubServiceTypeID = NULL`、`IsPerformance = 0`；`ProjectNumber` 保留老库原值。
- 所有 `.sql` 与 `.ps1` 文件必须 UTF-8 **带 BOM**；sqlcmd 一律带 `-f 65001`。无 BOM 的中文会被按 GBK 解码并静默吞行。
- 目标行数：客户 6819、合同 19847、项目 20545、渠道 120。测试 ID 最终为 0。
- 不修改表结构、不改应用代码、不重同步已有行、不迁移物理文件。
- 不执行 git commit（用户未要求；`artifacts/` 已被 `.gitignore` 忽略）。
- 脚本与日志统一放 `artifacts/migration-20261208/`。

## Review Focus

- 中文名称/描述在远程脚本中乱码：BOM + `sqlcmd -f 65001`，并用 `CHECKSUM_AGG(BINARY_CHECKSUM(...))` 本机/远程对账。
- `ProjectNumber` 被触发器重算：插入前禁用触发器，校验 21 个项目与老库 `ProjectNumber` 完全一致。
- 外键/引用缺失：渠道 871、客户、机构、字典必须先在目标库存在；插入顺序固定，校验时做孤儿检查。
- 测试数据隐藏关联：删除前扫描全部 18 张引用表，任何一张 >0 就回滚并报告。
- 远程脚本重复执行：每行 INSERT 套 `IF NOT EXISTS (…主键…)`，删除段允许 0 或 106 条。

---

### Task 1: 基线采集与清单落盘

**Files:**
- Create: `artifacts/migration-20261208/00-baseline.sql`
- Create: `artifacts/migration-20261208/test-contract-ids.txt`
- Create: `artifacts/migration-20261208/test-project-ids.txt`
- Create: `artifacts/migration-20261208/baseline.log`

**Interfaces:**
- Produces: 两个 ID 清单文件（每行一个整数），供 Task 8 生成远程删除语句；`baseline.log` 中的迁移前计数作为后续校验基准。

- [ ] **Step 1: 建目录并写基线脚本（UTF-8 BOM）**

脚本内容（`SET NOCOUNT ON` 开头）依次输出：

```sql
-- 1) 三张主表计数与 ID 范围（本机 / 老库各一份）
-- 2) 测试合同 ID：本机有、老库没有
-- 3) 测试项目 ID：本机有、老库没有
-- 4) 新增客户/合同/项目计数（老库有、本机没有）
-- 5) 渠道 871 是否缺失
-- 6) 新合同/新项目在 12 张关联表中的行数
-- 7) 测试合同/项目在 18 张引用表中的行数（必须全 0）
```

- [ ] **Step 2: 生成两个测试 ID 清单**

```bash
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB -h -1 -W \
  -Q "SET NOCOUNT ON; SELECT c.ContractID FROM dbo.Contract_BaseInfo c WHERE NOT EXISTS (SELECT 1 FROM OldSageLightDB.dbo.Contract_BaseInfo o WHERE o.ContractID=c.ContractID) ORDER BY c.ContractID" \
  | tr -d '\r' | grep -E '^[0-9]+$' > artifacts/migration-20261208/test-contract-ids.txt
```

项目清单同样处理 `Proj_BaseInfo`。两文件预期各 106 行。

- [ ] **Step 3: 运行基线并核对预期**

Run: `sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -i artifacts/migration-20261208/00-baseline.sql -o artifacts/migration-20261208/baseline.log -f 65001 -W -s "|"`

Expected：客户 6807/6819、合同 19933/19847、项目 20630/20545；测试合同 106、测试项目 106；新增 12/20/21；渠道 871 缺失 1；18 张引用表测试行数全部 0。

---

### Task 2: 本机表级备份

**Files:**
- Create: `artifacts/migration-20261208/10-local-backup.sql`

**Interfaces:**
- Produces: 12 张 `<表名>_bak_20261208` 备份表，供回滚使用。

- [ ] **Step 1: 写备份脚本**

对以下 12 张表循环执行：若备份表已存在则先 `DROP TABLE`，再 `SELECT * INTO dbo.<表>_bak_20261208 FROM dbo.<表>`。

```
Cust_Organization, Cust_Channel, Contract_BaseInfo, Proj_BaseInfo,
Contract_Receiveable, Contract_Payable, Fina_RealCollection, Fina_RealPayable,
Fina_HasReceived, Fina_HasPayable, Fina_Invoice, Proj_ReportInfo
```

用 `sys.tables` + 动态 SQL 实现循环，避免 12 段重复。

- [ ] **Step 2: 执行并验证**

Run: `sqlcmd ... -i 10-local-backup.sql -o backup.log -f 65001 -b`

Expected：`SELECT COUNT(*) FROM sys.tables WHERE name LIKE '%_bak_20261208'` 返回 12；备份表行数与本表一致。

---

### Task 3: 本机删除测试合同/项目

**Files:**
- Create: `artifacts/migration-20261208/20-local-cleanup.sql`

**Interfaces:**
- Consumes: Task 1 的基线（测试行数）。
- Produces: 本机合同 19827、项目 20524、测试 ID 归零。

- [ ] **Step 1: 写删除脚本（单事务 + 前置断言）**

```sql
SET NOCOUNT ON; SET XACT_ABORT ON;
BEGIN TRAN;

-- 前置断言：任何引用表存在测试行则回滚
IF EXISTS (SELECT 1 FROM dbo.Proj_ReportInfo r
           JOIN dbo.Proj_BaseInfo p ON p.ProjectID=r.ProjectID
           WHERE NOT EXISTS (SELECT 1 FROM OldSageLightDB.dbo.Proj_BaseInfo o WHERE o.ProjectID=p.ProjectID))
    THROW 51000, N'测试项目仍有关联报告，终止', 1;
-- （对其余 17 张引用表逐张做同类断言）

DELETE p FROM dbo.Proj_BaseInfo p
WHERE NOT EXISTS (SELECT 1 FROM OldSageLightDB.dbo.Proj_BaseInfo o WHERE o.ProjectID=p.ProjectID);

DELETE c FROM dbo.Contract_BaseInfo c
WHERE NOT EXISTS (SELECT 1 FROM OldSageLightDB.dbo.Contract_BaseInfo o WHERE o.ContractID=c.ContractID);

COMMIT;
```

- [ ] **Step 2: 执行并验证**

Run: `sqlcmd ... -i 20-local-cleanup.sql -o cleanup.log -f 65001 -b`

Expected：项目 20524、合同 19827；`test-contract-ids.txt` 中的 ID 在本机计数为 0；备份表仍保留原 20630/19933 行。

---

### Task 4: 本机主表迁移（渠道、客户、合同、项目）

**Files:**
- Create: `artifacts/migration-20261208/30-local-base.sql`

**Interfaces:**
- Consumes: Task 3 清理后的本机库。
- Produces: 渠道 871、12 客户、20 合同、21 项目；供 Task 5 的关联行引用。

- [ ] **Step 1: 写插入脚本（单事务）**

按顺序执行，每段都带 `IF NOT EXISTS` 防重：

1. `Cust_Channel`：插入老库有、本机无的行（仅 871）。
2. `Cust_Organization`：插入老库有、本机无的 12 行。
3. `Contract_BaseInfo`：20 行，显式列清单，末尾两列写死 `Name AS ContractNumber, CAST(0 AS bit) AS IsAutoCreated`。
4. `Proj_BaseInfo`：先 `DISABLE TRIGGER InsertProjectName`，插入 21 行（`NULL AS SubServiceTypeID, CAST(0 AS bit) AS IsPerformance`，`ProjectNumber` 取老库原值），再 `ENABLE TRIGGER`。

每张表 `SET IDENTITY_INSERT dbo.<表> ON/OFF`。

- [ ] **Step 2: 执行并验证**

Run: `sqlcmd ... -i 30-local-base.sql -o base.log -f 65001 -b`

Expected：客户 6819、合同 19847、项目 20545、渠道 120；新合同 20 条满足 `ContractNumber=Name AND IsAutoCreated=0`；21 个新项目 `ProjectNumber` 与老库逐条相等、`SubServiceTypeID IS NULL`、`IsPerformance=0`。

---

### Task 5: 本机关联数据迁移（财务与报告）

**Files:**
- Create: `artifacts/migration-20261208/40-local-dependent.sql`

**Interfaces:**
- Consumes: Task 4 插入的合同/项目 ID。
- Produces: 应收 17、应付 2、实收记录 14、实付记录 2、收款 14、付款 2、发票 11、报告 13。

- [ ] **Step 1: 写插入脚本（顺序固定）**

1. `Fina_RealCollection`（14，禁 `InsertRealCollection`）
2. `Fina_RealPayable`（2，禁 `InsertRealPayable`）
3. `Contract_Receiveable`（17）
4. `Contract_Payable`（2）
5. `Fina_HasReceived`（14）
6. `Fina_HasPayable`（2）
7. `Fina_Invoice`（11）
8. `Proj_ReportInfo`（13）

行集合定义：父 ID 属于“老库有、本机无”的合同/项目；实收/实付行再按其引用的 `RealCollectionID` / `RealPayableID` 带入对应主表行。每张表 `IDENTITY_INSERT`，插入后恢复触发器。

- [ ] **Step 2: 执行并验证**

Run: `sqlcmd ... -i 40-local-dependent.sql -o dependent.log -f 65001 -b`

Expected：行数 17/2/14/2/11/13；`Fina_HasReceived` 的 14 个 `RealCollectionID` 均能在本机命中，`Fina_HasPayable` 的 2 个 `RealPayableID` 同理；无孤儿外键。

---

### Task 6: 本机完整校验与对账清单

**Files:**
- Create: `artifacts/migration-20261208/90-verify-local.sql`
- Create: `artifacts/migration-20261208/local-checksums.txt`

**Interfaces:**
- Produces: 本机最终计数、ID 集合、转换抽查、与老库的 53 行逐列差异、12 张表的 `CHECKSUM_AGG(BINARY_CHECKSUM(...))` 清单，供 Task 10 与远程对比。

- [ ] **Step 1: 写校验脚本**

包含：

```sql
-- 计数：6819 / 19847 / 20545 / 120
-- 测试 ID 计数：0
-- 新增 ID 计数：12 / 20 / 21
-- 关联行计数：17 / 2 / 14 / 2 / 11 / 13
-- 转换抽查：ContractNumber=Name、IsAutoCreated=0、SubServiceTypeID IS NULL、IsPerformance=0
-- 与老库 53 行逐列 EXCEPT：两个方向都为 0（排除 ContractNumber/IsAutoCreated/SubServiceTypeID/IsPerformance）
-- 每张迁移表的 CHECKSUM_AGG(BINARY_CHECKSUM(全部迁移列))，按本次 ID 集合过滤
```

- [ ] **Step 2: 执行并保存结果**

Run: `sqlcmd ... -i 90-verify-local.sql -o verify-local.log -f 65001 -W -s "|"`

Expected：所有计数与断言为 0 差异；把 checksum 结果另存 `local-checksums.txt`。

---

### Task 7: 远程预检与备份

**Files:**
- Create: `artifacts/migration-20261208/ssh-remote.ps1`
- Create: `artifacts/migration-20261208/50-remote-backup.sql`
- Create: `artifacts/migration-20261208/remote-preflight.log`

**Interfaces:**
- Consumes: Posh-SSH 4.0、SSH 凭据（Administrator / 1234qwer!@#$QWER）。
- Produces: 远程 12 张 `_bak_20261208` 备份表；确认远程触发器/外键/身份列与预期一致；确认 106 条测试合同存在且无关联行。

- [ ] **Step 1: 写 SSH 封装脚本（UTF-8 BOM）**

复用已验证的 Posh-SSH 模式：`New-SSHSession -AcceptKey`、`Invoke-SSHCommand`、`Remove-SSHSession`；封装 `Run($cmd)` 输出 `exit code + stdout + stderr`。密码只出现在脚本内，不写入日志。

- [ ] **Step 2: 远程预检**

查询并核对：

```sql
SELECT IS_SRVROLEMEMBER('sysadmin');                 -- 1
SELECT name FROM sys.triggers WHERE name IN ('InsertProjectName','InsertRealCollection','InsertRealPayable'); -- 3
SELECT COUNT(*) FROM Contract_BaseInfo WHERE ContractID IN (<106 个 ID>);   -- 106
SELECT COUNT(*) FROM Contract_Receiveable WHERE ContractID IN (<106 个 ID>); -- 0
SELECT COUNT(*) FROM Contract_Payable   WHERE ContractID IN (<106 个 ID>);  -- 0
SELECT COUNT(*) FROM Proj_BaseInfo WHERE ProjectID BETWEEN 52988 AND 53009; -- 0
SELECT COUNT(*) FROM Cust_Organization WHERE CustID BETWEEN 31310 AND 31321;-- 0
SELECT COUNT(*) FROM Cust_Channel WHERE ChannelID=871;                      -- 0
```

- [ ] **Step 3: 上传并执行远程备份脚本**

`Set-SCPItem` 上传 `50-remote-backup.sql` 到 `C:\Temp\`，执行：

`sqlcmd -S localhost -E -C -d sagelightdb -i C:\Temp\50-remote-backup.sql -f 65001 -b`

Expected：备份表 12 张、行数与源表一致；`Contract_BaseInfo_bak_20261208` 含 19933 行（含 106 条测试合同）。

---

### Task 8: 生成并空跑远程迁移脚本

**Files:**
- Create: `artifacts/migration-20261208/generate-remote.ps1`
- Create: `artifacts/migration-20261208/remote-migrate-20261208.sql`

**Interfaces:**
- Consumes: Task 4/5 迁移后的本机行、Task 1 的两个测试 ID 清单。
- Produces: 幂等远程脚本，Task 9 上传执行。

- [ ] **Step 1: 写生成器（UTF-8 BOM）**

用 `System.Data.SqlClient` 连接本机，按固定表顺序和固定列清单（来自 `sys.columns`，排除计算列）读取行，逐行生成：

```sql
IF NOT EXISTS (SELECT 1 FROM dbo.<表> WHERE <主键>=<值>) BEGIN INSERT INTO dbo.<表> (<列…>) VALUES (<值…>); END;
```

值格式化规则：

| 类型 | 输出 |
|---|---|
| NULL | `NULL` |
| nvarchar/varchar/nchar/char/text/ntext | `N'…'`，单引号翻倍 |
| smalldatetime/datetime | `CONVERT(datetime,'yyyy-MM-ddTHH:mm:ss.fff',126)` |
| bit | `0` / `1` |
| int/tinyint/smallint/bigint | invariant 整数 |
| money/decimal | invariant，`.` 小数 |

脚本骨架：`SET NOCOUNT ON; SET XACT_ABORT ON; BEGIN TRAN;` → 删除远程测试合同 → 禁用三个触发器 → 按 Task 4/5 顺序逐表 `IDENTITY_INSERT ON` + 插入 + `OFF` → 恢复触发器 → `COMMIT;`。删除段：

```sql
DECLARE @n int = (SELECT COUNT(*) FROM dbo.Contract_BaseInfo WHERE ContractID IN (<106 个 ID>));
IF @n NOT IN (0,106) THROW 51001, N'远程测试合同数量异常', 1;
DELETE FROM dbo.Contract_BaseInfo WHERE ContractID IN (<106 个 ID>);
```

- [ ] **Step 2: 生成并静态检查**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File artifacts/migration-20261208/generate-remote.ps1`

Expected：文件 UTF-8 BOM；含 12 张表的插入段；`INSERT` 行数约 130；ID 集合与 Task 6 一致；无成对的裸零宽字符或乱码。

- [ ] **Step 3: 本机空跑验证幂等性**

Run: `sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB -i artifacts/migration-20261208/remote-migrate-20261208.sql -f 65001 -b -o artifacts/migration-20261208/remote-script-dryrun.log`

Expected：成功退出；本机计数不变（全部命中 `IF NOT EXISTS`）；测试删除计数为 0；触发器已恢复。

---

### Task 9: 远程执行迁移脚本

**Files:**
- Modify: `artifacts/migration-20261208/ssh-remote.ps1`（增加上传与执行命令）
- Create: `artifacts/migration-20261208/remote-execute.log`

**Interfaces:**
- Consumes: Task 8 生成的脚本。
- Produces: 远程库写入完成。

- [ ] **Step 1: 上传脚本**

`Set-SCPItem -ComputerName 152.136.255.177 -Credential $cred -Path remote-migrate-20261208.sql -Destination C:\Temp -AcceptKey`

Expected：返回成功；远程 `dir C:\Temp\remote-migrate-20261208.sql` 可见且字节数与本机一致。

- [ ] **Step 2: 执行**

Run（经 SSH）：`sqlcmd -S localhost -E -C -d sagelightdb -i C:\Temp\remote-migrate-20261208.sql -f 65001 -b -o C:\Temp\remote-migrate.log`

Expected：退出码 0；日志无“错误/Error”；无 `XACT_ABORT` 回滚。

- [ ] **Step 3: 失败处理**

若失败：脚本为单事务，远程数据不会半途提交；根据日志修正后重跑（幂等）。若反复失败，从 `_bak_20261208` 表恢复并停下报告。

---

### Task 10: 远程校验与对账

**Files:**
- Create: `artifacts/migration-20261208/verify-remote.sql`
- Create: `artifacts/migration-20261208/remote-checksums.txt`

**Interfaces:**
- Consumes: Task 6 的 `local-checksums.txt`。
- Produces: 远程最终校验结果。

- [ ] **Step 1: 上传并运行校验脚本**

`verify-remote.sql` 与 Task 6 相同的计数/ID/转换/孤儿检查，但使用远程可用的表名（无老库三部分名）。

Run（经 SSH）：`sqlcmd -S localhost -E -C -d sagelightdb -i C:\Temp\verify-remote.sql -f 65001 -b -W -s "|"`

- [ ] **Step 2: 对比 checksum**

把远程 12 张表的 `CHECKSUM_AGG(BINARY_CHECKSUM(...))` 与 `local-checksums.txt` 逐表对比。

Expected：全部相等；计数 6819/19847/20545/120；测试 ID 计数 0；关联行 17/2/14/2/11/13；孤儿检查 0。

---

### Task 11: 收尾与报告

**Files:**
- Create: `artifacts/migration-20261208/migration-20261208-report.md`

**Interfaces:**
- Consumes: Task 6/10 的校验输出。
- Produces: 一页迁移报告：执行时间、两边计数、校验结果、备份表清单、回滚方法。

- [ ] **Step 1: 写报告**

包含：

- 本机/远程最终计数与预期对照表。
- 测试数据删除确认（合同/项目各 106，引用表 0）。
- 新增数据 ID 清单与关联行计数。
- 本机 vs 远程 checksum 对比结果。
- 备份表名与保留建议。
- 遗留事项：已有合同/项目下的新子记录未迁（如发票 79993）；物理文件未迁。

- [ ] **Step 2: 最终确认**

Run: 报告中的每条结论都必须有对应日志行；没有日志证据的结论删除。

Expected：报告完成，备份保留，等待用户验收。

## Self-Review

- **Spec coverage:** 删除测试数据（Task 3）、主表迁移（Task 4）、关联数据（Task 5）、远程同步（Task 7–10）、转换规则（Task 4/5）、备份与回滚（Task 2/7/11）、校验（Task 6/10）均有对应任务。✓
- **Step scan:** 每个步骤都有明确命令与预期输出；没有“处理边界情况”式空话。✓
- **Type consistency:** 表名、列名、触发器名、文件路径在任务间一致。✓
- **Review Focus:** 中文乱码（Task 8/10 checksum）、触发器（Task 4/5 禁启用 + Task 6 校验）、外键 871（Task 4/7）、隐藏关联（Task 1/3 断言）、重复执行（Task 8 幂等 + 空跑）均有测试步骤。✓
- **Proportion:** 计划聚焦决策与验证，未展开逐条 INSERT 代码。✓
