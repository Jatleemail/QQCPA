# QQCPA.Server 流程进度与财务管理模块设计

- 日期：2026-12-13
- 状态：已批准（2026-12-13，用户确认“继续”）
- 关联：WPF 客户端 `QQCPA`（功能来源）、`QQCPA.Server`（Blazor Server）、共享库 `sagelightdb`
- 参考：`2026-11-24-qqcpa-server-design.md`、`2026-11-12-invoice-reversal-design.md`、`2026-11-16-flow-status-and-export-fields-design.md`

## 1. 目标与背景

在 QQCPA.Server（钉钉 H5）中补齐三类桌面端能力：

1. **流程进度**：项目浏览列表、项目编辑页也能看到流程节点；项目详情页的「群聊」页签前移到「基本信息」旁边。
2. **项目财务总表**：新增「财务管理 > 财务总表 > 项目财务总表」页面，复刻 WPF 的筛选、金额合计、绩效勾选与项目跳转，排除绩效导出、批处理绩效导入、合同财务总表。
3. **财务台账**：把 WPF「收款管理 / 付款管理 / 发票管理 / 发票冲销」的列表与增删改查移植到 Server；收款/付款保留“主单 + 拆分明细”，发票/冲销保留流程闭环（启动、流转、完成冲销）。

**为什么做**：销售/项目经理在手机上经常需要看流程走到哪、项目回款/付款情况，以及补录收款、付款、发票、冲销。桌面端必须回电脑前，是当前最大的断点。

**成功标准**：上述页面在手机 390×844 下可完成查看与增删改；金额、编号、状态与 WPF/老系统口径一致；权限与 WPF 同源；Playwright MCP 可重复走通全部测试用例，测试数据可完整清理。

## 2. 范围

### 2.1 纳入

- 项目列表 `/projects`：每行显示当前流程节点；「流程」按钮弹层显示完整时间线。
- 项目编辑页 `/projects/{id}/edit`：顶部只读流程时间线（启动/流转仍留在详情页）。
- 项目详情页 `/projects/{id}`：页签顺序调整为「基本信息、群聊、应收信息…报告信息」。
- 项目财务总表 `/finance/summary`：筛选、服务端分页、合计栏、绩效勾选、项目编号跳转、刷新、CSV 导出。
- 收款管理 `/finance/collections`：实收列表 + 已收信息两个页签；实收主单 + 拆分明细的增删改；已收信息只读。
- 付款管理 `/finance/payables`：实付列表 + 已付列表两个页签；实付主单 + 拆分明细的增删改；已付列表只读。
- 发票管理 `/finance/invoices`：列表、筛选、增删改、发票流程（启动/流转/退回）。
- 发票冲销 `/finance/invoice-reversals`：列表、筛选、增删改、冲销流程；流程结束时原发票置 276 并生成负数红字发票。
- 导航新增「财务管理」分组（财务总表、收款管理、付款管理、发票管理、发票冲销），按模块权限显隐。
- 测试用例文档 + xUnit/bUnit 自动化测试 + Playwright MCP 手工走查 + 测试数据清理。

### 2.2 明确不纳入

- 批量导入、导入模板、导入日志（收款/付款）。
- 绩效导出、批处理绩效导入、批处理日志、合同财务总表。
- 发票详细信息（`Fina_InvoiceDetail`）的独立维护；发票列表/编辑不涉及明细。
- 应付款基线（`Contract_Payable`）的独立台账；它仍由项目/合同财务页签维护，付款管理只覆盖实付与已付。
- 文件面板、COS 附件、打印、Excel 字段勾选导出。
- 发票/冲销的审批意见历史展示（只显示时间线与当前节点；意见仍写入 `Flow_Opinion`）。
- 客户窗口、合同窗口中的财务页签改造。

### 2.3 反目标

- 不改变 WPF 客户端和共享数据库的表结构（只允许新增非聚簇索引脚本）。
- 不为手机端发明新的审批流、状态机或金额口径。
- 不把 2 万行项目/近 2 万行台账一次性载入浏览器内存。

## 3. 约束与既有事实

- **数据库**：SQL Server `localhost / sagelightdb`，WPF 与 Server 双写；DB-first，不做 EF 迁移。新实体只映射既有表。
- **数据量（实测 2026-12-13）**：项目 20,626；`Fina_RealCollection` 18,544；`Fina_HasReceived` 20,873；`Fina_RealPayable` 12,274；`Fina_HasPayable` 15,011；`Fina_Invoice` 18,920；`Fina_InvoiceReversal` 0；`Flow_DealTransation` 107,302。所有列表必须服务端分页。
- **触发器**：`Fina_RealCollection`、`Fina_RealPayable` 各有一个 AFTER INSERT 触发器（按 `RelationID` 回填明细外键）。EF 必须对这两张表配置 `UseSqlOutputClause(false)`，否则自增主键取回会被触发器拒绝。
- **流程时间线**：Server 已有 `FlowProgressService` + `FlowTimeline`，已复刻微件 `FlowProgressBuilder`；项目详情页已使用。`Flow_DealTransation.TransationGUID` 上没有索引，列表按 GUID 取当前节点需要补索引（见 §7.6）。
- **客户端已知缺陷，Server 不照抄**：
  - 项目财务总表的“收款结算/付款结算”两列从未赋值，恒为 0；老系统存储过程口径是 `SUM(Fina_HasReceived.BalanceAmount)` / `SUM(Fina_HasPayable.BalanceAmount)`。
  - 项目财务总表的开始日期筛选控件是死控件。
  - 发票列表的筛选控件未传入查询。
  - 收款列表底部“实收合计”未实现。
  - 删除收款/付款主单不清理拆分明细；删除发票/冲销不清理流程历史。
- **发票冲销流程节点状态为空**：实测 `Flow_Node`（FlowID=3266）三个节点 `Status` 均为 NULL，而 `CompleteReversal` 要求冲销单状态为 251。Server 必须在流程结束分支显式把冲销单置 251 再执行完成动作，否则“完成冲销”永远不会发生。
- **权限源**：`Sys_UserRole` → `Sys_RoleModule`（CanLook/CanCreate/CanModify/CanDelete），按角色取并集；超级角色 4/5 跳过模块权限位。
- **框架**：.NET 10、Blazor InteractiveServer、DevExpress.Blazor 26.1.4（必须精确钉版本）。

## 4. 方案选择

### 4.1 财务页面形态

