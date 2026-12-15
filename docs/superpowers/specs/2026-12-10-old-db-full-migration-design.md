# 老库全量数据迁移设计（2026-12-10）

## 背景与目的

老系统生产库 `OldSageLightDB`（截止 2026-12-08 的线上快照，54 张表）需要迁入新系统的 `sagelightdb`（当前最新结构，80 张表，含 13 张 `_bak_*` 备份表）。本机两库在同一个 SQL Server 实例上。本机 `sagelightdb` 混有开发期测试业务数据，可以整体丢弃；正式环境的目标库将是“新结构 + 新设置、无业务数据”的空库。

目标是交付一套**可重复执行**的迁移脚本：以后每次拿到更新的老库快照，或正式环境上线时，都能按同一流程把老库业务数据完整搬到新库，保留新库的系统设置和新系统自有数据，并给出可核对的校验结果与回滚手段。

## 目标与非目标

**目标**

- 老库全部业务数据按原主键（ID）进入新库，行集合与老库完全一致。
- 新库“系统管理”设置数据保持不动（用户、角色、权限、组织、机构、工作流、项目编号、服务类型、字典、文号、菜单等）。
- 新系统自有数据（群聊、钉钉映射、上传任务、操作日志、导入批次）保留；其引用的项目/合同/用户 ID 因原样保留而继续有效。
- 新库新增列按既定规则补值，报告中已有的编号保持不变。
- 全程有备份、有前置检查、有逐表校验，可回滚、可重跑。

**非目标**

- 不迁移物理文件（Upload/ProjectFiles/COS），只迁数据库记录。
- 不创建或升级表结构；目标库结构与设置由现有部署流程提前准备好。
- 不把老库设置合并进新库设置（新库设置为准）；老库设置中缺失于新库的行只做报告。
- 不修复老库自身的历史孤儿数据（如指向不存在项目的报告），原样迁入并报告。
- 不保留本机 `sagelightdb` 中的测试业务数据。

## 关键事实（2026-12-10 实测）

**结构**

- 老库的每一列在新库中都存在；共享列只有 `Sys_UserLog.WorkContent` 从 `nvarchar(100)` 放宽到 `nvarchar(500)`。
- 新库新增 13 张表（`Fin_NumberSequence`、`Fina_InvoiceReversal`、`Proj_ChatMessage`、`Proj_GroupMembers`、`Proj_MessageReadStatus`、`Proj_UploadTask`、`Sys_PerformanceBatchLog(+Detail)`、`Sys_RealCollectionImportBatch(+Detail)`、`Sys_RealPayableImportBatch(+Detail)`、`sys_user_dingtalk`）。
- 共享表上的新增列：`Contract_BaseInfo.ContractNumber/IsAutoCreated`、`Contract_Receiveable.ReceiveableNumber`、`Contract_Payable.PayableNumber`、`Fina_HasReceived.HasReceivedNumber/BeginTime/EndTime`、`Fina_HasPayable.HasPayableNumber`、`Proj_BaseInfo.SubServiceTypeID`、`Proj_ReportInfo.ReportName/ReportNumber/ReportFolderName`、`Proj_SignReport.ModifyNumber/ModifyFolderName`、`Sys_UserLog.ModuleName`。除 `IsAutoCreated`（bit，NOT NULL，默认 0）外全部可空。
- 新库有 23 个外键、4 个触发器（`InsertProjectName`、`UpadateProjectName`、`InsertRealCollection`、`InsertRealPayable`）、无计算列、无 CHECK 约束。

**数据**

