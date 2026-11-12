# 发票金额不得超过项目应收金额（InvoiceWindow）

日期：2026-11-12
状态：已确认（用户选定推荐方案）

## 意图

在发票窗口（`InvoiceWindow`）新增或增加开票金额时，金额不得超过所选项目（`CmbProject`）对应的应收金额合计，防止开票超额。

## 背景 / 现状

- `InvoiceWindow.ToolbarSave_Click` 目前对金额没有任何业务校验。
- 应收金额存于 `ContractReceiveable` 表（ReceiveableTabControl 中 `txtAmount` 编辑的实体），每条含 `ProjectId`/`Amount`；一个项目可有多条应收记录，口径为**该项目的合计**。
- `Fina_Invoice` 表只有 `ContractId`、无 ProjectId，数据库层面无法追溯发票归属项目；项目选择只存在于窗口会话中。因此校验按**单张发票**口径：保存时用当前所选项目。

## 规则（已确认口径：单张校验，不累计）

保存时（新增与修改同路径）：

1. 若 `CmbProject` 已选项目：
   - 取 `Σ ContractReceiveable.Amount WHERE ProjectId = 所选项目`；
   - 项目无应收记录或合计为空/0 → 阻止保存，提示"该项目无应收金额"；
   - 本次开票金额 > 合计 → 阻止保存，提示"开票金额 X 不能超过项目应收金额 Y"。
2. 未选项目：不触发本校验（沿用现有必填校验逻辑，不额外强制选项目）。
3. 金额为空/非数字：沿用现状（解析失败按 0 处理后再走本校验，0 ≤ 应收即可通过）。

## 非目标

- 不做累计口径校验（该合同历史发票合计 vs 应收合计）——发票表无项目字段，口径无法按项目落地；如将来需要，按合同口径另立需求。
- 不修改 `Fina_Invoice` 表结构。

## 实现要点

- 校验逻辑放 `ContractFinanceService`（如 `ValidateInvoiceAmount(SageLightDbContext db, int projectId, decimal? amount)`），返回错误文案或 null，便于单测与 UI 复用。
- `InvoiceWindow.ToolbarSave_Click` 在保存前调用；错误时 MessageBox 提示并 return。
- UI 测试：沿用 `QQCPA.UITests/InvoiceWindowTests.cs` 的 STA + BackendSession 模式，新增用例覆盖"超额被阻止/未超额通过/无应收被阻止"。

## 方案取舍

- **单张校验（选定）**：严格按用户字面需求，改动小，无需表结构变更。
- **按合同累计校验（否决）**：发票表无 ProjectId，累计只能按合同口径，与"所选项目"不符；用户已确认单张口径。
