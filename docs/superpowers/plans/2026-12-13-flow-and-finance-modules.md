# QQCPA.Server 流程进度与财务管理模块 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在 QQCPA.Server（Blazor Server / 钉钉 H5）补齐项目流程节点展示、项目财务总表，以及收款/付款/发票/发票冲销的列表与增删改查，并用 Playwright MCP 验证。

**Architecture:** 复用现有纵向切片（`Features/UCxxx_*`）与参数化 SQL + `OFFSET/FETCH` 分页；抽取 `FlowEngine` 供项目/发票/冲销共用；财务模块采用路由式列表 + 独立编辑页，收款/付款主单内联拆分明细；共享 `sagelightdb`，DB-first。

**Tech Stack:** .NET 10、Blazor InteractiveServer、DevExpress.Blazor 26.1.4、EF Core 10、SQL Server、xUnit/bUnit、Playwright MCP。

**Spec:** `docs/superpowers/specs/2026-12-13-flow-and-finance-modules-design.md`

## Global Constraints

- .NET 10；DevExpress.Blazor 必须精确 `26.1.4`，不得浮动。
- DB-first：不改共享表结构，不跑 EF 迁移；只允许执行新增/调整非聚簇索引脚本。
- 列表一律服务端分页：默认 20，最大 100；禁止把 2 万行载入内存。
- 权限：父模块 OR 子模块；无权限记录即拒绝；写操作在服务层再校验一次。
- 时间用服务器本地时间；金额 `decimal`，显示 `N2`。
- 不修改 WPF、FileServer、既有数据库脚本的语义；只新增脚本或做兼容性调整。
- 构建/测试前确保 `QQCPA.exe` 未运行；只构建 `QQCPA.Server`/`QQCPA.Server.Tests` 时 FileServer 锁定不适用。
- 已确认的测试账号：`liujw`（UserID 211，超级角色 3/4/5/42）；开发登录 `/dev-login?user=liujw`。
- 测试数据统一前缀 `ZZTEST-{yyyyMMddHHmmss}`，结束时按主键/GUID 清理并复查。

## Review Focus

- **实收/实付主表 AFTER INSERT 触发器**：主单插入后明细必须通过 `RealCollectionId/RealPayableId` 关联；EF 若用 OUTPUT 取回自增会失败。测试 Task 10/13。
- **冲销流程节点 Status 为空**：流程结束必须强制置 251 再生成红字发票，否则完成动作永不触发。测试 Task 20/21。
- **拆分金额超额**：其他实收/实付单已占用金额、本次其他明细、编辑中的自身明细三者都要计入剩余额度。测试 Task 9/13。
- **发票金额校验边界**：项目无应收、未选项目、金额为 0、编辑 251/276 发票。测试 Task 16。
- **权限组合**：只有父模块、只有子模块、超级用户三种情况，按钮与服务工作一致。测试 Task 7/11/18/22。
- **项目无当前流程节点**：GUID 为空、流程已结束、从未启动三种状态在列表/编辑页都不能报错。测试 Task 5。

---

### Task 1: 财务实体、DbContext 与编号服务

**Files:**
- Create: `QQCPA.Server/Data/Entities/FinaRealCollection.cs`
- Create: `QQCPA.Server/Data/Entities/FinaRealPayable.cs`
- Create: `QQCPA.Server/Data/Entities/FinaInvoiceReversal.cs`
- Create: `QQCPA.Server/Data/Entities/FinNumberSequence.cs`
- Create: `QQCPA.Server/Data/Entities/BankAccount.cs`
- Modify: `QQCPA.Server/Data/Entities/FinaInvoice.cs`
- Modify: `QQCPA.Server/Data/Entities/FinaHasReceived.cs`
- Modify: `QQCPA.Server/Data/Entities/FinaHasPayable.cs`
- Modify: `QQCPA.Server/Data/SageLightDbContext.cs`
- Create: `QQCPA.Server/Services/Finance/FinanceNumberService.cs`
- Modify: `QQCPA.Server/Features/UC012_ProjectDetail/ProjectFinanceService.cs`
- Test: `QQCPA.Server.Tests/Services/FinanceNumberServiceTests.cs`
- Test: `QQCPA.Server.Tests/Data/FinanceEntityMappingTests.cs`

**Interfaces:**
- Consumes: 既有 `SageLightDbContext`、`TestDb`。
- Produces:
  - `public enum FinanceRecordKind { Receiveable, HasReceived, Payable, HasPayable }`
  - `public static class FinanceNumberService`：`string Prefix(FinanceRecordKind)`、`string BuildNumber(FinanceRecordKind, int sequence)`、`Task<string> NextNumberAsync(SageLightDbContext db, FinanceRecordKind kind)`
  - DbSet：`FinaRealCollections`、`FinaRealPayables`、`FinaInvoiceReversals`、`FinNumberSequences`、`BankAccounts`
  - `FinaInvoice` 新增属性：`PayTaxesNumber`、`Address`、`PhoneNumber`、`BankNumber`、`AccountNumber`、`OpenBank`、`InvoiceDate`（`DateTime?`）

- [ ] **Step 1: 写失败测试**

`FinanceNumberServiceTests`：
- `BuildNumber(Receiveable, 1) == "YS001"`、`BuildNumber(HasReceived, 999) == "SK999"`、`BuildNumber(HasPayable, 1000) == "FK1000"`。
- `NextNumberAsync` 在事务内连续调用两次，返回值序号相差 1；事务回滚后 `Fin_NumberSequence.LastValue` 恢复原值。