| | A. 路由式列表 + 独立编辑页（**采纳**） | B. 列表 + 弹层表单 | C. 单表轻量 CRUD |
|---|---|---|---|
| 手机操作 | 好：列表/表单各占一屏，明细与主单同页 | 中：21 个发票字段塞进弹层，滚动/键盘遮挡 | 好 |
| 与 Server 既有风格 | 一致（客户/项目均为路由页） | 不一致 | 一致 |
| 拆分明细 | 主单编辑页内联明细，金额校验直观 | 双层弹层，状态复杂 | 不实现，已收/已付无法挂项目 |
| 工作量 | 基准 | 略少 | 最少 |

采纳 A。拆分明细放在主单编辑页内联维护（新增/修改/删除明细行），不再套第二层弹窗。

### 4.2 发票/冲销是否复刻流程

| | A. 完整闭环（**用户已选**） | B. 仅 CRUD |
|---|---|---|
| 发票状态 | 249→250→251 可在 Web 完成 | 新建后停在 249，需回 WPF 审批 |
| 冲销完成 | Web 流转结束即回写 276 + 生成红字发票 | 需回 WPF 完成 |
| 风险 | 需复用流程引擎，测试面更大 | 业务半成品 |

采纳 A。

### 4.3 列表流程节点展示

| | A. 当前节点 + 弹层完整时间线（**采纳**） | B. 行内展开完整时间线 | C. 只显示状态胶囊（现状） |
|---|---|---|---|
| 信息量 | 当前节点一眼可见，完整节点按需查看 | 最全 | 不足 |
| 性能 | 每页 20 行只多一个 OUTER APPLY；弹层按需加载 | 20×N 节点，查询重 | 最轻 |
| 手机体验 | 好 | 页面过长 | 一般 |

采纳 A。

### 4.4 项目财务总表查询

采纳“服务端筛选 + 分页 + 单独合计查询”，不采用客户端的“一次全载 + 内存筛选”。合计按当前筛选条件汇总（不是当前页），与客户端“合计跟随筛选”语义一致。

## 5. 总体设计

### 5.1 路由与导航

| 菜单 | 路由 | 页面 |
|---|---|---|
| 财务管理 > 财务总表 > 项目财务总表 | `/finance/summary` | 项目财务汇总 |
| 财务管理 > 收款管理 | `/finance/collections` | 实收/已收两个页签 |
| 收款管理 > 新增/编辑 | `/finance/collections/new`、`/finance/collections/{id:int}/edit` | 实收主单 + 拆分明细 |
| 财务管理 > 付款管理 | `/finance/payables` | 实付/已付两个页签 |
| 付款管理 > 新增/编辑 | `/finance/payables/new`、`/finance/payables/{id:int}/edit` | 实付主单 + 拆分明细 |
| 财务管理 > 发票管理 | `/finance/invoices` | 发票列表 |
| 发票管理 > 新增/编辑 | `/finance/invoices/new`、`/finance/invoices/{id:int}/edit` | 发票表单 + 流程 |
| 财务管理 > 发票冲销 | `/finance/invoice-reversals` | 冲销列表 |
| 发票冲销 > 新增/编辑 | `/finance/invoice-reversals/new`、`/finance/invoice-reversals/{id:int}/edit` | 冲销表单 + 流程 |

`NavMenu.razor` 在「项目报告」之后增加「财务管理」分组及五个链接。分组本身不设权限；每个链接按页面查看权限显隐：

- 财务总表：`CanLook("004001001") || CanLook("004001")`
- 收款管理：`CanLook("004002")`
- 付款管理：`CanLook("004004")`
- 发票管理：`CanLook("004003")`
- 发票冲销：`CanLook("004005")`

### 5.2 权限矩阵

写法：`父模块 OR 子模块`，与 WPF“列表工具栏看父模块、子窗口看子模块”的实际授予情况兼容（实测父子模块都有授权记录）。

| 操作 | 模块号 |
|---|---|
| 项目财务总表查看 | 004001001 或 004001 |
| 项目财务总表绩效勾选 | 004001001 或 004001 的 CanModify |
| 收款管理列表 | 004002 的 CanLook |
| 实收主单新增/修改/删除 | 004002001（或 004002）的 CanCreate/CanModify/CanDelete |
| 已收信息查看 | 004002002（或 004002）的 CanLook |
| 付款管理列表 | 004004 的 CanLook |
| 实付主单新增/修改/删除 | 004004002（或 004004） |
| 已付列表查看 | 004004003（或 004004）的 CanLook |
| 发票管理列表 | 004003 的 CanLook |
| 发票新增/修改/删除 | 004003001（或 004003） |
| 发票流程启动/流转/退回 | 登录用户为当前处理人，或超级用户 |
| 发票冲销列表 | 004005 的 CanLook |
| 冲销新增/修改/删除 | 004005 的 CanCreate/CanModify/CanDelete |
| 冲销流程启动/流转/退回 | 登录用户为当前处理人，或超级用户 |

每个写操作在服务层再校验一次权限；UI 只负责显隐。财务总表绩效勾选写 `Proj_BaseInfo.IsPerformance` 并写审计日志。

### 5.3 数据实体（只新增映射，不改表）

新增/补全 `QQCPA.Server/Data/Entities`：

| 实体 | 表 | 关键列 |
|---|---|---|
| `FinaRealCollection` | `Fina_RealCollection` | RealCollectionID(PK), Title, Amount, RealCollectionTime, InstitutionID(tinyint), AccountID(int), SerialNumber, Description, CreateTime, CreateUserID, RelationID |
| `FinaRealPayable` | `Fina_RealPayable` | RealPayableID(PK), Title, Amount, RealPayableWay(smallint), PayableTarget, InstitutionID, AccountID, SerialNumber, PayableTime, Description, CreateTime, CreateUserID, RelationID |
| `FinaInvoiceReversal` | `Fina_InvoiceReversal` | ReversalID(PK), Title, OriginalInvoiceID, ContractID, Amount(decimal 18,2), Reason, RedInvoiceNumber, RedInvoiceDate(date), TransationGUID, Status(smallint), CreateUserID, CreateTime |
| `FinNumberSequence` | `Fin_NumberSequence` | SeqType(char(2), PK), LastValue(int) |
| `BankAccount` | `BankAccount` | AccountID(PK), InstitutionID, AccountNumber, AccountName, AccountOpenBank, Status |
| `FinaInvoice`（补字段） | `Fina_Invoice` | 增加 PayTaxesNumber, Address, PhoneNumber, BankNumber, AccountNumber, OpenBank, InvoiceDate；Description 长度按库 400、CompanyName 1000 |
| `FinaHasReceived` / `FinaHasPayable`（对齐长度） | 既有表 | Title 200、Description 400、编号 40 |

