# QQCPA 与 QQCPA.Server 全面测试计划与用例

日期：2026-12-15
适用环境：开发机（QQCPA.FileServer 为 **Cos** 模式，无 `storage.json` → 默认 Cos）
测试账号：`liujw` / `961217`（UserID 211，超级角色 3/4/5/42）
自动化手段：**Playwright MCP**（QQCPA.Server Blazor H5）+ **FlaUI.UIA3 / 后端直测**（QQCPA WPF）+ 数据库/COS 断言

---

## 1. 测试目标与范围

### 1.1 目标

1. 验证 QQCPA（WPF）与 QQCPA.Server（Blazor / 钉钉 H5）在 **COS 存储模式**下，八个重点业务模块的增删改查与业务流程启动、逐节点流转正确。
2. 验证两端共用同一数据库时的**跨端一致性**：一端创建的客户、渠道、项目、报告、财务单据和流程，另一端能正确读取、推进或拒绝。
3. 验证 COS 存储开关回归：FileServer 处于 Cos 模式时上传/下载/Range/列目录/删除正常，测试对象可按前缀清理。
4. 产出可重复执行的自动化用例与证据（截图/CSV/DB 查询结果）。

### 1.2 重点模块与菜单映射

| 用户表述的菜单 | QQCPA（WPF）入口/页面 | QQCPA.Server 路由/页面 | 核心表 |
|---|---|---|---|
| 客户管理 → 客户信息 | 根节点 `Module_002` → `BtnCustomer`「客户组织」→ CustomerWindow / CustomerListPage | `/customers`、`/customers/new`、`/customers/{id}`（CustomerList/Edit） | `Cust_BaseInfo`、`Cust_ConnectionPerson` |
| 客户管理 → 销售渠道 | `Module_002` → `BtnChannel`「销售渠道」→ SalesChannelWindow / SalesChannelListPage | `/channels`、`/channels/new`、`/channels/{id}`（ChannelList/Edit） | `Cust_Channel` |
| 项目管理 → 项目信息 | 根节点 `Module_003` → `BtnProjectList` → ProjectListPage / ProjectWindow | `/projects`、`/projects/new`、`/projects/{id}`、`/projects/{id}/edit` | `Proj_BaseInfo`、`Contract_BaseInfo` |
| 项目管理 → 项目报告 | `ProjectWindow` 报告页签 / ProjectReportListPage / ProjectReportWindow；修改记录在 ReportHistoryWindow | `/reports`、`/reports/new`、`/reports/{id}` | `Proj_ReportInfo`、`Proj_SignReport` |
| 财务管理 → 收款管理 | 根节点 `Module_004` → 「收款管理」实收管理（RealCollectionListPage/InfoWindow）、「已收记录」HasReceivedPage/Window | `/finance/collections`、`/new`、`/{id}/edit` | `Fina_RealCollection`、`Fina_HasReceived` |
| 财务管理 → 付款管理 | `Module_004` → 「付款管理」实付管理（PayableListPage/RealPayableWindow）、「已付记录」HasPayablePage/Window | `/finance/payables`、`/new`、`/{id}/edit` | `Fina_RealPayable`、`Fina_HasPayable` |
| 财务管理 → 发票管理 | `Module_004` → 「发票管理」InvoiceListPage / InvoiceWindow | `/finance/invoices`、`/new`、`/{id}/edit` | `Fina_Invoice` |
| 财务管理 → 发票冲销 | `Module_004` → 「发票冲销」（InvoiceReversalListPage / InvoiceReversalWindow） | `/finance/invoice-reversals`、`/new`、`/{id}/edit` | `Fina_InvoiceReversal`、`Fina_Invoice` |

### 1.3 范围外

- 钉钉真机免登/手机钉钉端发布验证（需真机与环境发布，单列人工项）。
- 知识管理、系统管理、群聊等非本次重点模块只在冒烟/跨端回归中覆盖。
- 存储开关的 Local 模式验收（已完成，见 `docs/superpowers/plans/2026-12-14-storage-mode-switch-acceptance.md`）；本计划固定在 Cos 模式执行。
- 性能压测与安全渗透（只做列表首屏/接口响应的冒烟观测）。

---

## 2. 测试环境与前置条件

### 2.1 服务拓扑（本机）

| 组件 | 地址/路径 | 说明 |
|---|---|---|
| SQL Server | `localhost` / `sagelightdb` | 与 WPF、Server 共用；`sa` 连接见 `appsettings.local.json` |
| QQCPA.FileServer | `http://127.0.0.1:5000`，FTP 21 | **Cos 模式**：无 `storage.json` 时默认 Cos；密钥在 `QQCPA.FileServer/appsettings.local.json` |
| QQCPA.Server | `http://127.0.0.1:5002` | `ASPNETCORE_ENVIRONMENT=Development`，`DevAuth:Enabled=true` |
| QQCPA WPF | `QQCPA/bin/Debug/net9.0-windows/QQCPA.exe` | 登录 `liujw / 961217` |
| 浏览器自动化 | Playwright MCP | 主测移动视口 390×844，桌面布局另做 1280×800 冒烟 |
| WPF 自动化 | xUnit + FlaUI.UIA3（`QQCPA.UITests`） | 导航/渲染用 FlaUI，CRUD/流程用后端直测（原因见 3.3） |

### 2.2 启动与健康检查

```powershell
# 1) FileServer（先停本机旧进程，避免锁 exe）
Get-Process QQCPA.FileServer -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Process "C:\Work\Project\QQCPA\QQCPA.FileServer\bin\Debug\net9.0\QQCPA.FileServer.exe"
curl.exe -s http://127.0.0.1:5000/healthz
# 期望: {"status":"ok","storage":"Cos"}

# 2) QQCPA.Server
dotnet run --project QQCPA.Server --urls http://127.0.0.1:5002
# 期望: http://127.0.0.1:5002/login 返回 200

# 3) QQCPA WPF（FlaUI 测试的 AppFixture 也可自行启动）
```

**Cos 模式确认**：仓库 `QQCPA.FileServer/` 下无 `storage.json`；`QQCPA.FileServer/appsettings.local.json` 的 `Cos:SecretId/SecretKey` 非空；`/healthz` 的 `storage` 必须为 `Cos`。若存在 `storage.json` 的 `Mode=Local`，先停用/备份并确认后再恢复 Cos，不能带着 Local 跑本计划。

### 2.3 测试账号与权限

- 正向用例统一用 `liujw`（Server 用 `/dev-login?user=liujw`；WPF 用 `liujw/961217`）。
- 权限负向用例**不**通过给 `liujw` 改权限实现，优先复用现有服务层/bUnit 权限测试（`CustomerEditServiceTests`、`ProjectEditServiceTests`、`FlowEngineTests` 等）；需要页面级负向时，临时创建 `ZZTEST-` 前缀测试用户/角色，用后删除。
- 业务角色客户归属限制（业务人员不能使用非本人客户）用服务层测试 + 临时受限用户覆盖。

### 2.4 测试数据约定

- 所有 UI 新建数据标题/名称/流水号前缀：`ZZTEST-{yyyyMMddHHmmss}-{模块}`；文件测试对象用 `QQCPA/_test/` 前缀。
- 每个用例结束必须清理：先记录新建主键，再按主键/前缀删除子表→主表；流程用例同时清理 `Flow_Opinion`、`Flow_DealTransation`；发票冲销同时清理红字发票、原票状态恢复（仅测试自建原票）。
- `Fin_NumberSequence` 允许保留递增（跳号是既定行为）。
- 不可修改既有业务行（尤其是真实项目 53009/53006 等）：新建单据可引用它们做金额校验，但删除后不得改变它们的业务状态。
- 参照数据（执行前先查询确认仍有效）：
  - 应收：项目 53009（合同 51717，应收 12,000）、53006（合同 51714，应收 3,000）
  - 应付：项目 48876（合同 47585，应付 25,000）、47851（合同 46560，应付 1,500）
  - 无应收项目：53004
  - 发票流程 FlowID=14；冲销流程 FlowID=3266；项目报告流程 FlowID=3195；报告修改流程 FlowID=15；项目审计流程 FlowID=1
  - 已开具完成发票（251）使用测试自建发票，用完清理；冲销完成会生成负数红字发票并置原票 276。

清理模板（按实际主键替换）：