| 项目 | 老库 | 新库 | 说明 |
|---|---|---|---|
| 客户 / 合同 / 项目 | 6819 / 19847 / 20545 | 同 | 按 ID 完全对齐，无单边行 |
| 测试数据 | — | 财务测试流水（实收 56、收款 110、实付 54、付款 108 等，标题“测试1/测试2”，CreateUserID=211）；报告 58155、签署 28196 | 可丢弃 |
| 老库领先 | 站内消息 +520、消息明细 +752、流程流水 +424、发票 +54、签署报告 +25、报告 +7、应收 +4、留言 +6 | — | 新库是较早副本 |
| 设置 | 用户/角色/菜单/字典/编号规则/流程定义为新库真子集 | 多 8 个菜单、73 条授权、1 个用户 | 保留新库不丢老库设置；仅 `Sys_UserRole` 有 1 条老库独有 |
| `Proj_BaseInfo.IsPerformance` | 1=5141、NULL=15342、0=62 | 全部 0 | 新库丢失生产“绩效”标记，须按老库恢复（NULL 归一为 0） |

**新列规则可复现（逐条核对）**

- `ReportName` = 项目名 + "-" + 子服务类名（无项目时取子服务类名），截断 200；24211 条全部一致（0 不符）。
- `ReportNumber` = 前缀 + 四位序号；前缀 = trim(项目名) + trim(子服务类名)；项目缺失的历史孤儿报告用 trim(子服务类名)×2（历史回填约定）；按现有数据复算 24211 条**全部一致**。
- `ReportFolderName` = `报告信息 # {ReportID}`；24210/24211 一致，唯一例外是新系统手工创建的 58155（会随测试数据删除）。
- `ModifyNumber` = 报告号 + `-修` + 两位序号（按报告内 SignReportID 递增）；4128 条老数据全部一致，唯一例外是新系统创建、会删除的 28196。
- `ModifyFolderName` = `报告修改 # {SignReportID}`；4130/4131 一致，例外同上。
- 合同号 = `Name`，`IsAutoCreated` = 0；财务编号列在历史数据中本就为 NULL。

## 方案选择

- **方案 1（采用）：清空重载。** 保留设置表与新系统自有表，按外键顺序清空业务表，再从老库全量 `INSERT … SELECT`，补新列规则、重算编号、校验。正式环境目标库为空，清空步骤等于空操作。结果确定、可重跑、与上线现场一致。
- 方案 2：差异合并。为保留新库现有数据而设计，但新库现有业务数据恰是测试数据；且老库领先新库的 700+ 行、`IsPerformance` 等共享列差异都要逐列制定覆盖策略，复杂且难以校验。不采用。
- 方案 3：还原老库备份后跑结构升级脚本。不用搬数据，但要把新库设置和 13 张新表完整重建，与“新库设置为准”冲突，也不是可复用迁移流程。不采用。

采用方案 1 的前提：目标库与老库在**同一 SQL 实例**（已确认正式环境可满足），脚本用跨库三段名读取老库。

## 表分类

### 保留不动（系统设置）

`Sys_User`、`Sys_UserRole`、`Sys_Role`、`Sys_RoleModule`、`Sys_Module`、`Sys_Organization`、`Sys_Institution`、`Sys_Position`、`Sys_ReferenceNumber`、`Sys_Dictionary`、`Sys_FileDictionary`、`Sys_ProjectDictionary`、`Sys_USBToken`、`Proj_NumberRule`、`Contract_NumberRule`、`Flow_BaseInfo`、`Flow_Node`、`Flow_FormType`。

对应用户明确要求不动的“机构管理/组织管理/用户管理/角色管理/权限管理/工作流管理/项目编号/服务类型管理”；同属系统管理的“字典管理、其他设置（文号）”和岗位、菜单一并按同一原则保留。

### 保留不动（新系统自有）

`Proj_ChatMessage`、`Proj_GroupMembers`、`Proj_MessageReadStatus`、`Proj_UploadTask`、`Sys_UserLog`、`Sys_PerformanceBatchLog(+Detail)`、`Sys_RealCollectionImportBatch(+Detail)`、`Sys_RealPayableImportBatch(+Detail)`、`Fina_InvoiceReversal`、`Fin_NumberSequence`、`sys_user_dingtalk`、`sysdiagrams`，以及全部 `_bak_*` 备份表。

`Fin_NumberSequence` 保持现有值；迁入的财务记录编号均为 NULL，不会与发号冲突。

### 清空后从老库重载（业务）

按外键依赖顺序装载：

