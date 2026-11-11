# ProjectWindow 应付/已付 Tab 权限收紧 — 设计（2026-11-12）

## 意图

ProjectWindow（项目详情窗口）中的「应付信息」「已付信息」两个 Tab 目前按合同模块码 002002003/002002005 控制可见性，能看到的角色有 9 个。业务要求收紧为仅 5 个角色可见：系统管理员、主任会计师、行政总监、会计、出纳 —— 即数据库付款管理（模块 004004）CanLook=1 的角色集合。

## 现状

- `ProjectWindow.xaml.cs:1705` `ApplyFinanceTabPermissions()`：`tabPayable`/`tabHasPayable` 按码 002002003/002002005 判 CanLook（代码注释明确"财务 Tab 与合同页共用权限码"，合同详情页仍在用这两个码）。
- `Session.HasPermission` 来自登录时 `AuthService` 聚合的 `RolePermissions`；未登录（调试直测）视为有权限。
- 数据库 004004（付款管理）CanLook=1 的角色恰为目标 5 角色，无需动库。

## 方案（已选定：改代码复用 004004 权限）

`ApplyFinanceTabPermissions()` 中仅这两个 Tab 的判定码改为 `"004004"`：

```csharp
tabReceiveable.Visibility  = CanLook("002002002") ? Visibility.Visible : Visibility.Collapsed;  // 不变
tabPayable.Visibility       = CanLook("004004")     ? Visibility.Visible : Visibility.Collapsed;  // 原 002002003
tabHasReceived.Visibility   = CanLook("002002004") ? Visibility.Visible : Visibility.Collapsed;  // 不变
tabHasPayable.Visibility    = CanLook("004004")     ? Visibility.Visible : Visibility.Collapsed;  // 原 002002005
tabInvoice.Visibility       = CanLook("002002006") ? Visibility.Visible : Visibility.Collapsed;  // 不变
```

落选方案：改数据库 002002003/002002005 的 CanLook —— 会连带收紧合同详情页同码 Tab，超出本次范围；硬编码 5 个角色名 —— 与系统 DB 驱动权限模型脱节。

## 非目标

- 不改数据库权限数据。
- 不动合同详情页（FinanceSummaryPage 等共用 00200200x 码的页面）。
- 不控制 Tab 内按钮的增删改粒度（沿用现有 CanCreate/CanModify 判定）。

## 行为语义

- 登录用户：付款管理 CanLook=1 → 两个 Tab 可见；否则 Collapsed（会计 CanLook=1 可见但按钮只读，符合预期）。
- 超管：走 004004 记录（系统管理员本身 CanLook=1），无需特判。
- 未登录（调试直测）：沿用 `CanLook` 现有语义，可见。
- Tab 数据加载为切到 Tab 时懒加载（1674-1676 行），Tab 不可见则不会加载数据。

## 验证

- 定向跑 `--filter "FullyQualifiedName~ProjectWindow"`（约 40 秒）。
- 手动：会计/出纳/主任会计师账号可见两个 Tab；市场总监/合同管理员账号不可见。
