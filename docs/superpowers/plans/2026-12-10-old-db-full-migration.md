# 老库全量迁移 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 交付 `database/migration/full/` 下可重复执行的 6 个 SQL 脚本与操作手册，把 `OldSageLightDB` 的业务数据全量装入新结构的 `sagelightdb`，保留新库系统设置与新系统自有数据。

**Architecture:** 同实例跨库 `INSERT … SELECT`。`00-preflight` 用元数据表登记“重载表清单、列转换规则、设置表主键、保留表引用”，并做全部前置检查；`20-wipe` 按外键倒序清空业务表；`30-load` 动态求列交集、禁用触发器与外键、显式 ID 逐表装载；`40-post` 回填已有编号、给缺失行发号、推进项目编号计数器；`90-verify` 逐项断言。所有脚本 UTF-8 带 BOM，`sqlcmd -f 65001` 执行。

**Tech Stack:** SQL Server（本机/正式环境同实例）、sqlcmd、PowerShell 5.1（仅 BOM 工具与编排）。

**Spec:** `docs/superpowers/specs/2026-12-10-old-db-full-migration-design.md`

## Global Constraints

- 所有 `.sql`/`.ps1` 文件必须 UTF-8 **带 BOM**；sqlcmd 一律 `-f 65001 -b`。无 BOM 的中文会被按 GBK 解码并静默吞行。
- 源库名由每个脚本顶部 `@SourceDb sysname = N'OldSageLightDB'` 指定；目标库为当前连接库。
- 重载表清单只登记一次：`00-preflight.sql` 写入 `dbo._mig_table`；`20/30/40/90` 都从该表读取，禁止在多个脚本重复硬编码。
- 列清单一律由 `sys.columns` 求交集动态生成；新列的值只来自 `dbo._mig_column_rule`。发现“目标库新增 NOT NULL、无默认值、又不在规则表”的列，预检必须 `THROW`。
- 显式 ID 必须保留：每张表 `SET IDENTITY_INSERT dbo.<表> ON/OFF`；禁止让数据库重发 ID。
- 装载期间必须禁用 4 个触发器：`InsertProjectName`、`UpadateProjectName`、`InsertRealCollection`、`InsertRealPayable`；`TRY/CATCH` 中恢复。
- 老库本身就违约的 2 条外键（`FK_Cust_Organization_Cust_Channel` 69 行、`FK_Proj_ReportInfo_Proj_BaseInfo` 23 行）装载时 `NOCHECK`，完成后 `WITH NOCHECK` 重新启用；其余 21 条外键保持启用。
- 保留不动的表：18 张系统设置 + `Sys_UserLog` + 13 张新系统自有表 + 全部 `_bak_*` + `sysdiagrams`。
- 转换值固定：`ContractNumber = Name`、`IsAutoCreated = 0`、财务编号列与 `BeginTime/EndTime/SubServiceTypeID = NULL`、`IsPerformance = ISNULL(老库值,0)`。
- 编号：清空前暂存目标库 `ReportID→ReportNumber`、`SignReportID→ModifyNumber`；重载后先回填，缺失行按前缀 `max+1` 发号；`ReportFolderName = N'报告信息 # ' + ReportID`、`ModifyFolderName = N'报告修改 # ' + SignReportID`。
- `40-post` 把 `Proj_NumberRule.SequenceNumber` 推进到 `max(当前值, 已用最大 SequenceNumber)`；`Contract_NumberRule` 不动。
- 不执行 `git commit`（用户未要求）。
- 破坏性操作只允许先对测试副本 `SageLightDB_MigTest` 演练；真实开发库执行必须等 Task 9 的显式确认。

## Review Focus

- **重复执行/中途失败**：`20/30/40` 必须可重跑；`30` 失败后 4 个触发器与 2 条外键必须已恢复。Task 4/5 各有一条重跑或失败复现测试。
- **未来新增列**：目标库以后加列时，预检必须拦截“NOT NULL、无默认值、无规则”的列，而不是装载时才报错。Task 2 用“删一条规则”复现。
- **中文编码**：脚本无 BOM 会静默损坏 `报告信息 #` 等字面量。Task 1/8 有 BOM 校验步骤。
- **编号重算**：已有报告/修改编号必须原样保留，缺失行不得撞号。Task 6 断言暂存编号 100% 保留且全表唯一。
- **大事务与日志**：`Sys_Information(163k)`、`Sys_InformationDetail(208k)`、`Flow_DealTransation(107k)` 在单个事务内删除/插入。Task 8 在完整副本上演练并记录耗时与日志增长。

---

### Task 1: 脚本目录、BOM 工具与测试副本

**Files:**
- Create: `database/migration/full/tools/Set-Utf8Bom.ps1`
- Create: `database/migration/full/README.md`（Task 8 填内容，此处先建空壳）
- Create: `artifacts/migration-full/`（gitignored，备份与日志）

**Interfaces:**
- Produces: 测试库 `SageLightDB_MigTest`（与 `SageLightDB` 同结构同数据）；`Set-Utf8Bom.ps1 -Path <file>` 把文件重写为 UTF-8 BOM。

- [ ] **Step 1: 写 BOM 工具（纯 ASCII，不需要 BOM）**

```powershell
param([Parameter(Mandatory=$true)][string]$Path)
$text = [IO.File]::ReadAllText($Path, [Text.Encoding]::UTF8)
[IO.File]::WriteAllText($Path, $text, (New-Object Text.UTF8Encoding $true))
Write-Output "BOM written: $Path"
```

- [ ] **Step 2: 建目录与空 README**

Run:
```bash
mkdir -p database/migration/full/tools artifacts/migration-full
printf '# 老库全量迁移操作手册\n' > database/migration/full/README.md
```

- [ ] **Step 3: 备份并还原测试副本**

Run:
```bash
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -b -Q "BACKUP DATABASE SageLightDB TO DISK=N'C:\Work\Project\QQCPA\artifacts\migration-full\dev-target-before.bak' WITH COPY_ONLY, INIT"
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -b -Q "RESTORE DATABASE SageLightDB_MigTest FROM DISK=N'C:\Work\Project\QQCPA\artifacts\migration-full\dev-target-before.bak' WITH MOVE N'SageLightDB' TO N'C:\Program Files\Microsoft SQL Server\MSSQL16.MSSQLSERVER\MSSQL\DATA\SageLightDB_MigTest.mdf', MOVE N'SageLightDB_log' TO N'C:\Program Files\Microsoft SQL Server\MSSQL16.MSSQLSERVER\MSSQL\DATA\SageLightDB_MigTest_log.ldf', REPLACE"
```