`FinanceEntityMappingTests`：
- 在事务内 `FinaRealCollections.Add(new FinaRealCollection { Title = "ZZTEST-MAP", Amount = 1, RelationId = Guid.NewGuid().ToString() })` + `SaveChangesAsync`，断言 `RealCollectionId > 0`（验证 `UseSqlOutputClause(false)` 与触发器共存）。
- 查询 `FinaInvoice` 的 7 个新字段可读写（插入后读回）。

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.Server.Tests/QQCPA.Server.Tests.csproj --filter "FullyQualifiedName~FinanceNumberServiceTests|FullyQualifiedName~FinanceEntityMappingTests"`
Expected: 编译失败或断言失败（类型不存在）。

- [ ] **Step 3: 实现实体、映射与编号服务**

按库结构映射（列名/长度以 `docs/superpowers/specs/2026-12-13-flow-and-finance-modules-design.md` §5.3 为准）；`SageLightDbContext` 增加 DbSet，并对 `FinaRealCollection`、`FinaRealPayable` 配置 `ToTable(t => t.UseSqlOutputClause(false))`。把 `ProjectFinanceService` 的私有发号逻辑替换为 `FinanceNumberService`（保留其公开 `BuildFinanceNumber` 兼容调用）。

- [ ] **Step 4: 运行测试确认通过**

Run: 同 Step 2。Expected: PASS。

- [ ] **Step 5: 提交**

```bash
git add QQCPA.Server/Data QQCPA.Server/Services/Finance QQCPA.Server/Features/UC012_ProjectDetail/ProjectFinanceService.cs QQCPA.Server.Tests/Services/FinanceNumberServiceTests.cs QQCPA.Server.Tests/Data/FinanceEntityMappingTests.cs
git commit -m "feat(server): 财务实体映射与编号服务"
```

---

### Task 2: 列表/流程索引脚本

**Files:**
- Create: `database/flow-finance-indexes.sql`
- Modify: `database/pro-finance-indexes.sql`
- Test: 手工 `sqlcmd` 验证（无需单元测试）

**Interfaces:**
- Consumes: 无。
- Produces: 幂等索引脚本；重复执行不报错。

- [ ] **Step 1: 写脚本**

`flow-finance-indexes.sql`（幂等）：
- `Flow_DealTransation(TransationGUID) INCLUDE (NodeID, IsCurrentDeal)`
- `Fina_RealCollection(RealCollectionTime) INCLUDE (Title, Amount, SerialNumber)`
- `Fina_RealPayable(PayableTime) INCLUDE (Title, Amount, SerialNumber)`
- `Fina_HasReceived(RealCollectionID) INCLUDE (ProjectID, Amount, BalanceAmount)`
- `Fina_HasPayable(RealPayableID) INCLUDE (ProjectID, Amount, BalanceAmount)`
- `Fina_Invoice(CreateTime) INCLUDE (Status, ContractID, CustomerID, InvoiceDate)`
- `Fina_InvoiceReversal(CreateTime) INCLUDE (Status, OriginalInvoiceID)`

`pro-finance-indexes.sql`：把四个 `IX_*_ProjectID` 的 `INCLUDE (Amount)` 改为 `INCLUDE (Amount, BalanceAmount)`；若已存在且缺 `BalanceAmount`，先 DROP 再 CREATE。

- [ ] **Step 2: 执行并验证**

Run:
```bash
sqlcmd -S localhost -d sagelightdb -E -i database/flow-finance-indexes.sql
sqlcmd -S localhost -d sagelightdb -E -i database/pro-finance-indexes.sql
```
再执行两次确认幂等；查询 `sys.indexes`/`sys.index_columns` 断言索引与包含列存在。

- [ ] **Step 3: 提交**

```bash
git add database/flow-finance-indexes.sql database/pro-finance-indexes.sql
git commit -m "perf(db): 流程与财务列表索引"
```

---

### Task 3: FlowEngine 抽取与项目流程回归

**Files:**
- Create: `QQCPA.Server/Features/Shared/FlowEntityState.cs`
- Create: `QQCPA.Server/Features/Shared/IFlowEntityAdapter.cs`
- Create: `QQCPA.Server/Features/Shared/FlowEngine.cs`
- Modify: `QQCPA.Server/Features/UC012_ProjectDetail/FlowActionService.cs`
- Modify: `QQCPA.Server/Program.cs`（注册 `FlowEngine`）
- Test: `QQCPA.Server.Tests/Features/Shared/FlowEngineTests.cs`

**Interfaces:**
- Consumes: `SageLightDbContext`、既有 `FlowCandidate`/`FlowCurrentInfo`/`FlowNextNode`/`FlowActionResult`。
- Produces:
  - `public sealed record FlowEntityState(string TransactionGuid, int? ServiceTypeId, string DisplayName);`
  - `public interface IFlowEntityAdapter`：
    `string ModuleId { get; }`
    `Task<FlowEntityState?> LoadEntityAsync(int entityId);`
    `Task SaveTransactionGuidAsync(int entityId, string guid);`
    `Task SyncStatusAsync(int? flowId, int? nodeId, string guid);`
    `Task<string?> BeforeGotoAsync(int entityId, string guid);`
    `Task<string?> AfterEnterNodeAsync(int entityId, FlowNode? node, string guid);`
    `Task OnFlowEndedAsync(int entityId, string guid);`
  - `public sealed class FlowEngine`：
    `Task<List<FlowCandidate>> GetStartCandidatesAsync(IFlowEntityAdapter adapter, int entityId);`
    `Task<FlowCurrentInfo?> GetCurrentInfoAsync(IFlowEntityAdapter adapter, int entityId);`
    `Task<FlowActionResult> StartAsync(IFlowEntityAdapter adapter, int entityId, int userId, int flowId, string? opinion);`
    `Task<FlowActionResult> GotoAsync(IFlowEntityAdapter adapter, int entityId, int userId, int? nextNodeId, string? opinion);`
    `Task<FlowActionResult> BackAsync(IFlowEntityAdapter adapter, int entityId, int userId, string? opinion);`
    `Task<bool> IsCurrentHandlerAsync(IFlowEntityAdapter adapter, int entityId, int userId);`
  - `FlowActionService` 继续实现 `IFlowDialogOperations`，内部委托 `FlowEngine`，并实现 `IFlowEntityAdapter`。

- [ ] **Step 1: 写失败测试**

`FlowEngineTests`（事务回滚模式，参照 `ReportFlowServiceTests`）：
- `Start_creates_current_node_and_sets_project_status`：新建项目 → 选 FlowID 1 起始节点 → 启动 → `Flow_DealTransation` 有当前行、`Proj_BaseInfo.Status` 等于起始节点 Status。
- `Goto_advances_and_back_returns`：流转到下一节点再退回，状态与当前节点名符合预期。
- `Start_candidates_narrow_by_module_and_service_type`：项目的 ServiceTypeID 只返回对应流程。

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.Server.Tests/QQCPA.Server.Tests.csproj --filter "FullyQualifiedName~FlowEngineTests"`
Expected: FAIL（`FlowEngine` 不存在）。

