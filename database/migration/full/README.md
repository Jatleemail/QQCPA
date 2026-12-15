# 老库全量迁移操作手册

把老系统库 `OldSageLightDB` 的业务数据全量装入新结构库（本机 `SageLightDB` / 正式环境 `sagelightdb`），保留新库的系统设置与新系统自有数据。设计见 `docs/superpowers/specs/2026-12-10-old-db-full-migration-design.md`。

## 1. 前置条件

- 老库备份已还原到与目标库**同一个 SQL Server 实例**，默认库名 `OldSageLightDB`（可改脚本顶部 `@SourceDb`）。
- 目标库已由现有部署流程建好：新结构 + 系统设置（用户、角色、权限、组织、机构、工作流、项目编号、服务类型、字典、文号、菜单），业务数据可以为空。
- 迁移窗口内停止 `QQCPA`、`QQCPA.Server`、`QQCPA.FileServer`，避免写入。
- 执行账号对目标库有 DDL/DML 权限（需要 `ALTER TABLE`、`IDENTITY_INSERT`、`BACKUP DATABASE`）。
- SQL Server 2017 及以上（脚本使用 `STRING_AGG`；本机实测 16.0 / 兼容级别 160）。
- 脚本必须 UTF-8 **带 BOM**，用 `sqlcmd -f 65001 -b` 执行；无 BOM 的中文会被按 GBK 解码并静默吞行。

## 1.1 容量与日志（实测）

2026-12-10 在 69.2 万行业务数据上实测：`20-wipe` + `30-load` + `40-post` 各为单个事务，测试库日志文件从约 38 MB 增长到 **1,082 MB**（约 1.0 GB）。生产执行前请：

- 预留 **≥ 2 GB** 的日志卷空间，或把目标库设为 SIMPLE 恢复模式并预先扩大日志文件；
- 在维护窗口内执行，避免与备份/索引重建争用日志；
- 若日志空间受限，按表拆分事务的备用方案尚未实现，需要另行改造 `30-load.sql`（当前是整批单事务）。
- `DBCC SQLPERF(LOGSPACE)` 在每次演练前后记录日志使用率。

## 2. 需要按环境修改的位置

| 位置 | 默认值 | 说明 |
|---|---|---|
| 各脚本顶部 `@SourceDb` | `N'OldSageLightDB'` | 老库实际库名 |
| `sqlcmd -d` | 无 | 目标库名；脚本不写 `USE`，一律取当前连接库 |
| `10-backup.sql` 的 `@BackupPath` | `artifacts\migration-full\target-before-migration.bak` | 正式执行建议改成带日期的绝对路径 |
| `20-wipe.sql` 的 `@CleanOrphans` | `0` | 保留表引用了老库不存在的业务 ID 时，预检会中止；确认后可置 1 清理 |

## 3. 执行顺序

以下命令假设当前目录是仓库根 `C:\Work\Project\QQCPA`；若已 `cd database/migration/full`，去掉路径前缀即可。

```powershell
sqlcmd -S <实例> -E -C -d <目标库> -i database/migration/full/00-preflight.sql -f 65001 -b -o preflight.log
sqlcmd -S <实例> -E -C -d <目标库> -i database/migration/full/10-backup.sql    -f 65001 -b -o backup.log
sqlcmd -S <实例> -E -C -d <目标库> -i database/migration/full/20-wipe.sql      -f 65001 -b -o wipe.log
sqlcmd -S <实例> -E -C -d <目标库> -i database/migration/full/30-load.sql      -f 65001 -b -o load.log
sqlcmd -S <实例> -E -C -d <目标库> -i database/migration/full/40-post.sql      -f 65001 -b -o post.log
sqlcmd -S <实例> -E -C -d <目标库> -i database/migration/full/90-verify.sql    -f 65001 -b -o verify.log
```

每步退出码必须为 0；`00-preflight.log` 末尾为 `PREFLIGHT OK`，`90-verify.log` 末尾为 `VERIFY OK`。任一步失败：停止，保留日志，按第 6 节回滚或修正后从失败步骤重跑。

**顺序铁律：** `10-backup.sql` 必须在 `20-wipe.sql` 之前执行。清空后重跑 10 会把报告/修改编号快照清空；历史目标上 `40-post.sql` 会用 `51412` 拒绝，此时只能从 10 重跑并重新清空/装载，不能只重跑 40。空业务目标库（全新安装）也按正常顺序执行：`00` 看到 0 份报告，`10` 得到空快照，`20` 记录 `ReportsBeforeWipe=0`，`40` 放行并从头发号。

## 4. 每一步做什么

