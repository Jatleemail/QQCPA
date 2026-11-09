# 项目财务总表：搜索、绩效导出与批处理绩效管理设计

日期：2026-11-09
状态：待评审
范围：财务管理 → 财务总表 → 项目财务总表（`FinanceSummaryPage` / `ProFinanceDataSummaryPage`）

## 1. 背景

`FinanceSummaryPage` 的工具栏当前只有「刷新」「导出」，`tabProject` 内嵌 `ProFinanceDataSummaryPage`：

- 网格无关键词搜索入口，用户只能在整表（约 2 万项目）中人工查找。
- 现有「导出」走 DevExpress `ExportToXlsx`，绩效列导出的是原始布尔值，且无法再导回系统。
- 绩效（`Proj_BaseInfo.IsPerformance`）需要在大量项目上批量调整，目前只能逐行勾选。
- 没有任何批处理历史、失败明细或可下载的更新日志。

本次需求（用户已确认）：

1. TabProject 内增加关键词搜索框（参考 `ProjectReportListPage`）。
2. 工具栏增加「绩效导出」，导出包含项目财务总表全部字段的 Excel，绩效列显示并可编辑为「是/否」。
3. 工具栏增加「批处理绩效导入」，导入上述格式批量更新绩效，带进度条与当前项目提示；完成后展示成功/失败明细并支持导出更新日志。
4. 工具栏增加「批处理日志」，查看历史批次与下载日志，仅财务人员可见。

### 已确认的决策

| # | 决策 | 结论 |
|---|---|---|
| 1 | 导入匹配键 | 导出额外携带「项目ID」列；导入按项目ID精确匹配（`ProjectNumber` 有 484 组重号、20 个空值，不能作唯一键） |
| 2 | 日志存储 | 新建数据库表（批次头 + 明细），下载时由明细生成 Excel |
| 3 | 日志权限 | 新增模块码 `004001002`，默认授予会计(34)、出纳(35)、系统管理员(3) |
| 4 | 搜索行为 | 匹配项目编号/项目名称，点「查询」生效 |
| 5 | 导入失败语义 | 逐行继续，失败行入日志，不影响其他行 |
| 6 | 导入权限 | 与批处理日志同权限码 `004001002` |

## 2. 权限模型

系统没有名为“财务”的独立角色；财务相关角色为 **会计(34)**、**出纳(35)**。

### 2.1 模块码

新增模块 `004001002`（父级 `004001001`，名称「批处理日志」，不挂菜单、不可导航）：

| 字段 | 值 |
|---|---|
| ModuleID | `004001002` |
| ModuleName | 批处理日志 |
| ParentModuleID | `004001001` |
| NavigateUri | 空 |
| isPublic | 0 |
| isListMenu | 0 |

`Sys_RoleModule` 默认授权：角色 3（系统管理员）、34（会计）、35（出纳），`CanLook = 1`。

### 2.2 按钮可见性

| 按钮 | 可见条件 |
|---|---|
| 绩效导出 | 常可用（只读；项目 tab） |
| 批处理绩效导入 | `Session.HasPermission("004001002")` 或超级管理员 |
| 批处理日志 | 同上 |

未登录（`Session.CurrentUser == null`，设计期/直测）时放行，沿用本仓 `ProjectReportWindow` 等页面的惯例。

超级管理员判定复用 `ProjectFilePermission.IsSuperUser`（`DataConfigModel.Instance.SupperRole`）。

## 3. 关键词搜索

`ProFinanceDataSummaryPage` 网格上方新增一行（与右侧「搜索面板」开关同一行，居左）：

`关键字：` + `dxe:TextEdit`（220px，空值提示「项目编号/项目名称」）+ `dx:SimpleButton`「查询」。

- 查询对 `_allRows` 做内存过滤：`ProjectNumber.Contains(keyword, OrdinalIgnoreCase) || Name.Contains(...)`。
- 清空关键字再查询恢复全量。
- 底部合计按当前展示行重算。
- `LoadData()`（刷新/筛选面板搜索）取数后重新应用当前关键字，过滤状态不丢。
- 过滤只影响展示与合计，不改数据。