1. `Cust_Channel`
2. `Cust_Organization`
3. `Cust_ConnectionPerson`
4. `Contract_BaseInfo`
5. `Contract_Receiveable`、`Contract_Payable`
6. `Proj_BaseInfo`
7. `Proj_ReportInfo`
8. `Proj_SignReport`
9. `Fina_RealCollection`、`Fina_RealPayable`
10. `Fina_HasReceived`、`Fina_HasPayable`
11. `Fina_Invoice`、`Fina_InvoiceDetail`
12. `Fina_ContractAccountReceiveable`
13. `Flow_DealTransation`、`Flow_Opinion`
14. `Sys_Information`、`Sys_InformationDetail`
15. `Sys_MessageBoard`、`Sys_Message`
16. `File_Management`
17. `Pers_EmployInfo`、`Pers_PositionChange`、`Pers_DailyReport`、`Pers_FileDictionary`
18. `Proj_ModifyReportLog`、`Proj_TaskInfo`、`Proj_TaskRecord`、`Proj_TaskType`、`Proj_WorkPlan`、`TempPay`
19. `BankAccount`（6 行；财务流水的 `AccountID` 引用它，应用里只能选择不能维护，按业务参考数据重载）

清空顺序为上述倒序（先子后父）。`BankAccount` 在 `Fina_RealCollection/Fina_RealPayable` 之前装载。

## 转换规则

| 表.列 | 规则 |
|---|---|
| `Contract_BaseInfo.ContractNumber` | `Name`（原样） |
| `Contract_BaseInfo.IsAutoCreated` | `0` |
| `Contract_Receiveable.ReceiveableNumber` | `NULL` |
| `Contract_Payable.PayableNumber` | `NULL` |
| `Fina_HasReceived.HasReceivedNumber` / `BeginTime` / `EndTime` | `NULL` / `NULL` / `NULL` |
| `Fina_HasPayable.HasPayableNumber` | `NULL` |
| `Proj_BaseInfo.SubServiceTypeID` | `NULL` |
| `Proj_BaseInfo.IsPerformance` | `ISNULL(老库值, 0)`，保留老的 1 |
| `Proj_ReportInfo.ReportName` | 项目名 + "-" + 子服务类名，截断 200；无项目取子服务类名 |
| `Proj_ReportInfo.ReportNumber` | 前缀 + 四位序号（见编号算法） |
| `Proj_ReportInfo.ReportFolderName` | `报告信息 # {ReportID}` |
| `Proj_SignReport.ModifyNumber` | 报告号 + `-修` + 两位序号（见编号算法） |
| `Proj_SignReport.ModifyFolderName` | `报告修改 # {SignReportID}` |
| 其余共享列 | 逐列原样复制 |

### 外键违约行的装载

老库自身有 2 条外键本身就违约，且新库这两条外键当前就是“启用但不可信”（`is_disabled=0, is_not_trusted=1`）：

- `FK_Cust_Organization_Cust_Channel`：69 个客户的 `ChannelID` 渠道不存在。
- `FK_Proj_ReportInfo_Proj_BaseInfo`：23 份报告的 `ProjectID` 项目不存在。

由于非目标明确“不修复老库历史孤儿、原样迁入”，装载时对这两条外键执行 `ALTER TABLE … NOCHECK CONSTRAINT`，装载完成后 `ALTER TABLE … CHECK CONSTRAINT` 会失败，因此用 `WITH NOCHECK` 重新启用，保持迁移前的不可信状态。其余 21 条外键保持启用并在装载时正常校验。校验口径相应改为“孤儿数 = 源库孤儿数”，而不是 0。

### 编号算法（保证重跑稳定）

1. 清空前把目标库现有 `ReportID → ReportNumber`、`SignReportID → ModifyNumber` 存入迁移暂存表。
2. 重载后先回填暂存表中的编号（已有编号不可变）。
3. 仍缺编号的行按 ReportID（签署按 SignReportID）顺序处理：
   - 前缀：报告 = trim(项目名)+trim(子服务类名)；项目缺失时 = trim(ReportName)+trim(子服务类名)。签署 = 该报告的报告号 + `-修`。
   - 序号 = 当前前缀下已用最大序号 + 行内递增（从 1 开始）。