`SageLightDbContext` 增加 DbSet；对 `FinaRealCollection`、`FinaRealPayable` 配置 `ToTable(t => t.UseSqlOutputClause(false))`。

### 5.4 列表查询与分页

沿用 `ProjectListQuery` 的参数化 SQL + `OFFSET/FETCH` 模式：

- 每个列表一个 `*ListQuery` 服务，返回 `PagedResult<Row>`；`Take` 上限 100，默认 20。
- 筛选参数全部走 `SqlParameter`；关键字用 `CHARINDEX`（避免 `%`/`_` 通配符）。
- 列表查询与合计查询分开：列表返回当前页，合计按同一筛选条件 `SUM`。
- 字典/下拉数据在页面初始化时一次加载。
- 新增只读索引脚本 `database/flow-finance-indexes.sql`（幂等）：
  - `Flow_DealTransation(TransationGUID) INCLUDE(NodeID, IsCurrentDeal)`
  - `Fina_RealCollection(RealCollectionTime) INCLUDE(Title, Amount, SerialNumber)`
  - `Fina_RealPayable(PayableTime) INCLUDE(Title, Amount, SerialNumber)`
  - `Fina_HasReceived(RealCollectionID) INCLUDE(ProjectID, Amount, BalanceAmount)`
  - `Fina_HasPayable(RealPayableID) INCLUDE(ProjectID, Amount, BalanceAmount)`
  - `Fina_Invoice(CreateTime) INCLUDE(Status, ContractID, CustomerID, InvoiceDate)`
  - `Fina_InvoiceReversal(CreateTime) INCLUDE(Status, OriginalInvoiceID)`
  - 并给 `pro-finance-indexes.sql` 中四个项目汇总索引补 `INCLUDE (BalanceAmount)`（新脚本中 `CREATE INDEX IF NOT EXISTS` 等价写法：先查 `sys.indexes`）。

## 6. 功能设计

### 6.1 流程进度

**6.1.1 详情页页签重排**

`ProjectDetail.razor` 把 `activeTab` 从整数改为字符串键，避免插入页签后索引错位：

- 顺序：`basic`（基本信息）、`chat`（群聊，条件显示）、`receiveable`、`payable`、`hasReceived`、`hasPayable`、`invoice`、`reports`。
- `SwitchTab(string key)` 只改键；默认 `basic`。
- 群聊页签的显示条件不变（`chatAllowed`）。

**6.1.2 项目列表当前节点**

`ProjectListQuery` 的 `SelectColumns` 增加：

```sql
OUTER APPLY (
    SELECT TOP (1) fn.NodeName
    FROM Flow_DealTransation ft
    JOIN Flow_Node fn ON fn.NodeID = ft.NodeID
    WHERE ft.TransationGUID = p.TransationGUID AND ft.IsCurrentDeal = 1
    ORDER BY ft.TransationID DESC
) flow
```

`ProjectListRow` 增加 `CurrentFlowNode`。列表行 meta 显示：

- 有当前节点：`当前流程：{NodeName}`
- 有 `TransationGUID` 但没有当前节点：`流程已结束`
- 空 GUID：不显示

行尾增加「流程」按钮（`<button class="tool-chip">流程</button>`），点击打开覆盖层弹窗：

- 调用 `FlowProgressService.LoadItemsAsync(project.TransationGuid)` 加载完整时间线；
- 复用 `FlowTimeline`；
- 弹层点击遮罩关闭；按钮使用 `@onclick:stopPropagation` 防止触发行链接跳转。
- 无流程历史时弹层显示「项目尚未启动流程」。

**6.1.3 编辑页时间线**

- `ProjectEditModel` 增加 `TransationGuid`；`ProjectEditService.LoadAsync` 填充。
- `ProjectEdit.razor` 注入 `FlowProgressService`，在「系统信息」之后渲染只读 `FlowTimeline`：
  - 有历史：显示时间线；
  - `Status is 0 or 90` 且无历史：显示「项目尚未启动流程」；
  - 其他情况不显示空面板。
- 编辑页不放置启动/流转按钮，避免与详情页的权限/编号逻辑重复；时间线下方给一个「去详情页流转」链接。

### 6.2 项目财务总表

**6.2.1 查询口径**

以老系统 `spGetProFinanceListByCondition` 为准，且修正客户端两处缺陷：

```sql
SELECT p.ProjectID, ISNULL(p.Name,'') Name, ISNULL(p.ProjectNumber,'') ProjectNumber,
       ISNULL(p.Annual,'') Annual, p.InstitutionID, p.ServiceTypeID, p.Status,
       p.SalesUserID, p.PMUserID, p.ChannelID, p.BeginTime,
       ISNULL(rec.Amount,0) AccountReceiveable,
       ISNULL(hr.Amount,0) HasAmount,
       ISNULL(hr.BalanceAmount,0) RecivedBalanceAmount,
       ISNULL(pay.Amount,0) Payable,
       ISNULL(hp.Amount,0) HasPayable,
       ISNULL(hp.BalanceAmount,0) PayableBalanceAmount,
       CAST(ISNULL(p.IsPerformance,0) AS bit) IsPerformance
FROM Proj_BaseInfo p
LEFT JOIN (SELECT ProjectID, SUM(Amount) Amount FROM Contract_Receiveable GROUP BY ProjectID) rec ON ...
LEFT JOIN (SELECT ProjectID, SUM(Amount) Amount, SUM(BalanceAmount) BalanceAmount
           FROM Fina_HasReceived
           WHERE RealCollectionID IS NOT NULL OR BalanceAmount > 0
           GROUP BY ProjectID) hr ON ...
LEFT JOIN (SELECT ProjectID, SUM(Amount) Amount FROM Contract_Payable GROUP BY ProjectID) pay ON ...
LEFT JOIN (SELECT ProjectID, SUM(Amount) Amount, SUM(BalanceAmount) BalanceAmount
           FROM Fina_HasPayable
           WHERE RealPayableID IS NOT NULL
           GROUP BY ProjectID) hp ON ...
WHERE <filters>
ORDER BY p.ProjectID DESC
OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY
```