## 4. 绩效导出

### 4.1 入口

工具栏顺序：`刷新 | 导出 | 绩效导出 | 批处理绩效导入 | 批处理日志`。

后三个按钮只在「项目财务总表」tab 可用；切到「合同财务总表」时 `IsEnabled = false`（不是隐藏，避免布局跳动）。

### 4.2 文件格式

EPPlus 生成 xlsx，表头固定如下（顺序即列序）：

| 列 | 表头 | 说明 |
|---|---|---|
| A | 绩效 | 文本「是」/「否」，数据有效性下拉（是,否） |
| B | 项目编号 | |
| C | 项目名称 | |
| D | 应收金额 | N2 |
| E | 已收金额 | N2 |
| F | 未收金额 | N2 |
| G | 收款结算 | N2 |
| H | 应付金额 | N2 |
| I | 已付金额 | N2 |
| J | 未付金额 | N2 |
| K | 付款结算 | N2 |
| L | 利润 | N2 |
| M | 项目ID（勿修改） | 导入匹配键 |

- 导出范围为当前筛选/搜索后的展示行。
- 首行冻结；表头加粗、浅灰底；列宽按内容适配。
- 保存对话框默认文件名：`项目财务绩效_yyyyMMddHHmm.xlsx`。
- 保留现有「导出」按钮，行为不变。

## 5. 批处理绩效导入

### 5.1 读取

- `OpenFileDialog` 选择 `.xlsx`。
- 读取第一个工作表，按**表头名**定位 `项目ID（勿修改）` 与 `绩效`（兼容表头是否带括号后缀：以「项目ID」开头匹配）。
- 缺失任一必需列 → 提示格式错误并终止，不写库。
- 数据从第 2 行开始，跳过整行为空的行。

### 5.2 校验与更新

逐行校验：

| 情况 | 结果 |
|---|---|
| 项目ID 为空/非整数 | 失败：「项目ID无效」 |
| 项目ID 在 `Proj_BaseInfo` 中不存在 | 失败：「项目不存在」 |
| 绩效值无法识别 | 失败：「绩效值应为 是/否」 |
| 同一文件内项目ID 重复 | 重复的每一行都失败：「文件内项目ID重复」 |
| 目标值与库中当前值相同 | 成功（无变化），不执行 UPDATE |
| 其他 | 执行 `UPDATE Proj_BaseInfo SET IsPerformance=@p WHERE ProjectID=@id`，成功 |

- 绩效值识别：`是` / `否`（去空白，兼容 `1/0`、`true/false`、`y/n`，忽略大小写）。
- 单行失败继续后续行；逐行 UPDATE 使用独立语句，不使用整批事务。
- 重复ID判定在文件内做：先扫一遍统计次数，命中重复的行不写库。

### 5.3 进度

复用 `QQCPA.Views.KnowledgeManagement.ProgressDialog`：

- 标题「正在批量更新绩效」。
- 进度条 `Done/Total`。
- 当前行文本：`正在更新：{项目编号} {项目名称}`。
- 每处理一行 `Report` 一次；UI 线程阻塞风险按 `ProgressDialog.RunModalAsync` 既有模式处理。

### 5.4 结果与日志

导入结束后：

1. 将批次头与全部明细写入数据库（见 §6）。
2. 弹出 `PerformanceBatchLogWindow`，自动选中本批次，展示明细。
3. 窗口内「导出日志」按钮生成 xlsx。

明细列：`行号、项目ID、项目编号、项目名称、原绩效、新绩效、结果、失败原因`；原/新绩效显示 是/否/空。

## 6. 数据模型

脚本：`database/performance-batch-log.sql`（幂等，UTF-8 BOM，沿用 `database/*.sql` 风格）。

### 6.1 `Sys_PerformanceBatchLog`

