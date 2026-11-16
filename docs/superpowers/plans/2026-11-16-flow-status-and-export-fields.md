# 流程状态列 + 导出字段选择 实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 项目/报告列表「状态」列显示流程当前节点(流程优先、状态兜底),CustomerWindow 隐藏 FilePanel,全部 13 处导出支持导出前勾选字段(默认全选)。

**Architecture:** 状态列走「混合分类器」:纯函数分类器 + 项目列表后台任务加载流程事实 / 报告列表 SQL OUTER APPLY(按模块过滤的修改流程)。导出走「通用勾选对话框 + 双通道」:DX 页面临时隐藏未勾选列导出后还原;EPPlus 页面用字段元数据(键/标题/取值委托/锁定标志)按勾选写列。

**Tech Stack:** WPF (.NET 9)、DevExpress 26.1.4(钉死)、EF Core、EPPlus、MSTest(QQCPA.UITests,BackendSession 后端直测)。

**Spec:** `docs/superpowers/specs/2026-11-16-flow-status-and-export-fields-design.md`

## Global Constraints

- DevExpress 引用必须保持 26.1.4 浮动(`qqcpa-devexpress-version-pin`)
- 跑测试前不能有 QQCPA.exe 在跑;构建前 FileServer 必须关闭(`qqcpa-build-fileserver-lock`)
- 报告列表是 EntityServerModeSource server mode:状态判定必须在 SQL 层完成,禁止内存补查
- 删除管控、勾选门禁等业务判断继续用 `Proj_BaseInfo.Status` 原始值,禁止反解显示文本
- 导出改动只允许动「列集合」维度,取数、排序、筛选逻辑不动
- 测试运行:`dotnet test QQCPA.UITests --filter "..."`(项目根解决方案目录)

## Review Focus

1. 存量项目 Status 92~96 且无流转行 → 显示状态字典文本而非「未开始」(Task 1 测试)
2. Status=94 且终端节点 open(「报告完成」)→ 「已结束」而非节点名(Task 1 测试)
3. 报告 GUID 在非 003002003 流程有 open 行 → 不串显别的流程节点;无修改流程报告 Status NULL → 「完结」语义保持(Task 2 测试)
4. DX 导出后网格列完整还原(含用户取消对话框、导出抛异常两条路径)(Task 5)
5. 绩效导出取消勾选普通列后文件仍可回导(「绩效」「项目ID(勿修改)」锁定)(Task 9 测试)

---

### Task 1: 项目列表状态列 — 纯函数分类器 + LoadNodeNames 改造

**Files:**
- Create: `QQCPA/Services/FlowStatusResolver.cs`
- Modify: `QQCPA/Views/ProjectManagement/ProjectListPage.xaml.cs`(`LoadNodeNames` 537-575、映射 371/373 附近)
- Modify: `QQCPA/Views/ProjectManagement/ProjectListPage.xaml`(398 行状态列注释;删除 401 行「节点」列)
- Test: `QQCPA.UITests/FlowStatusResolverTests.cs`

**Interfaces:**
- Produces: `QQCPA.Services.FlowStatusResolver.Resolve(short? projectStatus, string? openNodeName, bool openNodeIsTerminal, bool hasFlowHistory, Func<short, string> statusTextLookup) -> string`

分类规则(设计文档 §1):
- `openNodeName != null` 且 `openNodeIsTerminal` 且 Status ∈ {94,95,96} → 「已结束」
- `openNodeName != null` → 节点名
- `hasFlowHistory` → 「已结束」
- 否则 → `statusTextLookup(projectStatus)`(90/0→未开始,92/93→进行中/审核中,94/95/96→已结束)

- [ ] **Step 1: 写失败测试** — `FlowStatusResolverTests` 覆盖:open 非终端→节点名;open 终端+Status94→已结束;open 终端+Status92→节点名(不误吞进行中);无 open 有历史→已结束;无任何流转+Status95→状态字典文本;无流转+Status0→未开始
- [ ] **Step 2: 跑测试确认失败** — `dotnet test QQCPA.UITests --filter "FullyQualifiedName~FlowStatusResolver"` → 编译失败(类型不存在)
- [ ] **Step 3: 实现 `FlowStatusResolver.Resolve`**(纯静态,规则如上)
- [ ] **Step 4: 跑测试确认通过**
- [ ] **Step 5: 改造 `LoadNodeNames`** → 返回 `Dictionary<string, (string? OpenNodeName, bool IsTerminal, bool HasHistory)>`:
  - open 行改为 `IsCurrentDeal && CompleteTime == null`,多个 open 按 CreateTime 再 TransationID 取最新(消除随机覆盖)
  - 补查每个涉及 GUID 是否存在任何流转行(HasHistory)
  - 终端判定:`Node.NextNode` 为空/仅含 0