4. 全新空库（正式环境）没有暂存编号，全部按上述顺序生成，结果与历史约定一致（已逐条核对）。
5. 报告文件夹名、修改文件夹名统一按固定格式重算；`ReportName` 统一按当前项目名重算。

## 脚本结构

放在 `database/migration/full/`，全部 UTF-8 带 BOM，`sqlcmd -f 65001`：

| 脚本 | 作用 |
|---|---|
| `00-preflight.sql` | 库存在性、表/列交集、新列规则覆盖检查、设置表主键覆盖检查、新系统孤儿清单、触发器/外键/自增种子基线、计数基线 |
| `10-backup.sql` | 目标库完整备份 + 迁移暂存表（现存报告/修改编号映射） |
| `20-wipe.sql` | 单事务、按外键倒序清空业务表；断言行数；可选清理新系统孤儿 |
| `30-load.sql` | 单事务、禁用 4 个触发器、逐表 `IDENTITY_INSERT` + 显式列 `INSERT … SELECT` + 转换表达式；失败恢复触发器并回滚 |
| `40-post.sql` | 回填暂存编号、生成缺失报告/修改编号、文件夹名、合同号、推进 `Proj_NumberRule` 计数器、一致性检查 |
| `90-verify.sql` | 逐表计数、主键集合双向差、共享列逐行哈希差、转化列断言、编号唯一性、23 个外键孤儿检查、新系统引用完整性、设置表校验和、触发器状态、自增种子 |
| `README.md` | 正式环境操作手册（停服务、还原老库、备份、执行顺序、验收、回滚） |

所有脚本用变量 `@SourceDb sysname = N'OldSageLightDB'` 指定源库；表名、列名由 `sys.columns` 求交集动态生成，不手写列清单，未来结构变化时自动适配；遇到“新增 NOT NULL 且无默认值、又不在转换规则表”的列，预检直接报错停止。

## 备份与回滚

- 执行前对目标库做一次 `BACKUP DATABASE … WITH COPY_ONLY`（`10-backup.sql`）；正式环境由 DBA 另行保留。
- 清空、重载、后处理在各自事务内完成，失败整体回滚；触发器在 `TRY/CATCH` 中恢复。
- 回滚首选手工还原完整备份；若备份不可用，重跑 `20/30/40`（源库未变则结果相同）。
- 暂存表 `_mig_report_number` / `_mig_sign_number` 保留到验收通过后再删。

## 校验（全部通过才算完成）

- 每张重载表：目标行数 = 老库行数；主键集合双向差为 0。
- 共享列逐行比较：按主键连接后 `BINARY_CHECKSUM` 双向差为 0（排除有转换规则的列）。
- 转换列断言：`ContractNumber = Name`、`IsAutoCreated = 0`、财务编号列为 NULL、`IsPerformance = ISNULL(老库,0)`。
- 编号：`ReportNumber` / `ModifyNumber` 无重复、格式正确；暂存编号 100% 保留；文件夹名格式 100% 命中。
- 外键：源库本就违约的两条外键保留源库孤儿数（客户→渠道 69、报告→项目 23），其余 21 条外键孤儿为 0；两条外键迁移后仍为“启用但不可信”。
- 保留的新系统数据（群聊、成员、上传任务、用户日志、导入批次、发票冲红）引用不到老库业务 ID 的行数为 0；预检发现即中止，只有显式开启 `@CleanOrphans=1` 时才删除这些行。
- 设置表：迁移前后校验和一致（`Proj_NumberRule` 只排除 `SequenceNumber` 列，并断言计数器 ≥ 已用最大序号）；老库设置主键缺失清单为空（`Sys_UserRole` 的 1 条已知差异单独列出）。
- 触发器全部启用；自增种子 ≥ 各表最大 ID。

## 正式环境操作手册（脚本随附 README）

