# ProjectWindow 应付/已付 Tab 权限收紧 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** ProjectWindow 的「应付信息」「已付信息」两个 Tab 改为按付款管理模块（004004）的 CanLook 判定可见性，仅系统管理员、主任会计师、行政总监、会计、出纳可见。

**Architecture:** 登录时 `AuthService` 已把每个角色的 `Sys_RoleModule` 聚合进 `Session.RolePermissions`/`ModulePermissions`；`ApplyFinanceTabPermissions()` 只需把这两个 Tab 的判定码从合同模块码（002002003/002002005）换成 `004004`。为了让直测能触达，把 `CanLook` 从 private 提为 public 测试缝（本仓无 InternalsVisibleTo，此为既有模式）。

**Tech Stack:** WPF (.NET 9), xUnit, 现有 `Session` 静态会话。

**Spec:** `docs/superpowers/specs/2026-11-12-payable-tab-permission-design.md`

## Global Constraints

- 不改数据库权限数据；不动合同详情页共用 00200200x 码的页面。
- 未登录（调试直测）沿用现有语义：视为有权限（`Session.CurrentUser == null` → 可见）。
- Tab 数据为切 Tab 时懒加载（xaml.cs:1674-1676），Tab Collapsed 则不加载——无需额外数据防护。
- 测试定向跑：`dotnet test QQCPA.UITests --filter "FullyQualifiedName~PayableTab"`（FileServer 正在跑，禁全解决方案构建，改代码只 build `QQCPA/QQCPA.csproj`；`dotnet test` 自会构建所需项目）。

## Review Focus

- 登录用户在 `ModulePermissions` 里没有 004004（如市场总监，老码下可见）→ 两个 Tab 必须隐藏。
- 登录用户只有 004004 的 CanLook（会计：无 CanCreate/CanModify）→ Tab 可见（按钮只读属既有逻辑，不在本计划范围）。
- 未登录（`Session.CurrentUser == null`）→ Tab 可见（调试语义不回退）。
- 应收/已收/发票三个 Tab 仍走原码 002002002/002002004/002002006，不被本次改动波及。
- 超管（系统管理员）：004004 记录本身 CanLook=1，无需 IsSuperUser 特判。

---

### Task 1: 权限码切换 + 直测缝 + 测试

**Files:**
- Modify: `QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs:1703-1715`（`ApplyFinanceTabPermissions` 与 `CanLook`）
- Create: `QQCPA.UITests/PayableTabPermissionTests.cs`

**Interfaces:**
- Produces: `ProjectWindow.CanLook(string moduleId)` 改为 `public static`（测试缝，加注释「必须是 public：本仓没有 InternalsVisibleTo，直测走这里」）；签名不变：`bool CanLook(string moduleId)`，语义 `Session.CurrentUser == null || Session.HasPermission(moduleId)`。

- [ ] **Step 1: 写失败测试** `QQCPA.UITests/PayableTabPermissionTests.cs`，照 `ProjectChatAccessTests` 的保存/恢复 `Session.CurrentUser`、`Session.ModulePermissions` 模式（xUnit 集合沿用其所属集合或独立类，无 fixture 依赖）：

```csharp
[Theory]
[InlineData(true)]  // 会计/出纳/主任会计师：有 004004 CanLook
[InlineData(false)] // 市场总监/合同管理员等：无 004004
public void CanLook_004004_ByModulePermission(bool hasModule) { /* 设 Session 后断言 ProjectWindow.CanLook("004004") == hasModule */ }

[Fact]
public void CanLook_NotLoggedIn_Allowed() { /* Session.CurrentUser = null → CanLook("004004") 为 true */ }

[Fact]
public void CanLook_LegacyContractCodes_Unchanged() { /* 002002003/002002005/002002002 走同一 CanLook，语义仅看 ModulePermissions，不因码不同而特判 */ }
```

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~PayableTabPermission"`
Expected: FAIL — `ProjectWindow.CanLook` 不可访问（private）。

- [ ] **Step 3: 实现改动** `ProjectWindow.xaml.cs`：
  - `CanLook` private → public static，加测试缝注释；
  - `ApplyFinanceTabPermissions` 中 `tabPayable`/`tabHasPayable` 两行判定码 `002002003`/`002002005` → `"004004"`；注释更新为「应付/已付改按付款管理(004004)权限，2026-11-12 spec」；其余三行不动。

- [ ] **Step 4: 跑测试确认通过**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~PayableTabPermission"`
Expected: PASS（3 条用例）

- [ ] **Step 5: 回归 ProjectWindow 定向测试**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~ProjectWindow|FullyQualifiedName~Contract"`
Expected: 与基线一致（约 40 秒；无新增失败）

- [ ] **Step 6: Commit**

```bash
git add QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs QQCPA.UITests/PayableTabPermissionTests.cs docs/superpowers/specs/2026-11-12-payable-tab-permission-design.md
git commit -m "feat(project): 应付/已付Tab改按付款管理(004004)权限控制可见性"
```
