# 报告唯一编号、流程状态展示与文件夹命名 — 设计

日期：2026-10-30
分支：feat/project-centric-contract

## 背景与目标

项目窗口「报告信息」Tab 目前只有报告子编号、修改次数，没有可代表报告的唯一编号，
也看不到报告自身流程与每次修改流程走到哪一步。报告/修改文件夹仍按自增 ID 命名
（`历史文件/报告信息 # {ReportID}`、`历史文件/报告修改 # {SignReportID}`），
无法从群聊或文件管理器上直接认出是哪份报告。

本次改造目标：

1. 新增报告唯一编号，并补全历史报告/历史修改数据的编号。
2. 「报告信息」Tab 展示选中报告的流程节点进度。
3. 修复 FlowWindow 启动流程报错。
4. 报告列表展示报告流程状态、修改次数、每次修改流程的当前状态与节点。
5. 报告修改历史窗口展示修改编号、当前节点与状态。
6. 新建报告/修改记录的文件夹改用编号命名；历史文件夹保持原名不动。

## 编号规则

- 报告编号：`项目名称 + 服务子类名称 + 四位序号`。
  序号按「项目 + 服务子类」分别从 0001 递增。
  示例：项目「苏伊士环境科技(北京)有限公司2026审计」、服务子类「审计」
  → `苏伊士环境科技(北京)有限公司2026审计审计0001`。
- 修改编号：`报告编号 + "-修" + 两位序号`，按报告内从 01 递增。
  示例：`苏伊士环境科技(北京)有限公司2026审计审计0001-修01`。
- 报告编号在报告首次保存且已有服务子类时生成，此后**不可变**（项目改名、
  服务子类调整都不重算）。修改编号在修改记录创建时生成。
- 服务子类取报告自身的 `SunServiceTypeID`，为空时回退项目的 `SubServiceTypeID`；
  两者都为空时服务子类段为空字符串，仍按项目分组计数。

## 数据模型

`Proj_ReportInfo` 新增：

| 列 | 类型 | 说明 |
|---|---|---|
| `ReportNumber` | nvarchar(300) NULL | 报告唯一编号，非空时唯一索引 |
| `ReportFolderName` | nvarchar(300) NULL | FileServer 上的文件夹名（不含 `历史文件/`） |

`Proj_SignReport` 新增：

| 列 | 类型 | 说明 |
|---|---|---|
| `ModifyNumber` | nvarchar(300) NULL | 修改编号 |
| `ModifyFolderName` | nvarchar(300) NULL | 修改文件夹名（不含 `历史文件/`） |

### 迁移脚本 `database/proj-report-number.sql`

1. 加列（`COL_LENGTH` 判重，可重复执行）。
2. 回填历史报告编号：按 `ProjectID + COALESCE(Report.SunServiceTypeID, Project.SubServiceTypeID)`
   分组，组内按 `ReportID` 升序编号 0001…（前缀 = 项目名称 + 服务子类名称）。
3. 回填历史修改编号：按报告编号 + `-修NN`，同报告内按 `SignReportID` 升序。
4. 历史记录的 `ReportFolderName` / `ModifyFolderName` 钉成旧名
   （`报告信息 # {ReportID}`、`报告修改 # {SignReportID}`），保证老目录可用；
   升级后新建记录才写编号名。
5. `ReportNumber` 建唯一过滤索引（`WHERE ReportNumber IS NOT NULL`）。
6. 脚本以 UTF-8 BOM 保存；需要 UPDATE 的部分单独成批（`GO`），避免编译期列不存在。

## 服务层

### `ReportNumberService`（新增）

- `EnsureReportNumber(SageLightDbContext db, ProjReportInfo report)`：
  已有编号直接返回；否则取项目名 + 子类名，查询同组已用最大序号 +1，
  写回 `ReportNumber` 并保存。序号冲突（唯一索引/并发）时重试。
- `NextModifyNumber(SageLightDbContext db, ProjReportInfo report)`：
  确保报告先有编号，再查同报告最大 `-修NN` +1，返回 `{报告编号}-修{NN:00}`。