- [ ] **Step 6: 改 LoadData 映射** — `StatusText = FlowStatusResolver.Resolve(p.Status, ..., LookupStatus)`,`NodeName` 仍照旧填充;XAML 删除「节点」列(401 行);更新 398 行注释
- [ ] **Step 7: 跑全量相关测试 + 构建** — `dotnet build` 通过;`dotnet test QQCPA.UITests`(先确认无 QQCPA.exe 进程)
- [ ] **Step 8: Commit** — `feat(project): 项目列表状态列显示流程节点(流程优先、状态兜底)`

### Task 2: 报告列表状态列 — SQL OUTER APPLY

**Files:**
- Modify: `QQCPA/Views/ProjectManagement/ProjectReportListPage.xaml.cs`(`BaseSql` 20-57)
- Modify: `QQCPA/Models/ProjReportListRow.cs:20-21`(注释)
- Test: `QQCPA.UITests/ProjectReportListQueryTests.cs`(已有,扩展)

**Interfaces:**
- 消费: 既有 `ProjReportListRow.StatusName`(字段名与类型不变)

规则(设计文档 §2):最新签署记录(按 CreateTime 再 SignReportID)的修改流程(**`FlowID = 15`,必须按此过滤防跨流程串显**;实体/表列名以 `SageLightDbContext` 中 FlowDealTransation、Proj_SignReport 映射为准,实施时先核对)有 open 行 → 节点名;否则沿用现有 Status CASE(NULL→完结,93→审核,90→未开始,94/95/96→已结束)。

- [ ] **Step 1: 写失败测试** — 在 `ProjectReportListQueryTests` 增补:取一个有修改流程 open 行的报告,断言 `StatusName == 节点名`;取一个 GUID 在别的流程也有 open 行的报告,断言不显示外流程节点;既有 TC-RPTLIST-03(NULL→完结)保持不变。测试用 BackendSession 直跑 `BuildListSql` 结果集
- [ ] **Step 2: 跑测试确认失败**(现状 StatusName 是 Status 字典名)
- [ ] **Step 3: 改 BaseSql** — 增加 OUTER APPLY:最新 `Proj_SignReport`(该 ReportID)→ 其 TransationGUID 上 `FlowID=15` 的 open 当前行(`IsCurrentDeal=1 AND CompleteTime IS NULL`)取 `Flow_Node.NodeName`;终端节点判定(NextNode 空)在 SQL 里做 CASE;StatusName 变为 `CASE WHEN cur.NodeName 非空 AND 非终端完成 → 节点名 WHEN ... ELSE 现有 Status CASE END`
- [ ] **Step 4: 跑测试确认通过**(含既有 TC-RPTLIST-03)
- [ ] **Step 5: Commit** — `feat(report): 报告列表状态列显示修改流程当前节点`

### Task 3: CustomerWindow 隐藏 FilePanel

**Files:**
- Modify: `QQCPA/Views/CustomerManagement/CustomerWindow.xaml:308`
- Modify: `QQCPA/Views/CustomerManagement/CustomerWindow.xaml.cs:794`

- [ ] **Step 1: XAML 的 FilePanel 加 `Visibility="Collapsed"`**(附注释:功能暂隐藏,恢复时移除本属性并还原 794 行)
- [ ] **Step 2: 794 行 `filePanel.Visibility = Visibility.Visible;` 改为保持 Collapsed**(注释指向 XAML 恢复点)
- [ ] **Step 3: 构建 + 跑 `CustomerWindowSalesTests`、`FilePanelTests` 确认无回归**
- [ ] **Step 4: Commit** — `chore(customer): 隐藏客户窗口文件面板(功能保留)`

### Task 4: 导出字段勾选对话框(通用组件)

**Files:**
- Create: `QQCPA/Controls/ExportFieldSelectionWindow.xaml(.cs)`(按项目窗口样式惯例,普通 WPF Window,无 DX 依赖)
- Create: `QQCPA/Models/ExportFieldOption.cs`
- Test: `QQCPA.UITests/ExportFieldSelectionTests.cs`