Expected: 两条命令退出码 0。若数据文件路径不同，先用 `RESTORE FILELISTONLY` 查出逻辑名与实际目录再改 `MOVE`。

- [ ] **Step 4: 验证副本**

Run:
```bash
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -W -Q "SET NOCOUNT ON; SELECT (SELECT COUNT(*) FROM Cust_Organization) cust,(SELECT COUNT(*) FROM Contract_BaseInfo) contract,(SELECT COUNT(*) FROM Proj_BaseInfo) project,(SELECT COUNT(*) FROM Proj_ReportInfo) report;"
```

Expected: `6819 | 19847 | 20545 | 24211`（与 `SageLightDB` 当前值一致）。

---

### Task 2: 00-preflight.sql — 元数据登记与前置检查

**Files:**
- Create: `database/migration/full/00-preflight.sql`

**Interfaces:**
- Consumes: 数据库 `@SourceDb`、当前库。
- Produces: 以下持久表（每次运行先 `DROP` 再建）：
  - `dbo._mig_table(TableName sysname PK, LoadOrder int, WipeOrder int)` — 34 行
  - `dbo._mig_column_rule(TableName, ColumnName, ExprTemplate nvarchar(400))` — 15 行
  - `dbo._mig_setting_key(TableName, KeyColumn)` — 15 行
  - `dbo._mig_retained_ref(TableName, ColumnName, RefTable, RefColumn)` — 16 行
  - `dbo._mig_baseline(TableName sysname PK, SourceRows bigint)` — 34 行
  - `dbo._mig_settings_snapshot(TableName sysname PK, RowCount bigint, Checksum bigint)` — 19 行
  - `dbo._mig_state(Item sysname PK, Value nvarchar(400))`
- 顶部变量：`@SourceDb sysname=N'OldSageLightDB'`、`@CleanOrphans bit=0`。

- [ ] **Step 1: 写脚本骨架与变量**

```sql
SET NOCOUNT ON; SET XACT_ABORT ON;
-- 不写 USE：目标库 = 当前连接库（sqlcmd -d 指定），避免演练时误连真实库
DECLARE @SourceDb sysname = N'OldSageLightDB';
DECLARE @CleanOrphans bit = 0;
PRINT N'Target DB: ' + DB_NAME();
IF DB_ID(@SourceDb) IS NULL THROW 51000, N'源库不存在', 1;
IF DB_ID(@SourceDb) = DB_ID() THROW 51001, N'源库与目标库不能相同', 1;
```

- [ ] **Step 2: 重建 7 张元数据表并登记重载清单（34 表）**

```sql
-- DROP IF EXISTS 省略，逐表建
INSERT dbo._mig_table(TableName,LoadOrder,WipeOrder) VALUES
(N'Cust_Channel',1,34),(N'Cust_Organization',2,33),(N'Cust_ConnectionPerson',3,32),
(N'Contract_BaseInfo',4,31),(N'Contract_Receiveable',5,30),(N'Contract_Payable',6,29),
(N'Proj_BaseInfo',7,28),(N'Proj_ReportInfo',8,27),(N'Proj_SignReport',9,26),
(N'BankAccount',10,25),(N'Fina_RealCollection',11,24),(N'Fina_RealPayable',12,23),
(N'Fina_HasReceived',13,22),(N'Fina_HasPayable',14,21),(N'Fina_Invoice',15,20),
(N'Fina_InvoiceDetail',16,19),(N'Fina_ContractAccountReceiveable',17,18),
(N'Flow_DealTransation',18,17),(N'Flow_Opinion',19,16),
(N'Sys_Information',20,15),(N'Sys_InformationDetail',21,14),
(N'Sys_MessageBoard',22,13),(N'Sys_Message',23,12),(N'File_Management',24,11),
(N'Pers_EmployInfo',25,10),(N'Pers_PositionChange',26,9),(N'Pers_DailyReport',27,8),
(N'Pers_FileDictionary',28,7),(N'Proj_ModifyReportLog',29,6),
(N'Proj_TaskInfo',30,5),(N'Proj_TaskRecord',31,4),(N'Proj_TaskType',32,3),
(N'Proj_WorkPlan',33,2),(N'tempPay',34,1);
```

- [ ] **Step 3: 登记 14 条列转换规则**

```sql
INSERT dbo._mig_column_rule(TableName,ColumnName,ExprTemplate) VALUES
(N'Contract_BaseInfo',N'ContractNumber',N'o.Name'),
(N'Contract_BaseInfo',N'IsAutoCreated',N'CAST(0 AS bit)'),
(N'Contract_Receiveable',N'ReceiveableNumber',N'NULL'),
(N'Contract_Payable',N'PayableNumber',N'NULL'),
(N'Fina_HasReceived',N'HasReceivedNumber',N'NULL'),
(N'Fina_HasReceived',N'BeginTime',N'NULL'),
(N'Fina_HasReceived',N'EndTime',N'NULL'),
(N'Fina_HasPayable',N'HasPayableNumber',N'NULL'),
(N'Proj_BaseInfo',N'SubServiceTypeID',N'NULL'),
(N'Proj_BaseInfo',N'IsPerformance',N'CAST(ISNULL(o.IsPerformance,0) AS bit)'),
(N'Proj_ReportInfo',N'ReportName',N'NULL'),
(N'Proj_ReportInfo',N'ReportNumber',N'NULL'),
(N'Proj_ReportInfo',N'ReportFolderName',N'NULL'),
(N'Proj_SignReport',N'ModifyNumber',N'NULL'),
(N'Proj_SignReport',N'ModifyFolderName',N'NULL');
```

- [ ] **Step 4: 登记设置表主键与保留表引用**