- 纯格式化函数 `BuildReportNumber(projectName, subServiceName, seq)`、
  `BuildModifyNumber(reportNumber, seq)` 供单测。
- 文件夹名 = 编号；超过 Windows 单段 255 字符时截断项目名前缀、保留末尾序号。

### `ReportFolderNaming`（新增）

- `ReportFolder(ProjReportInfo)` → `历史文件/{ReportFolderName ?? 报告信息 # ID}`
- `ModFolder(ProjSignReport)` → `历史文件/{ModifyFolderName ?? 报告修改 # ID}`
- `ProjectFileLayout` 保留现有静态方法（迁移工具与测试在用），业务调用点改用新接口。

### `ReportFolderService`

- 建目录、群聊类型 3 通知的文件夹名改用编号；通知描述沿用现有文案。
- 老记录调用时路径解析到旧名，不新建目录、不改名。

### `ProjectFilePanel.IsReportFolderPath`

- 保留旧前缀判定；新增按「本项目已知报告/修改文件夹名集合」匹配的重载。
  集合由 `ReportFolderNaming` 查库得到，面板 `LoadAsync` 时取一次。

### `ReportFlowService`

- 抽出按模块号 + GUID 加载流程状态的入口（修改流程模块 `003002003`），
  供修改历史窗口与列表汇总复用。
- 新增批量汇总接口：输入一批报告与修改记录，一次查出流程记录/节点/状态字典，
  输出每份报告的流程状态文本、每份修改的节点与状态。
- 状态文本格式：`{状态名} · {节点名}`；已结束显示「已结束」；
  无 GUID 显示「历史数据」；有 GUID 无记录显示「未启动」。
- 修改汇总列：`1:已完成·修改报告归档；2:修改中·修改审核`，
  超过两项时保留前两项并追加「…等N次」。

## UI

### ProjectWindow「报告信息」Tab

- Grid 新增列：`报告编号`、`报告流程状态`、`修改流程`（现有「修改」列保留修改次数）。
- 底部表单新增只读「报告编号」字段（Row 7）。
- Grid 与表单之间新增报告流程进度条（复用报告窗口的节点样式），
  选中行变化、保存、流程启动/流转后刷新。
- 数据加载：报告列表、修改记录、流程记录、节点、状态字典全部批量查询，
  禁止逐行 N+1。

### ReportHistoryWindow

- 列表新增 `修改编号`、`当前节点` 两列；现有「状态」列保留。

### ProjectReportWindow

- 报告编号字段在窗口表单只读展示（与列表一致的数据源）。

## FlowWindow 启动流程报错修复

根因（已在测试库复现）：`ExecuteStart` 在 `SaveChanges` 之前把 `Flow_Opinion`
加入上下文，`TransationID` 仍为默认 0，触发
`FK_Flow_Opinion_Flow_DealTransation` 外键冲突，弹「启动流程失败: …」。

修复：先保存 `FlowDealTransation` 取得 `TransationID`，再写入处理意见。
`ExecuteGoto`（引用已存在记录）与 `ExecuteBack`（先保存后写意见）复核无需改动。

## 测试计划

- `ReportNumberServiceTests`：编号格式、按项目+子类分序号、不可变、修改编号格式、
  历史回填后的序号延续不冲突。
- `ReportFolderNamingTests`：新记录用编号名、老记录回退旧名、超长截断。
- `ReportFlowSummaryTests`：报告流程状态文本、修改汇总多行拼接、未启动/历史数据。
- `ReportFlowWindowStartTests` 扩展：启动流程时填写处理意见必须成功（回归外键 bug）。
- `ReportHistoryWindowTests`：新增列数据正确。
- `ProjectReportWindowTests` / `ProjectWindowReportSelectionTests`：报告编号展示与选中报告进度刷新。
- 迁移脚本在测试库执行两遍验证幂等，并抽查历史编号格式。

## 非目标

- 不改历史文件夹的物理名称，不重写历史群聊消息。
- 不改项目编号、合同编号的既有规则。
- 不调整报告流程/修改流程的节点配置。