```sql
-- 以某次运行前缀为例，先 SELECT 确认再 DELETE
-- 财务：先子表后主表
DELETE FROM Fina_InvoiceDetail WHERE InvoiceID IN (SELECT InvoiceID FROM Fina_Invoice WHERE Title LIKE 'ZZTEST-%');
DELETE FROM Fina_Invoice WHERE Title LIKE 'ZZTEST-%';
DELETE FROM Fina_HasReceived WHERE Title LIKE 'ZZTEST-%' OR RealCollectionID IN (SELECT RealCollectionID FROM Fina_RealCollection WHERE Title LIKE 'ZZTEST-%');
DELETE FROM Fina_RealCollection WHERE Title LIKE 'ZZTEST-%';
DELETE FROM Fina_HasPayable WHERE Title LIKE 'ZZTEST-%' OR RealPayableID IN (SELECT RealPayableID FROM Fina_RealPayable WHERE Title LIKE 'ZZTEST-%');
DELETE FROM Fina_RealPayable WHERE Title LIKE 'ZZTEST-%';
DELETE FROM Fina_InvoiceReversal WHERE Title LIKE 'ZZTEST-%';
-- 流程历史（测试自建 GUID）
DELETE FROM Flow_Opinion WHERE TransationID IN (SELECT TransationID FROM Flow_DealTransation WHERE TransationGuid IN ('<测试GUID列表>'));
DELETE FROM Flow_DealTransation WHERE TransationGuid IN ('<测试GUID列表>');
-- 项目/报告/客户/渠道按主键或 ZZTEST 前缀清理（先报告/签字/关联再项目/客户）
```

---

## 3. 测试策略与自动化架构

### 3.1 分层

| 层 | 工具 | 覆盖内容 | 运行时机 |
|---|---|---|---|
| L1 单元/服务/组件 | `dotnet test QQCPA.Server.Tests`、`QQCPA.UITests` 服务层 | 校验规则、权限闸门、流程引擎状态机、双候选键/对账、bUnit 导航 | 每次提交 + 每轮回归 |
| L2 Server UI 自动化 | **Playwright MCP** + `sqlcmd` 复核 | 八个重点模块页面：列表/筛选、CRUD 表单、流程启动/流转/退回、错误提示、只读态 | 每个模块一轮；回归轮全量 |
| L3 WPF UI 自动化 | **FlaUI.UIA3**（导航/渲染）+ **后端直测**（CRUD/流程） | 根节点导航、Overview 入口、窗口/网格渲染；业务 CRUD 与流程用真实 DbContext + 服务/FlowWindow | 每个模块一轮；回归轮全量 |
| L4 存储/数据断言 | FileServer HTTP、COS SDK、`sqlcmd` | COS 模式对象存在/字节一致/Range/删除；DB 行字段与状态/时间线 | 与 L2/L3 同步 |

### 3.2 Playwright MCP 自动化约定（QQCPA.Server）

1. **会话**：`browser_navigate` 到 `http://127.0.0.1:5002/dev-login?user=liujw`，接受跳转后 `browser_snapshot` 确认首页含「刘建伟」/导航菜单；保存登录前后截图。
2. **定位**：一律先 `browser_snapshot` 获取可访问性树，按 `role/name`（按钮文本、链接文本、表头、输入框可访问名）定位，不写脆弱的 CSS；点击用 snapshot 的 ref/唯一 selector。页面元素变化后重新 snapshot。
3. **表单**：输入框使用 MCP 的 fill/type（按可用工具）；DevExpress Blazor 下拉先点击打开，再在弹出层按选项文本选择；日期按控件格式输入或选择。每次保存后等待页面跳转/刷新并重新 snapshot。
4. **证据**：每个用例至少 1 张关键截图，路径 `docs/screenshots/2026-12-15/<case-id>-<step>.png`；失败时截当前页 + 记录错误文案。
5. **DB 复核**：每个写用例保存后用 `sqlcmd` 查询主键/字段/状态/流程行，结果附在用例执行记录（不单凭页面判断成功）。
6. **数据隔离**：Playwright MCP 用例串行执行；同一时间只操作一个测试数据前缀；测试结束执行清理 SQL 并复核 `LIKE 'ZZTEST-%'` 计数为 0（允许失败的清理记录在案）。
7. **视口**：主流程 390×844 手机视口；关键列表/表单另做 1280×800 桌面视口冒烟（不重复全部用例）。
8. **MCP 不可用时的降级**：记录为环境阻塞；用 `dotnet test QQCPA.Server.Tests` + 服务层直测覆盖逻辑，并在报告中明确标注 MCP 未执行。

### 3.3 FlaUI 自动化约定（QQCPA WPF）

1. **启动/登录**：复用 `AppFixture`（`liujw/961217`），`_fx.LoginSucceeded` 为前置断言。
2. **导航**：走根节点 `Module_002` / `Module_003` / `Module_004`（`TestNavigator.OpenCustomerOverview/OpenProjectListPage/OpenFinanceOverview`），点击 OverviewPage 的标准 WPF 按钮（`BtnCustomer`/`BtnChannel`/`BtnProjectList`/财务入口按钮文本）；等待 `DataGrid`/`Table` 渲染并截图。
3. **交互边界（必须如实标注）**：
   - 本机 RDP 会话不能注入合成键鼠；DevExpress `BarButtonItem` 的 `ItemClick` 在 UIA 下不稳定，DevExpress 下拉/模态 `ShowDialog` 也常无法稳定点击。
   - 因此 WPF 的 CRUD/权限/流程用**后端直测**：调用页面/窗口实际使用的同一套 `SageLightDbContext`、`Session` 权限闸门和服务（如 `CustomerCreateService`、`ProjectNumberService`、`ReportFlowService`、`InvoiceReversalService`）；流程窗口用 `FlowWindow` 直接构造并走 `ExecuteStart/ExecuteGoto/ExecuteBack` 同一路径（参照 `ReportFlowWindowStartTests`）。
   - FlaUI 只负责可稳定自动化的导航、渲染、控件存在性/可见性/文本断言。
4. **自清理**：测试数据前缀 `ZZTEST-`（或既有 `UITEST_` 约定），构造函数/Dispose 双重物理清理；流程测试必须记录并清理 GUID、Flow_DealTransation、Flow_Opinion。
5. **COS 相关**：文件面板的“新建/修改/删除”为 DevExpress 工具栏，走服务/端点直测；上传真实文件到 `QQCPA/_test/` 或测试项目目录，校验 COS 对象与本地副本后删除。

### 3.4 现有自动化资产复用

| 模块 | 现有测试类（可直接复用/扩展） |
|---|---|
| 客户 | `QQCPA.UITests/CustomerCrudTests`、`CustomerCreateServiceTests`、`CustomerListQueryTests`；`QQCPA.Server.Tests/.../UC002_CustomerList`、`UC003_CustomerEdit`、`UC004_CustomerDelete` |
| 渠道 | `SalesChannelCrudTests`；`UC005_Channel/ChannelServiceTests` |
| 项目 | `ProjectCrudTests`、`ProjectManagementNavTests`、`ProjectWindowFlowRefreshTests`、`FlowCandidateServiceTests`；`UC006_ProjectList`、`UC007_ProjectEdit`、`UC008_ProjectDelete`、`UC012_ProjectDetail/FlowActionService` 相关、`Shared/FlowEngineTests` |
| 项目报告 | `ProjectReportCrudUiTests`、`ProjectReportListQueryTests`、`ProjectReportWindowTests`、`ReportFlowServiceTests`、`ReportFlowWindowStartTests`、`ReportFlowSummaryTests`、`ReportHistoryWindowTests`；`UC009`–`UC011`、`UC010_ReportEdit/ReportFlowServiceTests` |
| 收款/付款 | `FinanceCrudTests`、`FinanceNumberAndPeriodTests`、`RealPayable*Tests`、`HasReceived*` 相关；`UC015_Collection`、`UC016_Payable` |
| 发票/冲销 | `FinanceCrudTests`、`InvoiceWindowTests`、`InvoiceListQueryServiceTests`、`InvoiceReversalServiceTests`、`InvoiceReversalWindowTests`；`UC017_Invoice`、`UC018_InvoiceReversal` |
| COS | `CosDownloadRangeTests`、`CosExistsTests`、`CosListMkdirDeleteTests`、`CosStorageIntegrationTests`、`ChatUploadCompleteCosTests`、`CosTestConfig` |
| Server UI 走查 | `docs/QQCPA.Server-验收清单.md`、`docs/QQCPA.Server-测试用例-流程与财务.md`（前一轮 Playwright MCP 证据） |

### 3.5 本轮需新增的自动化资产