- `NotHasAmount`、`NotPayable` 在 C# 行模型中计算。
- 利润列与利润合计保持隐藏（与客户端一致）。
- 合计查询对同一 `WHERE` 求六个 `SUM`。

**6.2.2 筛选**

| 控件 | 参数 | 规则 |
|---|---|---|
| 关键字 | `@kw` | `ProjectNumber LIKE` 或 `Name LIKE`（`CHARINDEX`） |
| 机构 | `@institution` | `InstitutionID =` |
| 服务类型 | `@serviceType` | `ServiceTypeID =` |
| 年度（多选） | `@annuals`（逗号串） | `Annual IN (SELECT value FROM STRING_SPLIT(@annuals, ','))`；不选或全选=不过滤；控件用 `DxTagBox`（DevExpress Blazor 无原生态多选 ComboBox） |
| 状态 | `@status` | 与项目列表一致：90 同时匹配 0/90 |
| 业务人员 | `@sales` | `SalesUserID =` |
| 项目经理 | `@pm` | `PMUserID =` |
| 渠道 | `@channel` | `ChannelID =` |
| 开始日期起/止 | `@from/@to` | `BeginTime >= / <=`（修正客户端死控件） |
| 收款 | `@hasCollection` | 1：`HasAmount > 0`；2：`HasAmount = 0` |
| 绩效 | `@performance` | 1：`IsPerformance = 1`；0：`= 0` |

**6.2.3 页面交互**

- 顶部：关键字输入 + 查询、筛选展开/收起、刷新、导出 CSV。
- 列表：移动端卡片行，显示项目名称、编号/年度/服务类型、应收/已收/未收/应付/已付/未付、绩效勾选。
- 金额 `N2` 格式、右对齐；未收/未付用红色。
- 底部合计：应收、已收、未收、应付、已付、未付（按筛选结果汇总，不是当前页）。
- 项目名/编号点击进入 `/projects/{id}`。
- 绩效勾选：
  - 仅当有修改权限时可点；
  - 行勾选立即写 `Proj_BaseInfo.IsPerformance` 并写审计日志；
  - 表头三态勾选作用于**当前页**（手机端分页后的可见行），文案标注“本页全选”；
  - 写入失败时回滚 UI 状态并显示错误条。
- 导出 CSV：导出当前筛选结果（全部页）的可见列，UTF-8 BOM，文件名 `项目财务汇总_yyyyMMdd.csv`。导出走 MVC 控制器流式输出（`/finance/export/project-summary?...`），避免在 Blazor 电路里缓冲 2 万行；控制器复用同一查询服务和权限校验。

### 6.3 收款管理

**6.3.1 列表页** `/finance/collections`

两个页签共用筛选区：

| 控件 | 规则 |
|---|---|
| 流水号 | `CHARINDEX(@serial, rc.SerialNumber) > 0` |
| 实收内容 | `CHARINDEX(@kw, rc.Title) > 0` |
| 机构 | `rc.InstitutionID =` |
| 账户 | `rc.AccountID =` |
| 收款日期起/止 | `rc.RealCollectionTime >= / <=` |
| 项目关键字（已收页签） | 项目名称/编号 `CHARINDEX` |

- **实收列表**列：实收内容、实收金额、收款日期、收款机构、收款账户、流水号；底部“实收合计”。
- **已收信息**列：编号、已收内容、已收金额、合同、项目、开始/结束时间、说明、实收内容、实收金额、收款日期、收款机构、收款账户、流水号。
- 实收行点击进入编辑页；已收行点击进入其主单编辑页（`RealCollectionID`）。
- 工具栏：新增（004002001 或 004002 的 CanCreate）、刷新、导出 CSV（当前页签的**全部筛选结果**，不是当前页；走流式控制器）。不做导入/导入模板/导入日志。
- 分页每页 20，服务端。

**6.3.2 主单编辑页** `/finance/collections/new|{id}/edit`

字段：实收内容*、金额、收款日期、收款机构、收款账户、流水号、说明。

拆分明细（内联）：
- 列表列：项目*、合同（自动）、金额*、开始时间、结束时间、说明、操作（修改/删除）。
- 「添加明细」展开内联表单：项目下拉（仅含有关联合同的项目；`Proj_BaseInfo.ContractId > 0`）、金额、开始/结束、说明。
- 项目下拉项显示“项目名（项目编号）”，选中后显示该项目应收/已收/还需接收。
- 校验（移植 `RealCollectionSplitService`）：
  1. 至少一条明细；
  2. 每条明细必须有项目、金额 > 0；
  3. 明细金额合计必须等于主单金额；
  4. 项目为财务服务类型（ServiceTypeID=68）时开始/结束必填；
  5. 每条明细金额不得超过项目剩余应收：
     `SUM(Contract_Receiveable.Amount, ProjectID) - SUM(Fina_HasReceived.Amount, ProjectID, 排除当前编辑明细) - 本次其他明细金额`；
  6. 项目已全部回款（剩余 ≤ 0）时拒绝。
- 保存（单事务）：
  - 主单：新增写 `CreateTime`、`CreateUserID`、`RelationID=Guid`、`RealCollectionTime`、`InstitutionID`、`AccountID`、`SerialNumber`、`Description`；
  - 明细：`RealCollectionID`、`Title=项目名`、`Amount`、`BalanceAmount=Amount`、`PaymentsReceivedDate = 主单收款日期`、`BeginTime/EndTime`、`Description`、`CreateTime/CreateUserID`；
  - 新增明细生成 `SK###` 编号（`Fin_NumberSequence` 原子取号）；已有明细编号不变；
  - 删除不在提交列表中的明细；
  - 写一条审计日志（收款管理/新增或修改/实收款项）。

**触发器说明**：`Fina_RealCollection` 的 AFTER INSERT 触发器只做 `UPDATE Fina_HasReceived SET RealCollectionID=... WHERE RelationID=...`。本设计采用与客户端一致的顺序：先插入主单（触发器按 `RelationID` 找不到无 `RelationID` 的明细，等于空操作），再插入/更新带 `RealCollectionID` 的明细。EF 对主表配置 `UseSqlOutputClause(false)` 以避开触发器与 OUTPUT 的冲突。

