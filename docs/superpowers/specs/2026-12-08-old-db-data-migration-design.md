# 老库新增数据迁移设计（2026-12-08）

## 背景与目的

老系统数据库 `OldSageLightDB` 已更新到最新生产数据，其中新增了 12 个客户、20 份合同、21 个项目及其财务/报告明细。本机 `SageLightDB` 是此前从老库复制出来的开发库，里面混入了 106 条测试合同和 106 条测试项目。测试轻量级应用服务器 `152.136.255.177` 上的 `sagelightdb` 又落后于本机，且残留同一批测试合同。

本次要做三件事：

1. 删除本机 `SageLightDB` 中的测试客户/合同/项目数据（实测没有测试客户，只有合同和项目）。
2. 把 `OldSageLightDB` 中**新增**的客户/合同/项目及其关联业务数据转换后迁入本机 `SageLightDB`。
3. 把本机新迁入的数据同步到 `152.136.255.177` 的 `sagelightdb`，并顺带清掉远程残留的测试合同。

## 目标与非目标

**目标**

- 本机与老库在客户/合同/项目三张主表上的数据集合完全一致（按 ID 对齐）。
- 新迁入的合同、项目在老系统中的财务、报告数据同步到位，页签内容与老系统一致。
- 远程测试库获得同样的新增数据，且不再保留测试合同。
- 全程有备份、有校验、可回滚。

**非目标**

- 不重同步已存在的老数据行。已发现少量历史行在本机与老库之间有差异（合同 ReaderID 8 行、IsSettlement 4 行、Description 1 行；项目 Status 6 行；客户 ReaderID/EditorID 8 行），本次保持本机现状不动。
- 不迁移老系统上传的物理文件（Upload/ProjectFiles 等），只迁数据库记录。
- 不迁移挂在**已有**合同/项目下的新子记录（例如挂在已有合同 50686 下的新发票 79993）。本次口径是“新增客户/合同/项目及其关联数据”。
- 不改表结构、不改应用代码。

## 数据事实（核对日期 2026-12-08）

| 项目 | 本机 SageLightDB | OldSageLightDB | 差异 |
|---|---|---|---|
| 客户 | 6807 | 6819 | 新增 12 条：CustID 31310–31321 |
| 合同 | 19933 | 19847 | 测试 106 条 + 老库新增 20 条：51698–51717 |
| 项目 | 20630 | 20545 | 测试 106 条 + 老库新增 21 条：52988–53009 |
| 渠道 | 119 | 120 | 新增 1 条：ChannelID 871（客户 31317、合同 51707 引用，外键必需） |

测试数据特征：

- 合同 106 条：`历史合同` / `同步后的名称` 各 53 条，CreateUserID 211，2026-10-20 至 2026-12-01，ID 54994–58520。
- 项目 106 条：`项目改名` / `同步后的名称` 各 53 条，ID 56563–61207。
- 已检查全部 18 张可能引用合同/项目/客户的表，测试记录**没有任何关联行**，可安全删除。

新增老数据附带的关联行（均属于上述 20 份合同 / 21 个项目）：

| 表 | 行数 | 备注 |
|---|---|---|
| Contract_Receiveable | 17 | |
| Contract_Payable | 2 | |
| Fina_RealCollection | 14 | 按 HasReceived 引用的 ID 带入，本机完全缺失 |
| Fina_RealPayable | 2 | 同上 |
| Fina_HasReceived | 14 | |
| Fina_HasPayable | 2 | |
| Fina_Invoice | 11 | 无 InvoiceDetail 行 |
| Proj_ReportInfo | 13 | 无 Proj_SignReport 行 |
| Cust_ConnectionPerson | 0 | |
| Fina_InvoiceDetail | 0 | |

远程 `152.136.255.177`（Windows Server，SQL Server 本地实例，`sqlcmd -E` 可用）：已有 106 条测试合同、没有测试项目，缺上述 12+20+21 条新增主表数据和渠道 871。

## 方案选择

- **方案 1（采用）：T-SQL 脚本。** 本机在同一 SQL 实例内跨库 `INSERT … SELECT`；远程从本机生成 INSERT 脚本，SCP 上传后用 `sqlcmd -i` 执行。
- 方案 2：扩展 `QQCPA.MigrationTool`（C#，SqlDataReader/SqlBulkCopy）。类型安全，但远程仍只能经 SSH 在服务器上用 sqlcmd，代码量明显更大，130 行数据不值得。
- 方案 3：整库备份/还原到远程。会覆盖远程独有数据（用户日志、钉钉映射、群聊等），且违背“只同步新增数据”，否决。

## 转换规则

老库没有新系统后来加的列，插入时按本机既有约定补齐：

- `Contract_BaseInfo.ContractNumber` = `Name`（本机 19826 条历史合同均如此）。
- `Contract_BaseInfo.IsAutoCreated` = 0（历史合同）。
- `Proj_BaseInfo.SubServiceTypeID` = NULL（本机全库均为 NULL）。
- `Proj_BaseInfo.IsPerformance` = 0（本机历史数据均为 0，老库为 NULL）。
- `Proj_BaseInfo.ProjectNumber` 保留老库原值。插入前禁用 `InsertProjectName` 触发器，否则会被 `F_GetProjectNumber` 重算覆盖。
- 其余列逐列原样复制，显式列名，禁止 `SELECT *`。

## 备份

执行前在本机和远程各建一份表级备份（`SELECT * INTO`）：