| 列 | 类型 | 说明 |
|---|---|---|
| BatchID | int IDENTITY PK | |
| CreateTime | datetime | |
| UserID | int | 操作人 |
| UserName | nvarchar(50) | 操作人姓名快照 |
| FileName | nvarchar(260) | 导入文件名 |
| TotalCount | int | 数据行数 |
| SuccessCount | int | 成功数（含无变化） |
| FailCount | int | 失败数 |

### 6.2 `Sys_PerformanceBatchLogDetail`

| 列 | 类型 | 说明 |
|---|---|---|
| DetailID | bigint IDENTITY PK | |
| BatchID | int | 外键/索引 |
| RowNo | int | Excel 行号 |
| ProjectID | int NULL | |
| ProjectNumber | nvarchar(100) NULL | |
| ProjectName | nvarchar(200) NULL | |
| OldValue | bit NULL | |
| NewValue | bit NULL | |
| IsSuccess | bit | |
| Message | nvarchar(200) NULL | 失败原因或「成功（无变化）」 |

索引：`IX_Sys_PerformanceBatchLogDetail_BatchID (BatchID)`。

明细写入按 1000 行分块 `SaveChanges`，避免 2 万行一次性跟踪。

## 7. 代码组织

| 文件 | 职责 |
|---|---|
| `Services/PerformanceBatchService.cs` | 导出/读取/校验/更新/写日志/导出日志，纯后端可直测 |
| `Models/SysPerformanceBatchLog.cs`、`SysPerformanceBatchLogDetail.cs` | EF 实体 |
| `Data/SageLightDbContext.cs` | 新增两个 DbSet |
| `Views/FinanceManagement/PerformanceBatchLogWindow.xaml(.cs)` | 批次历史 + 明细 + 导出日志 |
| `Views/FinanceManagement/FinanceSummaryPage.xaml(.cs)` | 新增三个工具栏按钮与 tab 联动 |
| `Views/FinanceManagement/ProFinanceDataSummaryPage.xaml(.cs)` | 关键词搜索行；对外暴露当前展示行/导出入口 |
| `Tests`：`PerformanceBatchServiceTests.cs` 等 | 后端直测 + UI 直测 |

`PerformanceBatchService` 对外接口（示意）：

- `Export(rows, path)` — 生成绩效 Excel（含数据有效性）。
- `RunImport(path, IProgress<ProgressState>, userId, userName)` — 校验、更新、写批次与明细，返回批次ID与统计。
- `ExportBatchLog(batchId, path)` — 由明细生成日志 Excel。
- `LoadBatches()` / `LoadDetails(batchId)` — 历史查询。

## 8. 错误处理

- 文件无法读取/格式错误：`MessageBox` 提示，不建批次。
- 写库异常：该行记失败；日志写入失败单独提示，不吞异常。
- 日志明细查询/导出失败：提示错误信息，不关闭窗口。
- 进度框遵循 `ProgressDialog` 约定：任务异常原样抛回调用方。

## 9. 测试

后端直测（`QQCPA Backend` 集合）：

1. 导出文件列头、绩效「是/否」、数据有效性、项目ID 列。
2. 导入：全部成功、非法绩效、项目不存在、文件内重复ID、空行、无变化行。
3. 批次头/明细落库计数正确，失败原因正确。
4. `ExportBatchLog` 生成的 Excel 行数与内容匹配。
5. 按值分组的更新正确性：True/False 混合文件更新后库中值一致。

UI 直测：

6. 关键词过滤与清空恢复、合计刷新。
7. 工具栏三个按钮在项目 tab 启用、合同 tab 禁用。
8. 权限：会计/出纳/系统管理员可见批处理按钮；无权限角色不可见（构造角色权限字典直测判定函数）。

测试数据使用独立临时 xlsx 与可回滚的测试项目ID；批次记录测试后清理。

## 10. 不在本次范围

- 筛选面板中各下拉（机构/服务类型/状态等）真正参与过滤（当前为无操作）。
- 合同财务总表的绩效导出/导入。
- 绩效之外的字段批量更新。
- Excel 模板下载（导出文件本身即模板）。