**Interfaces:**
- Produces:
  - `ExportFieldOption { string Key; string Header; bool IsRequired(锁定,默认 false); }`
  - `ExportFieldSelectionWindow(IReadOnlyList<ExportFieldOption> options, string title = "选择导出字段")`,`ShowDialog() == true` 后经 `GetSelectedKeys() -> IReadOnlyList<string>`(保持传入顺序)
  - 行为:默认全选;全选/全不选按钮;IsRequired 项置灰且恒选;取消返回 false(调用方中止)

- [ ] **Step 1: 写失败测试** — 纯逻辑部分(选中集构造、IsRequired 不可取消、默认全选)直接对 Window 实例操作后断言 `GetSelectedKeys()`(不 ShowDialog,直接置属性)
- [ ] **Step 2: 跑测试确认失败** → 编译失败
- [ ] **Step 3: 实现 Window + Option** — 复选框 ItemsControl + 全选/全不选 + 确定/取消
- [ ] **Step 4: 跑测试确认通过**
- [ ] **Step 5: Commit** — `feat(export): 通用导出字段勾选对话框`

### Task 5: DX 导出通道 — GridExportHelper + 8 页面接线

**Files:**
- Create: `QQCPA/Helpers/GridExportHelper.cs`
- Modify: `QQCPA/Views/SystemManagement/LogPage.xaml.cs`、`AuthorityPage.xaml.cs`、`QQCPA/Views/CustomerManagement/ContractListPage.xaml.cs`、`SalesChannelListPage.xaml.cs`、`QQCPA/Views/FinanceManagement/InvoiceListPage.xaml.cs`、`InvoiceReversalListPage.xaml.cs`、`ContractFinanceDataSummaryPage.xaml.cs`、`ProFinanceDataSummaryPage.xaml.cs`(各自 BtnExport_Click)
- Test: `QQCPA.UITests/GridExportHelperTests.cs`

**Interfaces:**
- 消费: Task 4 的 `ExportFieldSelectionWindow`/`ExportFieldOption`
- Produces: `GridExportHelper.ExportWithFieldSelection(DevExpress.Xpf.Grid.TableView view, string fileNameSuggest, Func<string?> chooseFilePath) -> bool`
  - 列清单 = `view.Columns` 中 `Header` 非空且非选择器/指示器列的 `GridColumn`(实施时看各页实际结构,必要时按类型黑名单排除)
  - 弹勾选框 → 取消返回 false;勾选后把未勾选列 `Visible=false`,`try { var p = chooseFilePath(); if (p != null) view.ExportToXlsx(p); return true; } finally { 逐列还原原 Visible 值 }`(还原必须 finally,覆盖取消与导出异常两条路径)
  - 各页面改动模式:`BtnExport_Click` 里 SaveFileDialog 移入 `chooseFilePath` lambda,`gridView.ExportToXlsx(...)` 一行删除,替换为 helper 调用;其余提示不动

- [ ] **Step 1: 写失败测试** — helper 纯逻辑部分:构造 TableView + 若干 GridColumn,断言「未勾选列被隐藏且 finally 后还原」(不真导出,chooseFilePath 返回 null 走取消路径;再断言抛异常路径也还原)
- [ ] **Step 2: 跑测试确认失败**
- [ ] **Step 3: 实现 helper**
- [ ] **Step 4: 跑测试确认通过**
- [ ] **Step 5: 8 个页面逐页接线**(每页 5~8 行改动,模式统一;FinanceSummaryPage 的导出按钮委托到 Contract/ProFinanceDataSummaryPage,无需另改)
- [ ] **Step 6: 构建 + 全量测试**
- [ ] **Step 7: Commit** — `feat(export): DX 导出页面支持字段勾选(临时隐藏列导出后还原)`

### Task 6: EPPlus 通道 — 客户列表 ExcelExporter

**Files:**
- Modify: `QQCPA/Helpers/ExcelExporter.cs`(ExportCustomers 9 列硬编码 → 字段元数据)
- Modify: `QQCPA/Views/CustomerManagement/CustomerListPage.xaml.cs:366`(导出调用点)
- Test: `QQCPA.UITests/ExcelExporterFieldSelectionTests.cs`

**Interfaces:**
- 消费: Task 4 对话框
- Produces: `ExcelExporter.ExportCustomers(string where, IReadOnlyList<string> selectedKeys)` — 列定义数组 `(Key, Header, Func<CustomerListRow, object?>)` 供选择与测试复用;selectedKeys 为空数组 → 直接返回 null 不写文件(防御)