**BalanceAmount 规则**：与客户端 `RealCollectionSplitService.ApplyPendingDetails` 一致——新增和修改明细都把 `BalanceAmount` 重置为 `Amount`；系统没有“部分结算”回写逻辑，`BalanceAmount` 就是该明细的收款金额快照。若未来引入部分结算，需要单独设计，不在本期范围。
- 删除主单：需要 CanDelete；同一事务删除 `Fina_HasReceived`（`RealCollectionID = 主单`）后删除主单；写审计日志。不级联删除其他数据。
- 并发：主单 + 明细在同一 `SaveChanges` 事务中，避免半条数据。

### 6.4 付款管理

与收款管理同构：

- 列表 `/finance/payables`：实付列表 + 已付列表。
  - 实付列：实付内容、实付金额、付款日期、付款方式、付款机构、付款账户、流水号、收款对象。
  - 已付列：编号、已付内容、金额、合同、项目、付款类型、说明、实付内容、实付金额、付款日期、付款方式、付款机构、付款账户、流水号、收款对象。
  - 筛选：流水号、实付内容、机构、账户、付款日期起止；已付页签加项目关键字。
- 编辑页 `/finance/payables/new|{id}/edit`：
  - 主单字段：款项*、金额、付款方式、收款对象、付款机构、付款账户、流水号、付款日期、说明。
  - 明细字段：项目*、合同（自动）、金额*、已付内容、付款类型、说明。
  - 校验：标题必填、金额 > 0、至少一条明细、每条明细项目+金额>0、合计等于主单、项目剩余应付足够（`Contract_Payable` − `Fina_HasPayable`，排除当前编辑行）。
  - 明细新增生成 `FK###`；`BalanceAmount=Amount`（修改同样重置为 `Amount`，与客户端一致）；`HasPayableDate=主单付款日期`。
  - 删除主单同事务删除明细。
  - 触发器/EF 处理与收款管理相同：先插主单，再写带 `RealPayableId` 的明细；主表 `UseSqlOutputClause(false)`。
- 权限：列表 004004；实付写入 004004002；已付查看 004004003。

### 6.5 发票管理（含流程）

**6.5.1 列表** `/finance/invoices`

列：发票项目、金额、合同、收款机构、付款单位、申请人员、状态、发票号、发票代码、开票日期。

筛选（修正客户端“筛选不生效”）：

| 控件 | 规则 |
|---|---|
| 关键字 | `Title / InvoiceNumber / InvoiceCode` `CHARINDEX` |
| 合同 | `i.ContractID =` |
| 收款机构 | `i.InstitutionID =` |
| 付款单位 | `i.CustomerID =` |
| 状态 | `i.Status =`（字典 `Fina_InvoiceState/Fina_Invoice`） |
| 申请人员 | `i.InvoicingUser =` |
| 开票日期起/止 | `i.InvoiceDate >= / <=`（空日期不参与） |

工具栏：新增（004003001 或 004003 CanCreate）、刷新、导出 CSV。行点击进入编辑页。

**6.5.2 编辑页** `/finance/invoices/new|{id}/edit`

字段（复刻 InvoiceWindow）：
- 项目（选择后自动带出合同；合同只读。`Fina_Invoice` 不存 ProjectID，项目只用于带出合同与金额校验；客户端未强制必填，Server 保持可选，但新建时推荐选择）
- 发票项目*
- 金额
- 收款机构
- 付款单位（客户，带选择/搜索下拉）
- 开票人员
- 状态（新增固定 249；编辑只读，由流程回写）
- 类型（字典 `Fina_Invoice/InvoiceType`）
- 发票号、发票代码、开票日期、说明
- 专用发票信息：单位名称、税号、地址、电话、开户行、银行账号、账户号

保存校验：
- 发票项目必填；
- 若选择了项目：金额不得超过该项目 `SUM(Contract_Receiveable.Amount)`；没有应收行时提示“该项目无应收金额，不能开票”（与客户端一致，不扣减历史发票）；
- 金额允许 0（与客户端一致）。

新增：
- `Status=249`、`TransationGuid=Guid.NewGuid().ToString().ToUpperInvariant()`、`CreateTime=DateTime.Now`、`CreateUserId=当前用户`；
- 保存成功后停留在编辑页，显示“启动流程”按钮。

**发票状态与流程节点映射**（`Sys_Dictionary` 表 `Fina_InvoiceState/Fina_Invoice`）：

| 状态值 | 名称 | 写入时机 |
|---|---|---|
| 249 | 发票申请 | 新建发票；流程起始节点「发票新建」（NodeID 1268） |
| 250 | 发票审核 | 流转到「发票开具」（150）或「修改信息」（1269） |
| 251 | 开具完成 | 流转到「开票完成」（151）或「开票结束」（152）；只有 251 可被冲销 |
| 263 | 发票作废 | 流转到「发票作废」（1270） |
| 276 | 已冲销 | 冲销完成动作写回，不在发票流程节点 |

编辑规则：
- 仅 `Status` 为 249/250、且当前用户有 CanModify 时允许修改业务字段；251 已完成、263 作废、276 已冲销以及负数红字发票一律只读（页面禁用输入，服务层拒绝）；
- 编辑不改变 `Status`/`TransationGuid`；
- 编辑页的项目下拉：按发票 `ContractID` 列出该合同下的项目并预选第一个（合同为 1:1 时就是原项目）；若合同为空则项目留空，金额-应收校验跳过（与客户端一致）。

删除：需要 CanDelete。为保护数据，删除前检查：
- 存在冲销记录（`Fina_InvoiceReversal.OriginalInvoiceID = 发票`）→ 拒绝；
- 否则同一事务删除该发票的 `Flow_Opinion`（按流程 GUID 关联的 TransationID）、`Flow_DealTransation`、发票本身；负数红字发票（`Amount < 0` 且 `Description` 以 `REVERSAL:` 开头）禁止手工删除。

**6.5.3 发票流程**

- 模块号 `004003001`；流程候选由 `Flow_FormType.ModuleID = '004003001'` 收窄（当前为 FlowID 14「发票流程」）。
- 编辑页复用 `FlowTimeline` + `FlowDialog`：
  - 无流程历史且 `Status=249` 且当前用户是创建人 → 显示“启动流程”；
  - 有当前节点且当前用户是 `ToDoUser` 成员或超级用户 → 显示“流转/退回”；
  - 流程时间线始终显示（有历史时）。