- [ ] **Step 3: 实现 FlowEngine 与项目适配**

把 `FlowActionService` 中与实体无关的机制（GUID、当前行、下一节点、意见、退回、处理人解析）移入 `FlowEngine`；项目适配保留现有：模块 `003002001`、服务类型收窄、`ValidateReportsBeforeGotoAsync`、`IsCreateNumber` 编号生成、`SyncRecordStatusAsync` 只写 `Proj_BaseInfo.Status`。`FlowActionService` 的公开方法与签名保持不变。

- [ ] **Step 4: 运行测试确认通过**

Run: 同 Step 2；再跑 `--filter "FullyQualifiedName~ReportFlowServiceTests|FullyQualifiedName~UC007|FullyQualifiedName~UC012"` 确认无回归。

- [ ] **Step 5: 提交**

```bash
git add QQCPA.Server/Features/Shared QQCPA.Server/Features/UC012_ProjectDetail/FlowActionService.cs QQCPA.Server/Program.cs QQCPA.Server.Tests/Features/Shared/FlowEngineTests.cs
git commit -m "refactor(server): 抽取通用流程引擎"
```

---

### Task 4: 项目详情页页签重排

**Files:**
- Create: `QQCPA.Server/Components/Pages/Projects/Detail/ProjectDetailTabs.razor`
- Modify: `QQCPA.Server/Components/Pages/Projects/ProjectDetail.razor`
- Test: `QQCPA.Server.Tests/Components/ProjectDetailTabsTests.cs`

**Interfaces:**
- Consumes: 无。
- Produces: `ProjectDetailTabs` 参数：`IReadOnlyList<string> FinanceTabs`、`bool ChatAllowed`、`string ActiveTab`、`EventCallback<string> ActiveTabChanged`；页签顺序固定为 `basic, chat, receiveable, payable, hasReceived, hasPayable, invoice, reports`（财务页签按 `FinanceTabs` 条件显示）。

- [ ] **Step 1: 写失败测试**

`ProjectDetailTabsTests`：
- 全部权限：按钮文本顺序为 `基本信息, 群聊, 应收信息, 应付信息, 已收信息, 已付信息, 已开发票, 报告信息`。
- `ChatAllowed=false`：不含「群聊」。
- 点击「群聊」触发 `ActiveTabChanged("chat")`。

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.Server.Tests/QQCPA.Server.Tests.csproj --filter "FullyQualifiedName~ProjectDetailTabsTests"`
Expected: FAIL（组件不存在）。

- [ ] **Step 3: 实现组件并接入 ProjectDetail**

`ProjectDetail.razor` 的 `activeTab` 改为 `string`（`basic` 默认），`@switch (activeTab)` 用字符串键；群聊页签紧随基本信息；`SwitchTab` 改为 `SetTab(string)`。

- [ ] **Step 4: 运行测试确认通过**

Run: 同 Step 2。Expected: PASS。

- [ ] **Step 5: 提交**

```bash
git add QQCPA.Server/Components/Pages/Projects/Detail/ProjectDetailTabs.razor QQCPA.Server/Components/Pages/Projects/ProjectDetail.razor QQCPA.Server.Tests/Components/ProjectDetailTabsTests.cs
git commit -m "feat(server): 项目详情页群聊页签前移"
```

---

### Task 5: 项目列表当前节点与编辑页时间线

**Files:**
- Modify: `QQCPA.Server/Features/UC006_ProjectList/ProjectListQuery.cs`
- Modify: `QQCPA.Server/Components/Pages/Projects/ProjectList.razor`
- Modify: `QQCPA.Server/Features/UC007_ProjectEdit/ProjectEditService.cs`
- Modify: `QQCPA.Server/Components/Pages/Projects/ProjectEdit.razor`
- Test: `QQCPA.Server.Tests/Features/UC006_ProjectList/ProjectListQueryFlowTests.cs`
- Test: `QQCPA.Server.Tests/Features/UC007_ProjectEdit/ProjectEditServiceTests.cs`

**Interfaces:**
- Consumes: `FlowProgressService.LoadItemsAsync(string?)`、`FlowTimeline`。
- Produces:
  - `ProjectListRow` 新增 `string CurrentFlowNode`（空串表示无当前节点）。
  - `ProjectEditModel` 新增 `string? TransationGuid`。
  - `ProjectEdit.razor` 参数/状态：`List<FlowNodeItem> flowItems`。

- [ ] **Step 1: 写失败测试**

`ProjectListQueryFlowTests`：
- 查询项目 53007（状态 92）→ `CurrentFlowNode == "项目提交"`。
- 查询一个 `TransationGUID` 为空的项目 → `CurrentFlowNode` 为空串。
- 查询项目 27339（流程已结束、无当前行）→ `CurrentFlowNode` 为空串。

`ProjectEditServiceTests`：
- `LoadAsync(27339).TransationGuid` 非空。
- `LoadAsync(不存在的ID)` 返回 null。

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.Server.Tests/QQCPA.Server.Tests.csproj --filter "FullyQualifiedName~ProjectListQueryFlowTests|FullyQualifiedName~ProjectEditServiceTests"`
Expected: FAIL（属性不存在）。

- [ ] **Step 3: 实现查询与页面**

`ProjectListQuery.SelectColumns` 追加 `OUTER APPLY` 当前节点列（放在最后，避免行读取序号错位）；列表行 meta 显示 `当前流程：…`；行尾「流程」按钮打开 `.flow-modal` 弹层，内部用 `FlowProgressService.LoadItemsAsync` + `FlowTimeline`；按钮 `@onclick:stopPropagation`。`ProjectEditService.LoadAsync` 填充 `TransationGuid`；编辑页注入 `FlowProgressService`，在「系统信息」后渲染只读时间线或「项目尚未启动流程」。

