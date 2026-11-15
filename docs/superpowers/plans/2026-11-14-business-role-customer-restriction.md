# 业务人员创建项目客户归属限制 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 拥有"业务人员"角色（RoleID=45）的用户新建项目时只能选择属于自己的客户（自己创建的，或客户业务人员含自己），否则保存时弹提示并中止。

**Architecture:** 判定逻辑抽成静态服务 `ProjectCustomerOwnershipService`（同 `ProjectDuplicateService` 模式，便于后端直测），在 `ProjectWindow.SaveProject()` 的查重校验之后、开事务之前调用拦截。角色判定走方案 A：只要拥有 RoleID=45 即限制，不豁免。

**Tech Stack:** WPF + EF Core（`SageLightDbContext`），xUnit 后端直测（`BackendSession.LoginAsTestUser()`）。

**Spec:** `docs/superpowers/specs/2026-11-14-business-role-customer-restriction-design.md`

## Global Constraints

- 角色 ID：业务人员 = `Sys_Role.RoleID = 45`（写常量，不硬编码散落）。
- 客户归属 = `Cust_Organization.CreateUserID == 当前用户ID` **或** `Cust_Organization.Sales`（逗号分隔 ID 串）解析出的整数 ID 包含当前用户ID。非整数 token（老数据里混存的姓名）忽略——与 `CustomerWindow.LoadSales` 行为一致。
- 只拦新建：`_isNew || _project.ProjectId == 0`；修改已有项目不校验。
- CustomerIds 解析复用逗号/分号兼容规则（同 `ProjectDuplicateService.ParseIds`，"1,2;3"）。
- 客户 ID 在库里查不到（已删除）→ 不算违规，原样放行。
- 测试自清理：随机大整数客户 ID + 测试结束物理删除（同 `ProjectDuplicateTests` 模式）；测试用的 `Sys_UserRole` 行也要删。
- 运行测试前不能有 `QQCPA.exe` 在跑，全解决方案构建前不能有 FileServer 在跑（见记忆）。
- 测试用户 liujw 的角色表可能已含/不含 45，测试必须先清理现场再断言（构造时删除该用户 RoleID=45 的残留行，结束时同样删）。

## Review Focus

1. **Sales 列混存姓名**（老系统 ID/姓名混存）：`Sales = "张三,123"` 时"张三"必须被忽略、123 正常参与判定 → Task 1 测试 TC-03/04。
2. **用户没有业务人员角色时完全不拦**（哪怕客户全是别人的）→ Task 1 TC-06 + Task 2 复查调用序（角色判断在前）。
3. **修改已有项目（ProjectId > 0）不触发校验**：归属校验块必须包在新建分支条件内 → Task 2 步骤里明确 if 条件。
4. **已删除客户 ID**：CustomerIds 含库里不存在的 ID 时不误报 → Task 1 TC-05。
5. **同一个人既是创建人又在 Sales 里**（重复归属）：不能因重复匹配出错 → Task 1 TC-02 用 `CreateUserID=自己, Sales=自己`。

---

### Task 1: 归属判定服务 ProjectCustomerOwnershipService

**Files:**
- Create: `QQCPA\Services\ProjectCustomerOwnershipService.cs`
- Test: `QQCPA.UITests\ProjectCustomerOwnershipTests.cs`

**Interfaces:**
- Produces（Task 2 依赖这两个，签名必须一致）:
  - `public const short BusinessRoleId = 45;`
  - `public static bool HasBusinessRole(SageLightDbContext db, int userId)` — 查 `Sys_UserRole` 是否存在 `UserId==userId && RoleId==BusinessRoleId` 的行。
  - `public static List<string> FindForeignCustomerNames(SageLightDbContext db, int userId, string? customerIds)` — 解析 customerIds（逗号/分号兼容），逐个查 `Cust_Organization`；不属于自己的客户返回其 `Name` 列表（按输入顺序）；查不到的 ID 跳过。

- [ ] **Step 1: 写失败测试**

新建 `QQCPA.UITests\ProjectCustomerOwnershipTests.cs`，参照 `ProjectDuplicateTests.cs` 的自清理模式：