- Server（Playwright MCP）：`docs/test_cases/TC-002-全模块CRUD与流程.md` 执行记录 + `docs/screenshots/2026-12-15/`；如需固化 C# Playwright 旅程，新增 `QQCPA.Server.Tests/Playwright/`（参考计划 Task 21）。
- WPF（FlaUI/后端直测）新增或扩展类：
  - `CustomerFullFlowTests`、`ChannelFullFlowTests`（扩展现有 CRUD 类）
  - `ProjectFlowAllNodesTests`（或扩展 `FlowEngineTests` + WPF `FlowWindow` 直测）
  - `ReportFlowAllNodesTests`（主流程 3195 + 修改流程 15）
  - `InvoiceFlowAllNodesTests`、`InvoiceReversalFlowAllNodesTests`
  - `CosStorageRegressionTests`（或在现有 COS 测试类增加开关/健康检查断言）

---

## 4. 测试用例

> 表格约定：优先级 P0（阻塞/数据正确性）> P1（核心功能）> P2（体验/边界）。  
> 标注 `MCP` 的走 Playwright MCP；标注 `FlaUI` 的走 WPF 导航/渲染；标注 `后端` 的走 xUnit 服务/`FlowWindow` 直测；标注 `DB` 的需 `sqlcmd` 复核。

### 4.1 通用：环境、登录、导航、COS 开关

| 用例ID | 优先级 | 手段 | 步骤 | 预期 |
|---|---|---|---|---|
| TC-ENV-01 | P0 | MCP + HTTP | 访问 `http://127.0.0.1:5000/healthz` | `{"status":"ok","storage":"Cos"}`；无 `storage.json` 也默认 Cos |
| TC-ENV-02 | P0 | MCP | 打开 `/dev-login?user=liujw` | 302 到首页；首页显示「刘建伟」；侧边导航按权限显示客户/渠道/项目/报告/财务入口 |
| TC-ENV-03 | P0 | FlaUI | 启动 QQCPA，输入 `liujw/961217` 登录 | 登录窗关闭，主窗口出现，状态栏显示当前用户 |
| TC-ENV-04 | P1 | MCP | 未登录直接访问 `/customers`、`/projects` | 重定向 `/login`（或提示无权限），不泄露数据 |
| TC-ENV-05 | P1 | MCP | 800×/1280× 与 390×844 打开列表页/详情页 | 桌面与手机布局无横向溢出、按钮可点、关键字段可读 |
| TC-COS-01 | P0 | 后端/接口 | 调 `/api/knowledge/upload/*` 或项目文件端点上传统计字节的文件；再查 COS `QQCPA/_test/...` 或测试项目键 | 上传成功；COS 对象存在且字节一致；本地副本存在（Cos 双写） |
| TC-COS-02 | P0 | 后端/HTTP | 对上述文件下载全量与 `Range: bytes=a-b`；查 `exists`/`folder`/`mkdir`/`delete` | 200 全量/206 精确字节/416 越界；exists 命中；空目录标记 `key/` 可见；delete 后 COS 与本地副本均消失 |
| TC-COS-03 | P0 | MCP + DB | 新建含附件/聊天文件的测试业务并上传，再从另一页面下载 | 页面可下载且内容一致；COS 对象键位于 `QQCPA/...` 预期域（Chat/ProjectFiles/Knowledge） |
| TC-COS-04 | P1 | 后端 | 校验 `StorageSettings` 默认值/非法值 | 缺文件默认 Cos；非法 `Mode` 启动失败并提示允许值（现有 `StorageSettingsTests`） |
| TC-COS-05 | P1 | 后端 | 测试后清理 `QQCPA/_test/` 前缀与新增 DB 记录 | 测试对象删除计数 0；无残留 |

### 4.2 客户管理 → 客户信息

#### 4.2.1 QQCPA.Server（Playwright MCP）

| 用例ID | 优先级 | 前置/数据 | 步骤 | 预期（含 DB 复核） |
|---|---|---|---|---|
| SRV-CUST-01 | P0 | 无 | 打开 `/customers`；观察首屏；输入不存在关键字查询；翻页/恢复 | 默认分页 20 行、总数正常；关键字仅匹配名称；分页/清空恢复；无脚本错误 |
| SRV-CUST-02 | P1 | 无 | 点「筛选」展开：客户类型、销售渠道下拉分别选择并查询 | 结果均满足所选条件；清空后恢复 |
| SRV-CUST-03 | P0 | 新建 `ZZTEST-CUST-*` | 点「新建客户」→ 填名称、类型/分类、渠道、机构类型、行业、地址、邮编、说明→点「添加联系人」填联系人姓名/手机/部门/职务/邮箱→保存 | 跳转/回到列表或详情可查；DB `Cust_BaseInfo` 新行 `Status=44`，`Cust_ConnectionPerson` 有对应联系人行；列表可搜到 |
| SRV-CUST-04 | P1 | 无 | 新建表单留空名称保存；输入超过 100 字符名称；输入已存在名称；联系人姓名超 20 字符 | 不保存；页面显示明确校验文案（如「客户名称不能为空/过长/已存在」），DB 无新增 |
| SRV-CUST-05 | P0 | 测试客户 | 编辑名称/地址/行业/说明；新增一个联系人、修改一个联系人、移除一个联系人→保存 | 页面显示更新；DB 客户字段更新；联系人新增/修改/物理删除同步正确 |
| SRV-CUST-06 | P0 | 新建未被引用测试客户 | 编辑页点「删除客户」→确认删除 | 跳回列表；客户及联系人记录删除；列表不再出现 |
| SRV-CUST-07 | P0 | 有项目/合同引用的客户 | 打开该客户编辑页→点删除→确认 | 拒绝删除并提示「该客户已被项目或合同引用，不能删除。」；DB 行仍在 |
| SRV-CUST-08 | P1 | 只读/无权限会话（服务层/临时用户） | 直接访问 `/customers/new` 或提交保存/删除 | 服务端拒绝（无权限提示/隐藏入口）；DB 不变 |
| SRV-CUST-09 | P1 | 不存在的客户 ID | 访问 `/customers/99999999` | 显示「客户不存在，可能已被删除。」或错误态，不 500 |

#### 4.2.2 QQCPA（WPF / FlaUI + 后端直测）

| 用例ID | 优先级 | 手段 | 步骤 | 预期 |
|---|---|---|---|---|
| WPF-CUST-01 | P0 | FlaUI | 选 `Module_002` → `BtnCustomer` 打开「客户组织」 | 弹窗出现，DataGrid/Table 渲染，列含客户名称/类型/渠道等；截图留存 |
| WPF-CUST-02 | P0 | 后端 | 走 CustomerWindow/CustomerCreateService 同一链路：新增含联系人→查询→改字段/联系人→删除 | 新增生成 CustID；`Status=44`；联系人同事务；修改同步；删除后客户/联系人无残留 |
| WPF-CUST-03 | P1 | 后端 | 同名、空名、空联系人、联系人超长校验 | 拒绝并给出与页面一致提示；DB 不落半截数据（事务回滚） |
| WPF-CUST-04 | P1 | 后端 | 删除被项目/合同引用的客户 | 被存储过程/校验拒绝，原行保留 |
| WPF-CUST-05 | P1 | 后端 | 权限闸门 `Session.CanCreate/CanModify/CanDelete` 及无权限 session | liujw 有权限；受限会话拒绝；对应 `CustomerCrudTests` 扩展 |
| WPF-CUST-06 | P2 | 端点/COS | CustomerWindow 附件面板上传/下载/删除（COS） | 上传后 COS `QQCPA/Customer/Cust{id}/...` 与本地副本存在；下载字节一致；删除两边消失 |

### 4.3 客户管理 → 销售渠道

#### 4.3.1 QQCPA.Server（Playwright MCP）

| 用例ID | 优先级 | 前置/数据 | 步骤 | 预期 |
|---|---|---|---|---|
| SRV-CHAN-01 | P0 | 无 | 打开 `/channels`；关键字搜索；展开筛选：业务人员/组织形式/来源 | 列表分页正常；关键字按名称过滤；筛选结果均满足；清空恢复 |
| SRV-CHAN-02 | P0 | 新建 `ZZTEST-CHAN-*` | 点「新建渠道」→填名称、状态、组织形式、来源、发现时间、说明→保存 | 保存成功并可查到；DB `Cust_Channel` 新行字段正确 |
| SRV-CHAN-03 | P1 | 无 | 空名称/超 50 字符/重名保存 | 拒绝并提示；DB 无新增 |
| SRV-CHAN-04 | P0 | 测试渠道 | 编辑名称/业务人员/状态/组织形式/来源/日期/说明→保存 | 更新生效；列表与 DB 一致 |
| SRV-CHAN-05 | P0 | 未被引用测试渠道 | 删除渠道→确认 | 删除成功；DB 无该行 |
| SRV-CHAN-06 | P0 | 被客户/项目/合同引用的渠道 | 删除渠道→确认 | 拒绝并提示「该渠道已被客户、项目或合同引用，不能删除。」；DB 行保留 |
| SRV-CHAN-07 | P1 | 无权限会话（服务层/临时用户） | 访问列表/新建/保存/删除 | 服务端权限拒绝；受限会话看不到入口 |