| 脚本 | 作用 | 关键预期 |
|---|---|---|
| `00-preflight.sql` | 登记 34 张重载表、15 条列规则、15 个设置主键、16 条保留表引用；检查表/列、设置覆盖、保留表孤儿；采集基线行数与设置快照 | `PREFLIGHT OK`；`_mig_table=34`、`_mig_column_rule=15`、`_mig_baseline=34`、`_mig_settings_snapshot=19` |
| `10-backup.sql` | 完整备份目标库；保存现有 `ReportID→ReportNumber`、`SignReportID→ModifyNumber` | 本机迁移前应为 24211 / 4131 |
| `20-wipe.sql` | 单事务按外键倒序清空 34 张业务表；校验保留表行数不变 | 总删除约 69 万行；保留表计数与快照一致 |
| `30-load.sql` | 禁用 4 个触发器、2 条已知违约外键；显式 ID 逐表装载；恢复触发器与外键 | `LOAD OK`；每张表行数等于基线 |
| `40-post.sql` | 重算报告名；回填保留编号；给缺失行发号；文件夹名；推进 `Proj_NumberRule` 计数器 | `POST OK`；编号无空无重 |
| `90-verify.sql` | 7 组断言：行数、主键集合与共享列哈希（逐列 SHA2，覆盖 xml/长文本）、转换列、编号、外键孤儿与状态、保留表引用、设置/触发器/计数器/种子 | 每项 `PASS`，`VERIFY OK` |

## 5. 验收

`90-verify.sql` 全 PASS 后，启动应用做冒烟：

- 登录（测试账号 `liujw/961217`）。
- 客户/合同/项目列表能打开，抽查新迁入的客户 `31310–31321`、合同 `51698–51717`、项目 `52988–53009`。
- 合同财务页签、项目财务总表（绩效标记）、项目报告页签、消息中心、系统管理页能打开且无报错。
- 抽查一份历史报告的报告号、修改号与文件夹名。

## 6. 回滚

- 首选：还原 `10-backup.sql` 生成的完整备份（或 DBA 另行保留的备份）。
- 若备份不可用：重跑 `20-wipe.sql` + `30-load.sql` + `40-post.sql`；只要 `_mig_report_number` / `_mig_sign_number` 仍在且早于清空，已有编号会原样回填，只给缺失行发号；若快照已丢失，编号会按当前源库重算（历史编号可能变化）。
- 暂存表 `_mig_*` 与备份保留到验收通过后再删除。

## 7. 已知差异（预期，不是故障）

- 老库自身有 2 条外键违约，原样迁入：69 个客户没有渠道、23 份报告没有项目；迁移后这两条外键仍为“启用但不可信”。
- 目标库 `FK_Sys_RoleModule_Sys_Role` 迁移前就是“启用但不可信”，脚本不改它；连同上面两条共 3 条不可信外键。
- 34 张重载表中有 4 张没有 identity 列（`Proj_TaskInfo`、`Proj_TaskRecord`、`Proj_TaskType`、`Proj_WorkPlan`），装载时跳过 `IDENTITY_INSERT`，其余表保留原 ID。
- `Sys_UserRole` 有 1 条老库独有的授权；用户/角色数据以新库为准，不补。
- 23 份历史孤儿报告按历史约定生成编号（前缀为子服务类名重复两次）。
- 本机目标库中的新系统测试数据（财务测试流水、报告 58155、签署 28196）会随清空删除。
- 不迁移物理文件（Upload/ProjectFiles/COS），只迁数据库记录。

## 8. 编码与故障排查

- 所有 `.sql` 必须 UTF-8 带 BOM：`powershell -File tools/Set-Utf8Bom.ps1 -Path <file>`；校验 `head -c 3 <file> | xxd` 为 `efbbbf`。
- `1934 QUOTED_IDENTIFIER` 错误：脚本已在顶部 `SET QUOTED_IDENTIFIER ON / ANSI_NULLS ON`，若自行改脚本勿删。
- `2627` 主键冲突：说明目标库未清空就重跑了 `30-load.sql`；事务会整体回滚，先重跑 `20-wipe.sql`。
- `51010`：目标库新增了 NOT NULL、无默认值、又没在 `_mig_column_rule` 登记的列；补规则后重跑 `00-preflight.sql`。
- `51020`：老库设置主键在目标库缺失；先确认目标库设置是否完整，不要强行迁移。
- `51030`：保留表引用了老库不存在的业务 ID；确认后把 `20-wipe.sql` 的 `@CleanOrphans` 置 1（并同步 `00-preflight.sql` 的同名变量），或手工清理。