- [ ] **Step 4: 运行测试确认通过**

Run: 同 Step 2。Expected: PASS。

- [ ] **Step 5: 提交**

```bash
git add QQCPA.Server/Features/UC006_ProjectList QQCPA.Server/Features/UC007_ProjectEdit QQCPA.Server/Components/Pages/Projects QQCPA.Server.Tests/Features/UC006_ProjectList/ProjectListQueryFlowTests.cs QQCPA.Server.Tests/Features/UC007_ProjectEdit/ProjectEditServiceTests.cs
git commit -m "feat(server): 项目列表与编辑页展示流程节点"
```

---

### Task 6: 项目财务总表查询与绩效写入服务

**Files:**
- Create: `QQCPA.Server/Features/UC014_ProjectFinanceSummary/ProjectFinanceSummaryQuery.cs`
- Create: `QQCPA.Server/Features/UC014_ProjectFinanceSummary/ProjectFinanceSummaryService.cs`
- Modify: `QQCPA.Server/Program.cs`
- Test: `QQCPA.Server.Tests/Features/UC014_ProjectFinanceSummary/ProjectFinanceSummaryQueryTests.cs`

**Interfaces:**
- Consumes: `SageLightDbContext`、`PermissionService`、`AuditLogService`。
- Produces:
  - `public sealed record ProjectFinanceSummaryRequest(string? Keyword, byte? InstitutionId, int? ServiceTypeId, IReadOnlyList<string> Annuals, int? Status, int? SalesUserId, int? PmUserId, int? ChannelId, DateTime? BeginFrom, DateTime? BeginTo, int? HasCollection, int? Performance, int Skip, int Take);`
  - `public sealed record ProjectFinanceSummaryRow(...)`：含 `AccountReceiveable, HasAmount, RecivedBalanceAmount, Payable, HasPayable, PayableBalanceAmount, IsPerformance`，并计算 `NotHasAmount`、`NotPayable`。
  - `public sealed record ProjectFinanceSummaryTotals(decimal AccountReceiveable, decimal HasAmount, decimal RecivedBalanceAmount, decimal Payable, decimal HasPayable, decimal PayableBalanceAmount);`
  - `public sealed record ProjectFinanceSummaryLookups(IReadOnlyList<LookupItem> Institutions, IReadOnlyList<LookupItem> ServiceTypes, IReadOnlyList<string> Annuals, IReadOnlyList<LookupItem> Statuses, IReadOnlyList<LookupItem> Users, IReadOnlyList<LookupItem> Channels);`
  - `public sealed class ProjectFinanceSummaryQuery`：`Task<PagedResult<ProjectFinanceSummaryRow>> ExecuteAsync(ProjectFinanceSummaryRequest, PermissionService)`、`Task<ProjectFinanceSummaryTotals> SumAsync(ProjectFinanceSummaryRequest, PermissionService)`、`Task<ProjectFinanceSummaryLookups> GetLookupsAsync()`。
  - `public sealed class ProjectFinanceSummaryService`：`Task<FinanceSaveResult> SetPerformanceAsync(int projectId, bool value, PermissionService, int userId)`、`Task<FinanceSaveResult> SetPerformanceAsync(IReadOnlyList<int> projectIds, bool value, PermissionService, int userId)`（复用 UC012 的 `FinanceSaveResult`/`FinanceSaveStatus`）。

- [ ] **Step 1: 写失败测试**

`ProjectFinanceSummaryQueryTests`：
- `Totals_match_direct_sums`：对全量 `Request`，`SumAsync` 的五个金额分别等于对 `Contract_Receiveable`、`Fina_HasReceived`（含 `RealCollectionID is not null or BalanceAmount>0` 条件）、`Contract_Payable`、`Fina_HasPayable`（`RealPayableID is not null`）的直接 SUM。
- `Paging_returns_20_and_total`：`Take=20` 返回 20 行，`TotalCount == 20626`（允许数据变动时用 `>= 20000`）。
- `Keyword_filters_by_number_or_name`、`Annual_list_filters`、`HasCollection_filter` 各返回预期子集。
- `Settlement_columns_use_balance_amount`：选一个有非零 `BalanceAmount` 的项目，`RecivedBalanceAmount` 不为 0。
- `SetPerformance_requires_modify_permission_and_writes_audit`：无权限返回 Denied；有权限写入 `Proj_BaseInfo.IsPerformance` 且 `Sys_UserLog` 新增一条「财务总表/修改」。
- 无权限（空 claims）调用抛 `UnauthorizedAccessException`。

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.Server.Tests/QQCPA.Server.Tests.csproj --filter "FullyQualifiedName~ProjectFinanceSummaryQueryTests"`
Expected: FAIL。

- [ ] **Step 3: 实现查询与服务**

按设计 §6.2 的 SQL；年度用 `STRING_SPLIT(@annuals, ',')`；合计与列表共用 `WHERE`；`SetPerformanceAsync` 校验 `CanModify("004001001") || CanModify("004001")`，写 `Proj_BaseInfo.IsPerformance` 并写审计日志（模块「财务总表」/「修改」）。

- [ ] **Step 4: 运行测试确认通过**

Run: 同 Step 2。Expected: PASS。

- [ ] **Step 5: 提交**

```bash
git add QQCPA.Server/Features/UC014_ProjectFinanceSummary QQCPA.Server/Program.cs QQCPA.Server.Tests/Features/UC014_ProjectFinanceSummary
git commit -m "feat(server): 项目财务总表查询与绩效写入"
```

---

### Task 7: 项目财务总表页面、导航与 CSV 导出

**Files:**
- Create: `QQCPA.Server/Components/Pages/Finance/Summary.razor`
- Create: `QQCPA.Server/Controllers/FinanceExportController.cs`
- Modify: `QQCPA.Server/Components/Layout/NavMenu.razor`
- Modify: `QQCPA.Server/Components/_Imports.razor`（如需）
- Test: `QQCPA.Server.Tests/Components/NavMenuTests.cs`（追加用例）

**Interfaces:**
- Consumes: Task 6 的服务。
- Produces:
  - 路由 `/finance/summary`。
  - `GET /finance/export/project-summary`：参数与列表筛选一致，返回 `text/csv; charset=utf-8`（带 BOM），文件名列 `项目财务汇总_yyyyMMdd.csv`。
  - NavMenu 财务分组链接：财务总表、收款管理、付款管理、发票管理、发票冲销。

- [ ] **Step 1: 写失败测试**

`NavMenuTests` 追加：
- `Finance_summary_permission_shows_summary_link`：只有 `004001001:L` → 含「财务总表」，不含收款/付款/发票/冲销。
- `Collection_permission_shows_collection_link`：只有 `004002:L` → 含「收款管理」。
- `No_finance_permission_hides_finance_group`：空权限 → 不含上述五个链接。

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.Server.Tests/QQCPA.Server.Tests.csproj --filter "FullyQualifiedName~NavMenuTests"`
Expected: FAIL。