- 本机：`Cust_Organization`、`Cust_Channel`、`Contract_BaseInfo`、`Proj_BaseInfo`、`Contract_Receiveable`、`Contract_Payable`、`Fina_RealCollection`、`Fina_RealPayable`、`Fina_HasReceived`、`Fina_HasPayable`、`Fina_Invoice`、`Proj_ReportInfo` → `<表名>_bak_20261208`。
- 远程：同样 12 张表 + 完整 `Contract_BaseInfo` 备份（含 106 条测试合同）。

备份表保留到验收通过后再决定是否清理。

## 本机执行步骤

单个事务内完成，失败整体回滚：

1. 建备份表。
2. 删除测试项目：`DELETE FROM Proj_BaseInfo WHERE ProjectID NOT IN (OldSageLightDB.dbo.Proj_BaseInfo.ProjectID)`（用 `NOT EXISTS` 写法）；再删除测试合同，同样按“本机有、老库没有”的 ID 集合。先项目后合同。
3. 开 `IDENTITY_INSERT`，按顺序插入：
   1. `Cust_Channel`（1 条，871）
   2. `Cust_Organization`（12 条）
   3. `Contract_BaseInfo`（20 条，补 ContractNumber/IsAutoCreated）
   4. `Proj_BaseInfo`（21 条，禁用 InsertProjectName，补 SubServiceTypeID/IsPerformance）
   5. `Fina_RealCollection`（14 条，禁用 InsertRealCollection）
   6. `Fina_RealPayable`（2 条，禁用 InsertRealPayable）
   7. `Contract_Receiveable`（17 条）
   8. `Contract_Payable`（2 条）
   9. `Fina_HasReceived`（14 条）
   10. `Fina_HasPayable`（2 条）
   11. `Fina_Invoice`（11 条）
   12. `Proj_ReportInfo`（13 条）
4. 恢复触发器，关闭 `IDENTITY_INSERT`。
5. 执行校验（见下）。

选行口径统一为“老库有、本机没有（按主键）”，不使用名称或时间过滤，避免误伤。

## 远程执行步骤

1. 建远端备份表。
2. 从本机读取本次迁入的精确 ID 集合（12/20/21 + 关联行 ID），生成 `remote-migrate-20261208.sql`：
   - UTF-8 **带 BOM**（sqlcmd 无 BOM 会按 GBK 解码导致中文损坏）。
   - `SET XACT_ABORT ON`、单事务；`SET IDENTITY_INSERT`、禁用三个触发器；插入顺序同上；先删 106 条测试合同。
   - 字符串按 `N'…'` 转义，日期用 `CONVERT(datetime,'yyyy-MM-ddTHH:mm:ss.fff',126)`，money/decimal 原值输出。
3. 用 Posh-SSH `Set-SCPItem` 上传到 `C:\Temp\`，执行：
   `sqlcmd -S localhost -E -C -d sagelightdb -i C:\Temp\remote-migrate-20261208.sql -f 65001 -b`
4. 校验远程行数与 ID 集合。

## 校验

本机与远程分别执行，全部通过才算完成：

- 主表行数：客户 6819、合同 19847、项目 20545、渠道 120。
- 测试 ID 全部消失：`ContractID`、`ProjectID` 落在测试集合中的行数为 0。
- 新增 ID 全部存在：31310–31321、51698–51717、52988–53009 各 12/20/21 条。
- 关联行数：应收 17、应付 2、实收 14、实付 2、收款 14、付款 2、发票 11、报告 13。
- 转换列抽查：20 条新合同 `ContractNumber = Name`、`IsAutoCreated = 0`；21 个新项目 `ProjectNumber` 与老库一致、`SubServiceTypeID IS NULL`、`IsPerformance = 0`。
- 引用完整性：新合同/项目引用的客户、渠道、机构、报告外键均能关联到本机/远程已有行。
- 与本机迁移结果对比远程的 53 条主表记录（12 客户 + 20 合同 + 21 项目，按主键 + 除新列外全部列）无差异。

## 回滚

- 本机：事务内失败自动回滚；事务外发现问题时，从 `<表>_bak_20261208` 恢复（先清空本次 ID 再回插，或整表还原）。
- 远程：同样从备份表恢复；测试合同可从 `Contract_BaseInfo_bak_20261208` 找回。
- 所有脚本保留在 `artifacts/migration-20261208/`，含执行日志与校验输出。

## 风险与对策

| 风险 | 对策 |
|---|---|
| 项目插入触发 ProjectNumber 重算 | 插入前 `DISABLE TRIGGER InsertProjectName`，插入后恢复 |
| 实收/实付触发按 RelationID 改关联 | 迁移期间禁用 `InsertRealCollection` / `InsertRealPayable` |
| 显式 ID 与现有行冲突 | 先按 ID 集合确认目标库不存在；插入前校验 |
| 外键顺序错误 | 固定插入顺序；本机可先用 `DBCC CHECKCONSTRAINTS` 抽查 |
| 中文脚本乱码 | 统一 UTF-8 BOM + `sqlcmd -f 65001` |
| 远程应用并发写入 | 迁移窗口内短暂停止 `QQCPAServer` 服务（可选，默认不停止，脚本单事务快速完成） |
| 身份列后续自增冲突 | `IDENTITY_INSERT` 插入较大 ID 后 SQL Server 会自动抬高种子，无需手工 reseed |

## 待实现者确认

- 远程 SQL Server 是否同样存在三个触发器、外键与身份列（执行前查询确认，不一致则调整脚本）。
- 远程 106 条测试合同是否与本机为同一批 ID（按本机集合删除，删除前校验行数=106）。
- 生成远程 INSERT 脚本的 PowerShell 工具需覆盖所有列类型：int/tinyint/smallint/bit/money/nvarchar/varchar/nchar/char/smalldatetime/datetime/bigint。
