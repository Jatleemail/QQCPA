# 发票金额不得超过项目应收金额 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** InvoiceWindow 保存发票时，若已选项目，开票金额不得超过该项目应收记录（Contract_Receiveable）的金额合计。

**Architecture:** 校验逻辑放 `ContractFinanceService.ValidateInvoiceAmount`（读库算合计、返回错误文案），`InvoiceWindow.ToolbarSave_Click` 保存前调用并弹 MessageBox 阻止。UI 测试用 STA + RaiseEvent + MessageBoxWatcher 模式，走"修改已有发票"路径避开保存后的流程弹窗。

**Tech Stack:** WPF + DevExpress 26.1.4（钉死，勿浮动）、EF Core、xUnit（QQCPA.UITests）。

**Spec:** `docs/superpowers/specs/2026-11-12-invoice-amount-vs-receivable-design.md`

## Global Constraints

- DevExpress 引用必须保持 26.1.4 版本钉死（浮动会漂到未注册的 26.1.5 导致 DX1000/DX1001 及登录弹窗卡死）。
- 跑 QQCPA.UITests 前不能有 QQCPA.exe 在运行；全解决方案构建前不能有 FileServer 在运行（锁自身 exe）。
- 新增 .cs 文件如含中文注释，保存必须带 UTF-8 BOM（否则 PowerShell/sqlcmd 场景按 GBK 解码；本仓库编译不受影响，但保持一致）。
- 不修改 `Fina_Invoice` 表结构。

## Review Focus

- 未选项目（CmbProject.EditValue 为 null）→ 不校验，保存照常通过。
- 项目无任何应收记录 → 阻止保存，提示"该项目无应收金额，不能开票"。
- 金额框为空/非数字 → 解析为 0，0 ≤ 应收，应通过校验（沿用现状语义）。
- 多条应收记录取合计（如 100 + 50.30 = 150.30），单看任一条都会误判。
- 修改已有发票与新增同一条校验路径；金额改小到不超限时应能正常保存。

---

### Task 1: ContractFinanceService.ValidateInvoiceAmount 后端校验

**Files:**
- Modify: `QQCPA/Services/ContractFinanceService.cs`（应收 region 内追加方法）
- Test: `QQCPA.UITests/ContractFinanceServiceTests.cs`

**Interfaces:**
- Produces: `public static string? ValidateInvoiceAmount(SageLightDbContext db, int? projectId, decimal? amount)` — 返回错误文案或 null（通过）。规则：
  - `projectId == null` → 返回 null（未选项目不校验）；
  - `db.ContractReceiveables.Where(r => r.ProjectId == projectId)` 为空 → 返回 `"该项目无应收金额，不能开票"`；
  - 合计（`Amount` 为 null 的行按 0 计）`< amount ?? 0` → 返回 `$"开票金额 {(amount ?? 0):F2} 不能超过项目应收金额 {sum:F2}"`；
  - 否则返回 null。

- [ ] **Step 1: 写失败测试（加进 ContractFinanceServiceTests，沿用其 fixture 合同与 Dispose 清理）**

```csharp
[Fact(DisplayName = "TC-CFS-06 开票金额不得超过项目应收合计")]
public void ValidateInvoiceAmount_AgainstProjectReceivableSum()
{
    var projectId = _contractId; // 无 FK 约束，直接用 fixture id 当测试项目号即可
    ContractFinanceService.SaveReceiveable(new ContractReceiveable
    {
        ContractId = _contractId, ProjectId = projectId, Title = "应收A", Amount = 100m
    }, _userId);
    ContractFinanceService.SaveReceiveable(new ContractReceiveable
    {
        ContractId = _contractId, ProjectId = projectId, Title = "应收B", Amount = 50.30m
    }, _userId);
    // 另一个项目的应收不应计入
    ContractFinanceService.SaveReceiveable(new ContractReceiveable
    {
        ContractId = _contractId, ProjectId = projectId + 1000000, Title = "他项目", Amount = 9999m
    }, _userId);

    using var db = new SageLightDbContext();
    Assert.Null(ContractFinanceService.ValidateInvoiceAmount(db, null, 999m)); // 未选项目不校验
    Assert.Null(ContractFinanceService.ValidateInvoiceAmount(db, projectId, 150.30m)); // 恰好等于
    Assert.Null(ContractFinanceService.ValidateInvoiceAmount(db, projectId, 0m));       // 空/非法输入按 0
    Assert.Null(ContractFinanceService.ValidateInvoiceAmount(db, projectId, null));
    var over = ContractFinanceService.ValidateInvoiceAmount(db, projectId, 150.31m);
    Assert.Contains("不能超过项目应收金额", over, StringComparison.Ordinal);
    Assert.Contains("150.30", over, StringComparison.Ordinal);
    Assert.Equal("该项目无应收金额，不能开票",
        ContractFinanceService.ValidateInvoiceAmount(db, projectId + 2000000, 1m));
}
```

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~ContractFinanceServiceTests.TC_CFS_06"`
Expected: 编译失败（方法不存在）。