- 节点状态经 `Flow_Node.Status` 回写 `Fina_Invoice.Status`（249/250/251/263）。
- 流程结束（无下一节点）时只关闭当前流转，不改写其他业务数据。
- 流程写操作在服务层校验“当前处理人或超级用户”。

### 6.6 发票冲销（含流程与完成动作）

**6.6.1 列表** `/finance/invoice-reversals`

列：冲销事由、原发票项目、冲销金额、合同名、付款单位、状态、红字发票号、申请人、申请日期。

筛选：关键字（`Title / Reason / RedInvoiceNumber`）、项目（按合同）、状态、申请人员、申请日期起止。

**6.6.2 编辑页** `/finance/invoice-reversals/new|{id}/edit`

字段：
- 项目*（选择后带出合同，并加载可冲销发票）
- 发票*（仅列出该合同下 `Status=251`、`Amount>0`、且没有 249/250/251 在途冲销的发票）
- 冲销金额*（选发票后默认 `abs(发票金额)`，可改）
- 冲销事由*（映射 `Fina_InvoiceReversal.Title`）
- 冲销原因*（映射 `Fina_InvoiceReversal.Reason`）
- 红字发票号、红字日期
- 状态（只读）

校验（移植 `InvoiceReversalService.ValidateReversal`）：
- 项目/发票/事由/原因必填；
- 金额 > 0；
- 发票必须存在且 `Status=251`，否则“只有已开具完成的发票可以冲销”；
- 同一发票不能有 249/250/251 的在途冲销（编辑时排除自身）。

新增：`Status=249`、`TransationGuid=Guid`、`CreateTime`、`CreateUserID`；保存后显示“启动流程”。

编辑：仅 `Status` 为 249/250 且用户有 CanModify 时允许修改；251 已完成只读。

删除：仅允许 `Status` 为 249 或 250 的未完成冲销；已完成的冲销（251）禁止删除，避免红字发票与已冲销状态失去台账。删除时同事务清理对应流程历史与意见。

**6.6.3 冲销流程与完成动作**

- 模块号 `004005001`；当前流程 `FlowID=3266`。
- 节点 `Status` 为空，因此：
  - 流转时若节点 `Status` 非空才回写；为空则保持当前状态；
  - **流程结束（无下一节点）时，先把冲销单状态置 251，再调用 `CompleteReversal`**。
- `CompleteReversal`（幂等）：
  - 取 `TransationGuid` 对应冲销单；
  - 若 `Fina_Invoice.Description = "REVERSAL:{ReversalId}"` 已存在 → 不再执行；
  - 原发票 `Status = 276`；
  - 新建红字发票：`Title = "【冲销】" + 原 Title`（截断 50）、`Amount = -冲销金额`、复制 Type/CustomerID/InstitutionID/ContractID/公司名称/税号/地址/电话/开户行/银行账号/账户号、`InvoiceDate = 原发票.InvoiceDate`（与客户端一致，**不**使用冲销单的 `RedInvoiceDate`）、`Status = 251`、`Description = "REVERSAL:{ReversalId}"`、`TransationGuid = NULL`、`InvoiceCode/InvoiceNumber = NULL`；
  - 与流程状态写入同一事务提交。
- 冲销单的 `RedInvoiceNumber`/`RedInvoiceDate` 是用户录入的红字票信息，`CompleteReversal` 只读取、不回写；红字发票不填发票号/代码（与客户端一致）。

## 7. 跨模块规则

### 7.1 编号

- 前缀：应收 `YS`、已收 `SK`、应付 `YF`、已付 `FK`。
- `FinanceNumberService` 从 `ProjectFinanceService` 中抽出，供项目财务页签和收款/付款模块共用：
  - `MERGE ... WITH (HOLDLOCK)` + `OUTPUT inserted.LastValue` 原子取号；
  - 编号只在新增时生成，生成后不变；
  - 保存失败允许跳号（与客户端一致）；
  - 三位补零只在 1–999 内生效，1000 起自然变为四位（`SK1000`），与客户端 `BuildNumber` 一致。
- 发票/冲销不生成业务编号。

### 7.2 金额与日期

- 金额统一 `decimal`，显示 `N2`；数据库 `money` 列按 `decimal` 映射。
- 日期只取日期部分的地方使用 `DxDateEdit`；起止日期筛选“止”按 `<= 当日 23:59:59` 或 `< 次日` 处理。
- 服务器本地时间，不做 UTC 转换。

### 7.3 事务与审计

- 主单 + 明细、发票 + 流程、冲销 + 完成动作都在单个事务内。
- 每个写操作写一条 `Sys_UserLog`（模块名、操作类型、内容），写日志失败不阻断主流程。
- 审计模块名：财务总表、收款管理、付款管理、发票管理、发票冲销。

### 7.4 删除策略

| 对象 | 规则 |
|---|---|
| 实收主单 | 同事务删除拆分明细后删除主单 |
| 实付主单 | 同事务删除拆分明细后删除主单 |
| 发票 | 有冲销记录拒绝；否则清理流程历史/意见后删除 |
| 冲销 | 仅 249/250 可删；同事务清理流程历史/意见 |

### 7.5 并发

- 列表查询只读、无事务。
- 编号取号用 `HOLDLOCK` 串行化。
- 主单保存使用 `IDbContextFactory` 或短生命周期 DbContext；避免 Blazor 电路级 DbContext 在并发事件间共享（沿用 Server 既有做法：每页注入 scoped DbContext，写操作后 `ChangeTracker.Clear()`；新增页面统一使用 `IDbContextFactory<SageLightDbContext>` 解决并发）。

### 7.6 性能

- 所有列表服务端分页，默认 20 条，最大 100。
- 项目列表当前节点用 `OUTER APPLY TOP 1` + `Flow_DealTransation(TransationGUID)` 索引。
- 项目财务总表：
  - 四个明细表先按 `ProjectID` 聚合再 LEFT JOIN；
  - 合计查询与列表查询共用同一 `WHERE`；
  - 不加载全量 2 万行到内存。
- 流水号/标题关键字用 `CHARINDEX`，避免前导通配符索引失效；仍按实际数据量压测，首屏目标 < 2 秒。

## 8. 测试与验收

### 8.1 测试用例文档

新增 `docs/QQCPA.Server-测试用例-流程与财务.md`，按 TC 编号记录：前置条件、步骤、预期、实际结果、证据（截图/DB 查询）。

用例分组：