- [ ] **Step 1: 写失败测试** — 断言列定义齐全(9 键);`selectedKeys` 传子集后生成的 xlsx 首行标题只含勾选列且顺序正确(读回 EPPlus 断言)
- [ ] **Step 2: 确认失败 → 改造 → 确认通过**
- [ ] **Step 3: 调用点接线** — 弹 Task 4 对话框(9 项)→ 取消中止 → `ExportCustomers(where, keys)`
- [ ] **Step 4: Commit** — `feat(export): 客户列表导出支持字段勾选`

### Task 7: EPPlus 通道 — 项目列表导出

**Files:**
- Modify: `QQCPA/Views/ProjectManagement/ProjectListPage.xaml.cs`(`ExportButton_Click` 839-941)
- Test: `QQCPA.UITests/ProjectListExportFieldSelectionTests.cs`

**Interfaces:**
- 消费: Task 4 对话框;Task 1 的流程状态文本(导出「状态」列取值与界面一致)
- Produces: 页面内私有静态字段定义 `(Key, Header)` + `BuildExportProjections` 不变;新增可测纯函数 `BuildExportHeaders(selectedKeys) -> string[]`

- [ ] **Step 1: 写失败测试** — BuildExportHeaders 子集/顺序断言;状态列键为 `FlowStatus` 且取值走 FlowStatusResolver(测试传入伪造流程事实断言文本)
- [ ] **Step 2: 确认失败 → 改造**(11 列元数据化;状态列改用流程状态文本;导出前弹勾选框)→ **确认通过**
- [ ] **Step 3: Commit** — `feat(export): 项目列表导出支持字段勾选且状态列与界面一致`

### Task 8: EPPlus 双 sheet — 实付/实收列表

**Files:**
- Modify: `QQCPA/Views/FinanceManagement/PayableListPage.xaml.cs`(432-536 导出区)、`RealCollectionListPage.xaml.cs`(492-593)
- Test: `QQCPA.UITests/PayableRealCollectionExportSelectionTests.cs`

**Interfaces:**
- 消费: Task 4 对话框(两次独立弹出,或一个窗口两组;实现取简单路径:**两个 sheet 各弹一次**,标题分别为「实付列表」/「已付列表」字段选择)
- Produces: 每页私有静态 `BuildSheetHeaders(selectedKeys)` 纯函数

- [ ] **Step 1: 写失败测试** — 两个 sheet 各自的列子集断言
- [ ] **Step 2: 确认失败 → 改造 → 确认通过**
- [ ] **Step 3: Commit** — `feat(export): 实付/实收双 sheet 导出支持分 sheet 字段勾选`

### Task 9: 绩效导出 — 锁定字段 + 按勾选重建

**Files:**
- Modify: `QQCPA/Services/PerformanceBatchService.cs`(`Export`)
- Modify: `QQCPA/Views/FinanceManagement/ProFinanceDataSummaryPage.xaml.cs`(ExportPerformance,393 起)
- Test: `QQCPA.UITests/PerformanceBatchExportTests.cs`(已有,扩展)

**Interfaces:**
- 消费: Task 4 对话框(IsRequired=true 置灰「绩效」「项目ID(勿修改)」)
- Produces: `PerformanceBatchService.Export(..., IReadOnlyList<string> selectedKeys)` — 内部校验/数字格式/列宽逻辑改为按实际勾选列序动态计算,不再用固定列下标;未勾锁定列时调用方已阻止,服务端再防御校验 selectedKeys 含两锁定键

- [ ] **Step 1: 写失败测试** — 全选时输出与现测试一致(13 列,格式不变);勾选子集(含两锁定列)时首行标题/数据列序正确且「绩效」与「项目ID」仍在;selectedKeys 缺锁定键 → 抛参数异常
- [ ] **Step 2: 确认失败 → 改造 → 确认通过**(含既有全选测试不回归)
- [ ] **Step 3: 调用点接线** — 弹对话框(2 项 IsRequired)→ ExportPerformance 传 keys
- [ ] **Step 4: Commit** — `feat(export): 绩效导出支持字段勾选,回导必需列锁定`

### Task 10: 收尾验证

- [ ] **Step 1: 全量构建 + 全量测试**(前置:FileServer 关闭、无 QQCPA.exe 进程)
- [ ] **Step 2: 手动冒烟**(用户执行,或按 `qqcpa-ui-verification` 流程):项目/报告列表状态三类显示、客户窗口面板隐藏、任一页面导出勾选流程(默认全选/子集/取消)
- [ ] **Step 3: 文档同步** — 设计文档标注已完成;如行为有出入回写