- [ ] **Step 3: 实现页面、导航与导出**

页面：关键字 + 筛选展开区（机构/服务类型/年度 `DxTagBox`/状态/业务员/PM/渠道/收款/绩效/开始日期）、列表卡片、底部合计、分页、绩效勾选（当前页全选）、项目链接、CSV 下载链接。控制器复用 `ProjectFinanceSummaryQuery`，校验权限后流式输出当前筛选结果。

- [ ] **Step 4: 运行测试确认通过**

Run: 同 Step 2。Expected: PASS。

- [ ] **Step 5: 提交**

```bash
git add QQCPA.Server/Components/Pages/Finance/Summary.razor QQCPA.Server/Controllers/FinanceExportController.cs QQCPA.Server/Components/Layout/NavMenu.razor QQCPA.Server/Components/_Imports.razor QQCPA.Server.Tests/Components/NavMenuTests.cs
git commit -m "feat(server): 项目财务总表页面与导航"
```

---

### Task 8: 收款列表查询

**Files:**
- Create: `QQCPA.Server/Features/UC015_Collection/CollectionListQuery.cs`
- Modify: `QQCPA.Server/Program.cs`
- Test: `QQCPA.Server.Tests/Features/UC015_Collection/CollectionListQueryTests.cs`

**Interfaces:**
- Consumes: `SageLightDbContext`、`PermissionService`。
- Produces:
  - `public sealed record CollectionListRequest(string? Keyword, string? SerialNumber, byte? InstitutionId, int? AccountId, DateTime? DateFrom, DateTime? DateTo, int Skip, int Take);`
  - `public sealed record CollectionMasterRow(int RealCollectionId, string Title, decimal? Amount, DateTime? RealCollectionTime, string InstitutionName, string AccountInfo, string SerialNumber);`
  - `public sealed record CollectionDetailRow(...)`：编号/内容/金额/合同/项目/起止/说明 + 实收单字段 + `RealCollectionId`。
  - `public sealed record CollectionLookups(...)`：机构、账户、项目选项。
  - `CollectionListQuery`：`ExecuteMasterAsync`、`ExecuteDetailsAsync`、`SumMasterAsync`、`GetLookupsAsync`。

- [ ] **Step 1: 写失败测试**

- `Master_paging_and_keyword`：`Take=20`；关键字命中标题；流水号过滤。
- `Details_join_master_and_filter`：已收行带出项目/合同；项目关键字过滤。
- `Sum_master_matches_filtered_rows`。
- 无 `CanLook("004002")` 抛 `UnauthorizedAccessException`。

- [ ] **Step 2: 运行确认失败** / **Step 3: 实现 SQL 查询** / **Step 4: 运行通过** / **Step 5: 提交**

提交信息：`feat(server): 收款列表查询`。

---

### Task 9: 收款拆分校验规则

**Files:**
- Create: `QQCPA.Server/Features/UC015_Collection/CollectionSplitRules.cs`
- Test: `QQCPA.Server.Tests/Features/UC015_Collection/CollectionSplitRulesTests.cs`

**Interfaces:**
- Consumes: `SageLightDbContext`。
- Produces:
  - `public sealed record CollectionSplitEntry(int HasReceivedId, int? ContractId, int? ProjectId, decimal? Amount, DateTime? BeginTime, DateTime? EndTime);`
  - `public static class CollectionSplitRules`：
    `string? ValidateEntries(IEnumerable<CollectionSplitEntry> entries, decimal total)`；
    `string? ValidateFinancialPeriods(IEnumerable<CollectionSplitEntry> entries, IReadOnlyDictionary<int, int> projectServiceTypes)`；
    `Task<string?> ValidateProjectReceivableAsync(SageLightDbContext db, IEnumerable<CollectionSplitEntry> entries, int realCollectionId)`。

- [ ] **Step 1: 写失败测试**

- 空明细 → 非空错误；缺项目 → 错误；金额 0 → 错误。
- 合计 100 但明细 90 → 错误文案含 `90.00` 与 `100.00`。
- 财务服务项目缺起止 → 错误；普通项目缺起止 → null。
- 项目剩余应收 100，明细 120 → 错误；其他实收单已占 60、本次 50 → 错误；编辑自身明细排除后不重复扣减 → null。

- [ ] **Step 2-5: TDD 循环并提交**（`feat(server): 收款拆分校验`）。

---

### Task 10: 收款编辑与删除服务

**Files:**
- Create: `QQCPA.Server/Features/UC015_Collection/CollectionEditService.cs`
- Test: `QQCPA.Server.Tests/Features/UC015_Collection/CollectionEditServiceTests.cs`

**Interfaces:**
- Consumes: Task 1 编号服务、Task 9 校验规则、`AuditLogService`。
- Produces:
  - `public sealed record CollectionEditModel { int RealCollectionId; string? Title; decimal? Amount; DateTime? RealCollectionTime; byte? InstitutionId; int? AccountId; string? SerialNumber; string? Description; List<CollectionSplitModel> Details = new(); }`
  - `public sealed record CollectionSplitModel(int HasReceivedId, int? ProjectId, int? ContractId, decimal? Amount, DateTime? BeginTime, DateTime? EndTime, string? Description);`
  - `public sealed record SplitProjectOption(int ProjectId, string Name, string ProjectNumber, int ContractId, string ContractName, int ServiceTypeId);`
  - `public sealed record SplitProjectInfo(decimal Receivable, decimal Received, decimal Remaining);`
  - `public sealed class CollectionEditService`：`Task<CollectionEditModel?> LoadAsync(int id)`、`Task<FinanceSaveResult> SaveAsync(CollectionEditModel, PermissionService, int userId)`、`Task<FinanceDeleteResult> DeleteAsync(int id, PermissionService, int userId)`、`Task<List<SplitProjectOption>> GetProjectOptionsAsync()`、`Task<SplitProjectInfo> GetProjectInfoAsync(int projectId, int realCollectionId)`。