```sql
INSERT dbo._mig_setting_key VALUES
(N'Sys_User',N'UserID'),(N'Sys_Role',N'RoleID'),(N'Sys_Module',N'ModuleID'),
(N'Sys_Organization',N'OrganizationID'),(N'Sys_Institution',N'InstitutionID'),
(N'Sys_Position',N'PositionID'),(N'Sys_ReferenceNumber',N'ReferenceID'),
(N'Sys_Dictionary',N'DictionaryID'),(N'Sys_FileDictionary',N'FileDictionaryID'),
(N'Sys_ProjectDictionary',N'ProjectDictionaryID'),(N'Flow_BaseInfo',N'FlowID'),
(N'Flow_Node',N'NodeID'),(N'Flow_FormType',N'FormTypeID'),
(N'Proj_NumberRule',N'NumberRoleID'),(N'Contract_NumberRule',N'NumberRoleID');

INSERT dbo._mig_retained_ref VALUES
(N'Proj_ChatMessage',N'GroupID',N'Proj_BaseInfo',N'ProjectID'),
(N'Proj_ChatMessage',N'SenderID',N'Sys_User',N'UserID'),
(N'Proj_ChatMessage',N'ReceiverID',N'Sys_User',N'UserID'),
(N'Proj_GroupMembers',N'ProjectID',N'Proj_BaseInfo',N'ProjectID'),
(N'Proj_GroupMembers',N'UserID',N'Sys_User',N'UserID'),
(N'Proj_MessageReadStatus',N'UserID',N'Sys_User',N'UserID'),
(N'Proj_UploadTask',N'ProjectID',N'Proj_BaseInfo',N'ProjectID'),
(N'Proj_UploadTask',N'SenderID',N'Sys_User',N'UserID'),
(N'Sys_UserLog',N'UserID',N'Sys_User',N'UserID'),
(N'Sys_UserLog',N'CreateUserID',N'Sys_User',N'UserID'),
(N'sys_user_dingtalk',N'UserID',N'Sys_User',N'UserID'),
(N'Sys_RealCollectionImportBatchDetail',N'RealCollectionID',N'Fina_RealCollection',N'RealCollectionID'),
(N'Sys_RealPayableImportBatchDetail',N'RealPayableID',N'Fina_RealPayable',N'RealPayableID'),
(N'Fina_InvoiceReversal',N'OriginalInvoiceID',N'Fina_Invoice',N'InvoiceID'),
(N'Fina_InvoiceReversal',N'ContractID',N'Contract_BaseInfo',N'ContractID'),
(N'Fina_InvoiceReversal',N'CreateUserID',N'Sys_User',N'UserID');
```

- [ ] **Step 5: 实现 6 类检查并输出报告**

按顺序，任何致命项 `THROW`：

1. 每张 `_mig_table` 表在源库和目标库都存在。
2. 列覆盖：对每张重载表，目标库新增列中 `is_nullable=0 AND default_object_id=0 AND name NOT IN _mig_column_rule` 的列数为 0，否则列出表.列并 `THROW 51010`。同时比较共享列的类型/长度/可空性（`sys.types.name`、`max_length`、`is_nullable`），有漂移即 `THROW 51011`（当前只有保留表 `Sys_UserLog.WorkContent` 有漂移，不在重载清单内）。
3. 设置主键覆盖：对每个 `_mig_setting_key`，`SELECT COUNT(*) FROM <源>.<表> o WHERE NOT EXISTS (SELECT 1 FROM <目标>.<表> n WHERE n.<键>=o.<键>)` 必须为 0，否则 `THROW 51020`。
4. `Sys_UserRole` 老库独有对数：报告数字（本地应为 1），不致命。
5. 保留表引用孤儿：对每个 `_mig_retained_ref` 统计 `源` 中引用不到的行；若 `@CleanOrphans=0` 且总数>0 则 `THROW 51030`，否则 `PRINT`。
6. 基线：把 34 张表的源库行数写入 `_mig_baseline`；把 19 张保留表的 `(RowCount, ChecksumAgg)` 写入 `_mig_settings_snapshot`。保留表清单固定为：`Sys_User, Sys_UserRole, Sys_Role, Sys_RoleModule, Sys_Module, Sys_Organization, Sys_Institution, Sys_Position, Sys_ReferenceNumber, Sys_Dictionary, Sys_FileDictionary, Sys_ProjectDictionary, Sys_USBToken, Proj_NumberRule, Contract_NumberRule, Flow_BaseInfo, Flow_Node, Flow_FormType, Sys_UserLog`。`Proj_NumberRule` 用显式列清单排除 `SequenceNumber`，其余用 `BINARY_CHECKSUM(*)`。
7. 写 `_mig_state`：`Triggers=4 enabled`、`FK_untrusted=FK_Cust_Organization_Cust_Channel,FK_Proj_ReportInfo_Proj_BaseInfo`、`TargetIdent_<表>=IDENT_CURRENT`。

- [ ] **Step 6: 加 BOM 并在副本上运行**

Run:
```bash
powershell -NoProfile -ExecutionPolicy Bypass -File database/migration/full/tools/Set-Utf8Bom.ps1 -Path database/migration/full/00-preflight.sql
head -c 3 database/migration/full/00-preflight.sql | xxd
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/00-preflight.sql -f 65001 -b -o artifacts/migration-full/00-preflight.log
tail -20 artifacts/migration-full/00-preflight.log
```

Expected: BOM 为 `efbbbf`；sqlcmd 退出码 0；日志末尾 `PREFLIGHT OK`；`SELECT COUNT(*) FROM _mig_table` 为 34。

- [ ] **Step 7: 负向测试——缺规则必须拦截**

Run:
```bash
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -Q "DELETE FROM dbo._mig_column_rule WHERE TableName='Proj_BaseInfo' AND ColumnName='SubServiceTypeID'"
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/00-preflight.sql -f 65001 -b -o artifacts/migration-full/00-preflight-neg.log
```

Expected: 退出码非 0；日志含 `51010` 与 `Proj_BaseInfo.SubServiceTypeID`。随后重跑 `00-preflight.sql` 恢复规则表。

- [ ] **Step 8: 负向测试——源库不存在**

Run:
```bash
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -Q "SET NOCOUNT ON; DECLARE @SourceDb sysname=N'NoSuchDb'; IF DB_ID(@SourceDb) IS NULL THROW 51000,N'源库不存在',1;"
```

Expected: 退出码非 0，错误号 51000。

---

### Task 3: 10-backup.sql — 完整备份与编号快照

**Files:**
- Create: `database/migration/full/10-backup.sql`

**Interfaces:**
- Consumes: 当前目标库、`@BackupPath` 变量。
- Produces: `artifacts/migration-full/target-before-migration.bak`；`dbo._mig_report_number(ReportID PK, ReportNumber)`、`dbo._mig_sign_number(SignReportID PK, ModifyNumber)`。

- [ ] **Step 1: 写脚本**