1. 按现有部署流程准备目标库 `sagelightdb`（新结构 + 新设置，无业务数据）。
2. 停止 `QQCPA`、`QQCPA.Server`、`QQCPA.FileServer`，避免迁移窗口写入。
3. 把老库备份还原到同一 SQL 实例，库名默认 `OldSageLightDB`（可在脚本顶部改）。
4. 执行 `10-backup.sql` 保留目标库完整备份。
5. 执行 `00-preflight.sql`，人工确认：设置覆盖、新列规则、孤儿清单、基线计数。
6. 依次执行 `20-wipe.sql`、`30-load.sql`、`40-post.sql`。
7. 执行 `90-verify.sql`，全部断言通过。
8. 启动应用，做登录、项目列表、合同/项目财务页签、报告页签、消息中心抽查。
9. 验收通过后再清理暂存表与备份。

## 风险与对策

| 风险 | 对策 |
|---|---|
| 迁移窗口内有应用写入 | 执行前停三个服务；正式环境放在维护窗口 |
| 项目插入触发 `ProjectNumber` 重算 | 装载前 `DISABLE TRIGGER InsertProjectName`，`TRY/CATCH` 恢复并校验 |
| 实收/实付插入触发关联更新 | 同时禁用 `InsertRealCollection`、`InsertRealPayable` |
| 外键顺序错误 | 固定父→子顺序；`XACT_ABORT ON` 单事务；校验阶段全外键孤儿检查 |
| 编号重算改变已有值 | 清空前暂存编号映射，重载后优先回填；仅对缺失行发号 |
| 新系统表引用的测试项目被删 | 预检列出引用不在老库中的项目/合同/用户的行并**中止**；确认后以 `@CleanOrphans=1` 删除这些行再跑，校验要求为 0 |
| 设置表被误改 | 保留表不参与清空；校验和前后对比 |
| 中文脚本乱码 | UTF-8 BOM + `sqlcmd -f 65001` |
| 自增 ID 冲突 | 显式 ID + `IDENTITY_INSERT`，插入后种子自动抬高并校验 |
| 大事务日志增长 | 按表分批提交与整库事务二选一：默认整库单事务；日志过大时改用按表事务并保留断点 |
| 未来新增列未定义规则 | 预检检测“NOT NULL 无默认值且无规则”的列并中止 |

## 已知差异与假设

- `Sys_UserRole` 有 1 条老库独有的授权；因用户/角色数据以新库为准，不补，预检中列出由用户决定。
- 目标库 `FK_Sys_RoleModule_Sys_Role` 迁移前即为“启用但不可信”；连同迁移处理的两条，共 3 条不可信外键，脚本不改第三条。
- 本机新库中的新系统测试数据（报告 58155、签署 28196、财务测试流水）会随清空删除；正式环境不存在这些行。
- 23 份历史孤儿报告（项目已不存在）原样迁入，按历史约定生成编号。
- 老库历史孤儿（如 69 个客户无渠道）原样迁入，不在本次修复。
- 假设目标库结构与分页/索引已由部署流程建好；迁移不负责 DDL。
- 假设源库以默认名 `OldSageLightDB` 还原，或按脚本变量调整。

## 项目编号计数器推进（已确认）

`Proj_NumberRule.SequenceNumber` 是发号计数器（`spGenerateProjectNumber` 先 +1 再回写）。实测 14 个规则组合的计数器低于老库已用最大序号，其中 2026 年 4 个；最严重的是规则 1935（ReferenceID 1 / InstitutionID 1 / Annual 2026 / ServiceTypeID 5）计数器 180，而老库项目已用到 0196——不推进会让该组合新建项目先发 0181，与现有项目重号。

已确认的处理：`40-post` 把每条规则计数器推进到 `max(当前值, 迁移后该组合的最大 SequenceNumber)`，只改 `SequenceNumber` 字段；校验对 `Proj_NumberRule` 断言“计数器 ≥ 已用最大序号”，其余设置表（含 `Contract_NumberRule`）仍要求校验和不变。`Contract_NumberRule` 不受影响（迁移合同的 `ContractNumber = Name`，不消耗序列）。