- [ ] **Step 1: 写失败测试**

- `Create_master_and_two_splits`：标题 `ZZTEST-COL`，总额 100，两条 60/40 → 主单 1 行、明细 2 行；明细 `RealCollectionId` 均等于主单；编号匹配 `^SK\d+$`；`BalanceAmount == Amount`；`PaymentsReceivedDate` 等于主单日期。
- `Create_rejects_sum_mismatch` / `Create_rejects_over_allocation` / `Create_rejects_missing_financial_period`。
- `Edit_replaces_details_and_keeps_numbers`：改一条、删一条、加一条 → 被保留明细编号不变，新明细有新编号。
- `Delete_removes_details_then_master`。
- 权限：无 CanCreate/CanModify/CanDelete 分别拒绝。
- 全部在事务内执行并回滚。

- [ ] **Step 2-5: TDD 循环并提交**（`feat(server): 收款编辑与删除`）。

---

### Task 11: 收款页面与页签组件

**Files:**
- Create: `QQCPA.Server/Components/Pages/Finance/Collections/CollectionList.razor`
- Create: `QQCPA.Server/Components/Pages/Finance/Collections/CollectionEdit.razor`
- Create: `QQCPA.Server/Components/Shared/FinanceTabBar.razor`
- Modify: `QQCPA.Server/Components/Layout/NavMenu.razor`
- Test: `QQCPA.Server.Tests/Components/FinanceTabBarTests.cs`

**Interfaces:**
- Consumes: Task 8/9/10 的服务。
- Produces:
  - 路由 `/finance/collections`、`/finance/collections/new`、`/finance/collections/{id:int}/edit`。
  - `FinanceTabBar` 参数：`IReadOnlyList<(string Key, string Text)> Tabs`、`string ActiveKey`、`EventCallback<string> ActiveKeyChanged`。
  - NavMenu「收款管理」链接。

- [ ] **Step 1: 写失败测试**：`FinanceTabBar` 渲染顺序、active 样式、点击回调。
- [ ] **Step 2-5: 实现列表/编辑页与内联拆分明细，跑测试并提交**（`feat(server): 收款管理页面`）。

---

### Task 12: 付款列表查询与服务

**Files:**
- Create: `QQCPA.Server/Features/UC016_Payable/PayableListQuery.cs`
- Create: `QQCPA.Server/Features/UC016_Payable/PayableSplitRules.cs`
- Create: `QQCPA.Server/Features/UC016_Payable/PayableEditService.cs`
- Modify: `QQCPA.Server/Program.cs`
- Test: `QQCPA.Server.Tests/Features/UC016_Payable/PayableListQueryTests.cs`
- Test: `QQCPA.Server.Tests/Features/UC016_Payable/PayableEditServiceTests.cs`

**Interfaces:**
- 与 Task 8/9/10 同构，类型前缀 `Payable`；编号 `FK`；剩余额度基准是 `Contract_Payable` − `Fina_HasPayable`；明细字段含 `HasPayableType`、`Description`。

- [ ] **Step 1: 写失败测试**：主/明细分页与筛选、合计、创建 60/40 明细、合计不等/超额/财务期间、编辑保留编号、删除级联、权限。
- [ ] **Step 2-5: TDD 循环并提交**（`feat(server): 付款管理查询与编辑`）。

---

### Task 13: 付款页面

**Files:**
- Create: `QQCPA.Server/Components/Pages/Finance/Payables/PayableList.razor`
- Create: `QQCPA.Server/Components/Pages/Finance/Payables/PayableEdit.razor`
- Modify: `QQCPA.Server/Components/Layout/NavMenu.razor`
- Test: 复用 `FinanceTabBarTests`；页面由 Playwright MCP 覆盖。

- [ ] **Step 1-5: 实现实付/已付两页签、主单+明细编辑页，提交**（`feat(server): 付款管理页面`）。

---

### Task 14: 发票列表查询

**Files:**
- Create: `QQCPA.Server/Features/UC017_Invoice/InvoiceListQuery.cs`
- Create: `QQCPA.Server/Features/UC017_Invoice/InvoiceStatusService.cs`
- Modify: `QQCPA.Server/Program.cs`
- Test: `QQCPA.Server.Tests/Features/UC017_Invoice/InvoiceListQueryTests.cs`

**Interfaces:**
- Consumes: `SageLightDbContext`。
- Produces:
  - `public static class InvoiceStatusService`：常量 `Apply=249, Examination=250, Completed=251, Terminated=252, Abolished=263, Reversed=276`；`const string TableName = "Fina_InvoiceState"`、`const string Type = "Fina_Invoice"`；`List<SysDictionary> Load(SageLightDbContext)`。
  - `public sealed record InvoiceListRequest(string? Keyword, int? ContractId, byte? InstitutionId, int? CustomerId, short? Status, int? InvoicingUserId, DateTime? DateFrom, DateTime? DateTo, int Skip, int Take);`
  - `public sealed record InvoiceListRow(int InvoiceId, string Title, decimal? Amount, string ContractName, string InstitutionName, string CustomerName, string InvoicingUserName, short Status, string StatusName, string InvoiceNumber, string InvoiceCode, DateTime? InvoiceDate);`
  - `InvoiceListQuery`：`ExecuteAsync`、`GetLookupsAsync`。

- [ ] **Step 1: 写失败测试**：关键字/合同/机构/客户/状态/申请人/日期筛选；分页；权限 `004003`。
- [ ] **Step 2-5: TDD 循环并提交**（`feat(server): 发票列表查询`）。

