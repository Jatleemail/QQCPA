# 流程状态列显示 + 导出字段选择 设计文档

日期:2026-11-16
状态:待批准

## 意图与背景

四项相关但独立的改动:

1. **项目列表「状态」列显示流程节点**:用户看列表时不关心项目状态字典值(立项中/进行中),只关心流程走到了哪一步。改为显示流程当前节点名,直观反映项目进度。
2. **报告列表「状态」列同样处理**:与项目列表保持一致的流程视角。
3. **客户窗口隐藏文件面板**:`FilePanel`(内含 gridFiles)暂时无用,隐藏但保留代码,便于将来恢复。
4. **所有导出功能支持选择导出字段**(重点):导出通常是挑几列给领导/同事看,硬编码全列导出迫使用户在 Excel 里手动删列。用户需要导出前勾选字段,默认全选。

## 目标

- 项目列表「状态」列:有流程且进行中 → 当前节点名;流程已办结 → 「已结束」;无流程记录 → 「未开始」
- 报告列表「状态」列:同样的流程状态文本(基于报告自身 TransationGUID 的修改流程)
- CustomerWindow 的 FilePanel 不可见,功能代码保留
- 全部 13 处数据导出在导出前弹出「选择导出字段」对话框,默认全选,支持全选/全不选快捷操作

## 非目标

- 不持久化字段勾选记忆(每次默认全选;如需记忆后续再加)
- 不改导入日志窗口的固定格式结果导出(RealCollectionImportLogWindow / RealPayableImportLogWindow / PerformanceBatchLogWindow — 诊断用途,列固定为导入结果本身)
- 不改导出文件格式、排序、筛选逻辑 — 只改"哪些列出现在文件里"

## 反目标

- 状态列语义混乱:列表显示流程节点,但**删除管控等业务判断必须继续用真实 Status 字段**,不能拿显示文本反推
- 导出功能回归:13 处导出现在都稳定,改动只允许在"列集合"维度,不允许动取数与写 sheet 的既有逻辑

## 约束

- 报告列表用 EntityServerModeSource + 原生 SQL(server mode),节点名必须在 SQL 层取,不能内存补(EF 会把整表拉下来)
- 项目列表已有 `LoadNodeNames()` 并行任务加载当前节点(仅 IsCurrentDeal,不区分 CompleteTime),沿用该通道但要补齐「已结束/未开始」判定
- smalldatetime 分钟级精度:同一 TransationGUID 多行流转历史的排序不受影响(状态判定不依赖排序)
- DevExpress 导出(`TableView.ExportToXlsx`)跳过 `Visible=false` 的列 — 这是 DX 通道的实现基础
- FilePanel 只是 `Visibility.Collapsed`,不改布局行/列定义,不删代码

## 方案选择(已与用户确认选 A)

**A(选定):通用勾选对话框 + 双通道适配** — 新建一个通用字段勾选对话框;DX 导出页面从 `TableView.Columns` 现取列、临时隐藏未勾选列、导出后还原;EPPlus 自写导出页面定义字段元数据(键+标题+取值),按勾选过滤写列。

B(否决):统一导出框架重构 — 收益仅是代码结构,要重写 5 个稳定页面的导出,风险翻倍。
C(否决):靠用户手动隐藏网格列 — 盖不住 EPPlus 通道,且强迫用户改界面。

## 详细设计

### 1. 项目列表状态列(2026-11-16 builder check 后修订:流程优先、状态兜底)

数据流(现状):`LoadData` 并行查 `LoadNodeNames()`(当前节点字典:TransationGUID → 节点名)→ 内存映射 `ProjectListRow.NodeName`;「状态」列 FieldName=StatusText 来自 `LookupStatus(p.Status)`。

**朴素规则(有历史→已结束、无历史→未开始)已被真实数据否决**:8,253 个 Status=94 的项目终端节点「报告完成」仍挂着 open 当前行;~11,400 个 Status 92~96 的项目无任何流转行(真未开始仅 78 个)。改为:

- **有 open 当前行(IsCurrentDeal && CompleteTime == null)** → 节点名;但若该节点是**终端节点(Flow_Node.NextNode 为空)且项目 Status 属完成/终止类(94/95/96)** → 「已结束」
- **无任何流转行** → 回退真实 Status 字典文本(90/0→未开始,92/93→进行中/审核中,94/95/96→已结束)
- 有历史但无 open 行(且未命中上两条)→ 「已结束」

实现:`LoadNodeNames()` 改为返回 `TransationGuid → 流程状态文本`,需加载 open 行(含 Node.NextNode 元数据)+ 该 GUID 是否存在任何流转行,与内存中的项目 Status 联合判定。
- 多个 open 当前行(171 个 GUID)→ 取**最新 CreateTime、再按 TransationID** 的那条,消除现字典随机覆盖
- 「状态」列(FieldName=StatusText)填充上述文本;`ProjectListRow.Status`(short)与勾选门禁、删除管控照旧用真实 Status
- 现有「节点」列与新的「状态」列信息重复 → **删除「节点」列**(GridColumn 移除;ProjectListRow.NodeName 保留,值继续填充)
- 导出里的「状态」列同步使用流程状态文本,与界面一致

### 2. 报告列表状态列(2026-11-16 builder check 后修订)

