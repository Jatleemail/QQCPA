# 发票冲销功能设计

日期：2026-11-12　分支：feat/project-centric-contract

## 意图与背景

发票开错、项目变更或客户退票时，需要对已开具完成的发票做冲销（红冲）。税务与财务上的通常做法：原发票标记为"已冲销"，同时生成一张负数金额的红字发票冲减收入。目前系统（QQCPA 与老系统 SageLight）完全没有冲销/红字/负数发票功能，属全新建设。

用户需求：
1. 财务管理（模块 004）下新增二级菜单"发票冲销"（新模块编码 **004005**）。
2. 新页面复用 InvoiceListPage 的列表形态，列出冲销申请记录；发票冲销只能针对**流程已走完（状态 251 开具完成）**的发票发起。
3. 冲销走新的"发票冲销流程"（通用流程引擎 Flow_FormType/Flow_BaseInfo/Flow_Node，表单类型模块 **004005001**）。
4. 新窗口参考 InvoiceWindow：先选项目，再从该项目下已完成发票中选一张冲销。

## 目标

- 从"发票冲销"菜单可发起、查看、跟踪冲销申请及其审批流程。
- 冲销流程走完后：原发票状态 → 已冲销（新字典值 **276**），并自动生成一张**负数金额**的红字发票记录（状态 251），保留收入冲减的完整台账。
- 已冲销的发票不可再次发起冲销（入口过滤 + 服务层并发校验）。发票目前没有按 InvoiceId 的核销引用链路（收款/核销按 ContractId 关联），"不可再被核销引用"暂无落点，视为结构性满足。

## 非目标

- 不对接税务开票系统/电子发票平台（红字发票号由用户手工录入或后补）。
- 不改造财务总表统计口径（负数发票天然参与 SUM，无需特殊处理；利润列当前已隐藏）。
- 不做部分冲销（一张发票只能整体冲销，金额不可拆分）。
- 冲销审批待办本版不进发票待办列表（InvoiceTodoService 不动），只能从"发票冲销"页面进入处理；后续有需要再扩展。

## 方案（已选）

**方案 A（选定）：独立冲销台账表 + 负数红字发票记录。**
新增 `Fina_InvoiceReversal` 表记录冲销申请（原因、关联原发票、流程 GUID、状态）；流程结束时原发票写 276、生成负数 Fina_Invoice。台账完整、可审计、原发票历史不被改写。
- 权衡：多一张表和一个流程写回分支，但这些正是流程引擎的标准扩展点。

**方案 B（否决）：只在 Fina_Invoice 上加"已冲销"状态，无独立台账。** 实现最简，但冲销原因、申请人、审批意见无处安放，无法回答"这张发票为什么被冲了"。
**方案 C（否决）：冲销即修改原发票为负数。** 毁掉原始开票记录，审计不可接受。

## 详细设计

### 1. 数据库（database/ 下新增 SQL 脚本，UTF-8 BOM）

```sql
-- 字典：发票状态追加 已冲销=276（TableName='Fina_InvoiceState', Type='Fina_Invoice'）
-- 冲销表
CREATE TABLE Fina_InvoiceReversal (
  ReversalId INT IDENTITY PRIMARY KEY,
  Title NVARCHAR(200) NOT NULL,        -- 冲销事由（列表显示列）
  OriginalInvoiceId INT NOT NULL,       -- FK Fina_Invoice.InvoiceId
  ProjectId INT NULL,                   -- 冗余，列表过滤用
  Amount DECIMAL(18,2) NOT NULL,        -- 冲销金额（正数存储，展示时带"冲减"语义）
  Reason NVARCHAR(500) NOT NULL,        -- 详细冲销原因
  RedInvoiceNumber NVARCHAR(50) NULL,   -- 红字发票号（可后补）
  RedInvoiceDate DATE NULL,
  TransationGUID UNIQUEIDENTIFIER NULL, -- 流程关联，同 Fina_Invoice 模式
  Status SMALLINT NOT NULL,             -- 复用发票状态值：249申请/250审核/251完成/252终止
  CreateUserID ..., CreateTime SMALLDATETIME ...  -- 遵循库内惯例：CreateTime，无 Modify 列
);
-- 菜单：Sys_Module 插 004005（ParentModuleID='004', NavigateUri='FinanceManagement/InvoiceReversalListPage'）
--       Sys_RoleModule 权限从 004003 复制
-- 流程：Flow_FormType(ModuleId='004005001') + Flow_BaseInfo'发票冲销流程'
--       + Flow_Node：发起冲销申请(Status=249, 起始节点) → 财务审核(Status=250) → 总经理审批(Status=251, NextNode 空=流程结束)
--       审批人 Roles/Users 由管理员在 WorkflowPage 界面配置，脚本只建结构
```

负数发票生成规则：复制原发票的 ContractId/CustomerId/InstitutionId/Type/单位名称/税号/地址/电话/开户行/银行账号/账户号/开票日期（Fina_Invoice 没有 ProjectId 列，项目关联只体现在 ContractId 与 Title 上），金额取负（-Amount），Title = "【冲销】+ 原发票项目名"（**截断到 50 字符**，Title 列 StringLength=50），Status = 251（生成即完成，不再走流程），TransationGUID 为空（无流程），InvoiceCode/InvoiceNumber 留空（红字发票号记在冲销台账上，避免列表同号混淆）。需要新增 EF 模型 `FinaInvoiceReversal` 并在 `SageLightDbContext` 注册 DbSet。