---

### Task 15: 发票编辑服务

**Files:**
- Create: `QQCPA.Server/Features/UC017_Invoice/InvoiceEditService.cs`
- Test: `QQCPA.Server.Tests/Features/UC017_Invoice/InvoiceEditServiceTests.cs`

**Interfaces:**
- Consumes: `InvoiceStatusService`、`AuditLogService`、`SageLightDbContext`。
- Produces:
  - `public sealed record InvoiceEditModel { int InvoiceId; int? ProjectId; int? ContractId; string? Title; decimal? Amount; byte? InstitutionId; int? CustomerId; int? InvoicingUserId; short? Type; string? InvoiceNumber; string? InvoiceCode; DateTime? InvoiceDate; string? Description; string? CompanyName; string? PayTaxesNumber; string? Address; string? PhoneNumber; string? BankNumber; string? AccountNumber; string? OpenBank; short Status; string? TransationGuid; }`
  - `public sealed record InvoiceProjectOption(int ProjectId, string Name, string ProjectNumber, int ContractId, string ContractName);`
  - `public sealed class InvoiceEditService`：`Task<InvoiceEditModel?> LoadAsync(int id)`、`Task<FinanceSaveResult> SaveAsync(InvoiceEditModel, PermissionService, int userId)`、`Task<FinanceDeleteResult> DeleteAsync(int id, PermissionService, int userId)`、`Task<List<LookupItem>> GetInvoicingUsersAsync()`、`Task<List<InvoiceProjectOption>> GetProjectsAsync()`、`Task<List<LookupItem>> GetTypesAsync()`、`Task<List<LookupItem>> GetCustomersAsync()`。

- [ ] **Step 1: 写失败测试**

- `Create_sets_apply_status_and_guid`：新建 → `Status=249`、`TransationGuid` 非空、`CreateUserId` 写入。
- `Create_rejects_amount_over_receivable`：项目应收 100，金额 120 → 错误；项目无应收 → 错误。
- `Create_allows_zero_amount_and_null_project`。
- `Edit_rejects_completed_invoice`：251 → 拒绝；249 → 成功。
- `Delete_rejects_invoice_with_reversal`；`Delete_cleans_flow_history`（种一条 Flow_DealTransation + 意见，删除后为 0）。
- 权限：`004003001` 或 `004003` 的父子组合均通过；都没有则拒绝。

- [ ] **Step 2-5: TDD 循环并提交**（`feat(server): 发票编辑与删除`）。

---

### Task 16: 发票流程适配器

**Files:**
- Create: `QQCPA.Server/Features/UC017_Invoice/InvoiceFlowService.cs`
- Modify: `QQCPA.Server/Program.cs`
- Test: `QQCPA.Server.Tests/Features/UC017_Invoice/InvoiceFlowServiceTests.cs`

**Interfaces:**
- Consumes: Task 3 `FlowEngine`、Task 15 `InvoiceEditService`（或直接 DbContext）。
- Produces: `public sealed class InvoiceFlowService : IFlowDialogOperations, IFlowEntityAdapter`；模块 `004003001`；`SyncStatusAsync` 写 `Fina_Invoice.Status`；`BeforeGotoAsync`/`AfterEnterNodeAsync`/`OnFlowEndedAsync` 返回 null/无操作。

- [ ] **Step 1: 写失败测试**

- `Start_sets_status_249_and_current_node`（FlowID 14）。
- `Goto_to_151_sets_status_251`；`Goto_to_1270_sets_status_263`。
- `IsCurrentHandler_returns_true_for_todo_user`。
- 事务回滚。

- [ ] **Step 2-5: TDD 循环并提交**（`feat(server): 发票流程`）。

---

### Task 17: 发票页面与导航

**Files:**
- Create: `QQCPA.Server/Components/Pages/Finance/Invoices/InvoiceList.razor`
- Create: `QQCPA.Server/Components/Pages/Finance/Invoices/InvoiceEdit.razor`
- Modify: `QQCPA.Server/Components/Layout/NavMenu.razor`
- Test: Playwright MCP（Task 24）覆盖 UI；导航用例追加到 `NavMenuTests`。

- [ ] **Step 1-5: 实现列表/编辑页、流程时间线与 FlowDialog，提交**（`feat(server): 发票管理页面`）。

---

### Task 18: 冲销列表查询

**Files:**
- Create: `QQCPA.Server/Features/UC018_InvoiceReversal/InvoiceReversalListQuery.cs`
- Modify: `QQCPA.Server/Program.cs`
- Test: `QQCPA.Server.Tests/Features/UC018_InvoiceReversal/InvoiceReversalListQueryTests.cs`

**Interfaces:**
- `InvoiceReversalListRequest(string? Keyword, int? ContractId, short? Status, int? CreateUserId, DateTime? DateFrom, DateTime? DateTo, int Skip, int Take)`
- `InvoiceReversalListRow(int ReversalId, string Title, string OriginalInvoiceTitle, decimal Amount, string ContractName, string CustomerName, short Status, string StatusName, string RedInvoiceNumber, string CreateUserName, DateTime? CreateTime)`
- `InvoiceReversalListQuery`：`ExecuteAsync`、`GetLookupsAsync`。

- [ ] **Step 1: 写失败测试**：关键字（Title/Reason/RedInvoiceNumber）、合同、状态、申请人、日期、分页、权限 `004005`。
- [ ] **Step 2-5: TDD 循环并提交**（`feat(server): 发票冲销列表查询`）。

---

### Task 19: 冲销编辑服务与完成动作

**Files:**
- Create: `QQCPA.Server/Features/UC018_InvoiceReversal/InvoiceReversalEditService.cs`
- Create: `QQCPA.Server/Features/UC018_InvoiceReversal/InvoiceReversalCompletionService.cs`
- Modify: `QQCPA.Server/Program.cs`（注册两个服务）
- Test: `QQCPA.Server.Tests/Features/UC018_InvoiceReversal/InvoiceReversalEditServiceTests.cs`