```sql
SET NOCOUNT ON; SET XACT_ABORT ON;
-- 目标库 = 当前连接库
DECLARE @BackupPath nvarchar(400) = N'C:\Work\Project\QQCPA\artifacts\migration-full\target-before-migration.bak';
DECLARE @sql nvarchar(max) = N'BACKUP DATABASE ' + QUOTENAME(DB_NAME()) + N' TO DISK = N''' + REPLACE(@BackupPath,'''','''''') + N''' WITH COPY_ONLY, INIT;';
EXEC sp_executesql @sql;
DROP TABLE IF EXISTS dbo._mig_report_number, dbo._mig_sign_number;
SELECT ReportID, ReportNumber INTO dbo._mig_report_number FROM dbo.Proj_ReportInfo WHERE ReportNumber IS NOT NULL;
SELECT SignReportID, ModifyNumber INTO dbo._mig_sign_number FROM dbo.Proj_SignReport WHERE ModifyNumber IS NOT NULL;
ALTER TABLE dbo._mig_report_number ADD PRIMARY KEY (ReportID);
ALTER TABLE dbo._mig_sign_number ADD PRIMARY KEY (SignReportID);
SELECT (SELECT COUNT(*) FROM dbo._mig_report_number) report_map, (SELECT COUNT(*) FROM dbo._mig_sign_number) sign_map;
```

- [ ] **Step 2: BOM、运行、验证**

Run:
```bash
powershell -NoProfile -ExecutionPolicy Bypass -File database/migration/full/tools/Set-Utf8Bom.ps1 -Path database/migration/full/10-backup.sql
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/10-backup.sql -f 65001 -b
ls -l artifacts/migration-full/target-before-migration.bak
```

Expected: 输出 `24211 | 4131`；备份文件存在且大于 100MB。

- [ ] **Step 3: 负向测试——重跑**

Run: 再执行一次 `10-backup.sql`。

Expected: 退出码 0；快照行数仍为 24211/4131（`DROP TABLE IF EXISTS` 后重建）。

---

### Task 4: 20-wipe.sql — 按外键倒序清空

**Files:**
- Create: `database/migration/full/20-wipe.sql`

**Interfaces:**
- Consumes: `dbo._mig_table`、`@CleanOrphans bit`。
- Produces: 34 张业务表清空；保留表行数不变；`@CleanOrphans=1` 时删除保留表中引用不到老库业务行的行。

- [ ] **Step 1: 写脚本**

```sql
SET NOCOUNT ON; SET XACT_ABORT ON;
-- 目标库 = 当前连接库
DECLARE @CleanOrphans bit = 0;
IF OBJECT_ID('dbo._mig_table') IS NULL THROW 51100, N'请先运行 00-preflight.sql', 1;
BEGIN TRAN;
DECLARE @tbl sysname, @sql nvarchar(max), @n int;
DECLARE cur CURSOR LOCAL FAST_FORWARD FOR SELECT TableName FROM dbo._mig_table ORDER BY WipeOrder;
OPEN cur; FETCH NEXT FROM cur INTO @tbl;
WHILE @@FETCH_STATUS=0
BEGIN
  SET @sql = N'DELETE FROM dbo.' + QUOTENAME(@tbl) + N'; SET @c = @@ROWCOUNT;';
  EXEC sp_executesql @sql, N'@c int OUTPUT', @c=@n OUTPUT;
  PRINT CONCAT(N'wiped ', @tbl, N' rows=', @n);
  FETCH NEXT FROM cur INTO @tbl;
END
CLOSE cur; DEALLOCATE cur;
-- @CleanOrphans=1 时：按 _mig_retained_ref 删除引用不到源库业务行的保留行
--   DELETE FROM dbo.<子表> WHERE <列> IS NOT NULL
--     AND NOT EXISTS (SELECT 1 FROM <源库>.dbo.<父表> p WHERE p.<父列> = dbo.<子表>.<列>);
COMMIT;
-- 断言：34 张表计数全部为 0；保留表计数与 _mig_settings_snapshot 一致
```

- [ ] **Step 2: 实现断言**

在 `COMMIT` 前用动态 SQL 逐表 `IF EXISTS (SELECT 1 FROM dbo.<表>) THROW 51101`；`COMMIT` 后逐张保留表比较 `COUNT(*)` 与 `_mig_settings_snapshot.RowCount`（`Sys_UserLog` 也用迁移前快照），不一致 `THROW 51102`。

- [ ] **Step 3: BOM、在副本上运行**

Run:
```bash
powershell -NoProfile -ExecutionPolicy Bypass -File database/migration/full/tools/Set-Utf8Bom.ps1 -Path database/migration/full/20-wipe.sql
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/20-wipe.sql -f 65001 -b -o artifacts/migration-full/20-wipe.log
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -W -Q "SET NOCOUNT ON; SELECT (SELECT COUNT(*) FROM Cust_Organization) cust,(SELECT COUNT(*) FROM Contract_BaseInfo) contract,(SELECT COUNT(*) FROM Proj_BaseInfo) project,(SELECT COUNT(*) FROM Sys_Module) modules,(SELECT COUNT(*) FROM Sys_UserLog) logs,(SELECT COUNT(*) FROM Proj_ChatMessage) chat;"
```

Expected: 业务表 `0|0|0`；保留表 `100|23288|32` 原值不变。

- [ ] **Step 4: 负向/重跑测试**

Run: 再执行一次 `20-wipe.sql`。

Expected: 退出码 0，重复删除 0 行；保留表计数仍与快照一致。

---

### Task 5: 30-load.sql — 禁用触发器/外键并逐表装载

**Files:**
- Create: `database/migration/full/30-load.sql`

**Interfaces:**
- Consumes: `dbo._mig_table`、`dbo._mig_column_rule`、`dbo._mig_baseline`、`@SourceDb`。
- Produces: 34 张业务表按 `LoadOrder` 装满源库数据；4 个触发器启用；2 条外键启用但不可信。

- [ ] **Step 1: 写脚本骨架与恢复逻辑**