- [ ] **Step 3: 在 ContractFinanceService.cs 应收 region 实现方法**

按 Interfaces 块的签名与规则实现，一处 LINQ：`Sum` 空表返回 0（decimal? Sum 记得 `?? 0m`，且先 `Any()` 判断空表）。注意 `Sum(r => (decimal?)r.Amount) ?? 0m` 写法避免空表抛异常。

- [ ] **Step 4: 跑测试确认通过**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~ContractFinanceServiceTests"`
Expected: 全部 PASS（含既有 TC-CFS-01~05）。

- [ ] **Step 5: Commit**

```bash
git add QQCPA/Services/ContractFinanceService.cs QQCPA.UITests/ContractFinanceServiceTests.cs
git commit -m "feat(finance): 开票金额校验服务方法（不得超过项目应收合计）"
```

---

### Task 2: InvoiceWindow 保存前校验接线 + UI 回归

**Files:**
- Modify: `QQCPA/Views/FinanceManagement/InvoiceWindow.xaml.cs`（`ToolbarSave_Click`，约 162-168 行）
- Create: `QQCPA.UITests/MessageBoxWatcher.cs`（从 `ProjectWindowReportSelectionTests.cs:205` 的私有嵌套类提取为 internal 共享类，不改动其逻辑）
- Modify: `QQCPA.UITests/ProjectWindowReportSelectionTests.cs`（删私有嵌套类，改用共享类）
- Test: `QQCPA.UITests/InvoiceWindowTests.cs`

**Interfaces:**
- Consumes: Task 1 的 `ContractFinanceService.ValidateInvoiceAmount(SageLightDbContext db, int? projectId, decimal? amount)`。
- Produces: internal `MessageBoxWatcher`（IDisposable，`.Text` 属性），InvoiceWindowTests / ProjectWindowReportSelectionTests 共用。

- [ ] **Step 1: 提取共享 MessageBoxWatcher**

把 `ProjectWindowReportSelectionTests.cs` 里 `private sealed class MessageBoxWatcher`（约 205-280 行）原样搬到新文件 `QQCPA.UITests/MessageBoxWatcher.cs`，可见性改 `internal sealed`，命名空间 `QQCPA.UITests`；原文件删除嵌套类、调用点不变。项目若按约定自动含编（sdk-style 默认 glob）无需改 csproj。

- [ ] **Step 2: 写失败 UI 测试（加进 InvoiceWindowTests）**

要点：走"修改已有发票"路径（新增保存成功后会拉起 FlowWindow 模态窗，测试环境无法关闭）。用例覆盖 Review Focus 的后三条之外的路径——超额阻止与降额通过：