三个数据事实改变了原设计:
- 报告自身流程(模块 003007,`Proj_ReportInfo.TransationGUID`)库里只有 1 条记录;活跃的是挂在 **Proj_SignReport.TransationGUID** 上的报告修改流程(1,272 个报告有记录)
- 48 个报告 GUID 在非 003007 流程里也有 open 行 → 必须按模块过滤,否则张冠李戴
- 13,339 个报告 Status IS NULL 且无流程,现有 SQL 与测试(TC-RPTLIST-03)断言 NULL→「完结」,不能推翻

判定规则(与项目列表同构,**流程优先、状态兜底**):
- 该报告**最新签署记录(按 CreateTime,再按 SignReportID)的修改流程**(限定模块 003002003 / FlowID 15)有 open 当前行 → 节点名(终端节点且 Status 完成类 → 已结束)
- 否则 → 现有 Status 回退不变(NULL→完结,93→审核,90→未开始,94/95/96→已结束/完结)

`BaseSql` 增加 OUTER APPLY(按 SignReport 最新记录关联 + FlowID 过滤 + Status CASE 兜底);`ProjReportListRow.StatusName` 字段名不变,无流程时取值语义与现状一致。

### 3. CustomerWindow 隐藏 FilePanel

`CustomerWindow.xaml:308` 的 `<ctrls:FilePanel x:Name="filePanel" .../>` 加 `Visibility="Collapsed"`。
**同时必须中和 `CustomerWindow.xaml.cs:794`**:客户创建向导退出路径会重新显示 filePanel(`filePanel.Visibility = Visibility.Visible` 之类),需一并改为保持 Collapsed(注释标明恢复点)。代码后置不删。

### 4. 导出字段选择(重点)

**新控件 `Views/Shared/ExportFieldSelectionWindow`(或 Dialog,按项目现有窗口惯例):**
- 输入:`IReadOnlyList<ExportFieldOption>`(Key、标题、默认是否勾选、**是否锁定必选**)
- UI:复选框列表 + 「全选」「全不选」按钮;确认返回勾选集合,取消返回 null(中止导出)
- 默认全部勾选;**锁定字段**置灰不可取消(供回导格式列使用)

**绩效导出(`ProFinanceDataSummaryPage.ExportPerformance` → `PerformanceBatchService.Export`)特例**:该文件是绩效批次**回导格式**,`Import` 要求「绩效」「项目ID(勿修改)」两列存在,测试(PerformanceBatchExportTests)断言全部 13 列 → 这两列在对话框中**锁定必选**;且 `Export` 内部的校验/数字格式/列宽逻辑需按「实际勾选列序」重建,不能再用固定列下标。

**DX 通道(8 页面)**:LogPage、AuthorityPage、ContractListPage、SalesChannelListPage、InvoiceListPage、InvoiceReversalListPage、ContractFinanceDataSummaryPage、ProFinanceDataSummaryPage
- 封装一个静态助手如 `GridExportHelper.ExportWithFieldSelection(TableView view, Action<string> export)`:
  - 列清单 = View.Columns 中排除服务列(选择列/指示器等非数据列)的全部列
  - 弹对话框 → 记录未勾选列 → 临时 `Visible=false` → 执行既有导出 → finally 还原
  - 各页面把 `gridView.ExportToXlsx(dialog.FileName)` 一行替换为助手调用,其余不动

**EPPlus 通道(5 处)**:ProjectListPage、CustomerListPage(ExcelExporter)、PayableListPage(双 sheet)、RealCollectionListPage(双 sheet)、ProFinanceDataSummaryPage 绩效导出
- 每处定义字段元数据数组:`(key, 标题, 取值委托)`
- 弹同一对话框 → 只写勾选的列(标题行与数据行同列序)
- 双 sheet 页面(实付+已付 / 实收+已收):两个 sheet 字段结构不同 → 对话框分两组显示(「实付列表」「已付列表」两组勾选),仍默认全选
- ProjectListPage 导出的「状态」列取值改为流程状态文本(与改动 1 一致)

**排除(非目标已列)**:三个导入日志窗口的固定格式导出。

## 验收口径

- 项目列表:有 open 流程行的项目显示节点名;办结(含终端节点 open 的完成项目)显示「已结束」;无流转行的项目显示真实 Status 字典文本(存量 92~96 不再误标「未开始」);删除管控提示仍正确
- 报告列表:有 open 修改流程行的显示节点名(按模块过滤、取最新签署记录);其余沿用现有 Status 回退语义(现有测试 TC-RPTLIST-03 语义保持)
- CustomerWindow 打开后文件面板不可见(含向导退出路径),窗口布局不塌陷
- 绩效导出的「绩效」「项目ID(勿修改)」两列锁定必选,导出文件始终可回导
- 任一 DX 导出页面:点导出 → 勾选框出现且默认全选 → 取消则不导出 → 勾选子集后文件只含勾选列,导出后界面网格列完整还原
- 5 处 EPPlus 导出同样支持勾选,双 sheet 页面两组独立勾选
- 全量 UI 测试无回归(注意 FileServer/QQCPA.exe 进程前置条件)

## 留给实施的细节

- 对话框具体样式(简单 WPF Window + ListBox 即可,沿用项目无 DX 弹窗惯例的话)
- DX 服务列的判定方式(按类型/按已知 FieldName 黑名单),实施时看各页实际列结构
- ExportFieldOption 是否带"宽度/顺序"信息 — 暂不需要,按页面列序即可