**Interfaces:**
- `InvoiceReversalEditModel { int ReversalId; int? ProjectId; int? ContractId; int OriginalInvoiceId; decimal? Amount; string? Title; string? Reason; string? RedInvoiceNumber; DateTime? RedInvoiceDate; short Status; string? TransationGuid; }`
- `InvoiceReversalEditService`：`LoadAsync`、`SaveAsync`、`DeleteAsync`、`GetReversibleInvoicesAsync(int contractId)`、`Task<string?> ValidateAsync(int invoiceId, int? excludeReversalId)`。
- `InvoiceReversalCompletionService`：`Task<bool> CompleteAsync(string transationGuid, int userId)`。

- [ ] **Step 1: 写失败测试**

- `Validate_rejects_non_completed_invoice`（249）与 `allows_completed`（251）。
- `Validate_rejects_in_flight_reversal`；`allows_after_terminated`（252）。
- `Create_sets_apply_status_and_guid`；`Edit_rejects_completed_reversal`；`Delete_rejects_completed`；`Delete_draft_cleans_flow_history`（249/250 删除后其流程行/意见为 0）。
- `Complete_sets_original_276_and_creates_red_invoice`：金额取负、Title 前缀、Status 251、TransationGuid null、字段复制。
- `Complete_is_idempotent`：第二次返回 false，红字发票仍 1 张。
- `Complete_requires_status_251`：249 时返回 false。
- 事务回滚。

- [ ] **Step 2-5: TDD 循环并提交**（`feat(server): 冲销编辑与完成动作`）。

---

### Task 20: 冲销流程适配器

**Files:**
- Create: `QQCPA.Server/Features/UC018_InvoiceReversal/InvoiceReversalFlowService.cs`
- Modify: `QQCPA.Server/Program.cs`
- Test: `QQCPA.Server.Tests/Features/UC018_InvoiceReversal/InvoiceReversalFlowServiceTests.cs`

**Interfaces:**
- `InvoiceReversalFlowService : IFlowDialogOperations, IFlowEntityAdapter`；模块 `004005001`；`SyncStatusAsync` 在节点 Status 非空时写状态；`OnFlowEndedAsync` 先置 251 再调用 `InvoiceReversalCompletionService.CompleteAsync`。

- [ ] **Step 1: 写失败测试**

- 种一张 251 测试发票 + 新建 249 冲销单 → 启动 Flow 3266 → 流转到 5842 → 再结束（nextNodeId=null）→ 冲销单 251、原发票 276、红字发票 1 张。
- 断言节点 Status 为 NULL 时中间流转不把状态写坏（仍为 249）。
- 事务回滚。

- [ ] **Step 2-5: TDD 循环并提交**（`feat(server): 冲销流程与完成钩子`）。

---

### Task 21: 冲销页面与导航

**Files:**
- Create: `QQCPA.Server/Components/Pages/Finance/Reversals/ReversalList.razor`
- Create: `QQCPA.Server/Components/Pages/Finance/Reversals/ReversalEdit.razor`
- Modify: `QQCPA.Server/Components/Layout/NavMenu.razor`
- Test: `NavMenuTests` 追加冲销链接用例；UI 由 Task 24 覆盖。

- [ ] **Step 1-5: 实现列表/编辑页、项目→发票级联、流程时间线，提交**（`feat(server): 发票冲销页面`）。

---

### Task 22: 测试用例文档

**Files:**
- Create: `docs/QQCPA.Server-测试用例-流程与财务.md`

- [ ] **Step 1: 写用例**

按设计 §8.1 的 TC-FLOW/SUM/COL/PAY/INV/REV/CLEAN 分组，每条含：编号、名称、前置、步骤、预期、测试数据（`ZZTEST-` 前缀/参照项目 ID）、清理方式。

- [ ] **Step 2: 提交**（`docs: 流程与财务测试用例`）。

---

### Task 23: Playwright MCP 全流程走查与数据清理

**Files:**
- Modify: `docs/QQCPA.Server-测试用例-流程与财务.md`（记录实际结果/证据）
- Create: `docs/screenshots/2026-12-13-*.png`

- [ ] **Step 1: 构建并启动服务**

```bash
dotnet build QQCPA.Server/QQCPA.Server.csproj
dotnet run --project QQCPA.Server --no-build
```
确认 `http://localhost:5002/login` 返回 200；用 `browser_navigate` 打开 `/dev-login?user=liujw`。

- [ ] **Step 2: 按 TC 分组执行**

每组：操作 → 断言页面文本/金额/状态 → 截图 → 在用例文档记录「通过/失败 + 证据」。重点覆盖 Review Focus 六项。

- [ ] **Step 3: 清理测试数据**

按设计 §8.3 的清理 SQL 模板执行，复查 `ZZTEST-%` 计数为 0、流程历史/意见为 0、参照项目/发票状态未被改变。

- [ ] **Step 4: 最终验证**

```bash
dotnet build QQCPA.Server/QQCPA.Server.csproj
dotnet test QQCPA.Server.Tests/QQCPA.Server.Tests.csproj
```
Expected: 0 错误、0 警告；全部测试通过。

- [ ] **Step 5: 提交**

```bash
git add docs/QQCPA.Server-测试用例-流程与财务.md docs/screenshots
git commit -m "test(server): 流程与财务 Playwright MCP 验收记录"
```

---

## Self-Review

**Spec coverage:** 流程进度（Task 3/4/5）、项目财务总表（Task 6/7）、收款（8/9/10/11）、付款（12/13）、发票（14/15/16/17）、冲销（18/19/20/21）、测试（22/23）；数据/索引（1/2）。无遗漏。

**Type consistency:** 列表 Request/Row/服务签名在各 Task 首次定义后，后续页面只引用；`FinanceSaveResult`/`FinanceDeleteResult` 复用 Task 10 定义；`InvoiceStatusService` 常量在 Task 14 定义、15/16/19/20 引用；`FlowEngine`/`IFlowEntityAdapter` 在 Task 3 定义、16/20 引用。

**Review Focus tests:** 触发器（10/13）、冲销 NULL 状态（20）、超额（9/13）、发票边界（15）、权限组合（7/11/18/21）、无当前节点（5）。

**Proportion:** 计划以文件/接口/测试名为主，未抄写实现体。