```sql
SET NOCOUNT ON; SET XACT_ABORT ON;
-- 目标库 = 当前连接库
DECLARE @SourceDb sysname = N'OldSageLightDB';
IF OBJECT_ID('dbo._mig_table') IS NULL THROW 51200, N'请先运行 00-preflight.sql', 1;

BEGIN TRY
  BEGIN TRAN;
  ALTER TABLE dbo.Proj_BaseInfo DISABLE TRIGGER InsertProjectName;
  ALTER TABLE dbo.Proj_BaseInfo DISABLE TRIGGER UpadateProjectName;
  ALTER TABLE dbo.Fina_RealCollection DISABLE TRIGGER InsertRealCollection;
  ALTER TABLE dbo.Fina_RealPayable DISABLE TRIGGER InsertRealPayable;
  ALTER TABLE dbo.Cust_Organization NOCHECK CONSTRAINT FK_Cust_Organization_Cust_Channel;
  ALTER TABLE dbo.Proj_ReportInfo NOCHECK CONSTRAINT FK_Proj_ReportInfo_Proj_BaseInfo;
  -- 装载循环
  COMMIT;
  -- 成功后恢复
  ALTER TABLE dbo.Proj_BaseInfo ENABLE TRIGGER InsertProjectName;
  ALTER TABLE dbo.Proj_BaseInfo ENABLE TRIGGER UpadateProjectName;
  ALTER TABLE dbo.Fina_RealCollection ENABLE TRIGGER InsertRealCollection;
  ALTER TABLE dbo.Fina_RealPayable ENABLE TRIGGER InsertRealPayable;
  ALTER TABLE dbo.Cust_Organization WITH NOCHECK CHECK CONSTRAINT FK_Cust_Organization_Cust_Channel;
  ALTER TABLE dbo.Proj_ReportInfo WITH NOCHECK CHECK CONSTRAINT FK_Proj_ReportInfo_Proj_BaseInfo;
END TRY
BEGIN CATCH
  IF @@TRANCOUNT > 0 ROLLBACK;
  ALTER TABLE dbo.Proj_BaseInfo ENABLE TRIGGER InsertProjectName;
  ALTER TABLE dbo.Proj_BaseInfo ENABLE TRIGGER UpadateProjectName;
  ALTER TABLE dbo.Fina_RealCollection ENABLE TRIGGER InsertRealCollection;
  ALTER TABLE dbo.Fina_RealPayable ENABLE TRIGGER InsertRealPayable;
  ALTER TABLE dbo.Cust_Organization WITH NOCHECK CHECK CONSTRAINT FK_Cust_Organization_Cust_Channel;
  ALTER TABLE dbo.Proj_ReportInfo WITH NOCHECK CHECK CONSTRAINT FK_Proj_ReportInfo_Proj_BaseInfo;
  THROW;
END CATCH;
```

- [ ] **Step 2: 实现动态装载循环**

循环前声明 `@tbl sysname, @sql nvarchar(max), @insert nvarchar(max), @cols nvarchar(max), @exprs nvarchar(max), @n int`。对 `_mig_table` 按 `LoadOrder` 每行：

```sql
-- 1) 求列交集与表达式。源库名是变量，三段名必须动态拼接。
SET @sql = N'
SELECT @cols = STRING_AGG(QUOTENAME(c.name), '','') WITHIN GROUP (ORDER BY c.column_id),
       @exprs = STRING_AGG(ISNULL(r.ExprTemplate, N''o.'' + QUOTENAME(c.name)), '','') WITHIN GROUP (ORDER BY c.column_id)
FROM sys.columns c
JOIN ' + QUOTENAME(@SourceDb) + N'.sys.columns oc ON oc.object_id = OBJECT_ID(@src + N''.dbo.'' + @tb) AND oc.name = c.name
LEFT JOIN dbo._mig_column_rule r ON r.TableName = @tb AND r.ColumnName = c.name
WHERE c.object_id = OBJECT_ID(N''dbo.'' + @tb);';
EXEC sp_executesql @sql, N'@src sysname, @tb sysname, @cols nvarchar(max) OUTPUT, @exprs nvarchar(max) OUTPUT',
     @src=@SourceDb, @tb=@tbl, @cols=@cols OUTPUT, @exprs=@exprs OUTPUT;

-- 2) 显式 ID 插入；无 identity 列的表（Proj_TaskInfo/TaskRecord/TaskType/WorkPlan）跳过 IDENTITY_INSERT
SET @insert = N'INSERT INTO dbo.' + QUOTENAME(@tbl) + N' (' + @cols + N') SELECT ' + @exprs
            + N' FROM ' + QUOTENAME(@SourceDb) + N'.dbo.' + QUOTENAME(@tbl) + N' o;';
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.' + @tbl) AND is_identity = 1)
    SET @sql = N'SET IDENTITY_INSERT dbo.' + QUOTENAME(@tbl) + N' ON;' + @insert
             + N'SET IDENTITY_INSERT dbo.' + QUOTENAME(@tbl) + N' OFF;';
ELSE
    SET @sql = @insert;
EXEC sp_executesql @sql;

-- 3) 行数断言
IF (SELECT COUNT(*) FROM dbo.<表>) <> (SELECT SourceRows FROM dbo._mig_baseline WHERE TableName=@tbl)
    THROW 51201, N'装载行数不符', 1;
```

`STRING_AGG` 需要 SQL Server 2017+；先执行 `SELECT compatibility_level FROM sys.databases WHERE name=DB_NAME()`，若 <140 改用 `FOR XML PATH` 拼接（实现时二选一，行为相同）。

- [ ] **Step 3: BOM、在副本上运行**

Run:
```bash
powershell -NoProfile -ExecutionPolicy Bypass -File database/migration/full/tools/Set-Utf8Bom.ps1 -Path database/migration/full/30-load.sql
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/30-load.sql -f 65001 -b -o artifacts/migration-full/30-load.log
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -W -Q "SET NOCOUNT ON; SELECT (SELECT COUNT(*) FROM Cust_Organization) cust,(SELECT COUNT(*) FROM Contract_BaseInfo) contract,(SELECT COUNT(*) FROM Proj_BaseInfo) project,(SELECT COUNT(*) FROM Proj_SignReport) sign; SELECT name,is_disabled FROM sys.triggers; SELECT name,is_disabled,is_not_trusted FROM sys.foreign_keys WHERE name IN ('FK_Cust_Organization_Cust_Channel','FK_Proj_ReportInfo_Proj_BaseInfo');"
```

Expected: 计数与 `_mig_baseline` 全部一致；4 个触发器 `is_disabled=0`；两条外键 `is_disabled=0, is_not_trusted=1`。

- [ ] **Step 4: 抽查转换值**

Run:
```bash
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -W -s "|" -Q "SET NOCOUNT ON; SELECT COUNT(*) FROM Contract_BaseInfo WHERE ISNULL(ContractNumber,N'')<>ISNULL(Name,N''); SELECT COUNT(*) FROM Proj_BaseInfo WHERE SubServiceTypeID IS NOT NULL; SELECT COUNT(*) FROM Proj_BaseInfo WHERE IsPerformance=1; SELECT COUNT(*) FROM Fina_HasReceived WHERE HasReceivedNumber IS NOT NULL;"
```