#### 4.3.2 QQCPA（WPF）

| 用例ID | 优先级 | 手段 | 步骤 | 预期 |
|---|---|---|---|---|
| WPF-CHAN-01 | P0 | FlaUI | `Module_002` → `BtnChannel` 打开「销售渠道」 | 弹窗渲染数据网格；截图留存 |
| WPF-CHAN-02 | P0 | 后端 | 新增渠道→查→改→删（SalesChannelCrudTests 链路） | 各步成功；DB 字段正确；删除无残留 |
| WPF-CHAN-03 | P1 | 后端 | 重名、删除被引用、无权限 | 分别拒绝；DB 不变 |
| WPF-CHAN-04 | P2 | 后端 | 列表筛选/搜索（按名称/组织/来源/业务人员） | 结果匹配；清空恢复 |

### 4.4 项目管理 → 项目信息

#### 4.4.1 QQCPA.Server（Playwright MCP）

| 用例ID | 优先级 | 前置/数据 | 步骤 | 预期 |
|---|---|---|---|---|
| SRV-PROJ-01 | P0 | 无 | 打开 `/projects`；关键字搜索；展开筛选：机构/年度/服务类型→子服务类型/状态/项目经理/业务人员/开始日期起止；分页 | 条件均生效（子服务类型随服务类型联动）；分页正常；列表展示编号/名称/客户/状态/当前流程等 |
| SRV-PROJ-02 | P0 | 使用测试客户 + 服务类型 5（或可用服务类型） | 点「新建项目」→选择客户、服务对象、年度、服务类型/子服务类型、文号、机构、部门、业务人员、项目经理、助理、工作方式等→保存 | 项目保存成功，自动名称/合同同步创建；DB `Proj_BaseInfo.Status=90`、`CreateUserID=当前用户`、`ProjectNumber` 为空；列表可搜到 |
| SRV-PROJ-03 | P1 | 无 | 必填项缺失（客户/年度等）、重名项目、业务角色选非本人客户（服务层/临时用户） | 保存被拒并显示校验提示；DB 无半截行 |
| SRV-PROJ-04 | P0 | 测试项目（未启动） | 编辑主档：名称/年度/服务类型/机构/部门/项目经理/助理/工作方式等→保存；再对已启动项目用普通用户编辑主档 | 未启动可改并落库；已启动非项目变更角色主档只读、客户/服务对象可改（服务层覆盖） |
| SRV-PROJ-05 | P1 | 测试项目（未启动） | 删除项目→确认；再尝试删除已启动项目/有关联数据项目 | 未启动无关联可删且自动合同清理；已启动提示「仅未启动项目可删除。」；有关联提示「项目存在关联数据，不能删除。」 |
| SRV-PROJ-06 | P0 | 测试项目 | 打开 `/projects/{id}` 详情：查看页头/基本信息/群聊/应收/应付/已收/已付/发票/报告信息页签；返回 `/projects` 再点「流程」弹层 | 页头字段与 DB 一致；页签按权限/业务显示；未启动显示「项目尚未启动流程。」；列表流程弹层显示当前流程时间线或空态 |
| SRV-PROJ-07 | P0 | 测试项目（状态 90、无流程） | 详情页点「启动」→弹窗查看候选流程与起始节点→选择「财务报表审计流程」（FlowID=1，服务类型 5 匹配）→填意见→确认启动 | 生成/复用 TransationGuid；`Flow_DealTransation` 当前行 `FlowID=1, NodeID=1262（项目开始）, IsCurrentDeal=1`；页面显示当前节点与待处理人；重复启动被拒 |
| SRV-PROJ-08 | P0 | 已启动测试项目 | 按第 5.1 节节点路径依次「流转」：项目开始→项目分配→项目提交→项目审核→客户确认→项目终审→出具报告→报告完成→项目结束；每步填意见确认 | 每步新 `Flow_DealTransation` 当前行、旧行办结；`Proj_BaseInfo.Status` 按节点 Status 变化 90→92→92→93→93→93→94→94→95；项目分配后 `ProjectNumber/ContractNumber` 生成；时间线/历史正确；流程结束无可选下一节点 |
| SRV-PROJ-09 | P1 | 已启动测试项目 | 分支一：项目分配→二次分配→项目提交；分支二：项目审核→项目终止；测试终止流程 | 二次分配回项目提交状态仍 92；项目终止 status=96 且流程结束；分支结果与时间线一致 |
| SRV-PROJ-10 | P1 | 已启动测试项目 | 从非首节点点「流转」→「退回上一步」；在起始节点尝试退回 | 退回生成新当前行指向前驱节点，状态回退到前驱节点 Status；起始节点提示「当前已是流程第一步，无法退回。」 |
| SRV-PROJ-11 | P1 | 已启动测试项目 | 用非待处理人账号执行流转/退回（服务层/临时用户）；对已结束流程再流转 | 非待处理人拒绝「当前用户不是该流程的待处理人。」；已结束无当前行，拒绝流转 |
| SRV-PROJ-12 | P1 | 详情页财务/报告页签 | 在项目详情新增/删除应收、应付（按权限）；查看已收/已付/发票/报告只读行 | 新增后列表/DB 正确；只读页无新增按钮；删除有已收记录时拒绝 |

#### 4.4.2 QQCPA（WPF）

| 用例ID | 优先级 | 手段 | 步骤 | 预期 |
|---|---|---|---|---|
| WPF-PROJ-01 | P0 | FlaUI | `Module_003` → `BtnProjectList` 打开项目列表 | 列表窗口打开、网格渲染、工具栏新增/修改/删除按钮存在；截图 |
| WPF-PROJ-02 | P0 | 后端 | ProjectCrudTests 链路：新增项目（含自动合同/名称）→搜索→改字段→删除 | 状态 90、合同同步、查询命中、删除成功且无残留 |
| WPF-PROJ-03 | P1 | 后端 | 重名/业务角色越权/已启动锁定/删除已启动或有关联 | 各项被拒或按规则只读；DB 不变 |
| WPF-PROJ-04 | P0 | 后端/FlowWindow | 直接走 `FlowWindow`（模块 003002001）启动 FlowID=1，再按 5.1 节点路径逐节点 `ExecuteGoto`；测试退回、结束、内部编号生成 | `Status`/当前行/时间线/编号生成与 Server 用例一致；同库两端交替推进一致 |
| WPF-PROJ-05 | P1 | FlaUI/后端 | ProjectWindow 页签渲染（基本信息/财务/报告/群聊）；报告页签打开报告列表 | 页签内容加载不报错；空态/有数据态正确 |
| WPF-PROJ-06 | P2 | 后端/COS | 项目文件面板上传/列出/下载/删除 | 文件落 `QQCPA/ProjectFiles/{id}/...` 与本地副本；下载一致；删除后消失 |

### 4.5 项目管理 → 项目报告

#### 4.5.1 QQCPA.Server（Playwright MCP）

