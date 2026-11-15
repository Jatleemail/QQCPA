# 发票冲销功能实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 财务管理下新增"发票冲销"菜单（模块 004005），可对已开具完成的发票发起冲销审批流程，流程结束后原发票标记"已冲销"并自动生成负数红字发票。

**Architecture:** 新表 `Fina_InvoiceReversal` 作冲销台账；复用通用流程引擎（Flow_FormType 模块 004005001 → Flow_BaseInfo → Flow_Node 三节点）；流程结束钩子在 `FlowWindow.ExecuteGoto` 调 `InvoiceReversalService.CompleteReversal` 完成业务动作。UI 复刻 InvoiceListPage / InvoiceWindow 模式。

**Tech Stack:** .NET 9 WPF + DevExpress 26.1.4 + EF Core (SQL Server)，xUnit（QQCPA.UITests，BackendSession 后端直测）。

**Spec:** docs/superpowers/specs/2026-11-12-invoice-reversal-design.md（本计划的设计依据，执行时同读）

## Global Constraints

- DevExpress 一律 26.1.4（浮动 26.1.* 会漂到未注册版本导致试用弹窗卡死测试）。
- `database/*.sql` 必须 UTF-8 带 BOM（无 BOM 中文注释会静默吞掉下一行）。
- 全解决方案构建/测试前：停掉 FileServer（锁自身 exe 使构建失败），确认无 QQCPA.exe 进程。
- 测试用 `BackendSession.LoginAsTestUser()` 登录（账号 liujw），走真实数据库。
- 状态值沿用 Fina_InvoiceState 字典：249申请/250审核/251完成/252终止/263作废，新增 **276 已冲销**；冲销台账 Status 直接复用 249/250/251/252。
- 流程节点脚本一律 `IsCreateNumber = 0`，审批人（Roles/Users）留空由管理员在 WorkflowPage 配置。

## Review Focus

- **重复冲销**：同一发票被两个并发冲销申请锁定 → 保存时 ValidateReversal 必须挡住；CompleteReversal 幂等（二次调用不重复生成负数发票）。
- **金额为负/零**：金额不可为负或 0；发票下拉不得出现已是负数的红字发票（Status==251 但 Amount<0）。
- **Title 超长**：原发票 Title 47 字 + "【冲销】"前缀 = 截断逻辑必须有测试钉死 50 字符上限。
- **冲销中删除/作废原发票**：原发票不存在时 CompleteReversal 不崩、不生成孤儿负数发票。
- **流程终止/退回后的再冲销**：冲销申请走 252 终止后，原发票必须能再次发起新冲销（ValidateReversal 只拦截 249/250/251 状态的存量冲销）。

---

### Task 1: 数据库脚本（表/字典/菜单/流程种子）

**Files:**
- Create: `database/invoice-reversal.sql`

**Interfaces:**
- Produces: 表 `dbo.Fina_InvoiceReversal`（列名见 Step 1）、字典值 276、模块 004005、表单类型 004005001、流程"发票冲销流程"及三节点。后续所有任务依赖这些数据库对象。

- [ ] **Step 1: 写脚本**