Expected: `0 | 0 | 5141 | 0`。

- [ ] **Step 5: 负向测试——不先清空直接重跑**

Run: 在副本上再执行一次 `30-load.sql`。

Expected: 退出码非 0（主键冲突 2627）；随后检查触发器与外键状态，必须已恢复为 Step 3 的期望值；业务表行数仍等于基线（事务回滚）。

---

### Task 6: 40-post.sql — 编号回填、发号与计数器推进

**Files:**
- Create: `database/migration/full/40-post.sql`

**Interfaces:**
- Consumes: `dbo._mig_report_number`、`dbo._mig_sign_number`、装载后的业务表。
- Produces: 全部报告 `ReportName/ReportNumber/ReportFolderName` 非空且唯一；全部签署 `ModifyNumber/ModifyFolderName` 非空且唯一；`Proj_NumberRule.SequenceNumber` 不小于已用最大序号。

- [ ] **Step 1: 回填报告名（派生值全部重算）**

```sql
UPDATE r SET ReportName = LEFT(
  CASE WHEN LTRIM(RTRIM(p.Name)) IS NULL OR LTRIM(RTRIM(p.Name)) = '' THEN ISNULL(LTRIM(RTRIM(d.Name)),'')
       WHEN LTRIM(RTRIM(d.Name)) IS NULL OR LTRIM(RTRIM(d.Name)) = '' THEN LTRIM(RTRIM(p.Name))
       ELSE LTRIM(RTRIM(p.Name)) + N'-' + LTRIM(RTRIM(d.Name)) END, 200)
FROM dbo.Proj_ReportInfo r
LEFT JOIN dbo.Proj_BaseInfo p ON p.ProjectID = r.ProjectID
LEFT JOIN dbo.Sys_FileDictionary d ON d.FileDictionaryID = ISNULL(r.SunServiceTypeID, p.SubServiceTypeID);
```

- [ ] **Step 2: 回填暂存编号**

```sql
UPDATE r SET ReportNumber = m.ReportNumber
FROM dbo.Proj_ReportInfo r JOIN dbo._mig_report_number m ON m.ReportID = r.ReportID;
UPDATE s SET ModifyNumber = m.ModifyNumber
FROM dbo.Proj_SignReport s JOIN dbo._mig_sign_number m ON m.SignReportID = s.SignReportID;
```

- [ ] **Step 3: 给缺失报告发号**

前缀：有项目 = `trim(p.Name)+trim(d.Name)`；无项目 = `trim(ReportName)+trim(d.Name)`（历史孤儿约定的重复前缀）。序号 = 同前缀已用最大尾号 + 按 ReportID 的行内序号。

```sql
;WITH pre AS (
  SELECT r.ReportID,
    CASE WHEN p.ProjectID IS NULL
         THEN ISNULL(LTRIM(RTRIM(r.ReportName)),'') + ISNULL(LTRIM(RTRIM(d.Name)),'')
         ELSE ISNULL(LTRIM(RTRIM(p.Name)),'') + ISNULL(LTRIM(RTRIM(d.Name)),'') END AS Prefix
  FROM dbo.Proj_ReportInfo r
  LEFT JOIN dbo.Proj_BaseInfo p ON p.ProjectID=r.ProjectID
  LEFT JOIN dbo.Sys_FileDictionary d ON d.FileDictionaryID=ISNULL(r.SunServiceTypeID,p.SubServiceTypeID)
), used AS (
  SELECT pre.Prefix, TRY_CONVERT(int, SUBSTRING(r.ReportNumber, LEN(pre.Prefix)+1, 20)) Seq
  FROM dbo.Proj_ReportInfo r JOIN pre ON pre.ReportID=r.ReportID
  WHERE r.ReportNumber IS NOT NULL AND LEFT(r.ReportNumber, LEN(pre.Prefix)) = pre.Prefix
), mx AS (SELECT Prefix, MAX(Seq) MaxSeq FROM used GROUP BY Prefix),
miss AS (
  SELECT pre.ReportID, pre.Prefix, ROW_NUMBER() OVER (PARTITION BY pre.Prefix ORDER BY pre.ReportID) rn
  FROM dbo.Proj_ReportInfo r JOIN pre ON pre.ReportID=r.ReportID WHERE r.ReportNumber IS NULL
)
UPDATE r SET ReportNumber = miss.Prefix + RIGHT(N'0000' + CAST(ISNULL(mx.MaxSeq,0)+miss.rn AS nvarchar(10)), 4)
FROM dbo.Proj_ReportInfo r JOIN miss ON miss.ReportID=r.ReportID LEFT JOIN mx ON mx.Prefix=miss.Prefix;
```

序号超过 4 位时直接输出完整数字（`CASE WHEN LEN(seq) > 4 THEN seq ELSE RIGHT(N'0000'+seq,4) END`），当前历史最大尾号为 41；签署同理，超过 2 位不截断。

- [ ] **Step 4: 给缺失签署发号**

```sql
;WITH used AS (
  SELECT s.ReportID, TRY_CONVERT(int, SUBSTRING(s.ModifyNumber, LEN(r.ReportNumber)+3, 20)) Seq
  FROM dbo.Proj_SignReport s JOIN dbo.Proj_ReportInfo r ON r.ReportID=s.ReportID
  WHERE s.ModifyNumber IS NOT NULL AND LEFT(s.ModifyNumber, LEN(r.ReportNumber)+2) = r.ReportNumber + N'-修'
), mx AS (SELECT ReportID, MAX(Seq) MaxSeq FROM used GROUP BY ReportID),
miss AS (
  SELECT s.SignReportID, s.ReportID, r.ReportNumber, ROW_NUMBER() OVER (PARTITION BY s.ReportID ORDER BY s.SignReportID) rn
  FROM dbo.Proj_SignReport s JOIN dbo.Proj_ReportInfo r ON r.ReportID=s.ReportID
  WHERE s.ModifyNumber IS NULL
)
UPDATE s SET ModifyNumber = miss.ReportNumber + N'-修' + RIGHT(N'00' + CAST(ISNULL(mx.MaxSeq,0)+miss.rn AS nvarchar(10)), 2)
FROM dbo.Proj_SignReport s JOIN miss ON miss.SignReportID=s.SignReportID LEFT JOIN mx ON mx.ReportID=miss.ReportID;
```

- [ ] **Step 5: 文件夹名与计数器**