| 用例ID | 优先级 | 前置/数据 | 步骤 | 预期 |
|---|---|---|---|---|
| SRV-RPT-01 | P0 | 无 | 打开 `/reports`；按关键字（报告名/项目名/子编号/防伪编号/项目编号）搜索；翻页 | 结果匹配；状态列按计算口径显示；分页正常 |
| SRV-RPT-02 | P0 | 一个可建报告的项目 | 点「新建报告」→搜索并选择项目→填服务公司/防伪/子服务类型/份数/类型/领取人/领取方式/日期等→保存 | 自动生成 `ReportName/ReportNumber`（项目名+子服务类名+四位序号），状态 90、GUID 生成；DB 行正确；再次新建同前缀序号递增 |
| SRV-RPT-03 | P1 | 项目状态 95 / 非法份数 | 在已结束项目上新建报告；ReportNum 填负数/越界；必填缺失 | 保存被拒并提示；不产生 DB 行 |
| SRV-RPT-04 | P0 | 未启动/进行中测试报告 | 编辑字段保存（未启动）；进行中/审核中由当前处理人或项目变更角色编辑；已完成（94/95/96）只允许改领取人/领取方式/防伪编号 | 允许分支保存成功；不允许分支字段只读/保存被拒；DB 与页面一致 |
| SRV-RPT-05 | P0 | 测试报告 | 删除无签字/修改记录报告→确认；再对已有签字/修改记录报告删除 | 前者成功；后者提示「报告已有签字或修改记录，不能删除。」 |
| SRV-RPT-06 | P0 | 测试报告（状态 90、有 GUID） | 报告编辑页点「启动流程」→选择「项目报告流程」（FlowID=3195）→起始节点「报告发起」→确认启动 | `Flow_DealTransation` 当前行 FlowID=3195、NodeID=5761、IsCurrentDeal=1；报告状态 92；页面显示当前节点/待处理人；重复启动被拒 |
| SRV-RPT-07 | P0 | 已启动测试报告 | 按 5.2 节路径流转：报告发起→报告审核→报告出具→报告完成→结束；每步确认 | 状态 92→93→94→94；当前行/历史/时间线更新；最后一步无下一节点确认后流程结束 |
| SRV-RPT-08 | P1 | 已启动测试报告 | 退回上一步（非首节点）；非待处理人流转；启动非报告流程（服务层） | 退回生成前驱当前行并回退状态；非待处理人拒绝；非报告流程拒绝 |
| SRV-RPT-09 | P1 | 项目详情报告页签 | 从 `/projects/{id}` 报告信息页签进入报告列表/编辑 | 报告行显示编号/修改次数/状态；跳转正确 |

#### 4.5.2 QQCPA（WPF）

| 用例ID | 优先级 | 手段 | 步骤 | 预期 |
|---|---|---|---|---|
| WPF-RPT-01 | P0 | FlaUI | ProjectWindow 报告页签 / ProjectReportListPage 打开 | 报告列表窗口打开、网格渲染；状态/修改次数列正确 |
| WPF-RPT-02 | P0 | 后端 | 项目报告新增（选项目自动填充/生成报告名编号）→查询→修改→删除（无签字） | 名称/编号自动；修改生效；删除成功无残留 |
| WPF-RPT-03 | P1 | 后端 | 报告状态门禁：项目 95 拒绝 CRUD；进行中/审核中非处理人拒绝；已完成仅领取信息可改；有签字/修改记录拒绝删除 | 各分支符合规则；DB 不变或仅白名单字段变化 |
| WPF-RPT-04 | P0 | 后端/FlowWindow | `ReportFlowWindowStartTests` 模式：启动 3195（起始 5761），逐节点流转至 5764 结束；再测退回/非处理人 | 状态与时间线与 Server 一致；FlowWindow 模块号 003007/3195 被钉住 |
| WPF-RPT-05 | P0 | 后端/FlowWindow | 报告修改记录（Proj_SignReport）走修改流程 15：156 报告修改→157 修改审核→158 出具报告→159 修改报告完成→结束 | 修改记录状态按节点 Status（92→93→94→94）；历史窗口显示进度与历史 |
| WPF-RPT-06 | P2 | 后端/COS | 报告文件夹/修改文件夹通知与文件面板 | 文件夹名 `报告信息 # {ReportID}` / `报告修改 # {SignReportID}`；文件上传落 COS 并可按项目下载 |

### 4.6 财务管理 → 收款管理

#### 4.6.1 QQCPA.Server（Playwright MCP）

| 用例ID | 优先级 | 前置/数据 | 步骤 | 预期 |
|---|---|---|---|---|
| SRV-COL-01 | P0 | 无 | 打开 `/finance/collections`；关键字「实收内容」查询；展开筛选：流水号/项目关键字/机构/账户/收款日期起止；翻页 | 列表分页显示；各筛选项生效；清空恢复 |
| SRV-COL-02 | P0 | 参照项目 53009/53006 | 点「+ 新增实收」→填实收内容 `ZZTEST-COL-*`、金额 100、日期、机构、账户、流水号、备注；点「+ 添加明细」：项目 53009 金额 60、项目 53006 金额 40→逐条确定→保存 | 保存成功；主单金额 100、明细两条、合计=100；明细生成 SK 编号；`BalanceAmount=Amount`；列表可查；DB 行/关联/项目/日期正确 |
| SRV-COL-03 | P1 | 无 | 主单 100 仅拆 90 保存；明细金额超项目应收余额（如 53009 填 12,001）；财务服务项目（如 48940）明细不填起止；金额空/负数/非数字 | 分别拒绝并显示合计不符/超应收余额/必须填财务服务期间/格式错误提示；DB 无半截主单 |
| SRV-COL-04 | P0 | 测试实收主单 | 编辑主单与明细：改金额/项目/备注，删除一条明细、新增一条明细→保存 | 保存成功；已有明细编号不变，新增明细获得新 SK 编号；`BalanceAmount` 同步；DB 明细集合正确 |
| SRV-COL-05 | P0 | 测试实收主单 | 点「删除实收」→确认 | 主单与全部明细删除；列表不可见；DB 计数 0 |
| SRV-COL-06 | P1 | 无权限会话（服务/临时用户） | 访问 `/finance/collections`、`/new`、保存/删除 | 无权限提示/入口隐藏，服务端拒绝；DB 不变 |
| SRV-COL-07 | P1 | 测试实收主单 | 查看引用项目详情「已收信息」页签 | 新增实收及明细同步出现在已收台账（只读），金额/日期一致 |

#### 4.6.2 QQCPA（WPF）

| 用例ID | 优先级 | 手段 | 步骤 | 预期 |
|---|---|---|---|---|
| WPF-COL-01 | P0 | FlaUI | `Module_004` →「收款管理」打开「实收管理」；再打开「已收记录」 | 窗口打开、网格渲染；截图 |
| WPF-COL-02 | P0 | 后端 | 实收管理：新增主单+两条明细→查→改（保留编号）→删除（含明细） | 金额/编号/`BalanceAmount`/明细与 DB 一致；删除级联 |
| WPF-COL-03 | P1 | 后端 | 合计不符、超项目应收、财务服务期间缺失、权限受限 | 各校验拒绝，无残留；受限会话拒绝 |
| WPF-COL-04 | P0 | 后端 | 已收记录（Fina_HasReceived）：新增（含拆分明细）→编辑→删除；`FinanceNumberAndPeriodTests` 链路 | 新记录生成编号；期间校验生效；编辑保留编号；删除级联/清理正确 |
| WPF-COL-05 | P1 | 后端/DB | 跨端：在 Server 新建实收后在 WPF 列表/项目财务页签刷新 | 可见且字段一致（共用 DB） |

### 4.7 财务管理 → 付款管理

#### 4.7.1 QQCPA.Server（Playwright MCP）

| 用例ID | 优先级 | 前置/数据 | 步骤 | 预期 |
|---|---|---|---|---|
| SRV-PAY-01 | P0 | 无 | 打开 `/finance/payables`；关键字「实付内容」查询；筛选：流水号/项目关键字/机构/账户/付款日期起止；翻页 | 列表分页/筛选正常；清空恢复 |
| SRV-PAY-02 | P0 | 参照项目 48876/47851 | 点「+ 新增实付」→填款项 `ZZTEST-PAY-*`、金额 150、付款方式、收款对象、机构、账户、流水号、日期、备注；添加明细：48876 金额 100、47851 金额 50→确定→保存 | 保存成功；明细生成 FK 编号；`BalanceAmount=Amount`；DB/列表一致 |
| SRV-PAY-03 | P1 | 无 | 主单 150 仅拆 100；明细超项目应付余额（如 48876 填 25,001）；空/负金额/非数字 | 分别拒绝并提示合计不符/超应付余额/格式错误；无半截数据 |
| SRV-PAY-04 | P0 | 测试实付主单 | 编辑明细/金额、删除一条、新增一条→保存；再删除主单→确认 | 已有编号保留、新增有新编号；删除主单级联删除明细；DB 计数 0 |
| SRV-PAY-05 | P1 | 无权限会话 | 访问页面/保存/删除 | 服务端拒绝，入口隐藏；DB 不变 |

#### 4.7.2 QQCPA（WPF）