照抄 `database/proj-report-menu.sql` 的事务 + IF NOT EXISTS 幂等模式（UTF-8 带 BOM）。内容：
1. 建表 `Fina_InvoiceReversal`：`ReversalID INT IDENTITY(1,1) PRIMARY KEY, Title NVARCHAR(200) NOT NULL, OriginalInvoiceID INT NOT NULL, ContractID INT NULL, Amount DECIMAL(18,2) NOT NULL, Reason NVARCHAR(500) NOT NULL, RedInvoiceNumber NVARCHAR(50) NULL, RedInvoiceDate DATE NULL, TransationGUID VARCHAR(50) NULL, Status SMALLINT NOT NULL, CreateUserID INT NULL, CreateTime SMALLDATETIME NULL`。
2. `Sys_Dictionary` 追加 `TableName='Fina_InvoiceState', Type='Fina_Invoice'`，Value=276，Name=N'已冲销'（先 IF NOT EXISTS 判重）。
3. `Sys_Module` 插 `004005`：ParentModuleID='004'，NavigateUri='FinanceManagement/InvoiceReversalListPage.xaml'，isListMenu=1，Sort=340；`Sys_RoleModule` 从 `004003` 复制权限（模式同 proj-report-menu.sql:14-21）。
4. `Flow_FormType` 插 ModuleID='004005001'、FormTypeName=N'发票冲销'；`Flow_BaseInfo` 插 FlowName=N'发票冲销流程'、Version=1、Flag=1；`Flow_Node` 三行：发起冲销申请(IsStartNode=1, Status=249, Sort=1) → 财务审核(Status=250, Sort=2) → 总经理审批(Status=251, Sort=3, NextNode=NULL)。所有节点 CirculationMethod=215、CirculationRule=211、IsCreateNumber=0、Roles/Users 留空；NextNode 用变量串起 1→2→3。注意 FlowNode 主键 Identity 需先插前两行取 @@IDENTITY 再 UPDATE。

- [ ] **Step 2: 执行并验证**

Run: `sqlcmd -S <服务器> -d <库> -i database/invoice-reversal.sql`（连接串从 QQCPA App.config / 测试配置取），然后 `sqlcmd ... -Q "SELECT COUNT(*) FROM Fina_InvoiceReversal; SELECT ModuleID FROM Sys_Module WHERE ModuleID='004005'"`。
Expected: 表存在、模块/表单类型/流程/节点各 1 行。

- [ ] **Step 3: Commit**

```bash
git add database/invoice-reversal.sql
git commit -m "feat(finance): 发票冲销表/字典/菜单/流程种子脚本"
```

### Task 2: EF 模型与状态常量

**Files:**
- Create: `QQCPA/Models/FinaInvoiceReversal.cs`
- Modify: `QQCPA/Data/SageLightDbContext.cs`（DbSet，模式同 FinaInvoices）
- Modify: `QQCPA/Services/InvoiceStatusService.cs:30`（新增 Reversed = 276）
- Test: `QQCPA.UITests/InvoiceReversalServiceTests.cs`（本任务先建骨架）

**Interfaces:**
- Produces: `FinaInvoiceReversal`（属性：`int ReversalId, string Title, int OriginalInvoiceId, int? ContractId, decimal Amount, string Reason, string? RedInvoiceNumber, DateTime? RedInvoiceDate, string? TransationGuid, short Status, int? CreateUserId, DateTime? CreateTime`，Table "Fina_InvoiceReversal"）；`DbSet<FinaInvoiceReversal> FinaInvoiceReversals`；`InvoiceStatusService.Reversed`。

- [ ] **Step 1: 写失败测试**（新建 InvoiceReversalServiceTests，构造函数模式抄 ContractFinanceServiceTests.cs:17-22：TestConfigBootstrap.Ensure + BackendSession.LoginAsTestUser）

```csharp
[Fact(DisplayName = "TC-REV-00 字典与映射冒烟")]
public void Model_And_Dictionary_Smoke()
{
    using var db = new SageLightDbContext();
    var dict = InvoiceStatusService.Load(db).Single(d => d.DictionaryId == InvoiceStatusService.Reversed);
    Assert.Equal("已冲销", dict.Name);
    Assert.Empty(db.FinaInvoiceReversals.AsNoTracking().Where(r => r.Title == "UITEST_NO_SUCH"));
}
```

- [ ] **Step 2: 跑测试确认失败**（模型/常量未建）　Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~InvoiceReversalServiceTests"`　Expected: FAIL（Reversed/FinaInvoiceReversals 不存在）
- [ ] **Step 3: 实现**——建模型（列名映射风格照抄 FinaInvoice.cs：`[Column("ReversalID")]` 等）、DbSet、`InvoiceStatusService.Reversed = 276` 常量（注释同款风格）
- [ ] **Step 4: 跑测试确认通过**　Expected: PASS
- [ ] **Step 5: Commit**　`git add -A && git commit -m "feat(finance): FinaInvoiceReversal 模型与已冲销状态常量"`