```sql
UPDATE dbo.Proj_ReportInfo SET ReportFolderName = N'报告信息 # ' + CAST(ReportID AS nvarchar(20));
UPDATE dbo.Proj_SignReport SET ModifyFolderName = N'报告修改 # ' + CAST(SignReportID AS nvarchar(20));

;WITH u AS (
  SELECT r.NumberRoleID, MAX(TRY_CONVERT(int,p.SequenceNumber)) UsedMax
  FROM dbo.Proj_NumberRule r
  JOIN dbo.Proj_BaseInfo p ON p.ReferenceID=r.ReferenceID AND p.InstitutionID=r.InstitutionID
       AND p.Annual=r.Annual AND p.ServiceTypeID=r.ServiceTypeID
  GROUP BY r.NumberRoleID
)
UPDATE r SET SequenceNumber = CASE WHEN u.UsedMax > ISNULL(r.SequenceNumber,0) THEN u.UsedMax ELSE r.SequenceNumber END
FROM dbo.Proj_NumberRule r JOIN u ON u.NumberRoleID=r.NumberRoleID;
```

- [ ] **Step 6: 断言并运行**

断言：`ReportNumber/ReportName/ReportFolderName` 无 NULL；`ReportNumber` 全表唯一；`ModifyNumber` 全表唯一；`_mig_report_number` 的每一行在装载后仍等于原值；`Proj_NumberRule` 计数器 ≥ 已用最大。

Run:
```bash
powershell -NoProfile -ExecutionPolicy Bypass -File database/migration/full/tools/Set-Utf8Bom.ps1 -Path database/migration/full/40-post.sql
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/40-post.sql -f 65001 -b -o artifacts/migration-full/40-post.log
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -W -s "|" -Q "SET NOCOUNT ON; SELECT COUNT(*) FROM Proj_ReportInfo WHERE ReportNumber IS NULL OR ReportFolderName IS NULL; SELECT COUNT(*)-COUNT(DISTINCT ReportNumber) FROM Proj_ReportInfo; SELECT COUNT(*) FROM _mig_report_number m JOIN Proj_ReportInfo r ON r.ReportID=m.ReportID WHERE r.ReportNumber<>m.ReportNumber; SELECT COUNT(*) FROM Proj_NumberRule r WHERE ISNULL(r.SequenceNumber,0) < ISNULL((SELECT MAX(TRY_CONVERT(int,p.SequenceNumber)) FROM Proj_BaseInfo p WHERE p.ReferenceID=r.ReferenceID AND p.InstitutionID=r.InstitutionID AND p.Annual=r.Annual AND p.ServiceTypeID=r.ServiceTypeID),0);"
```

Expected: `0 | 0 | 0 | 0`。

- [ ] **Step 7: 重跑测试**

Run: 再执行一次 `40-post.sql`。

Expected: 退出码 0；编号不变化（暂存回填覆盖同值；缺失行为 0）。

---

### Task 7: 90-verify.sql — 全量校验

**Files:**
- Create: `database/migration/full/90-verify.sql`

**Interfaces:**
- Consumes: `_mig_table`、`_mig_baseline`、`_mig_settings_snapshot`、`_mig_state`、`_mig_report_number`、`_mig_sign_number`。
- Produces: 每项输出 `PASS/FAIL`；任一 FAIL 时脚本末尾 `THROW 51999`。

- [ ] **Step 1: 写 8 组检查**

1. 行数：每张重载表 `COUNT(*) = _mig_baseline.SourceRows`。
2. 主键集合：对有主键的重载表，`源 NOT EXISTS 目标` 与 `目标 NOT EXISTS 源` 均为 0；`tempPay` 无主键，只比对行数（当前两边都是 0 行）。
3. 共享列哈希：按主键连接，比较除 `_mig_column_rule` 列以外的所有共享列 `BINARY_CHECKSUM(o.*)` 双向差为 0；无主键的 `tempPay` 跳过逐行比较。
4. 转换断言：`ISNULL(ContractNumber,'')=ISNULL(Name,'')` 0 差；`IsAutoCreated=0`；财务编号列与 `BeginTime/EndTime` 全 NULL；`SubServiceTypeID` 全 NULL；`IsPerformance` 与源 `ISNULL(...,0)` 逐行一致；`ReportFolderName`/`ModifyFolderName` 格式 100% 命中。
5. 编号：`ReportNumber`、`ModifyNumber` 唯一且非空；`_mig_report_number` 100% 保留。
6. 外键：21 条外键孤儿为 0；两条已知外键孤儿数恰为 69 与 23；`is_disabled=0`、`is_not_trusted=1`。
7. 保留表引用：`_mig_retained_ref` 全部为 0。
8. 设置：19 张保留表校验和与快照一致（`Proj_NumberRule` 排除 `SequenceNumber`）；`Proj_NumberRule` 计数器 ≥ 已用最大；4 个触发器 `is_disabled=0`；每张有 identity 列的重载表 `IDENT_CURRENT >= MAX(id)`（无 identity 的表跳过）。

- [ ] **Step 2: BOM、运行**

Run:
```bash
powershell -NoProfile -ExecutionPolicy Bypass -File database/migration/full/tools/Set-Utf8Bom.ps1 -Path database/migration/full/90-verify.sql
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/90-verify.sql -f 65001 -b -o artifacts/migration-full/90-verify.log
```

Expected: 退出码 0；日志每项 `PASS`；末尾 `VERIFY OK`。

- [ ] **Step 3: 负向测试——篡改一行必须 FAIL**

Run:
```bash
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -Q "UPDATE dbo.Contract_BaseInfo SET Name=N'篡改测试' WHERE ContractID=1"
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/90-verify.sql -f 65001 -b
```

Expected: 退出码非 0；日志中“共享列哈希”项 `FAIL`。随后用源库值恢复该行并重跑校验至 PASS。

---

### Task 8: README 与端到端演练（含“空目标库”路径）

**Files:**
- Modify: `database/migration/full/README.md`

**Interfaces:**
- Consumes: Task 1–7 的脚本。
- Produces: 正式环境操作手册；两条端到端演练记录。

- [ ] **Step 1: 写 README**

包含：前置条件（同实例、目标库已由部署流程建好、服务已停）、变量修改位置（`@SourceDb`、`sqlcmd -d` 目标库、备份路径；正式执行建议用带日期的备份文件名）、执行顺序、每步预期输出、验收清单、回滚（还原备份）、已知差异（69/23 孤儿、`Sys_UserRole` 1 条、23 份孤儿报告）。特别注明：`10-backup.sql` 必须在 `20-wipe.sql` 之前执行；清空后重跑 10 会把编号快照清空，`40-post.sql` 失败时只重跑 40，不要重跑 10。