| 用例ID | 优先级 | 手段 | 步骤 | 预期 |
|---|---|---|---|---|
| WPF-PAY-01 | P0 | FlaUI | `Module_004` →「付款管理」打开「实付管理」；再打开「已付记录」 | 窗口打开、网格渲染；截图 |
| WPF-PAY-02 | P0 | 后端 | 实付管理 CRUD（主单+拆分+编号+删除级联）；参考 `FinanceCrudTests`/`RealPayableWindowTests` | 字段/编号/级联正确 |
| WPF-PAY-03 | P1 | 后端 | 已付记录（Fina_HasPayable）新增/编辑/删除与权限 | 规则与实付一致；权限拒绝生效 |
| WPF-PAY-04 | P1 | 后端/DB | 跨端：Server 新建实付后 WPF 列表/项目财务页签可见 | 数据一致 |

### 4.8 财务管理 → 发票管理

#### 4.8.1 QQCPA.Server（Playwright MCP）

| 用例ID | 优先级 | 前置/数据 | 步骤 | 预期 |
|---|---|---|---|---|
| SRV-INV-01 | P0 | 无 | 打开 `/finance/invoices`；关键字（发票项目/发票号/代码）查询；筛选：合同/收款机构/付款单位/状态/申请人员/开票日期起止；分页 | 结果匹配；状态名按字典显示（发票申请/发票审核/开具完成/已冲销/发票作废）；分页正常 |
| SRV-INV-02 | P0 | 有应收项目 53009 | 点「+ 新增发票」→选择项目（合同自动带出）→填发票项目 `ZZTEST-INV-*`、金额 100、机构、客户、开票人员、类型、发票号/代码、日期、备注、专用发票字段→保存 | 保存成功；`Fina_Invoice.Status=249`、GUID 已生成、合同=项目合同（如 51717）；列表可查；DB 字段一致 |
| SRV-INV-03 | P1 | 无 | 金额超项目应收（53009 填 12,001）；无应收项目 53004；空发票项目；金额非数字 | 分别提示不能超过应收/该项目无应收金额/必填/格式错误；不落库 |
| SRV-INV-04 | P0 | 测试发票 | 249 可编辑保存；启动流程到 250 仍可编辑；流转到 251/263/276 后打开编辑页 | 249/250 保存成功；251/263/276 页面显示只读、fieldset disabled、保存按钮 disabled；红字发票不可修改 |
| SRV-INV-05 | P0 | 测试发票 | 删除无冲销草稿发票（249/250）→确认；对已有冲销记录的发票删除；对红字发票删除（服务层/构造） | 草稿可删且清理流程历史；有冲销提示「该发票已有冲销记录，不能删除。」；红字提示「红字发票为系统留痕，不能删除。」 |
| SRV-INV-06 | P0 | 测试发票（249、GUID） | 点「启动流程」→候选仅「发票流程」（FlowID=14）→起始「发票新建」→确认启动 | 当前行 FlowID=14、NodeID=1268、状态 249；页面显示当前节点/待处理人；重复启动被拒 |
| SRV-INV-07 | P0 | 已启动测试发票 | 按 5.3 路径流转：发票新建→发票开具→开票完成→开票结束→结束 | 状态 249→250→251→251；当前行/历史/时间线正确；结束时无当前待办 |
| SRV-INV-08 | P1 | 已启动测试发票 | 分支：发票开具→修改信息→发票开具；发票开具/开票完成→发票作废；退回上一步；非处理人流转 | 修改信息回 250 再到 250；作废状态 263 且流程结束；退回恢复前驱节点状态；非处理人拒绝 |
| SRV-INV-09 | P1 | 已完成发票 | 打开 251 发票编辑页 | 显示「发票已完成/作废/已冲销或为红字发票，以下内容只读。」，不可保存 |

#### 4.8.2 QQCPA（WPF）

| 用例ID | 优先级 | 手段 | 步骤 | 预期 |
|---|---|---|---|---|
| WPF-INV-01 | P0 | FlaUI | `Module_004` →「发票管理」打开发票列表 | 窗口/网格渲染；截图 |
| WPF-INV-02 | P0 | 后端 | 发票 CRUD：新增（项目自动带出合同、校验应收）→查→改→删；`InvoiceWindowTests` 扩展 | 金额超应收拦截；状态/字段正确；删除无残留 |
| WPF-INV-03 | P0 | 后端/FlowWindow | 走 FlowWindow（模块 004003001）启动 14、逐节点流转（含 1269/1270 分支）、退回、结束 | 状态与时间线与 Server 一致；非处理人拒绝；`ShouldGenerateNumberForNode` 相关规则正确 |
| WPF-INV-04 | P1 | 后端 | 251 只读；有冲销删除拦截；红字发票只读/删除拦截 | 规则与服务端一致 |

### 4.9 财务管理 → 发票冲销

#### 4.9.1 QQCPA.Server（Playwright MCP）

| 用例ID | 优先级 | 前置/数据 | 步骤 | 预期 |
|---|---|---|---|---|
| SRV-REV-01 | P0 | 无 | 打开 `/finance/invoice-reversals`；关键字（事由/原因/红字发票号）查询；筛选：合同/状态/申请人/申请日期起止；翻页 | 列表分页正常；筛选均生效；显示原发票标题/红字发票号等 |
| SRV-REV-02 | P0 | 自建 251 发票（金额 100，项目 53009） | 点「+ 新增冲销」→选择项目后选可冲销发票（251）→冲销金额默认/输入 100、填冲销事由 `ZZTEST-REV-*`、原因、红字发票号/日期→保存 | 保存成功；`Fina_InvoiceReversal.Status=249`、GUID 生成；列表可查；DB 字段一致 |
| SRV-REV-03 | P1 | 249/250 发票；已有在途冲销的 251 发票 | 选择不可冲销发票；重复对同一发票发起冲销；空事由/原因/金额≤0 | 发票下拉仅列 251 且无在途冲销；提交被拒并提示「只有已开具完成的发票可以冲销」「该发票已有冲销流程在途，不能重复冲销」等；不落库 |
| SRV-REV-04 | P0 | 测试 249 冲销 | 编辑金额/事由/原因/红字号→保存；启动流程到 250 再编辑；完成 251 后打开编辑页 | 249/250 保存成功；251 显示「冲销已完成，以下内容只读。」，保存禁用 |
| SRV-REV-05 | P0 | 测试 249/250 冲销；测试 251 冲销 | 删除草稿冲销（249/250）；删除已完成冲销（251） | 草稿删除成功并清理流程历史；已完成提示「已完成的冲销不能删除。」 |
| SRV-REV-06 | P0 | 测试 249 冲销 | 启动流程→确认候选仅「发票冲销流程」（FlowID=3266）→起始「发起冲销申请」；逐节点流转：发起冲销申请→财务审核→总经理审批→确认结束 | 启动后当前行 FlowID=3266、NodeID=5840；逐节点当前行 5841/5842；节点 Status 为 NULL，冲销状态流程中保持 249；结束时冲销状态强制 251，原发票 276，生成负数红字发票（金额=-100、标题【冲销】前缀、状态 251、字段复制、无 GUID） |
| SRV-REV-07 | P1 | 已完成冲销 | 再次触发完成动作（服务层幂等）；退回上一步；非处理人流转；原发票缺失场景（服务层） | 幂等不重复生成红字发票；退回生成前驱当前行；非处理人拒绝；原票缺失时完成失败并回滚冲销状态/流程 |

#### 4.9.2 QQCPA（WPF）

| 用例ID | 优先级 | 手段 | 步骤 | 预期 |
|---|---|---|---|---|
| WPF-REV-01 | P0 | FlaUI | `Module_004` → 发票冲销列表页打开 | 窗口/网格渲染；截图 |
| WPF-REV-02 | P0 | 后端 | 冲销 CRUD（InvoiceReversalWindowTests/InvoiceReversalServiceTests 扩展）：新建（入口校验/金额默认）→编辑→删除（草稿/已完成） | 规则与 Server 一致；草稿可改删；已完成只读不可删 |
| WPF-REV-03 | P0 | 后端/FlowWindow | FlowWindow 启动 3266 并按 5840→5841→5842→结束推进；调 `CompleteReversal` 验证原票/红字发票/幂等 | 与 Server 端结果一致；重复调用不重复生成红字发票 |

### 4.10 跨端一致性、权限与健壮性