### Task 3: InvoiceReversalService（校验/可选发票/冲销完成）

**Files:**
- Create: `QQCPA/Services/InvoiceReversalService.cs`
- Test: `QQCPA.UITests/InvoiceReversalServiceTests.cs`

**Interfaces:**
- Consumes: Task 2 的模型与常量。
- Produces（全部 static，供窗口与 FlowWindow 调用）:
  - `string? ValidateReversal(SageLightDbContext db, int invoiceId, int? excludeReversalId)` — null=可冲销
  - `List<FinaInvoice> ListReversibleInvoices(SageLightDbContext db, int contractId)` — 该合同下 Status==251 且 Amount>0 且无 249/250/251 冲销在途
  - `bool CompleteReversal(SageLightDbContext db, string transationGuid)` — 幂等；true=本次完成动作

- [ ] **Step 1: 写失败测试**（构造函数里种一张 Status=251 的发票 + 关联合同，模式抄 ContractFinanceServiceTests）

测试用例（每个一个 Fact）：
- TC-REV-01 `ValidateReversal`：251 发票→null；249 发票→错误；251 但已有在途冲销(249)→错误；在途冲销改 252 终止后→null；excludeReversalId 排除自身。
- TC-REV-02 `ListReversibleInvoices`：合同下 251/249/负数(251, Amount=-100)/已在途 各一张 → 只含 251 正数那张。
- TC-REV-03 `CompleteReversal`：对种好的冲销行（Status=251、关联 251 发票）调用 → 返回 true；原发票 Status==276；新 FinaInvoice：Amount==-原金额、Status==251、TransationGuid==null、InvoiceCode/InvoiceNumber==null、Title=="【冲销】"+原名（超 50 截断）、CustomerId/ContractId/Type/InstitutionId/CompanyName/PayTaxesNumber/Address/PhoneNumber/BankNumber/AccountNumber/OpenBank/InvoiceDate 与原票一致。
- TC-REV-04 幂等：TC-REV-03 后再次调用 → false 且不产生第二张负数发票。
- TC-REV-05 原发票被删：`_db.FinaInvoices.Remove` 原票后调用 → false 不崩。

- [ ] **Step 2: 跑测试确认全部失败**　Expected: FAIL（类不存在）
- [ ] **Step 3: 实现**