流程启动方式（照抄 InvoiceWindow 模式）：冲销窗口保存时只创建 Fina_InvoiceReversal 行并生成 TransationGUID，然后打开通用流程窗口 `FlowWindow("004005001", isStart: true, reversal.TransationGuid, serviceTypeId: null, businessName: "发票冲销")` —— 起始 Flow_DealTransation 行由 FlowWindow.ExecuteStart 插入，冲销窗口不自己插流程行。

流程结束钩子：`FlowWindow.ExecuteGoto` 在第二次 SaveChanges 之后、当 `nextNodeId == null`（用户选"流程已完成"）且 FormType.ModuleId == "004005001" 时调用 `InvoiceReversalService.CompleteReversal(db, reversalId)`；**不要**放进 SyncRecordStatus（该方法在 ExecuteStart/ExecuteBack 也会被调用，且终节点自身 Status=251 会经现有机制写回，无需重复处理）。

### 2. 客户端

- **InvoiceReversalListPage**（Views/FinanceManagement/，参考 InvoiceListPage）：DevExpress Grid 列——冲销事由、原发票项目（超链开冲销窗口）、冲销金额、项目、申请人、状态、红字发票号、申请日期；筛选面板（关键字/项目/状态/申请人/日期）；工具栏新增/修改/删除按 `Session.Can*(004005)` 控制；只列出冲销记录，行点击打开冲销窗口看详情和流程。
- **InvoiceReversalWindow**（参考 InvoiceWindow）：字段——*项目下拉（复用 `RealCollectionSplitService.GetProjectOptions`，用户直接选项目名称；系统已改为项目为核心、项目自动生成对应合同即项目↔合同一一对应，故发票下拉按所选项目的 ContractId 过滤即等价于按项目过滤：Status=251 且未在未终止冲销记录中。历史遗留的多项目共享合同数据中可能出现兄弟项目发票，选错由"冲销事由/原因"必填与发票明细回显兜底）、冲销金额（默认原发票金额）、*冲销事由、*冲销原因、红字发票号/日期（可空）、状态（只读）。保存即建台账行 + 打开 FlowWindow 启动流程（见上）。
- **MainWindow**：`ResolvePage` 加 case → `InvoiceReversalListPage`（NavigateUri 按库内惯例带 .xaml 后缀）；`ModuleDevExpressIcons` 加 004005 图标（如 bo_remove.svg 系）。
- **FlowWindow**：`SyncRecordStatus` 加 case `"004005001"` → 写 `Fina_InvoiceReversal.Status`；`ExecuteGoto` 加流程结束钩子调 `InvoiceReversalService.CompleteReversal(db, reversalId)`（原发票 Status=276 + 插入负数 Fina_Invoice，封装在服务里便于测试）；`GenerateNumbersIfNeeded` 的发票模块豁免扩展覆盖 004005001（或种子脚本一律 IsCreateNumber=0）。
- **WorkflowConfigService**：`IsInvoiceModule` 扩展匹配 "004005001"，使管理员在 WorkflowPage 配置冲销流程节点时能选到 Fina_InvoiceState 状态字典（否则会错误落到项目状态字典）。

### 3. 校验规则

- 冲销窗口的发票下拉只显示 Status=251 且原发票 Id 不在（未终止的冲销记录）中的发票 —— 从入口杜绝重复冲销。
- 保存冲销申请时再校验一次（防止并发下重复冲销）：`InvoiceReversalService.ValidateReversal(db, invoiceId, excludeReversalId)`。
- 负数发票不参与 `ValidateInvoiceAmount` 上限校验（该校验仅用于正常开票保存路径）。

### 4. 测试

- `InvoiceReversalServiceTests`：冲销完成动作（原发票 276、负数发票生成、金额取负、字段复制）、重复冲销校验。
- `InvoiceReversalWindowTests`：项目→发票联动、必填校验、保存启动流程（BackendSession 后端直测模式，遵循本机无合成输入的约束）。
- `FinanceManagementNavTests` 模式复用：新菜单导航冒烟。

## 约束

- DevExpress 固定 26.1.4；脚本必须 UTF-8 带 BOM（sqlcmd 中文注释坑）。
- FileServer 运行中不可全解决方案构建；跑测试前关闭 QQCPA.exe。
- 流程节点/审批人配置走既有 WorkflowPage 管理界面，不在本次代码里写死审批人。

## 留给实现的细节

- 红字发票的"类型"字段值（沿用原发票类型 vs 新增"红字发票"字典类型）——实现时看 InvoiceType 字典现状再定，倾向沿用原类型+标题前缀区分。
- 冲销金额是否允许小于原发票金额（部分红冲）——本版按整体冲销实现，金额默认等于原发票金额且允许改小（负数发票按实际冲销金额生成），下不为例外做校验阻断。