| 用例ID | 优先级 | 手段 | 步骤 | 预期 |
|---|---|---|---|---|
| X-01 | P0 | MCP + FlaUI/DB | Server 新建 `ZZTEST-CUST-*`，WPF 客户列表搜索；WPF 改字段，Server 刷新 | 两端看到同一行且字段一致；无缓存陈旧 |
| X-02 | P0 | MCP + WPF 后端 | WPF 新建项目，Server 详情页启动流程并推进 2 个节点；WPF 刷新项目窗口/流程进度；再在 WPF 继续推进一个节点，Server 刷新 | 流程当前节点、状态、时间线两端一致；按钮可见性按当前处理人刷新 |
| X-03 | P0 | MCP + WPF 后端 | Server 新建报告并启动 3195；WPF ProjectReportWindow 查看/流转；反向 | 状态、待处理人、历史一致 |
| X-04 | P0 | MCP + WPF 后端 | Server 新建发票并走完流程 14；WPF InvoiceWindow 查看只读；WPF 新建冲销，Server 走完冲销流程 | 发票状态 251 两端一致；冲销完成后原票 276/红票可见 |
| X-05 | P1 | MCP + WPF 后端 | Server 新建实收/实付拆分；WPF 项目财务页签/汇总查看 | 金额、明细、编号两端一致 |
| X-06 | P1 | 服务层/bUnit | 权限矩阵：无 look/create/modify/delete 位访问各模块的页面/服务 | 服务端强制拒绝；列表/按钮按权限隐藏 |
| X-07 | P2 | MCP | 重复点击保存/刷新、浏览器后退、断开重连后再操作 | 不产生重复数据；错误提示友好；重新加载状态正确 |
| X-08 | P2 | 服务层 | `FlowEngineTests` 已有负向：非创建人启动、非处理人流转、非法下一节点、候选流程按模块/服务类型收窄 | 全部通过，作为本轮回归门 |

---

## 5. 流程专项矩阵（逐节点）

> 状态值为 `Flow_Node.Status`；`isCreateNumber=1` 的节点进入时触发项目/合同编号生成。每个节点用例都要：填处理意见→选下一节点→确认流转→DB 查 `Flow_DealTransation`（旧行 `IsCurrentDeal=0`、新行 `IsCurrentDeal=1` 且 `PreviousTransationId` 指旧行、`ToDoUser` 为节点 Users∪Roles 解析）→业务表 Status 与时间线断言。

### 5.1 项目流程（FlowID=1「财务报表审计流程」，模块 003002001）

| 序号 | 当前节点(NodeID/Status) | 可选下一节点 | 预期状态/副作用 | 用例 |
|---|---|---|---|---|
| 1 | 项目开始 1262 / 90（起始） | 项目分配 58 | 启动生成 GUID + 当前行；状态 90（起始节点 Status）；重复启动拒绝 | SRV-PROJ-07 |
| 2 | 项目分配 58 / 92（isCreateNumber=1） | 项目提交 80；二次分配 2302 | 进入时生成 ProjectNumber/ContractNumber；合同状态同步；状态 92 | SRV-PROJ-08/09 |
| 2a | 二次分配 2302 / 92 | 项目提交 80 | 状态保持 92；下一节点回主路径 | SRV-PROJ-09 |
| 3 | 项目提交 80 / 92 | 项目审核 92；项目终止 139 | 状态按选择：审核 93 / 终止 96（终止后流程结束） | SRV-PROJ-08/09 |
| 4 | 项目审核 92 / 93 | 客户确认 1264；项目终止 139 | 93；终止结束 | SRV-PROJ-08/09 |
| 5 | 客户确认 1264 / 93 | 项目终审 104 | 93 | SRV-PROJ-08 |
| 6 | 项目终审 104 / 93 | 出具报告 116；项目终止 139 | 出具报告→94；终止→96 结束 | SRV-PROJ-08/09 |
| 7 | 出具报告 116 / 94 | 报告完成 122；上传工商 1271 | 94；上传工商→报告完成 94 | SRV-PROJ-08 |
| 8 | 报告完成 122 / 94（注意节点名尾部空格） | 项目结束 127 | 94→项目结束 95，无下一节点，确认流转后流程结束（无当前待办） | SRV-PROJ-08 |
| 9 | 项目结束 127 / 95 | 无（终态） | 流程结束；时间线全部完成；再次流转提示无当前记录 | SRV-PROJ-11 |
| B1 | 退回上一步 | 非首节点任意节点 | `BackAsync`/FlowWindow 退回生成新当前行指向前驱，状态回退为前驱节点 Status | SRV-PROJ-10 |
| B2 | 首节点退回 | 项目开始 1262 | 拒绝「当前已是流程第一步，无法退回。」 | SRV-PROJ-10 |

### 5.2 项目报告流程与修改流程

**主报告流程（FlowID=3195「项目报告流程」，模块 003007）**

| 序号 | 当前节点(NodeID/Status) | 下一节点 | 预期 | 用例 |
|---|---|---|---|---|
| 1 | 报告发起 5761 / 92（起始） | 报告审核 5762 | 启动生成/复用 GUID；当前行 5761；报告 Status=92 | SRV-RPT-06 |
| 2 | 报告审核 5762 / 93 | 报告出具 5763 | 状态 93；时间线 | SRV-RPT-07 |
| 3 | 报告出具 5763 / 94 | 报告完成 5764 | 状态 94 | SRV-RPT-07 |
| 4 | 报告完成 5764 / 94 | 无（终态） | 确认流转后流程结束；状态保持 94；历史/时间线完成 | SRV-RPT-07 |
| B | 退回/非处理人/非报告流程 | — | 退回前驱成功；非待处理人拒绝；FlowID 非 3195 模块拒绝 | SRV-RPT-08 |

**报告修改流程（FlowID=15「修改报告流程」，模块 003002003，WPF ReportHistoryWindow/FlowWindow 为主）**

| 序号 | 节点(NodeID/Status) | 下一节点 | 预期 | 用例 |
|---|---|---|---|---|
| 1 | 报告修改 156 / 92（起始） | 修改审核 157 | 修改记录 GUID/当前行；状态 92 | WPF-RPT-05 |
| 2 | 修改审核 157 / 93 | 出具报告 158 | 状态 93 | WPF-RPT-05 |
| 3 | 出具报告 158 / 94 | 修改报告完成 159 | 状态 94 | WPF-RPT-05 |
| 4 | 修改报告完成 159 / 94 | 无（终态） | 流程结束，修改次数/列表状态正确 | WPF-RPT-05 |

### 5.3 发票流程（FlowID=14「发票流程」，模块 004003001）

| 序号 | 当前节点(NodeID/Status) | 可选下一节点 | 预期 | 用例 |
|---|---|---|---|---|
| 1 | 发票新建 1268 / 249（起始） | 发票开具 150 | 启动当前行 1268；发票状态 249；重复启动拒绝 | SRV-INV-06 |
| 2 | 发票开具 150 / 250 | 开票完成 151；修改信息 1269；发票作废 1270 | 状态分别为 251/250/263 | SRV-INV-07/08 |
| 2a | 修改信息 1269 / 250 | 发票开具 150 | 回到 150，状态 250 | SRV-INV-08 |
| 3 | 开票完成 151 / 251 | 开票结束 152；发票作废 1270 | 状态 251 或 263 | SRV-INV-07/08 |
| 3a | 发票作废 1270 / 263 | 无（终态） | 流程结束；状态 263；表单只读 | SRV-INV-08 |
| 4 | 开票结束 152 / 251 | 无（终态） | 流程结束；状态 251；表单只读；可被冲销 | SRV-INV-07 |
| B | 退回上一步 / 非处理人 | — | 前驱节点回退；非处理人拒绝 | SRV-INV-08 |

### 5.4 发票冲销流程（FlowID=3266「发票冲销流程」，模块 004005001）

| 序号 | 当前节点(NodeID/Status) | 下一节点 | 预期 | 用例 |
|---|---|---|---|---|
| 1 | 发起冲销申请 5840 / NULL（起始） | 财务审核 5841 | 当前行 5840；节点 Status 为 NULL → 冲销状态保持 249 | SRV-REV-06 |
| 2 | 财务审核 5841 / NULL | 总经理审批 5842 | 当前行 5841；状态仍 249 | SRV-REV-06 |
| 3 | 总经理审批 5842 / NULL | 无（终态） | 确认流转后流程结束：`OnFlowEnded` → 冲销 251、原发票 276、生成负数红字发票（标题【冲销】前缀、金额取负、状态 251、复制原票字段、无 GUID）；幂等不重复 | SRV-REV-06/07 |
| B | 退回/非处理人/原票缺失 | — | 退回前驱；非处理人拒绝；原票缺失完成返回错误并回滚流程/状态（服务层） | SRV-REV-07 |

---

## 6. 执行顺序与排期