要点：`CompleteReversal` 内部 —— 按 TransationGuid 取冲销行；若已无 Status==251 或已生成过（查 `FinaInvoices.Any(i => i.ContractId==reversal.ContractId && i.Amount<0 && i.Description 含台账号)`，更简单：完成时往冲销行的 Reason 不动、用 `RedInvoiceNumber` 是否已写? 不可靠——**用查重键：负数发票 Description 存 $"REVERSAL:{reversalId}"`，幂等判断 `FinaInvoices.Any(i => i.Description == $"REVERSAL:{reversalId}")`）；Title 前缀 `"【冲销】"` + 原 Title，`Length > 50` 截断；负数发票 `CreateTime=DateTime.Now, CreateUserId=Session.CurrentUser?.UserId`；一个 `db.SaveChanges()` 完成全部写入。

- [ ] **Step 4: 跑测试确认通过**　Expected: PASS
- [ ] **Step 5: Commit**　`git commit -m "feat(finance): 发票冲销服务（校验/可选发票/冲销完成生成负数红字发票）"`

### Task 4: 流程引擎接入（SyncRecordStatus + 完成钩子 + 字典豁免）

**Files:**
- Modify: `QQCPA/Services/WorkflowConfigService.cs:27,113-114`（新增 `ReversalFormTypeModuleId = "004005001"` 常量；`IsInvoiceModule` 同时匹配两者）
- Modify: `QQCPA/Views/ProjectManagement/FlowWindow.xaml.cs:473`（完成钩子）、`:668-671`（SyncRecordStatus case）、GenerateNumbersIfNeeded 豁免随 IsInvoiceModule 扩展自动生效
- Test: `QQCPA.UITests/WorkflowConfigServiceTests.cs`（若无此文件则新建）

**Interfaces:**
- Consumes: Task 3 的 `InvoiceReversalService.CompleteReversal(db, transationGuid)`。
- Produces: `WorkflowConfigService.ReversalFormTypeModuleId`；FlowWindow 对 004005001 的状态写回与结束钩子。

- [ ] **Step 1: 写失败测试**：`IsInvoiceModule(WorkflowConfigService.ReversalFormTypeModuleId)` 为 true；`IsInvoiceModule("003002001")` 仍为 false。
- [ ] **Step 2: 确认失败** → **Step 3: 实现**
  - WorkflowConfigService：加常量，`IsInvoiceModule` 改为 `moduleId == InvoiceModuleId || moduleId == ReversalFormTypeModuleId`（OrdinalIgnoreCase）。
  - FlowWindow.SyncRecordStatus switch 加 `case WorkflowConfigService.ReversalFormTypeModuleId: var rev = _db.FinaInvoiceReversals.FirstOrDefault(r => r.TransationGuid == transationGuid); if (rev != null) rev.Status = status; break;`
  - FlowWindow.ExecuteGoto 在第二次 `_db.SaveChanges()`（473 行）之后加：`if ((!nextNodeId.HasValue || nextNodeId.Value <= 0) && string.Equals(_moduleId, WorkflowConfigService.ReversalFormTypeModuleId, StringComparison.OrdinalIgnoreCase)) InvoiceReversalService.CompleteReversal(_db, _transationGuid);` — **不得**放进 SyncRecordStatus（ExecuteStart/ExecuteBack 也会调它）。
- [ ] **Step 4: 跑测试确认通过**（含 Task 3 全量回归）
- [ ] **Step 5: Commit**　`git commit -m "feat(finance): 流程引擎接入发票冲销（状态写回与流程结束钩子）"`

### Task 5: InvoiceReversalWindow（冲销窗口）

**Files:**
- Create: `QQCPA/Views/FinanceManagement/InvoiceReversalWindow.xaml` + `.xaml.cs`
- Test: `QQCPA.UITests/InvoiceReversalWindowTests.cs`

**Interfaces:**
- Consumes: `RealCollectionSplitService.GetProjectOptions(db)`、`InvoiceReversalService.ValidateReversal/ListReversibleInvoices`、`FlowWindow(moduleId, isStart, transationGuid, serviceTypeId, businessName)`、`FlowHistoryService/FlowProgressBuilder`（流程进度区照抄 InvoiceWindow.xaml.cs:232-324）。
- Produces: 构造函数 `InvoiceReversalWindow(FinaInvoiceReversal? item = null, string moduleCode = "")`。

- [ ] **Step 1: 写失败测试**（[Collection("QQCPA App")] + BackendSession；种 251 发票）：
  - TC-RW-01：`new InvoiceReversalWindow(item: null, moduleCode: "004005")` 构造不崩，`CmbProject` ItemsSource 非空（STA 线程跑，模式参考 InvoiceWindowTests）。
  - TC-RW-02：选中种好数据的项目的合同后，发票下拉经 `ListReversibleInvoices` 只含那张 251 发票（断言经服务，窗口只做绑定冒烟）。
- [ ] **Step 2: 确认失败** → **Step 3: 实现**

XAML 复刻 InvoiceWindow 布局（DXWindow + 工具栏 新增/修改/删除/保存/取消），字段：*项目(CmbProject)、*发票(CmbInvoice，DisplayMember=Title，编辑态下选项目后按 `ListReversibleInvoices(_db, option.ContractId)` 装载)、冲销金额 TxtAmount(选发票后自动带出正数金额)、*冲销事由 TxtTitle、*冲销原因 TxtReason、红字发票号 TxtRedInvoiceNumber、红字日期 DatRedInvoiceDate、状态只读文本。保存逻辑（ToolbarSave_Click）：
1. 必填：项目/发票/事由/原因；金额必须 >0。
2. `InvoiceReversalService.ValidateReversal(_db, invoiceId, _editItem?.ReversalId)` 非空则弹窗返回。
3. 新增：`new FinaInvoiceReversal { Status=InvoiceStatusService.Apply, TransationGuid=Guid.NewGuid().ToString().ToUpperInvariant(), CreateTime=DateTime.Now, CreateUserId=Session.CurrentUser?.UserId }`，填表保存后立即 `new FlowWindow(WorkflowConfigService.ReversalFormTypeModuleId, isStart:true, reversal.TransationGuid, null, "发票冲销"){Owner=this}.ShowDialog()`（照抄 InvoiceWindow.OpenFlowWindow 的 IsSuccess* 后重载逻辑）。
4. 流程进度条/启动/流转按钮照抄 InvoiceWindow 的 RefreshFlowState/UpdateFlowButtons/HasFlowHistory，只是把 FinaInvoice 换成 FinaInvoiceReversal、按钮可见条件 `Status == InvoiceStatusService.Apply`。

- [ ] **Step 4: 跑测试确认通过**　- [ ] **Step 5: Commit**　`git commit -m "feat(finance): 发票冲销窗口（项目→发票联动、发起流程）"`

### Task 6: InvoiceReversalListPage + 菜单接线

**Files:**
- Create: `QQCPA/Views/FinanceManagement/InvoiceReversalListPage.xaml` + `.xaml.cs`
- Create: `QQCPA/Services/InvoiceReversalListQueryService.cs`（照抄 InvoiceListQueryService 的 raw-SQL EntityServerModeSource 模式）+ Create: `QQCPA/Models/InvoiceReversalListRow.cs`（照抄 InvoiceListRow.cs）
- Modify: `QQCPA/MainWindow.xaml.cs:317-343`（ResolvePage case）+ `:37-65`（ModuleDevExpressIcons["004005"]）+ `QQCPA/DataConfig.xml:121-128`（PageModuleID 加 InvoiceReversalListPage=004005）
- Test: `QQCPA.UITests/FinanceManagementNavTests.cs`（追加用例）

**Interfaces:**
- Consumes: Task 5 的 InvoiceReversalWindow。
- Produces: 页面 `QQCPA.Views.FinanceManagement.InvoiceReversalListPage`，菜单 004005 可导航。

- [ ] **Step 1: 写失败测试**：导航冒烟——登录后经 TestNavigator 切到模块 004005，页面类型解析为 InvoiceReversalListPage（模式抄 FinanceManagementNavTests 现有用例）。
- [ ] **Step 2: 确认失败** → **Step 3: 实现**

列表列：冲销事由(Title，超链开 InvoiceReversalWindow)、原发票项目(OriginalInvoiceTitle)、冲销金额、合同名、付款单位、状态(StatusName，字典 Fina_InvoiceState)、红字发票号、申请人、申请日期。筛选面板：关键字/项目/状态(InvoiceStatusService.Load)/申请人/日期。工具栏权限 `Session.Can*(Session.CurrentModuleId)`。Row DTO SQL：`Fina_InvoiceReversal` LEFT JOIN Fina_Invoice/Sys_Dictionary(Fina_InvoiceState)/Sys_User/Contract_BaseInfo/Cust_Organization，DefaultSorting 按 ReversalID DESC。Loaded/Unloaded 的 EntityServerModeSource 释放生命周期照抄 InvoiceListPage.xaml.cs:41-72。

- [ ] **Step 4: 跑测试确认通过**（全量 `dotnet test QQCPA.UITests` 回归）
- [ ] **Step 5: Commit**　`git commit -m "feat(finance): 发票冲销列表页与菜单接线"`

### Task 7: 全分支收尾

- [ ] `dotnet test QQCPA.UITests` 全量绿；手动启动 QQCPA.exe 走一遍：菜单 004005 → 发起冲销 → FlowWindow 推进三节点到结束 → 验证原发票变已冲销、负数发票出现在发票管理列表（金额负数）。
- [ ] 按 superpowers:finishing-a-development-branch 流程处理合并。