- **TC-FLOW**：详情页页签顺序；列表当前节点；列表弹层时间线；编辑页时间线；未启动项目空态。
- **TC-SUM**：权限显隐；关键字/机构/服务类型/年度多选/状态/业务员/PM/渠道/收款/绩效筛选；分页；合计；绩效勾选（单行/本页全选/无权限只读）；项目跳转；CSV 导出。
- **TC-COL**：列表两页签与筛选；新增主单+两条明细（编号 SK、金额合计、项目剩余校验）；编辑明细；删除主单+明细；权限（无权限不显示按钮）；金额不等/超剩余/财务服务缺期间被拒绝。
- **TC-PAY**：同 TC-COL，编号 FK、剩余应付校验。
- **TC-INV**：列表筛选；新增（249）；金额超应收拒绝；启动流程→审核→完成（状态 249→250→251）；编辑；删除（有冲销拒绝）；权限。
- **TC-REV**：列表筛选；新增（仅 251 发票可选）；非 251/在途冲销拒绝；启动/流转；流程结束→原发票 276 + 红字发票（负数、字段复制、幂等）；未完成可删、已完成不可删。
- **TC-CLEAN**：所有 `ZZTEST-` 测试数据按 ID 清理，复查为 0。

### 8.2 自动化测试

`QQCPA.Server.Tests`：

- `FinanceNumberServiceTests`：前缀、连续取号、跨 999、失败跳号。
- `CollectionSplitServiceTests`：合计不等、超剩余、财务服务期间、删除明细。
- `PayableSplitServiceTests`：同上。
- `ProjectFinanceSummaryQueryTests`：合计与直接 SUM 一致；筛选/分页；BalanceAmount 口径。
- `InvoiceServiceTests`：金额超应收、创建状态 249/GUID、删除守卫。
- `InvoiceReversalServiceTests`：可冲销校验、在途拦截、CompleteReversal 字段复制/幂等/原票 276。
- `FlowEngineTests`：发票/冲销启动、流转、结束；项目流程回归（行为不变）。
- `FinancePermissionTests`：父子模块权限组合。
- bUnit：`NavMenuTests` 增加财务菜单显隐；关键页面渲染筛选/按钮/合计。

### 8.3 Playwright MCP 走查

1. `dotnet run --project QQCPA.Server`（Development，端口 5002）。
2. `browser_navigate` 到 `/dev-login?user=liujw`（测试账号 liujw，模块 003002/004001001/004002/004003/004004/004005 均有权限）。
3. 按 TC 分组逐步操作，截图存 `docs/screenshots/2026-12-13-*.png`。
4. 测试数据统一用标题前缀 `ZZTEST-{yyyyMMddHHmmss}`，并记录生成的 ID。
5. 结束后执行清理 SQL，复查：

**可用的真实参照数据（只读）**：

- 项目 27339（状态 94，28 条流程记录）— 详情/编辑页时间线与列表弹层。
- 项目 53007（状态 92，当前节点「项目提交」）— 列表当前节点。
- 项目 53009（应收 12,000，已收 0，合同 51717）— 收款拆分与发票金额校验。
- 项目 48876（应付 25,000，已付 0）— 付款拆分。
- 测试账号 `liujw`（UserID 211，角色 3/4/5/42）对 004001/004002/004003/004004/004005 全部有 CRUD 权限，且是超级角色。

**清理 SQL 模板**（占位符替换为本次记录的主键/GUID）：

```sql
DECLARE @rc int = <实收主单ID>, @rp int = <实付主单ID>;
DECLARE @invoice int = <测试发票ID>, @red int = <红字发票ID>, @rev int = <冲销ID>;
DECLARE @guidInvoice varchar(50) = '<测试发票流程GUID>';
DECLARE @guidReversal varchar(50) = '<测试冲销流程GUID>';

DELETE FROM Flow_Opinion WHERE TransationID IN
    (SELECT TransationID FROM Flow_DealTransation WHERE TransationGUID IN (@guidInvoice, @guidReversal));
DELETE FROM Flow_DealTransation WHERE TransationGUID IN (@guidInvoice, @guidReversal);
DELETE FROM Fina_HasReceived WHERE RealCollectionID = @rc;
DELETE FROM Fina_RealCollection WHERE RealCollectionID = @rc;
DELETE FROM Fina_HasPayable WHERE RealPayableID = @rp;
DELETE FROM Fina_RealPayable WHERE RealPayableID = @rp;
DELETE FROM Fina_InvoiceReversal WHERE ReversalID = @rev;
DELETE FROM Fina_Invoice WHERE InvoiceID IN (@invoice, @red);
-- 复查
SELECT COUNT(*) FROM Fina_RealCollection WHERE Title LIKE 'ZZTEST-%';
SELECT COUNT(*) FROM Fina_RealPayable WHERE Title LIKE 'ZZTEST-%';
SELECT COUNT(*) FROM Fina_Invoice WHERE Title LIKE 'ZZTEST-%' OR Title LIKE '【冲销】ZZTEST-%';
SELECT COUNT(*) FROM Fina_InvoiceReversal WHERE Title LIKE 'ZZTEST-%';
```

   - `Fina_RealCollection/Fina_HasReceived/Fina_RealPayable/Fina_HasPayable/Fina_Invoice/Fina_InvoiceReversal` 中 `Title LIKE 'ZZTEST-%'` 为 0；
   - 测试产生的 `Flow_DealTransation`/`Flow_Opinion` 为 0；
   - 被测试引用过的真实项目/发票状态未被改变（只使用新建的测试发票）；
   - `Fin_NumberSequence` 允许保留递增（跳号是既定行为），在用例文档中注明。

### 8.4 验收标准

- 构建 0 错误、0 警告；DevExpress 仍为 26.1.4。
- 新增/修改的 xUnit/bUnit 全绿；既有测试不回归。
- 390×844 下五个新页面可读可操作。
- TC 全部通过；测试数据清理复查通过。

## 9. 已定的取舍与风险