| 阶段 | 内容 | 预估 |
|---|---|---|
| P0 准备 | 启动 FileServer（确认 `storage=Cos`）、QQCPA.Server、SQL 连通；备份/记录基线 `ZZTEST-%` 计数；确认参照项目/金额 | 0.5h |
| P1 通用冒烟 | TC-ENV-01~05、TC-COS-01~05、登录/导航/权限；WPF AppFixture 启动 | 0.5h |
| P2 客户/渠道 | SRV-CUST、SRV-CHAN（MCP）→ WPF-CUST、WPF-CHAN（FlaUI+后端）→ 清理 | 1.5h |
| P3 项目/报告 | SRV-PROJ、SRV-RPT（MCP）→ WPF-PROJ/RPT（FlaUI+FlowWindow）→ 重点覆盖 5.1/5.2 全节点与分支 → 清理 | 2.5h |
| P4 财务四模块 | SRV-COL/PAY/INV/REV（MCP）→ WPF-COL/PAY/INV/REV（后端/FlowWindow）→ 覆盖 5.3/5.4 → 清理 | 2.5h |
| P5 跨端与回归 | X-01~08；执行 `dotnet test QQCPA.Server.Tests`、相关 `QQCPA.UITests` 过滤集 + COS 套件；清理复核 `ZZTEST-%`=0 | 1h |
| P6 报告 | 汇总用例结果/截图/DB 证据/缺陷清单；更新测试报告文档 | 0.5h |

---

## 7. 准入 / 准出标准与缺陷分级

### 7.1 准入

- SQL Server、FileServer（`storage=Cos`）、Server（5002）、WPF 构建可启动；`liujw` 可登录。
- 测试数据前缀与清理 SQL 已确认；参照项目/发票/流程配置（1/14/15/3195/3266）存在且节点与本文档一致（执行前用 SQL 重新核对一次）。

### 7.2 准出

- 所有 P0 用例通过；P1 通过或因已记录原因豁免并经确认；P2 失败有记录。
- 八个模块的增删改查与流程启动/逐节点流转全覆盖；无已知数据丢失/状态错乱/越权。
- 测试数据清理后 `ZZTEST-%` 在相关表计数为 0；既有参照业务行状态未被改变。
- 回归门：`dotnet test QQCPA.Server.Tests`、相关 `QQCPA.UITests` 过滤集通过；COS 相关回归通过（或记录已知环境阻塞，如 COS 451）。

### 7.3 缺陷分级

| 级别 | 定义 | 处理 |
|---|---|---|
| P0 阻塞 | 无法登录/页面崩溃；保存丢数据；流程状态错乱；越权；COS 文件不可用 | 立即停止该模块，修复后重跑相关用例 |
| P1 严重 | 主要功能不可用/校验缺失导致脏数据；流程分支错误；删除守卫失效 | 本轮修复/复测，或明确豁免 |
| P2 一般 | 文案、布局、提示不清、边界体验问题 | 记录，后续处理 |

---

## 8. 风险与应对

| 风险 | 应对 |
|---|---|
| 测试数据污染共用业务库 | `ZZTEST-` 前缀 + 主键记录 + Dispose/清理 SQL 双重清理；不修改既有业务行；每轮结束核对计数 |
| 流程测试中途失败留下当前行/GUID | 记录 GUID 并在 finally 清理 `Flow_Opinion`/`Flow_DealTransation`；业务行按主键恢复/删除 |
| 项目流程候选流程不止一个（服务类型 5 匹配 1/16/18） | 用例显式按名称选择「财务报表审计流程」（FlowID=1）；断言起始节点与当前行 FlowID=1 |
| liujw 为超级用户导致负向权限用例失真 | 负向权限走服务层/临时受限用户；不通过改 liujw 权限 |
| Playwright MCP 会话/工具不可用或页面刷新丢 ref | 每步重新 snapshot；失败重试 1 次并保存截图/日志；记录为环境阻塞而非伪造通过 |
| DevExpress 控件/FlaUI 不能点击 | WPF CRUD/流程固定后端直测 + FlowWindow 直测；FlaUI 只做导航/渲染/可见性断言 |
| COS 上传 known issue（历史 451 bucket policy） | 执行 TC-COS-02/03 前先确认凭据与桶策略；复现时记录为环境阻塞，使用后端直测/COS 只读断言补充 |
| FileServer 运行锁 exe / 全解决方案构建失败 | 构建前停 FileServer；只构建对应项目；FileServer 已在跑时不重建 |
| Server 与 WPF 同时启动导致端口/进程冲突 | FileServer 5000、Server 5002、FTP 21 分离；FlaUI AppFixture 单独启动 QQCPA.exe，测试前确认无残留进程 |
| 长列表/项目下拉加载 2 万项慢 | 下拉输入过滤（项目编号/名称）再选择；列表用关键字/条件缩小范围；超时重试并记录性能 |

---

## 9. 交付物

1. 本测试计划与用例文档（`docs/QQCPA与QQCPA.Server-全面测试计划与用例-2026-12-15.md`）。
2. 执行记录（按用例编号记录：结果、证据截图、DB 查询结果、缺陷 ID/备注）：`docs/QQCPA与QQCPA.Server-测试报告-2026-12-15.md`。
3. `docs/screenshots/2026-12-15/` 关键截图。
4. 自动化代码：新增/扩展的 `QQCPA.UITests` 类与（如需要）`QQCPA.Server.Tests` 服务/权限用例。
5. 缺陷清单与遗留项（含 MCP/FlaUI 未自动化项及原因）。

---

## 10. 执行模板

### 10.1 Playwright MCP 单个用例模板

```
1. browser_navigate("http://127.0.0.1:5002/dev-login?user=liujw")
2. browser_snapshot() → 确认首页/导航
3. browser_navigate("<路由>") → browser_snapshot() → 定位搜索框/按钮/表单
4. 操作（点击/填写/下拉选择）→ browser_snapshot() 断言页面
5. 截图：docs/screenshots/2026-12-15/<case-id>-<step>.png
6. sqlcmd 查询 DB 主键/字段/状态/流程行 → 记录结果
7. 清理：按主键/前缀删除 → sqlcmd 复核计数 0
```

### 10.2 SQL 复核常用查询

```sql
-- 测试数据定位
SELECT CustID, Name, Status, CreateTime FROM Cust_BaseInfo WHERE Name LIKE 'ZZTEST-%';
SELECT ChannelID, Name, Status FROM Cust_Channel WHERE Name LIKE 'ZZTEST-%';
SELECT ProjectID, Name, Status, ProjectNumber, TransationGUID FROM Proj_BaseInfo WHERE Name LIKE 'ZZTEST-%';
SELECT ReportID, ReportName, ReportNumber, Status, TransationGuid FROM Proj_ReportInfo WHERE ReportName LIKE 'ZZTEST-%';
SELECT RealCollectionID, Title, Amount FROM Fina_RealCollection WHERE Title LIKE 'ZZTEST-%';
SELECT RealPayableID, Title, Amount FROM Fina_RealPayable WHERE Title LIKE 'ZZTEST-%';
SELECT InvoiceID, Title, Amount, Status, TransationGuid FROM Fina_Invoice WHERE Title LIKE 'ZZTEST-%';
SELECT ReversalID, Title, Amount, Status, TransationGuid, OriginalInvoiceID FROM Fina_InvoiceReversal WHERE Title LIKE 'ZZTEST-%';

-- 流程当前行/历史
SELECT t.TransationID, t.TransationGuid, t.FlowID, t.NodeID, n.NodeName, t.IsCurrentDeal,
       t.DealUser, t.ToDoUser, t.PreviousTransationID, t.CreateTime
FROM Flow_DealTransation t LEFT JOIN Flow_Node n ON n.NodeID = t.NodeID
WHERE t.TransationGuid = '<GUID>' ORDER BY t.TransationID;
```

### 10.3 WPF 自动化类骨架约定

```csharp
[Collection("QQCPA App")] // FlaUI 用例串行
public class ProjectFlowAllNodesTests
{
    // 1) 后端/FlowWindow 直测：创建 ZZTEST- 项目 → FlowWindow 启动 FlowID=1 →
    //    按 5.1 表逐节点 ExecuteGoto/ExecuteBack → 断言 Status/Flow_DealTransation
    // 2) finally 中按 GUID/主键清理 Flow_Opinion、Flow_DealTransation、Proj_BaseInfo
}
```

> 说明：`[Collection("QQCPA App")]` 与 `QQCPA Backend` 集合可按现有工程约定选择；涉及共享数据库写入的测试必须串行。