```csharp
[Collection("QQCPA App")]
public sealed class ProjectCustomerOwnershipTests : IDisposable
// 构造：BackendSession.LoginAsTestUser()；记录 _me = Session.CurrentUser!.UserId；
//      删除该用户 Sys_UserRole 中 RoleId==45 的残留行（测试现场清理）。
// Dispose：删除本次插入的客户（随机 ID 9_000_000+）与 Sys_UserRole 行。

// TC-01 CreateUserID 是自己 → 不命中
// 插入客户 new CustOrganization { CustId=rand, Name="UITEST_归属_...", CreateUserId=_me, Sales=null }
// Assert.Empty(FindForeignCustomerNames(db, _me, custId.ToString()));

// TC-02 CreateUserID 是自己且 Sales 也含自己 → 不命中（重复归属不炸）
// Sales = $"{_me},{_me}" → Assert.Empty(...)

// TC-03 Sales 含自己（含非整数 token 混存）→ 不命中
// Sales = "张三,123," + _me → Assert.Empty(...)

// TC-04 CreateUserID 是别人且 Sales 是别的 ID → 命中
// CreateUserId=_me+1, Sales="123" → Assert.Equal(["名字"], FindForeignCustomerNames(...))

// TC-05 customerIds 里混入不存在的 ID → 跳过不报，其余照常判定
// 传入 rand(不存在), ownedCustId → Assert.Empty(...)

// TC-06 HasBusinessRole：给 _me 插 Sys_UserRole(RoleId=45) → true；删除后 → false
// 两个断言间物理删除该行再调一次。
```

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~ProjectCustomerOwnershipTests"`（先确认没有 QQCPA.exe 在跑）
Expected: 编译失败，`ProjectCustomerOwnershipService` 不存在。

- [ ] **Step 3: 实现服务**

新建 `QQCPA\Services\ProjectCustomerOwnershipService.cs`（namespace `QQCPA.Services`，`public static class`）。ID 解析照抄 `ProjectDuplicateService.ParseIds` 的逗号/分号规则（可把该方法提为服务内私有副本，避免跨类耦合）；`HasBusinessRole` 用 `_db.SysUserRoles.AsNoTracking().AnyAsync` 同步版 `Any(u => u.UserId == userId && u.RoleId == BusinessRoleId)`（确认 `SageLightDbContext` 中 DbSet 名称为 `SysUserRoles`）。

- [ ] **Step 4: 跑测试确认通过**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~ProjectCustomerOwnershipTests"`
Expected: 全部 PASS。

- [ ] **Step 5: Commit**

```bash
git add QQCPA/Services/ProjectCustomerOwnershipService.cs QQCPA.UITests/ProjectCustomerOwnershipTests.cs
git commit -m "feat(project): 客户归属判定服务——业务人员角色+自己创建/业务人员客户(TDD)"
```

---

### Task 2: SaveProject 接入拦截 + 提示语

**Files:**
- Modify: `QQCPA\Views\ProjectManagement\ProjectWindow.xaml.cs:1213`（查重块之后、`using var tx` 之前插入）

**Interfaces:**
- Consumes: `ProjectCustomerOwnershipService.HasBusinessRole(SageLightDbContext, int)` 与 `FindForeignCustomerNames(SageLightDbContext, int, string?)`（Task 1 签名）。

- [ ] **Step 1: 在 SaveProject 插入归属校验块**

位置：`ProjectWindow.xaml.cs` 查重 `MessageBox` + `return` 的 `}` 之后、`using var tx = ...` 之前（约 1214 行）。代码：

```csharp
// 业务人员角色（方案A：只要拥有即限制，不豁免）只能为"属于自己的客户"创建项目。
var currentUserId = Session.CurrentUser?.UserId ?? 0;
if ((_isNew || _project.ProjectId == 0)
    && ProjectCustomerOwnershipService.HasBusinessRole(_db, currentUserId))
{
    var foreignNames = ProjectCustomerOwnershipService.FindForeignCustomerNames(
        _db, currentUserId, _project.CustomerIds);
    if (foreignNames.Count > 0)
    {
        MessageBox.Show(
            "不能创建不属于您的客户的项目。\n\n" +
            "以下客户不属于您（既不是您创建的客户，其业务人员中也未包含您）：\n" +
            "　" + string.Join("、", foreignNames.Select(n => $"“{n}”")) + "\n\n" +
            "如需为这些客户创建项目，请联系该客户的业务人员或创建人操作，" +
            "或请系统管理员在“客户信息”中将您添加为该客户的业务人员。",
            "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        return;
    }
}
```

注意：`userId` 变量在方法后面 1237 行已有一处定义（`var userId = Session.CurrentUser?.UserId ?? 0;`），校验块用 `currentUserId` 避免重名冲突。

- [ ] **Step 2: 构建全解决方案确认编译通过**

Run: `dotnet build`（先确认 FileServer 没在跑）
Expected: 0 errors。

- [ ] **Step 3: 跑项目相关测试回归**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~ProjectDuplicateTests|FullyQualifiedName~ProjectCustomerOwnershipTests|FullyQualifiedName~ProjectWindowCreateResetTests"`
Expected: 全部 PASS（查重/新建复位回归不受影响）。

- [ ] **Step 4: Commit**

```bash
git add QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs
git commit -m "feat(project): 业务人员新建项目限选自己的客户,越权保存弹丰富提示拦截"
```