- [ ] **Step 2: 演练 A——有历史编号的目标库**

Run（先重建干净副本，避免用已迁移的库）：
```bash
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -b -Q "RESTORE DATABASE SageLightDB_MigTest FROM DISK=N'C:\Work\Project\QQCPA\artifacts\migration-full\dev-target-before.bak' WITH MOVE N'SageLightDB' TO N'C:\Program Files\Microsoft SQL Server\MSSQL16.MSSQLSERVER\MSSQL\DATA\SageLightDB_MigTest.mdf', MOVE N'SageLightDB_log' TO N'C:\Program Files\Microsoft SQL Server\MSSQL16.MSSQLSERVER\MSSQL\DATA\SageLightDB_MigTest_log.ldf', REPLACE"
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/00-preflight.sql -f 65001 -b
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/10-backup.sql -f 65001 -b
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/20-wipe.sql -f 65001 -b
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/30-load.sql -f 65001 -b
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/40-post.sql -f 65001 -b
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/90-verify.sql -f 65001 -b
```

Expected: 全部退出码 0，`VERIFY OK`；记录每个脚本耗时与数据库日志增长（`DBCC SQLPERF(LOGSPACE)` 前后）。

- [ ] **Step 3: 演练 B——空业务目标库（正式环境路径）**

Run（重建副本后，**先手工清空 34 张业务表且不写 `_mig_state`**，模拟“设置齐全、业务为空”的正式目标；不能先跑 `20-wipe`，否则它会记录 `ReportsBeforeWipe=24211`，`40-post` 会用 `51412` 拒绝）：
```bash
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -b -Q "RESTORE DATABASE SageLightDB_MigTest FROM DISK=N'C:\Work\Project\QQCPA\artifacts\migration-full\dev-target-before.bak' WITH MOVE N'SageLightDB' TO N'C:\Program Files\Microsoft SQL Server\MSSQL16.MSSQLSERVER\MSSQL\DATA\SageLightDB_MigTest.mdf', MOVE N'SageLightDB_log' TO N'C:\Program Files\Microsoft SQL Server\MSSQL16.MSSQLSERVER\MSSQL\DATA\SageLightDB_MigTest_log.ldf', REPLACE"
# 用一次性脚本按外键倒序 DELETE 34 张业务表（可复用 artifacts/migration-full/make-empty-target.sql；不写 _mig_state）
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i artifacts/migration-full/make-empty-target.sql -f 65001 -b
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/00-preflight.sql -f 65001 -b
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/10-backup.sql -f 65001 -b
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/20-wipe.sql -f 65001 -b
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/30-load.sql -f 65001 -b
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/40-post.sql -f 65001 -b
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB_MigTest -i database/migration/full/90-verify.sql -f 65001 -b
```

Expected: 全部退出码 0，`VERIFY OK`；`_mig_report_number` 为 0 行（空目标无历史编号），全部报告号按 ID 顺序重新生成。两条路径的编号可以不同（A 保留历史编号并只给缺失行发号；B 按完整老库重排），各自唯一即可，不要求相同；记录 A/B 编号差异条数。

- [ ] **Step 4: 校验 BOM 与脚本清单**

Run:
```bash
for f in database/migration/full/*.sql; do printf '%s ' "$f"; head -c 3 "$f" | xxd -p; done
```

Expected: 每个文件都以 `efbbbf` 开头。

---

### Task 9: 在开发库 `SageLightDB` 正式执行（需用户确认）

**Files:**
- 无新增；执行现有脚本。
- Create: `artifacts/migration-full/real-run-YYYYMMDD.log`

**Interfaces:**
- Consumes: Task 1–8 的脚本与演练结果。
- Produces: `SageLightDB` 完成迁移；`90-verify` 全部 PASS。

- [ ] **Step 1: 执行前确认**

向用户确认：停止 `QQCPA`、`QQCPA.Server`、`QQCPA.FileServer`；`SageLightDB` 业务数据允许丢弃；备份路径可写。未确认不得执行。

- [ ] **Step 2: 依次执行 00 → 90**

Run:
```bash
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB -i database/migration/full/00-preflight.sql -f 65001 -b -o artifacts/migration-full/real-00.log
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB -i database/migration/full/10-backup.sql -f 65001 -b -o artifacts/migration-full/real-10.log
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB -i database/migration/full/20-wipe.sql -f 65001 -b -o artifacts/migration-full/real-20.log
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB -i database/migration/full/30-load.sql -f 65001 -b -o artifacts/migration-full/real-30.log
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB -i database/migration/full/40-post.sql -f 65001 -b -o artifacts/migration-full/real-40.log
sqlcmd -S localhost -U sa -P '1qaz!QAZ' -C -d SageLightDB -i database/migration/full/90-verify.sql -f 65001 -b -o artifacts/migration-full/real-90.log
```

Expected: 每步退出码 0；`90-verify` 输出 `VERIFY OK`。任一步失败：停止，保留日志，按 README 回滚或修正后从失败步骤重跑。

- [ ] **Step 3: 应用冒烟**

启动 `QQCPA`，用测试账号 `liujw/961217` 登录；检查客户/合同/项目列表、合同财务页签、项目报告页签、消息中心、系统管理页；确认无报错。

- [ ] **Step 4: 验收与清理**

把 `real-*` 日志与本计划一并交付；暂存表 `_mig_*` 与备份保留到用户验收后再删。

---

## Self-Review

- **Spec coverage:** 保留/清空/重载清单（Task 2）、转换规则（Task 2/5/6）、外键孤儿处理（Task 5/7）、编号算法（Task 6）、计数器推进（Task 6）、备份回滚（Task 3/8）、校验（Task 7）、正式环境手册（Task 8/9）均有对应任务。✓
- **Step scan:** 每一步都有命令与预期输出；SQL 关键算法（发号、计数器、动态列）给出可执行骨架；未写“处理边界情况”式空话。✓
- **Type consistency:** `_mig_*` 表名、列名、变量名在任务间一致；`@SourceDb`、`@CleanOrphans` 在 00/20 顶部保持一致。✓
- **Review Focus:** 重跑/失败恢复（Task 4/5/6）、未来新增列（Task 2 Step 7）、编码（Task 1/8）、编号保留（Task 6/7）、大事务演练（Task 8）均有测试。✓
- **Proportion:** 计划聚焦决策与可验证步骤，未逐行转写脚本实现。✓