| 项 | 决定 | 理由 |
|---|---|---|
| 列表分页 | 服务端分页 | 数据量 1–2 万，浏览器内存/首屏不可接受 |
| 绩效全选 | 仅当前页 | 避免一次误改 2 万项目；文案标注“本页全选” |
| 结算金额 | 按老系统 SP 汇总 BalanceAmount | 修正客户端恒 0 缺陷 |
| 收款/付款删除 | 同事务删除拆分明细 | 避免已收/已付残留继续计入财务总表 |
| 发票删除 | 有冲销拒绝；无冲销清理流程历史 | 避免红字/已冲销状态失去台账 |
| 冲销删除 | 仅 249/250 可删 | 已完成冲销是财务留痕，不应物理删除 |
| 冲销完成 | 流程结束时强制置 251 再 CompleteReversal | 实测节点 Status 为空，照抄客户端会导致完成动作不触发 |
| 发票列表筛选 | 服务端实现 | 修正客户端筛选不生效 |
| 导出 | CSV（UTF-8 BOM），不做字段勾选/xlsx | 不引入 Excel 依赖；满足手机端导出 |
| 流程引擎 | 抽取 `FlowEngine` 供项目/发票/冲销共用 | 避免三份流转/退回/意见代码，行为用测试锁定 |

**风险**：

- 共享库写入：测试与手工操作可能影响真实台账。缓解：只操作 `ZZTEST-` 新建数据；清理后复查；不修改既有发票/项目状态。
- 流程配置漂移：不同环境 `Flow_Node.Status` 可能不同。缓解：冲销结束强制 251；发票按节点状态回写，空状态保持原值。
- 索引脚本：需在生产库手工执行；未执行时功能可用但列表/当前节点可能变慢。
- DevExpress/DbContext：Blazor 交互事件并发写同一 scoped DbContext 会抛异常。缓解：新页面使用 `IDbContextFactory`，写后清理跟踪。

## 10. 实施顺序

1. 数据层：新增实体/DbSet、补 `FinaInvoice` 字段、`UseSqlOutputClause(false)`、`FinanceNumberService` 抽取、索引脚本。
2. 流程基础设施：`FlowEngine` 抽取 + 项目 `FlowActionService` 回归测试；`InvoiceFlowService`、`InvoiceReversalFlowService`。
3. 流程 UI：详情页页签重排、列表当前节点+弹层、编辑页时间线。
4. 项目财务总表：查询/合计/分页/页面/绩效勾选/CSV。
5. 收款管理：列表两页签、编辑页主单+拆分、校验、审计、删除。
6. 付款管理：同收款。
7. 发票管理：列表/编辑/流程/删除守卫。
8. 发票冲销：列表/编辑/流程/完成动作/删除守卫。
9. 测试：xUnit/bUnit、测试用例文档、Playwright MCP 走查、数据清理与验收记录。

## 11. 附录：流程引擎适配（供实施参考）

`FlowEngine` 只保留与实体无关的机制：

```csharp
public interface IFlowEntityAdapter
{
    string ModuleId { get; }                                   // 003002001 / 004003001 / 004005001
    Task<FlowEntityState?> LoadAsync(int entityId);            // GUID、名称、服务类型
    Task SaveGuidAsync(int entityId, string guid);             // 首次启动时生成并落库
    Task SyncStatusAsync(int? flowId, int? nodeId, string guid); // 节点 Status 回写业务表
    Task<string?> BeforeGotoAsync(string guid);                // 项目：报告完整性校验；其他：null
    Task<string?> AfterEnterNodeAsync(FlowNode? node, string guid); // 项目：编号生成；其他：null
    Task OnFlowEndedAsync(string guid);                        // 冲销：置 251 + CompleteReversal；其他：null
}
```

`FlowEngine` 提供 `GetStartCandidatesAsync`、`GetCurrentInfoAsync`、`StartAsync`、`GotoAsync`、`BackAsync`、`IsCurrentHandlerAsync`；项目、发票、冲销各实现一个适配器。项目适配器必须保留现有行为：

- 候选流程按模块 `003002001` 收窄，再按服务类型收窄并回退；
- `BeforeGotoAsync` 保留 `ValidateReportsBeforeGotoAsync` 的全部状态/字段校验；
- `AfterEnterNodeAsync` 保留 `IsCreateNumber` 节点的项目/合同编号生成；
- `SyncStatusAsync` 只对模块 `003002001` 写 `Proj_BaseInfo.Status`；
- 页面/服务层的流转权限保持现有口径：当前处理人 **或** `PermissionService.IsProjectChangeUser`（发票/冲销为当前处理人 **或** 超级用户）。

发票/冲销适配器：

- 候选流程按模块号收窄，不按服务类型；
- `SyncStatusAsync` 在节点 `Status` 非空时写业务状态；冲销结束分支由 `OnFlowEndedAsync` 强制置 251 并完成冲销；
- 流程写操作在 `FlowEngine` 入口校验“当前处理人或超级用户”，并在页面按钮上同样显隐。

新增 Razor 页面若引用同目录外的组件/服务，需在页面顶部加 `@using`（或补 `_Imports.razor`）；本项目曾因漏 `@using` 导致组件标签原样输出且无报错。

## 12. 实施前问题决议（builder check）

| # | 问题 | 决议 |
|---|---|---|
| 1 | 触发器与 EF 的插入顺序 | 先插主单，再写带 `RealCollectionId/RealPayableId` 的明细；触发器按 `RelationID` 找不到本次明细，等于空操作；主表 `UseSqlOutputClause(false)`。见 §6.3.2。 |
| 2 | 修改拆分明细时 `BalanceAmount` 怎么处理 | 重置为 `Amount`，与客户端一致；系统没有部分结算回写。见 §6.3.2。 |
| 3 | 发票状态模型与节点映射 | 249 申请（1268）、250 审核（150/1269）、251 完成（151/152）、263 作废（1270）、276 已冲销（完成动作）。见 §6.5.2。 |
| 4 | 红字发票用哪个日期 | 复制原发票 `InvoiceDate`，不用冲销单 `RedInvoiceDate`；`RedInvoiceNumber/RedInvoiceDate` 不回写。见 §6.6.3。 |
| 5 | 编辑发票时项目字段怎么处理 | 按合同列出项目并预选第一个；合同为空则留空、金额校验跳过。见 §6.5.2。 |
| 6 | 实收主单是否有合同字段 | 没有；删除“主单已选合同”表述，明细项目下拉只按“项目必须有关联合同”过滤。见 §6.3.2。 |
| 7 | 收款/付款 CSV 导出范围 | 当前页签的全部筛选结果（不是当前页），流式控制器输出。见 §6.3.1。 |
| 8 | 哪些发票/冲销可编辑 | 发票仅 249/250 可编辑；251/263/276/负数红字只读。冲销仅 249/250 可编辑，251 只读且不可删除。见 §6.5.2、§6.6.2。 |