```csharp
[Fact(DisplayName = "TC-INVOICE-07 开票金额不得超过所选项目应收合计")]
public void TC_INVOICE_07_AmountExceedsProjectReceivable_Blocked()
{
    var option = PickProjectWithContract();
    using (var db = new SageLightDbContext())
    {
        db.ContractReceiveables.Add(new ContractReceiveable
        {
            ContractId = option.ContractId, ProjectId = option.ProjectId,
            Title = "[TEST-INV-AMT]", Amount = 100m,
            CreateTime = DateTime.Now, CreateUserId = Session.CurrentUser?.UserId
        });
        db.SaveChanges();
    }

    try
    {
        var result = RunOnSta(() =>
        {
            int invoiceId;
            using (var db = new SageLightDbContext())
            {
                var inv = new FinaInvoice
                {
                    Title = "[TEST-INV-AMT]发票" , CreateTime = DateTime.Now,
                    CreateUserId = Session.CurrentUser?.UserId, Status = InvoiceStatusService.Apply,
                    TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant()
                };
                db.FinaInvoices.Add(inv); db.SaveChanges();
                invoiceId = inv.InvoiceId;
            }
            var wnd = new InvoiceWindow(/* 从库取该发票 */, BackendSession.InvoiceModuleId);
            try
            {
                // 进入编辑态
                ((UIElement)wnd.FindName("BtnToolbarModify")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                var project = Find<DevExpress.Xpf.Grid.LookUp.LookUpEdit>(wnd, "CmbProject");
                var amount = Find<TextEdit>(wnd, "TxtAmount");
                project.EditValue = option.ProjectId;
                string? blockedText, savedText;
                using (var watcher = new MessageBoxWatcher())
                {
                    amount.Text = "100.01";
                    ((UIElement)wnd.FindName("BtnToolbarSave")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    blockedText = watcher.Text;
                }
                using (var watcher = new MessageBoxWatcher())
                {
                    amount.Text = "90";
                    ((UIElement)wnd.FindName("BtnToolbarSave")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    savedText = watcher.Text;
                }
                return (Blocked: blockedText, Saved: savedText, InvoiceId: invoiceId);
            }
            finally { wnd.Close(); DeleteInvoices(invoiceId); }
        });

        Assert.Contains("不能超过项目应收金额", result.Blocked ?? "", StringComparison.Ordinal);
        Assert.Contains("保存成功", result.Saved ?? "", StringComparison.Ordinal);
        using var db2 = new SageLightDbContext();
        var row = db2.FinaInvoices.AsNoTracking().First(i => i.InvoiceId == result.InvoiceId);
        Assert.Equal(90m, row.Amount);
    }
    finally
    {
        using var db = new SageLightDbContext();
        db.ContractReceiveables.RemoveRange(
            db.ContractReceiveables.Where(r => r.ProjectId == option.ProjectId && r.Title == "[TEST-INV-AMT]"));
        db.SaveChanges();
    }
}
```

注意：构造 InvoiceWindow 需要传 `FinaInvoice` 实体（参考 TC-INVOICE-05 先 `AsNoTracking` 取出）；`BtnToolbarModify`/`BtnToolbarSave` 若 XAML 中名称不同（保存按钮可能叫 `BtnToolbarSave`，与 xaml.cs 事件字段同名），先在 `InvoiceWindow.xaml` 里核对按钮 x:Name 后照实写。`DeleteInvoices` 已有。

- [ ] **Step 3: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~InvoiceWindowTests.TC_INVOICE_07"`
Expected: FAIL —— "Blocked" 里是"保存成功"（当前无校验，100.01 也能存进去），且 Amount 断言为 100.01。

- [ ] **Step 4: 在 ToolbarSave_Click 接线**

在现有发票项目非空校验（`InvoiceWindow.xaml.cs:164-165`）之后、`isNew` 判断之前插入：

```csharp
var projectId = CmbProject.EditValue as int?;
var invoiceAmount = decimal.TryParse(TxtAmount.Text, out var amt) ? amt : 0m;
var amountError = ContractFinanceService.ValidateInvoiceAmount(_db, projectId, invoiceAmount);
if (amountError != null)
{ MessageBox.Show(amountError, "提示", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
```

无需其他改动：新增与修改共用此方法体。

- [ ] **Step 5: 跑 InvoiceWindowTests 与 ProjectWindowReportSelectionTests 全量确认通过**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~InvoiceWindowTests|FullyQualifiedName~ProjectWindowReportSelectionTests"`
Expected: 全部 PASS（MessageBoxWatcher 提取未破坏原用例）。

- [ ] **Step 6: Commit**

```bash
git add QQCPA/Views/FinanceManagement/InvoiceWindow.xaml.cs QQCPA.UITests/MessageBoxWatcher.cs QQCPA.UITests/ProjectWindowReportSelectionTests.cs QQCPA.UITests/InvoiceWindowTests.cs
git commit -m "feat(finance): 发票窗口保存时校验开票金额不超过项目应收合计"
```

- [ ] **Step 7: 跑受影响的财务测试面（回归）**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~FinanceCrud|FullyQualifiedName~ContractFinanceService|FullyQualifiedName~RealPayable|FullyQualifiedName~InvoiceWindow"`
Expected: 全部 PASS。若出现恒定失败且报 DX1000/试用弹窗，先检查 DevExpress 版本是否被改动（见 Global Constraints）。
