# 项目列表页右列（群聊 + 文件管理）Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 让项目列表页在选中一行时，右侧出现该项目的「群聊」和「文件管理」两个 tab（选中即加载、点开页签才标已读），并把这份右列与项目编辑窗的右列抽成同一个共用控件。

**Architecture:** 新建共用控件 `ProjectRightColumn`（视图 + 面板生命周期 + 页签策略），宿主注入策略回调；切项目的调度抽成零 WPF 依赖的 `ProjectContextSwitcher`（严格串行 + 末次胜 + 同项目去重），从而可直测。`ProjectWindow` 与 `ProjectListPage` 各自只保留「何时加载哪个项目」的宿主策略。本轮顺带修掉 `ChatService` 一个「断线期间换项目 → 重连加入旧组」的静默缺陷。

**Tech Stack:** WPF / .NET 9（`net9.0-windows`）、DevExpress 26.1（`DXTabControl` / `DXTabItem` / `GridControl` / `TableView`）、EF Core（`SageLightDbContext`）、SignalR（`HubConnection`）、xUnit 2.9.3。

**Spec:** `docs/superpowers/specs/2026-09-19-project-list-right-column-design.md`

## Global Constraints

- 目标框架 `net9.0-windows`，`UseWPF=true`；测试工程 `QQCPA.UITests/QQCPA.UITests.csproj` 引用主工程 `..\QQCPA\QQCPA.csproj`。
- **后端/数据库相关测试类必须标 `[Collection("QQCPA Backend")]`**（`DisableParallelization = true`，避免与 AppFixture 启动的 `QQCPA.exe` 抢同一 `Proj_UploadTask` 行）；纯函数测试类**不加**该 attribute。
- 每个后端测试类的构造函数调用 `TestConfigBootstrap.Ensure()`（注入连接串；testhost 下 `ConfigurationManager` 读不到被测程序集的 `.config`）。
- DbContext 一律 `using var db = new SageLightDbContext();`；测试数据用**探针命名**（前缀 + Guid），`finally` 里用 `ExecuteDelete()` / `Directory.Delete` 清理；只断言自己的探针行（库里可能有真实数据）。
- 固定测试项目 `ProjectId = 52987`。
- **本仓没有 `InternalsVisibleTo`**（`RequireNoAppProcess` 虽标 `internal`，但它声明在测试程序集内部）。**任何需要被 `QQCPA.UITests` 调用的新成员必须是 `public`**，`internal` 一律编译不过。
- **环境前置（沿用既有三条，另加一条本轮特有的）**：
  1. `dotnet build QQCPA.sln` / `dotnet test QQCPA.sln` 在 FileServer 运行时必失败（锁自身 exe）→ 本轮一律**用工程级命令**：`dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter …`（只构建 QQCPA + UITests，不碰 FileServer，故 FileServer 可保持在线）。
  2. 跑后端测试前**不能有 `QQCPA.exe` 在跑**（既锁 `QQCPA.exe` 自身导致构建失败，也与 AppFixture 抢同一行）。
  3. 传输类测试前**手动**启动 FileServer（应用不会自动拉起），开头调用本测试文件内的 `RequireServer()`。
  4. `ProjectFilePanel` / `ProjectChatPanel` 的控件级测试必须在 **STA 线程**上跑（`RunOnSta`）。本仓**每个测试文件各自持有一份** `RunOnSta`，没有共享 helper —— 新测试文件照抄 `QQCPA.UITests/ProjectChatPanelLifecycleTests.cs:104-133` 那一份。
- 本机不可自动化的 UI 用例：`[Fact(Skip = "本机为 RDP 会话，无法注入合成输入（SendInput 被拒/SetCursorPos 返回 False）…；需交互式桌面会话执行。", DisplayName = "TC-…")]` + **空方法体**，如实标注，不假装跑通。
- 命名沿用仓库风格：中文 XML 注释，注释里带 spec 章节号；测试 `DisplayName = "TC-XXX-NN 中文描述"`。
- 提交信息结尾必须有 `Co-Authored-By: Claude Code <noreply@anthropic.com>`。
- **TC 编号按自适应策略取该前缀下的下一个空闲号**（先 `grep -rn "TC-PSWITCH-" QQCPA.UITests/ | grep -o "TC-PSWITCH-[0-9]*" | sort -u` 找最大号，再取下一个）。本文档里的编号是意图占位，撞号时以实际空闲号为准并在改动的测试里保持一致。

---

## File Structure

| 文件 | 动作 | 职责 |
|---|---|---|
| `QQCPA/Services/ProjectFilePermission.cs` | 新建 | 文件面板写权限规则唯一一份（状态锁定 + 特权用户 + 模块权限） |
| `QQCPA/Services/ProjectContextSwitcher.cs` | 新建 | 零 WPF 依赖的切项目调度：串行 / 末次胜 / 同项目去重 |
| `QQCPA/Services/ChatService.cs` | 改 5 处 | 意图记录修复、`MarkReadAsync` 转 `virtual`、`serverUrl` 重载、`CurrentProjectIdForTest` |
| `QQCPA/Controls/ProjectChatPanel.xaml.cs` | 中改 | `OpenProjectAsync` 拆出 `PrepareProjectAsync` / `MarkReadCurrentAsync` |
| `QQCPA/Controls/ProjectRightColumn.xaml` | 新建 | 双页签右列视图（搬自 `ProjectWindow.xaml:564-581`） |
| `QQCPA/Controls/ProjectRightColumn.xaml.cs` | 新建 | 页签策略（`ChatLoadMode` / 点开页签标已读）+ `SelectProjectAsync` / `CloseAsync` |
| `QQCPA/Views/ProjectManagement/ProjectWindow.xaml` | 小改 | 右列 18 行 → `<local:ProjectRightColumn x:Name="RightColumn"/>` |
| `QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs` | 中改 | 右列接线改走共用控件；权限三属性委托 `ProjectFilePermission` |
| `QQCPA/Views/ProjectManagement/ProjectListPage.xaml` | 中改 | 3 列 → 5 列 + 分隔条 + 右列（初始折叠） |
| `QQCPA/Views/ProjectManagement/ProjectListPage.xaml.cs` | 中改 | `FocusedRowChanged` → 切换器；重载恢复；`Page_Loaded` 重挂 |
| `QQCPA.UITests/ProjectFilePermissionTests.cs` | 新建 | TC-PFP-* |
| `QQCPA.UITests/ChatServiceIntentTests.cs` | 新建 | TC-CHAT-* |
| `QQCPA.UITests/ProjectContextSwitcherTests.cs` | 新建 | TC-PSWITCH-*（纯函数，**不**加 Backend collection） |
| `QQCPA.UITests/ProjectRightColumnTests.cs` | 新建 | TC-PRCOL-* |
| `QQCPA.UITests/ProjectChatPanelLifecycleTests.cs` | 扩 | TC-PCLIFE-04/05/06 |

---

### Task 1: `ProjectFilePermission`（写权限规则唯一一份）

**Files:**
- Create: `QQCPA/Services/ProjectFilePermission.cs`
- Test: `QQCPA.UITests/ProjectFilePermissionTests.cs`

**Interfaces:**
- Consumes: `QQCPA.Config.DataConfigModel`（`SupperRole` / `ProjectChangeRoles` 是 `Dictionary<string, short>`，`ProjectStatus` 元素有 `DatabaseValue`）、`QQCPA.Helpers.Session`、`QQCPA.Data.SageLightDbContext`、`QQCPA.Models.SysUserRole`（`UserId:int` + `RoleId:short` 复合主键）。
- Produces（Task 6/Task 7 依赖）：
  - `static bool ProjectFilePermission.CanManage(SageLightDbContext db, short? projectStatus, string moduleCode)`
  - `static bool ProjectFilePermission.IsSuperUser(SageLightDbContext db)`
  - `static bool ProjectFilePermission.IsProjectChangeUser(SageLightDbContext db)`

- [ ] **Step 1: 写失败测试**

新建 `QQCPA.UITests/ProjectFilePermissionTests.cs`：

```csharp
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19B §6.5 / TC-PFP-*：文件面板写权限规则唯一一份。
///
/// 全程**只读**，不写库、不清理：用「库里已有的超级角色成员 UserId」与「必然无角色的 UserId(-1)」
/// 构造 Session.CurrentUser（内存对象，不落库）。SysUserRole 的 UserId 外键指向 Sys_User，
/// 所以造探针角色行就得连带造探针用户行——直接借真实行读出来当 UserId 更省事且无副作用。</summary>
[Collection("QQCPA Backend")]
public class ProjectFilePermissionTests
{
    private const string ModuleCode = "003001";

    /// <summary>一个「非未启动、非完成/结束/终止」的状态值，用于触发状态锁定分支。
    /// 规则只做相等比较，故取 short.MinValue 必然落入该分支；若哪天它真成了一个配置状态，
    /// 下面 CheckPreconditions 里的断言会先失败。</summary>
    private const short InProgressStatus = short.MinValue;

    public ProjectFilePermissionTests() => TestConfigBootstrap.Ensure();

    /// <summary>库里某个超级角色成员的用户 ID；库里没有则让用例明确失败，而不是静默通过。</summary>
    private static int ExistingSuperUserId(SageLightDbContext db)
    {
        var superRoleIds = DataConfigModel.Instance.SupperRole.Values.ToArray();
        Assert.NotEmpty(superRoleIds);
        var uid = db.SysUserRoles.AsNoTracking()
            .Where(ur => superRoleIds.Contains(ur.RoleId))
            .Select(ur => ur.UserId)
            .FirstOrDefault();
        Assert.True(uid != 0, "库里没有任何 SupperRole 成员，本用例前置不成立");
        return uid;
    }

    /// <summary>借来的前置自检：InProgressStatus 不得撞上任何已配置状态。</summary>
    private static void CheckPreconditions()
    {
        var ps = DataConfigModel.Instance.ProjectStatus;
        foreach (var key in new[] { "NotStart", "Complete", "Finish", "Abort" })
        {
            var v = ps.GetValueOrDefault(key)?.DatabaseValue;
            Assert.NotEqual(InProgressStatus, v);
        }
    }

    /// <summary>包住 Session 的静态状态，退出时逐项还原（Session 是全局单例，漏还原会污染同集合的其它用例）。</summary>
    private static T WithSession<T>(SysUser? user, Dictionary<string, ModuleAccess> perms, Func<T> body)
    {
        var oldUser = Session.CurrentUser;
        var oldPerms = Session.RolePermissions;
        var oldModules = Session.ModulePermissions;
        var oldModuleId = Session.CurrentModuleId;
        try
        {
            Session.CurrentUser = user;
            Session.RolePermissions = perms;
            Session.ModulePermissions = new List<SysModule>();
            Session.CurrentModuleId = "003";
            return body();
        }
        finally
        {
            Session.CurrentUser = oldUser;
            Session.RolePermissions = oldPerms;
            Session.ModulePermissions = oldModules;
            Session.CurrentModuleId = oldModuleId;
        }
    }

    private static Dictionary<string, ModuleAccess> WithModify(bool canModify) => new()
    {
        [ModuleCode] = new ModuleAccess(
            CanLook: true, CanCreate: false, CanModify: canModify, CanDelete: false, CanManage: false)
    };

    private static short? StatusOf(string key) =>
        DataConfigModel.Instance.ProjectStatus.GetValueOrDefault(key)?.DatabaseValue;

    [Fact(DisplayName = "TC-PFP-01 未登录（调试/离线）→ 允许，且不受项目状态影响")]
    public void NotLoggedIn_Allowed()
    {
        var result = WithSession(null, new Dictionary<string, ModuleAccess>(), () =>
        {
            using var db = new SageLightDbContext();
            return (
                complete: ProjectFilePermission.CanManage(db, StatusOf("Complete"), ModuleCode),
                abort: ProjectFilePermission.CanManage(db, StatusOf("Abort"), ModuleCode),
                noStatus: ProjectFilePermission.CanManage(db, null, ModuleCode));
        });

        Assert.True(result.complete);
        Assert.True(result.abort);
        Assert.True(result.noStatus);
    }

    [Fact(DisplayName = "TC-PFP-02 已登录但无该模块权限记录 → 禁止")]
    public void LoggedIn_NoModuleRecord_Denied()
    {
        var allowed = WithSession(new SysUser { UserId = -1 }, new Dictionary<string, ModuleAccess>(), () =>
        {
            using var db = new SageLightDbContext();
            return ProjectFilePermission.CanManage(db, StatusOf("NotStart"), ModuleCode);
        });

        Assert.False(allowed);
    }

    [Theory(DisplayName = "TC-PFP-03 完成/结束/终止 → 禁止（连特权用户也拦，因为这一条在特权绕过之前）")]
    [InlineData("Complete")]
    [InlineData("Finish")]
    [InlineData("Abort")]
    public void TerminalStatus_Denied(string statusKey)
    {
        CheckPreconditions();
        var allowed = WithSession(new SysUser { UserId = -1 }, WithModify(canModify: true), () =>
        {
            using var db = new SageLightDbContext();
            return ProjectFilePermission.CanManage(db, StatusOf(statusKey), ModuleCode);
        });

        Assert.False(allowed);
    }

    [Fact(DisplayName = "TC-PFP-04 未启动 → 看模块 CanModify（真则允许、假则禁止）")]
    public void NotStart_FollowsCanModify()
    {
        var canModify = WithSession(new SysUser { UserId = -1 }, WithModify(canModify: true), () =>
        {
            using var db = new SageLightDbContext();
            return ProjectFilePermission.CanManage(db, StatusOf("NotStart"), ModuleCode);
        });
        var cannotModify = WithSession(new SysUser { UserId = -1 }, WithModify(canModify: false), () =>
        {
            using var db = new SageLightDbContext();
            return ProjectFilePermission.CanManage(db, StatusOf("NotStart"), ModuleCode);
        });

        Assert.True(canModify);
        Assert.False(cannotModify);
    }

    [Fact(DisplayName = "TC-PFP-05 已启动 + 无项目修改特权 → 状态锁定禁止")]
    public void InProgress_NoPrivilege_Denied()
    {
        CheckPreconditions();
        var result = WithSession(new SysUser { UserId = -1 }, WithModify(canModify: true), () =>
        {
            using var db = new SageLightDbContext();
            return (
                isSuper: ProjectFilePermission.IsSuperUser(db),
                isChange: ProjectFilePermission.IsProjectChangeUser(db),
                canManage: ProjectFilePermission.CanManage(db, InProgressStatus, ModuleCode));
        });

        // 前置：UserId = -1 在 Sys_UserRole 里必然没有行
        Assert.False(result.isSuper);
        Assert.False(result.isChange);
        // 真正的断言：即便 CanModify 为真，状态锁定也把它拦下
        Assert.False(result.canManage);
    }

    [Fact(DisplayName = "TC-PFP-06 已启动 + 有项目修改特权 → 绕过状态锁定，回到 CanModify")]
    public void InProgress_WithPrivilege_BypassesLock()
    {
        using var probe = new SageLightDbContext();
        var superUserId = ExistingSuperUserId(probe);

        var result = WithSession(new SysUser { UserId = superUserId }, WithModify(canModify: true), () =>
        {
            using var db = new SageLightDbContext();
            return (
                isSuper: ProjectFilePermission.IsSuperUser(db),
                isChange: ProjectFilePermission.IsProjectChangeUser(db),
                canManage: ProjectFilePermission.CanManage(db, InProgressStatus, ModuleCode));
        });

        Assert.True(result.isSuper);
        Assert.True(result.isChange);
        Assert.True(result.canManage);   // 锁定被绕过
    }

    [Fact(DisplayName = "TC-PFP-07 无项目上下文（status = null）→ 直接看 CanModify")]
    public void NoProjectContext_FollowsCanModify()
    {
        var allowed = WithSession(new SysUser { UserId = -1 }, WithModify(canModify: true), () =>
        {
            using var db = new SageLightDbContext();
            return ProjectFilePermission.CanManage(db, null, ModuleCode);
        });

        Assert.True(allowed);
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectFilePermissionTests"`
Expected: 编译失败 —— `error CS0103: 当前上下文中不存在名称"ProjectFilePermission"`（类型还没建）。

- [ ] **Step 3: 写最小实现**

新建 `QQCPA/Services/ProjectFilePermission.cs`。三个方法体逐字外提自 `QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs:54-88`（`IsSuperUser` / `IsProjectChangeUser`）与 `:594-615`（`CanManageProjectFiles`），**只把 `_project != null` 换成 `projectStatus != null`**：

```csharp
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Helpers;
using System.Linq;

namespace QQCPA.Services;

/// <summary>文件管理面板的写权限规则：唯一一份（spec 2026-09-19B §6.5）。
///
/// 逐字外提自 ProjectWindow 的三个私有属性，行为不变：
/// 未登录（调试/离线）→ 允许；无模块权限记录 → 禁止；
/// 项目状态 Complete/Finish/Abort → 禁止（此条在特权绕过**之前**，故特权用户也拦不住它）；
/// 非「未启动」且非项目修改特权用户 → 禁止；否则看该模块的 CanModify。</summary>
public static class ProjectFilePermission
{
    /// <summary>超级管理员（匹配老系统 WebContext.Current.User.isSupperUser）。</summary>
    public static bool IsSuperUser(SageLightDbContext db)
    {
        if (!Session.IsLoggedIn || Session.CurrentUser?.UserId == null) return false;
        var userRoles = db.SysUserRoles
            .Where(ur => ur.UserId == Session.CurrentUser.UserId)
            .Select(ur => ur.RoleId)
            .ToList();
        var superRoleIds = DataConfigModel.Instance.SupperRole.Values;
        return userRoles.Any(r => superRoleIds.Contains(r));
    }

    /// <summary>项目修改特权（匹配老系统 isProjectChangeUser）：超管，或拥有 ProjectChangeRoles 中任一角色。</summary>
    public static bool IsProjectChangeUser(SageLightDbContext db)
    {
        if (!Session.IsLoggedIn || Session.CurrentUser?.UserId == null) return false;
        if (IsSuperUser(db)) return true;
        var userRoles = db.SysUserRoles
            .Where(ur => ur.UserId == Session.CurrentUser.UserId)
            .Select(ur => ur.RoleId)
            .ToList();
        var changeRoleIds = DataConfigModel.Instance.ProjectChangeRoles.Values;
        return userRoles.Any(r => changeRoleIds.Contains(r));
    }

    /// <summary>能否管理该项目的文件。projectStatus 传 null 表示「没有项目上下文」
    /// （对应原实现的 _project == null）。moduleCode 由调用方拼（子模块号随宿主不同）。</summary>
    public static bool CanManage(SageLightDbContext db, short? projectStatus, string moduleCode)
    {
        if (!Session.IsLoggedIn) return true;
        if (!Session.RolePermissions.ContainsKey(moduleCode)) return false;

        if (projectStatus != null)
        {
            var ps = DataConfigModel.Instance.ProjectStatus;
            var status = projectStatus.Value;

            // Complete / Finish / Abort → 禁止（不受特权影响）
            if (status == ps.GetValueOrDefault("Complete")?.DatabaseValue
                || status == ps.GetValueOrDefault("Finish")?.DatabaseValue
                || status == ps.GetValueOrDefault("Abort")?.DatabaseValue)
                return false;

            // 非未启动 且 无项目修改特权 → 禁止
            var notStartValue = ps.GetValueOrDefault("NotStart")?.DatabaseValue;
            if (notStartValue != null && status != notStartValue.Value && !IsProjectChangeUser(db))
                return false;
        }

        return Session.CanModify(moduleCode);
    }
}
```

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectFilePermissionTests"`
Expected: PASS，7 个用例全绿（`TC-PFP-03` 是 `Theory`，计 3 例）。

- [ ] **Step 5: 变异检验（确认用例真的钉得住）**

把 `CanManage` 里 `if (!Session.RolePermissions.ContainsKey(moduleCode)) return false;` 整行删掉 → 重跑 → `TC-PFP-02` 必须失败。改回来，重跑确认恢复全绿。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Services/ProjectFilePermission.cs QQCPA.UITests/ProjectFilePermissionTests.cs
git commit -m "$(cat <<'EOF'
feat(services): 文件面板写权限规则外提为 ProjectFilePermission

从 ProjectWindow 的三个私有属性逐字外提，行为不变（TC-PFP-01..07 钉住）。
列表页右列要用同一条规则，故必须只有一份实现（spec 2026-09-19B §6.5）。

Co-Authored-By: Claude Code <noreply@anthropic.com>
EOF
)"
```

---

### Task 2: `ChatService` 意图记录修复 + 两处可测性 seam

**Files:**
- Modify: `QQCPA/Services/ChatService.cs`（构造器 `:33-51`、`JoinProjectAsync` `:64-72`、`LeaveProjectAsync` `:75-81`、`MarkReadAsync` `:212`）
- Test: `QQCPA.UITests/ChatServiceIntentTests.cs`

**Interfaces:**
- Consumes: 无（本任务不依赖 Task 1）。
- Produces（Task 3 / Task 5 / Task 6 依赖）：
  - `ChatService(string? serverUrl = null)` 构造重载
  - `bool ChatService.CurrentProjectIdForTest { get; }`（**public**）
  - `virtual Task ChatService.MarkReadAsync(int projectId)`

- [ ] **Step 1: 写失败测试**

新建 `QQCPA.UITests/ChatServiceIntentTests.cs`。要点：指向**死端口**让服务确定性地处于断线态——不依赖 FileServer 是否在跑，也就与 AppFixture 无关：

```csharp
using QQCPA.Services;
using System;
using System.Threading.Tasks;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19B §7.2 / TC-CHAT-*：`_currentProjectId` 的语义是
/// 「本面板**意图**所在的组」，不是「已成功加入的组」。
///
/// 断线期间的 Join 早退若不记录意图，Reconnected 处理器（ChatService.cs:43-50）会按过期的
/// `_currentProjectId` 重新入组——面板显示项目 B、连接却加入项目 A，静默接错群。
///
/// 观察手段：把服务指向死端口（127.0.0.1:1）→ 确定性地断线，无需 FileServer。
/// 死端口连接被拒是即时的，不会等待超时。
///
/// **本类不是纯函数测试**：`ChatService` 的字段初始化器里有 `new SageLightDbContext()`，
/// 构造即需要连接串，故**必须**进后端集合、**必须**调 TestConfigBootstrap.Ensure()
/// （不满足全局约束里「纯函数测试类不加该 attribute」的豁免条件）。</summary>
[Collection("QQCPA Backend")]
public class ChatServiceIntentTests
{
    private const string DeadServer = "http://127.0.0.1:1";
    private const int ProjectA = 52901;
    private const int ProjectB = 52902;

    public ChatServiceIntentTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-CHAT-01 断线时 Join(B) 也要记下意图 B")]
    public async Task JoinWhileDisconnected_RecordsIntent()
    {
        var chat = new ChatService(DeadServer);
        Assert.False(chat.IsConnected);   // 前置：死端口上连不上

        await chat.JoinProjectAsync(ProjectB);

        Assert.Equal(ProjectB, chat.CurrentProjectIdForTest);
    }

    [Fact(DisplayName = "TC-CHAT-02 断线时 Leave(B) 要把意图清 0（否则重连会复活已关闭的群）")]
    public async Task LeaveWhileDisconnected_ClearsIntent()
    {
        var chat = new ChatService(DeadServer);
        await chat.JoinProjectAsync(ProjectB);

        await chat.LeaveProjectAsync(ProjectB);

        Assert.Equal(0, chat.CurrentProjectIdForTest);
    }

    [Fact(DisplayName = "TC-CHAT-03 断线时从 A 切到 B，意图是 B 而不是 A（重连加入的将是 B）")]
    public async Task SwitchWhileDisconnected_IntentIsNewProject()
    {
        var chat = new ChatService(DeadServer);
        await chat.JoinProjectAsync(ProjectA);

        await chat.JoinProjectAsync(ProjectB);

        Assert.Equal(ProjectB, chat.CurrentProjectIdForTest);
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ChatServiceIntentTests"`
Expected: 编译失败 —— `error CS1729: "ChatService"不包含采用 1 个参数的构造函数`（重载还没加）。加上重载后重跑，`TC-CHAT-01`/`03` 与 `TC-CHAT-02` 都应因 `CurrentProjectIdForTest` 仍是旧值而 **FAIL**（断言 0 != 52902 之类），这就是要修的行为。

- [ ] **Step 3: 改实现**

`QQCPA/Services/ChatService.cs` 改 5 处：

（a）构造器加可注入 `serverUrl` 的重载，并把默认构造转发给它：

```csharp
    public ChatService() : this(null) { }

    /// <summary>可注入服务地址：直测需要「确定性地连不上」以观察断线路径（spec 2026-09-19B §7.2），
    /// 与 <see cref="ChatFileService(string?)"/> 同一路数。</summary>
    public ChatService(string? serverUrl)
    {
        var url = serverUrl ?? ConfigurationManager.AppSettings["ChatServerUrl"] ?? "http://localhost:5000";
        _hub = new HubConnectionBuilder()
            .WithUrl(url + "/chatHub")
            .WithAutomaticReconnect(new InfiniteRetryPolicy())
            .Build();
        // …以下原样保留（On/Reconnecting/Closed/Reconnected 四个挂接）
    }
```

（b）加直测锚点（放在事件声明之后、构造器之前）：

```csharp
    /// <summary>直测用只读视图：本面板**意图**所在的组（0 = 无）。
    /// 必须是 public：本仓没有 InternalsVisibleTo，internal 在测试程序集里编译不过
    /// （既有 ProjectChatPanel.CurrentProjectIdForTest 也是 public）。</summary>
    public int CurrentProjectIdForTest => _currentProjectId;
```

（c）`JoinProjectAsync` 改为先记意图再判连接：

```csharp
    public async Task JoinProjectAsync(int projectId)
    {
        // 先记意图：断线也要记住「本面板想要在 projectId 这个组」，
        // 否则 Reconnected 处理器会按过期的 _currentProjectId 加入旧组（spec 2026-09-19B §7.2）。
        var previous = _currentProjectId;
        _currentProjectId = projectId;

        await ConnectAsync();
        if (!IsConnected) return;
        if (previous > 0 && previous != projectId)
            await LeaveProjectAsync(previous);
        await _hub.InvokeAsync("JoinProject", projectId);
    }
```

（d）`LeaveProjectAsync` 改为先清意图再判连接（保持 `virtual`）：

```csharp
    /// <summary>virtual 只为直测可观察：测试注入录制替身，与是否连上 hub 无关（spec 2026-09-19 §5.2）。</summary>
    public virtual async Task LeaveProjectAsync(int projectId)
    {
        // 先清意图：未连接也要清，否则已关闭的群会在重连时复活（spec 2026-09-19B §7.2）。
        if (_currentProjectId == projectId) _currentProjectId = 0;
        if (!IsConnected) return;
        try { await _hub.InvokeAsync("LeaveProject", projectId); }
        catch { }
    }
```

（e）`MarkReadAsync` 加 `virtual`（直测要观察「是否请求标已读」，Task 3 用）：

```csharp
    /// <summary>把本项目内他人发来的消息记入已读表（去重，幂等）。
    /// virtual 只为直测可观察：测试注入录制替身（spec 2026-09-19B §7.1）。</summary>
    public virtual async Task MarkReadAsync(int projectId)
```

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ChatServiceIntentTests"`
Expected: PASS，3 个用例全绿。

- [ ] **Step 5: 变异检验**

把（c）里的 `_currentProjectId = projectId;` 挪回 `if (!IsConnected) return;` **之后** → 重跑 → `TC-CHAT-01` 与 `TC-CHAT-03` 必须失败；把（d）里的清 0 挪到 `if (!IsConnected) return;` 之后 → `TC-CHAT-02` 必须失败。全部改回，重跑确认全绿。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Services/ChatService.cs QQCPA.UITests/ChatServiceIntentTests.cs
git commit -m "$(cat <<'EOF'
fix(chat): 断线期间换项目不再于重连时加入旧组

_currentProjectId 的语义改为「意图所在的组」，赋值移到连通性判断之前。
此前断线时 Join(B) 早退，意图仍是 A，Reconnected 会按 A 重新入组，
而面板显示的是 B——静默接错群。

同时补两处 seam：ChatService(string? serverUrl)（死端口 → 确定性断线，
不依赖 FileServer）与 public CurrentProjectIdForTest；MarkReadAsync 转 virtual。

Co-Authored-By: Claude Code <noreply@anthropic.com>
EOF
)"
```

---

### Task 3: `ProjectChatPanel` 拆分 `PrepareProjectAsync` / `MarkReadCurrentAsync`

**Files:**
- Modify: `QQCPA/Controls/ProjectChatPanel.xaml.cs:91-124`
- Test: `QQCPA.UITests/ProjectChatPanelLifecycleTests.cs`（扩写，沿用同文件既有的 `RecordingChatService` / `RunOnSta`）

**Interfaces:**
- Consumes: Task 2 的 `virtual ChatService.MarkReadAsync(int)`。
- Produces（Task 5 / Task 6 依赖）：
  - `Task<bool> ProjectChatPanel.PrepareProjectAsync(int projectId, string projectName)`（`true` = 本次真的打开且用户有权）
  - `Task ProjectChatPanel.MarkReadCurrentAsync()`
  - `Task ProjectChatPanel.OpenProjectAsync(int, string)` **签名与净语义不变**（Task 6 的编辑窗路径零改动）

- [ ] **Step 1: 写失败测试**

在 `QQCPA.UITests/ProjectChatPanelLifecycleTests.cs` 里给 `RecordingChatService` 加一行录制，并追加三个用例。

先把既有的内嵌替身（`:28-36`）改成同时录制标已读：

```csharp
    /// <summary>录制「被请求退群」与「被请求标已读」的次数，与是否连上 hub 无关。</summary>
    private sealed class RecordingChatService : ChatService
    {
        public List<int> LeaveRequests { get; } = new();
        public List<int> MarkReadRequests { get; } = new();

        public override async Task LeaveProjectAsync(int projectId)
        {
            LeaveRequests.Add(projectId);
            await base.LeaveProjectAsync(projectId);
        }

        public override async Task MarkReadAsync(int projectId)
        {
            MarkReadRequests.Add(projectId);
            await base.MarkReadAsync(projectId);
        }
    }
```

再追加用例（放在 `TC-PCLIFE-03` 之后、`RunOnSta` 之前）：

```csharp
    [Fact(DisplayName = "TC-PCLIFE-04 PrepareProjectAsync 只入群拉消息，不标已读（D2：点开页签才标）")]
    public void Prepare_DoesNotMarkRead()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new RecordingChatService();
            var panel = new ProjectChatPanel(chat);

            var prepared = await panel.PrepareProjectAsync(52987, "生命周期探针");
            return (prepared, projectId: panel.CurrentProjectIdForTest,
                    loads: panel.LoadStampForTest, markReads: chat.MarkReadRequests.ToArray());
        });

        Assert.True(observed.prepared);
        Assert.Equal(52987, observed.projectId);
        Assert.Equal(1, observed.loads);                        // 真的加载了
        Assert.Empty(observed.markReads);                       // 但一次都没标
    }

    [Fact(DisplayName = "TC-PCLIFE-05 MarkReadCurrentAsync 在已打开且有权时标一次")]
    public void MarkReadCurrent_MarksOpenProject()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new RecordingChatService();
            var panel = new ProjectChatPanel(chat);
            await panel.PrepareProjectAsync(52987, "生命周期探针");

            await panel.MarkReadCurrentAsync();
            return chat.MarkReadRequests.ToArray();
        });

        Assert.Equal(new[] { 52987 }, observed);
    }

    [Fact(DisplayName = "TC-PCLIFE-06 OpenProjectAsync 净语义不变：有权 → 标了已读")]
    public void OpenProject_StillMarksRead()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new RecordingChatService();
            var panel = new ProjectChatPanel(chat);

            await panel.OpenProjectAsync(52987, "生命周期探针");   // 编辑窗路径
            var afterFirst = chat.MarkReadRequests.Count;
            await panel.OpenProjectAsync(52987, "生命周期探针");   // 幂等命中
            return (afterFirst, afterSecond: chat.MarkReadRequests.Count);
        });

        // 有权 → 标一次
        Assert.Equal(1, observed.afterFirst);
        // 幂等命中（Prepare 返回 false）→ 不再标第二次，与拆分前的守卫语义一致
        Assert.Equal(1, observed.afterSecond);
    }
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectChatPanelLifecycleTests"`
Expected: 编译失败 —— `error CS1061: "ProjectChatPanel"不包含"PrepareProjectAsync"的定义`（方法还没拆）。

- [ ] **Step 3: 改实现**

把 `QQCPA/Controls/ProjectChatPanel.xaml.cs:91-124` 的 `OpenProjectAsync` 整段替换为三个方法。注意两处刻意的语义选择，都要落到注释里：

```csharp
    /// <summary>打开某项目群聊（窗口切到「群聊」页签时调用）。签名与净语义不变（spec 2026-09-19B §7.1）：
    /// 先 Prepare（内含 Join），再标已读。Prepare 返回 false 的两条路径（已打开 / 无权）都不标已读，
    /// 与拆分前那道守卫「不重复标已读」的行为一致。</summary>
    public async Task OpenProjectAsync(int projectId, string projectName)
    {
        if (await PrepareProjectAsync(projectId, projectName))
            await MarkReadCurrentAsync();
    }

    /// <summary>准备某项目群聊：幂等守卫 → 置上下文 → 补成员表 → 权限判定 → 入群 → 拉消息。
    /// **不标已读**（spec 2026-09-19B §7.1，决策 D2：点开页签才标）。
    /// 返回 true 表示「本次真的打开且用户有权」。</summary>
    public async Task<bool> PrepareProjectAsync(int projectId, string projectName)
    {
        // 幂等守卫：同一项目已打开且有权 → 直接返回，不清空消息、不重置滚动、不重复标已读（spec §5.2）
        if (_openedProjectId == projectId && _projectId == projectId && _canChat) return false;

        _projectId = projectId;
        _openedProjectId = projectId;
        _loadStamp++;

        TitleText.Text = projectName;
        _messages.Clear();
        StatusBar.Visibility = Visibility.Collapsed;

        await _chat.EnsureMembersAsync(projectId);
        _canChat = _chat.CanAccessProjectChat(projectId);
        if (!_canChat)
        {
            ShowStatus("您没有该项目的群聊权限");
            SetInputEnabled(false);
            await _chat.LeaveCurrentProjectAsync();
            RenderUploadArea();   // 必须重渲染：否则会残留上一个项目的进度区，按钮还连着别人的任务
            return false;
        }
        SetInputEnabled(true);
        MemberCountText.Text = $"成员 {_chat.MemberCount(projectId)}";
        await _chat.JoinProjectAsync(projectId);
        if (!_chat.IsConnected)
            ShowStatus("聊天服务未连接，仅查看历史消息");

        LoadInitial();
        RenderUploadArea();   // 重开面板能接上后台任务
        return true;
    }

    /// <summary>把当前项目标记为已读（spec 2026-09-19B §7.1，决策 D2）。未打开或无权时什么都不做。</summary>
    public async Task MarkReadCurrentAsync()
    {
        if (_projectId <= 0 || !_canChat) return;
        await _chat.MarkReadAsync(_projectId);
    }
```

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectChatPanelLifecycleTests"`
Expected: PASS，6 个用例全绿（既有的 `TC-PCLIFE-01..03` **必须继续绿**——它们钉的是拆分不该动的生命周期）。

- [ ] **Step 5: 变异检验**

把 `OpenProjectAsync` 改成无条件 `await PrepareProjectAsync(...); await MarkReadCurrentAsync();`（丢掉 `if`）→ 重跑 → `TC-PCLIFE-06` 的第二段断言（`afterSecond == 1`）必须失败。改回来，重跑确认全绿。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Controls/ProjectChatPanel.xaml.cs QQCPA.UITests/ProjectChatPanelLifecycleTests.cs
git commit -m "$(cat <<'EOF'
refactor(chat): OpenProjectAsync 拆出 Prepare / MarkReadCurrent

Prepare 只入群+拉消息，不标已读，供列表页「选中即加载、点开页签才标」使用
（spec 2026-09-19B §7.1）；OpenProjectAsync 组合回原语义，调用点零改动。

Co-Authored-By: Claude Code <noreply@anthropic.com>
EOF
)"
```

---

### Task 4: `ProjectContextSwitcher`（串行 / 末次胜 / 同项目去重）

**Files:**
- Create: `QQCPA/Services/ProjectContextSwitcher.cs`
- Test: `QQCPA.UITests/ProjectContextSwitcherTests.cs`

**Interfaces:**
- Consumes: 无。
- Produces（Task 7 依赖）：
  - `ProjectContextSwitcher(Func<int, Task> activate, Func<int, Task> deactivate)`
  - `Task ProjectContextSwitcher.SelectAsync(int projectId)`（`0` = 关闭）
  - `Task ProjectContextSwitcher.CloseAsync()`
  - `int ProjectContextSwitcher.CurrentProjectId { get; }`

- [ ] **Step 1: 写失败测试**

新建 `QQCPA.UITests/ProjectContextSwitcherTests.cs`。**纯函数，不加 `[Collection("QQCPA Backend")]`**（不碰库）：

```csharp
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19B §6.3 / TC-PSWITCH-*：切项目调度的四条语义。
/// 纯类，无 WPF、无数据库，故直测；不标 Backend collection。</summary>
public class ProjectContextSwitcherTests
{
    /// <summary>记录调用顺序；activate 可被要求「卡住」以制造飞行中的窗口。</summary>
    private sealed class Recorder
    {
        public List<string> Calls { get; } = new();
        public TaskCompletionSource? Gate { get; set; }

        public async Task ActivateAsync(int projectId)
        {
            Calls.Add($"activate({projectId})");
            if (Gate != null) await Gate.Task;
        }

        public Task DeactivateAsync(int projectId)
        {
            Calls.Add($"deactivate({projectId})");
            return Task.CompletedTask;
        }
    }

    [Fact(DisplayName = "TC-PSWITCH-01 顺序：先离开旧项目，再激活新项目")]
    public async Task Switch_DeactivatesBeforeActivating()
    {
        var rec = new Recorder();
        var switcher = new ProjectContextSwitcher(rec.ActivateAsync, rec.DeactivateAsync);

        await switcher.SelectAsync(101);
        await switcher.SelectAsync(202);

        Assert.Equal(new[] { "activate(101)", "deactivate(101)", "activate(202)" }, rec.Calls);
        Assert.Equal(202, switcher.CurrentProjectId);
    }

    [Fact(DisplayName = "TC-PSWITCH-02 同项目去重：连选三次只激活一次")]
    public async Task SameProject_ActivatedOnce()
    {
        var rec = new Recorder();
        var switcher = new ProjectContextSwitcher(rec.ActivateAsync, rec.DeactivateAsync);

        await switcher.SelectAsync(101);
        await switcher.SelectAsync(101);
        await switcher.SelectAsync(101);

        Assert.Equal(new[] { "activate(101)" }, rec.Calls);
        Assert.Equal(101, switcher.CurrentProjectId);
    }

    [Fact(DisplayName = "TC-PSWITCH-03 末次胜 + 合并：飞行中连来 B/C/D 只多落一次激活，且落的是 D")]
    public async Task RapidSelects_CoalesceToLast()
    {
        var rec = new Recorder();
        var switcher = new ProjectContextSwitcher(rec.ActivateAsync, rec.DeactivateAsync);

        rec.Gate = new TaskCompletionSource();          // 让 activate(101) 卡住
        var first = switcher.SelectAsync(101);
        await Task.Delay(50);                            // 确保 101 已在飞
        Assert.Equal(new[] { "activate(101)" }, rec.Calls);

        _ = switcher.SelectAsync(202);                   // B、C、D 都在飞行中到来
        _ = switcher.SelectAsync(303);
        var last = switcher.SelectAsync(404);

        rec.Gate.SetResult();                            // 放行
        await first;
        await last;

        // 101 一次、404 一次；202/303 被合并掉（这正是「方向键扫 10 行只落 1 次加载」）
        Assert.Equal(new[] { "activate(101)", "deactivate(101)", "activate(404)" }, rec.Calls);
        Assert.Equal(404, switcher.CurrentProjectId);
    }

    [Fact(DisplayName = "TC-PSWITCH-04 严格串行：同一时刻只有一个 activate 在飞")]
    public async Task NeverOverlaps()
    {
        var rec = new Recorder();
        var switcher = new ProjectContextSwitcher(rec.ActivateAsync, rec.DeactivateAsync);

        rec.Gate = new TaskCompletionSource();
        var first = switcher.SelectAsync(101);
        await Task.Delay(50);
        var second = switcher.SelectAsync(202);

        await Task.Delay(50);
        // 101 还没放行，202 的 activate 绝不许已经开始
        Assert.Equal(new[] { "activate(101)" }, rec.Calls);

        rec.Gate.SetResult();
        await first;
        await second;

        Assert.Equal(202, switcher.CurrentProjectId);
    }

    [Fact(DisplayName = "TC-PSWITCH-05 CloseAsync：离开当前项目并把当前置 0")]
    public async Task Close_DeactivatesAndClears()
    {
        var rec = new Recorder();
        var switcher = new ProjectContextSwitcher(rec.ActivateAsync, rec.DeactivateAsync);
        await switcher.SelectAsync(101);

        await switcher.CloseAsync();

        Assert.Equal(0, switcher.CurrentProjectId);
        Assert.Equal(new[] { "activate(101)", "deactivate(101)" }, rec.Calls);
    }

    [Fact(DisplayName = "TC-PSWITCH-06 未选任何项目时 CloseAsync 是空操作")]
    public async Task Close_WhenNothingSelected_IsNoOp()
    {
        var rec = new Recorder();
        var switcher = new ProjectContextSwitcher(rec.ActivateAsync, rec.DeactivateAsync);

        await switcher.CloseAsync();

        Assert.Empty(rec.Calls);
        Assert.Equal(0, switcher.CurrentProjectId);
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectContextSwitcherTests"`
Expected: 编译失败 —— `error CS0246: 未能找到类型或命名空间名"ProjectContextSwitcher"`。

- [ ] **Step 3: 写实现**

新建 `QQCPA/Services/ProjectContextSwitcher.cs`：

```csharp
using System;
using System.Threading.Tasks;

namespace QQCPA.Services;

/// <summary>项目上下文切换器（spec 2026-09-19B §6.3）：严格串行 + 末次胜 + 同项目去重。
///
/// 纯类，零 WPF 依赖：宿主注入 activate/deactivate，故可直测。
///
/// **线程约束（spec §4.5）**：本类刻意用「await 前序 → 让出一拍 → 续跑」的接力方式，
/// 且**不加** ConfigureAwait(false)。宿主在 UI 线程调用 SelectAsync 时，
/// `await previous`（已完成）与 `await Task.Yield()` 都会捕获调用方的
/// DispatcherSynchronizationContext，于是整条链留在 UI 线程——activate 里改绑定到 UI 的
/// ObservableCollection 才合法。若改成 ContinueWith(..., TaskScheduler.Default)，
/// 泵会在线程池上开跑并丢掉 UI 上下文，activate 随即抛 NotSupportedException。</summary>
public sealed class ProjectContextSwitcher
{
    private readonly Func<int, Task> _activate;
    private readonly Func<int, Task> _deactivate;
    private readonly object _gate = new();

    private Task _chain = Task.CompletedTask;
    private int _desired;      // 期望所在的项目；0 = 无
    private int _current;      // 已生效的项目；0 = 无
    private bool _dirty;       // 是否有尚未被泵消费的期望

    public ProjectContextSwitcher(Func<int, Task> activate, Func<int, Task> deactivate)
    {
        _activate = activate ?? throw new ArgumentNullException(nameof(activate));
        _deactivate = deactivate ?? throw new ArgumentNullException(nameof(deactivate));
    }

    /// <summary>已生效的项目（0 = 无）。</summary>
    public int CurrentProjectId { get { lock (_gate) return _current; } }

    /// <summary>请求切到 projectId（0 = 关闭）。同项目已生效则直接返回；
    /// 飞行中到来的请求互相覆盖而不排队，故连点 N 次只多落一次激活。</summary>
    public Task SelectAsync(int projectId)
    {
        Task chain;
        lock (_gate)
        {
            if (projectId == _desired && projectId == _current) return Task.CompletedTask;
            _desired = projectId;
            _dirty = true;
            chain = _chain = RelayAsync(_chain);
        }
        return chain;
    }

    /// <summary>关闭：切到「无项目」。</summary>
    public Task CloseAsync() => SelectAsync(0);

    private async Task RelayAsync(Task previous)
    {
        await previous;      // 严格串行：同一时刻只有一个泵在跑
        // 刻意让出一拍：避免在 SelectAsync 的锁内同步续跑，从而杜绝
        // activate 重入 SelectAsync 时把新链覆盖掉的窗口；也保证 _chain 已赋值。
        await Task.Yield();
        await PumpAsync();
    }

    private async Task PumpAsync()
    {
        int target;
        lock (_gate)
        {
            if (!_dirty) return;     // 同一批请求已被前一个泵消费掉
            _dirty = false;
            target = _desired;
        }

        int from;
        lock (_gate) from = _current;
        if (target == from) return;

        if (from != 0) await _deactivate(from);      // 顺序：先离开旧项目
        if (target != 0) await _activate(target);    // 再激活新项目

        lock (_gate) _current = target;
    }
}
```

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectContextSwitcherTests"`
Expected: PASS，6 个用例全绿。

- [ ] **Step 5: 变异检验（两条都要咬）**

> **实施期修正（Δ）：本步原先给的变异 1（删 `_dirty`）是无效杠杆，已换掉。**
> 我在派发前先论证了「该行能否影响返回值/副作用」，发现 `_dirty` **行为上完全惰性**：`PumpAsync` 末尾的 `if (target == from) return;` 已经提供了幂等——每次 Pump 都从 `_desired` 现读目标、并在结束时把 `_current` 置为它，所以任何多余的 Pump 都会在 `target == from` 处直接返回。删掉 `_dirty` 只会让若干 Pump 空跑，调用序列一字不差，任何断言都不会变红。
> 结论：`_dirty` 是**纯优化**（省掉无意义的 Pump 执行），保留它但**不得为它要求测试**；评审也不得把它当缺陷。同时这也排除了原先那个变异作为证据的资格。

1. **把 `PumpAsync` 里的 `if (target == from) return;` 删掉** → 重跑 → `TC-PSWITCH-02` 必须失败（连选同一项目三次时，后续 Pump 会各自多发一对 `deactivate(101)`/`activate(101)`，而该用例断言 `Calls == ["activate(101)"]`）。**这一条是可观测的**：删除该行会让「同项目去重」不再由它兜底。
2. 把 `if (from != 0) await _deactivate(from);` 移到 `await _activate(target);` **之后** → 重跑 → `TC-PSWITCH-01` 必须失败（它断言精确序列 `["activate(101)", "deactivate(101)", "activate(202)"]`，换序即不匹配）。

两条都改回来，重跑确认全绿。若任一条实测不咬，按既有规矩**如实上报并换一条先论证过可观测的**，不许改断言去凑红。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Services/ProjectContextSwitcher.cs QQCPA.UITests/ProjectContextSwitcherTests.cs
git commit -m "$(cat <<'EOF'
feat(services): 新增 ProjectContextSwitcher（串行/末次胜/去重）

列表页连点切行会交叉 Leave/Join 并每次打满一次加载，故把调度抽成
零 WPF 依赖的纯类：严格串行 + 飞行中请求合并为最后一次 + 同项目去重，
且整条链留在调用方（UI）上下文，activate 里改 UI 集合才合法。

Co-Authored-By: Claude Code <noreply@anthropic.com>
EOF
)"
```

---

### Task 5: 共用控件 `ProjectRightColumn`

**Files:**
- Create: `QQCPA/Controls/ProjectRightColumn.xaml`
- Create: `QQCPA/Controls/ProjectRightColumn.xaml.cs`
- Test: `QQCPA.UITests/ProjectRightColumnTests.cs`

**Interfaces:**
- Consumes: Task 3 的 `ProjectChatPanel.PrepareProjectAsync` / `MarkReadCurrentAsync` / `CloseProjectAsync`；`ProjectFilePanel.LoadAsync(int)` / `ShowNotSavedHint()` / `RefreshAsync()` / `RefreshPermissions()` / `CanManageResolver`。
- Produces（Task 6 / Task 7 依赖）：
  - `enum ChatLoadMode { LazyOnTab, EagerOnSelect }`（`QQCPA.Controls` 命名空间）
  - `ProjectFilePanel ProjectRightColumn.FilePanel { get; }`
  - `ProjectChatPanel ProjectRightColumn.ChatPanel { get; }`
  - `Func<bool>? ProjectRightColumn.CanManageResolver { get; set; }`
  - `bool ProjectRightColumn.IsChatTabSelected { get; }`
  - `void ProjectRightColumn.SetChatAvailable(bool available, string hint)`
  - `ChatLoadMode ProjectRightColumn.ChatLoadMode { get; set; }`
  - `int ProjectRightColumn.CurrentProjectId { get; }`
  - `ProjectRightColumn()` 与 `ProjectRightColumn(ProjectChatPanel? chatPanel, ProjectFilePanel? filePanel)`（注入重载，直测用）
  - `Task ProjectRightColumn.SelectProjectAsync(int projectId, string projectName)`
  - `Task ProjectRightColumn.CloseAsync()`
  - `void ProjectRightColumn.ShowNotSavedHint()`
  - `string ProjectRightColumn.ChatHintTextForTest { get; }` / `Visibility ProjectRightColumn.ChatTabVisibilityForTest { get; }` / `Task ProjectRightColumn.OpenChatTabForTestAsync()`
    （**实施期修正**：本行原列 `bool IsChatTabPresentForTest`，它恒真、钉不住任何东西，已删除；替换为可失败的 `ChatTabVisibilityForTest`。详见 Step 4 的 Δ 第 3 条）

- [ ] **Step 1: 写失败测试**

新建 `QQCPA.UITests/ProjectRightColumnTests.cs`。**注意**：`SetChatAvailable` 后控件必须已进可视树才谈得上可见性；这里断言的是 `Visibility` 属性值，构造出来即可读，无需 `Show()`。

```csharp
using QQCPA.Controls;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19B §4 / TC-PRCOL-*：共用右列的页签策略与生命周期。
/// 群聊加载的真实网络副作用由注入的录制替身观察（ChatService.MarkReadAsync 已 virtual）。</summary>
[Collection("QQCPA Backend")]
public class ProjectRightColumnTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(60);

    public ProjectRightColumnTests() => TestConfigBootstrap.Ensure();

    private sealed class RecordingChatService : ChatService
    {
        public List<int> MarkReadRequests { get; } = new();
        public override async Task MarkReadAsync(int projectId)
        {
            MarkReadRequests.Add(projectId);
            await base.MarkReadAsync(projectId);
        }
    }

    [Fact(DisplayName = "TC-PRCOL-01 默认停在「文件管理」；LazyOnTab 下选中项目不 prepare 群聊")]
    public void LazyOnTab_DefaultsToFileTab_AndDoesNotPrepare()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var column = new ProjectRightColumn(new ProjectChatPanel(new RecordingChatService()), null)
            {
                ChatLoadMode = ChatLoadMode.LazyOnTab
            };

            // 构造后默认停在「文件管理」：DXTabControl 在解析期会选中**第一个**页签（群聊），
            // 是构造器显式改回 FileTabItem 才成为既定行为（spec §5 第 1 条）。
            // 声明顺序是「群聊」在前，故这条断言真的能咬住 —— 删掉构造器那一行就会失败。
            var defaultIsFileTab = !column.IsChatTabSelected;

            await column.SelectProjectAsync(52987, "右列探针");
            return (defaultIsFileTab,
                    chatProject: column.ChatPanel.CurrentProjectIdForTest,
                    current: column.CurrentProjectId);
        });

        Assert.True(observed.defaultIsFileTab);      // 默认页签 = 文件管理
        Assert.Equal(52987, observed.current);       // 文件面板照常加载（CurrentProjectId 已置）
        Assert.Equal(0, observed.chatProject);       // 但群聊一次都没碰
    }

    [Fact(DisplayName = "TC-PRCOL-02 EagerOnSelect：选中即 prepare 群聊，但不标已读（D1 + D2）")]
    public void EagerOnSelect_PreparesWithoutMarkingRead()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new RecordingChatService();
            var column = new ProjectRightColumn(new ProjectChatPanel(chat), null)
            {
                ChatLoadMode = ChatLoadMode.EagerOnSelect
            };

            await column.SelectProjectAsync(52987, "右列探针");
            return (chatProject: column.ChatPanel.CurrentProjectIdForTest, markReads: chat.MarkReadRequests.Count);
        });

        Assert.Equal(52987, observed.chatProject);   // 已 prepare（已入群、消息已就绪）
        Assert.Equal(0, observed.markReads);         // 但没标已读
    }

    [Fact(DisplayName = "TC-PRCOL-03 点开「群聊」页签 → 标已读，且只标一次")]
    public void ChatTabSelected_MarksReadOnce()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new RecordingChatService();
            var column = new ProjectRightColumn(new ProjectChatPanel(chat), null)
            {
                ChatLoadMode = ChatLoadMode.EagerOnSelect
            };

            await column.SelectProjectAsync(52987, "右列探针");
            var afterSelect = chat.MarkReadRequests.Count;

            await column.OpenChatTabForTestAsync();      // 模拟用户点开群聊页签
            var afterOpen = chat.MarkReadRequests.Count;

            await column.OpenChatTabForTestAsync();      // 再点一次（幂等）
            return (afterSelect, afterOpen, afterSecondOpen: chat.MarkReadRequests.Count);
        });

        Assert.Equal(0, observed.afterSelect);        // D2：选中时不标
        Assert.Equal(1, observed.afterOpen);          // 点开页签才标，且只标一次
        Assert.Equal(1, observed.afterSecondOpen);    // 再点幂等
    }

    [Fact(DisplayName = "TC-PRCOL-04 SetChatAvailable(false) 折叠群聊面板、显示提示，且页签仍在")]
    public void ChatUnavailable_CollapsesPanelKeepsTab()
    {
        var observed = RunOnSta(() =>
        {
            var column = new ProjectRightColumn();
            column.SetChatAvailable(false, "保存项目后可用");
            return (chatVisible: column.ChatPanel.Visibility,
                    tabVisible: column.IsChatTabPresentForTest,
                    hint: column.ChatHintTextForTest);
        });

        Assert.Equal(Visibility.Collapsed, observed.chatVisible);
        Assert.True(observed.tabVisible);              // 页签仍在（与现状逐字一致）
        Assert.Equal("保存项目后可用", observed.hint);
    }

    [Fact(DisplayName = "TC-PRCOL-05 群聊不可用时，即便 EagerOnSelect 也不 prepare")]
    public void ChatUnavailable_NeverPrepares()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var column = new ProjectRightColumn { ChatLoadMode = ChatLoadMode.EagerOnSelect };
            column.SetChatAvailable(false, "保存项目后可用");
            await column.SelectProjectAsync(52987, "右列探针");
            return column.ChatPanel.CurrentProjectIdForTest;
        });

        Assert.Equal(0, observed);
    }

    [Fact(DisplayName = "TC-PRCOL-06 CloseAsync 释放项目上下文（群聊面板归零）")]
    public void CloseAsync_ReleasesContext()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var column = new ProjectRightColumn(new ProjectChatPanel(new RecordingChatService()), null)
            {
                ChatLoadMode = ChatLoadMode.EagerOnSelect
            };
            await column.SelectProjectAsync(52987, "右列探针");
            await column.CloseAsync();
            return (current: column.CurrentProjectId, chatProject: column.ChatPanel.CurrentProjectIdForTest);
        });

        Assert.Equal(0, observed.current);
        Assert.Equal(0, observed.chatProject);
    }

    private T RunOnSta<T>(Func<Task<T>> action)
    {
        Exception? error = null;
        T result = default!;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
                var task = action();
                var frame = new DispatcherFrame();
                _ = task.ContinueWith(_ => frame.Continue = false, CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                if (!task.IsCompleted) Dispatcher.PushFrame(frame);
                result = task.GetAwaiter().GetResult();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(StaTimeout))
            throw new TimeoutException($"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成");
        if (error is not null) throw new InvalidOperationException("STA 动作抛出", error);
        return result;
    }

    private T RunOnSta<T>(Func<T> action) => RunOnSta(() => Task.FromResult(action()));
}
```

> **观察手段（已裁定，不留裁量）**：全部用 `ProjectRightColumn(ProjectChatPanel?, ProjectFilePanel?)` 注入重载把 `RecordingChatService` 送进去，断言「录到的标记已读请求」——不读真库的读状态表（时序脆弱），也不依赖真实 hub。
> 规则：**凡会真正走到 `PrepareProjectAsync` 的用例都必须注入替身**（否则会真的入群）；`TC-PRCOL-01`（LazyOnTab 不 prepare）与 `TC-PRCOL-05`（群聊不可用）结构上走不到 prepare，用默认构造即可，但 05 仍断言面板字段。
> `TC-PRCOL-02/03/06` 已按此写死注入。

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectRightColumnTests"`
Expected: 编译失败 —— `error CS0246: 未能找到类型或命名空间名"ProjectRightColumn"`。

- [ ] **Step 3: 写实现**

先新建 `QQCPA/Controls/ProjectRightColumn.xaml`（结构搬自 `QQCPA/Views/ProjectManagement/ProjectWindow.xaml:564-581`）。

**与原文的唯一差别**：两个面板**不在 XAML 里声明**，改为占位 `Grid`，由构造器把面板实例加进去。原因是本任务需要可注入替身的直测（`TC-PRCOL-02/03` 要观察「是否标已读」），而写在 XAML 里的元素只能靠「从可视树里摘掉再塞一个」来替换——那条路又脆又难读；程序化加入则一次到位。两个宿主 Grid 的 `x:Name` 就叫 `ChatHostGrid` / `FileHostGrid`。

```xml
<UserControl x:Class="QQCPA.Controls.ProjectRightColumn"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:dx="http://schemas.devexpress.com/winfx/2008/xaml/core">
    <dx:DXTabControl x:Name="RightTabControl" SelectionChanged="RightTabControl_SelectionChanged">
        <dx:DXTabItem x:Name="ChatTabItem" Header="群聊">
            <Grid>
                <Grid.RowDefinitions>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="*"/>
                </Grid.RowDefinitions>
                <TextBlock Grid.Row="0" x:Name="ChatNotSavedHint" Margin="8"
                           Text="保存项目后可用" Foreground="#FF808080"
                           Visibility="Collapsed"/>
                <!-- 面板由构造器程序化加入（可注入替身，见 .xaml.cs 的构造重载） -->
                <Grid Grid.Row="1" x:Name="ChatHostGrid"/>
            </Grid>
        </dx:DXTabItem>
        <dx:DXTabItem Header="文件管理" x:Name="FileTabItem">
            <Grid x:Name="FileHostGrid"/>
        </dx:DXTabItem>
    </dx:DXTabControl>
</UserControl>
```

再新建 `QQCPA/Controls/ProjectRightColumn.xaml.cs`：

```csharp
using DevExpress.Xpf.Core;
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Controls;

/// <summary>群聊加载模式（spec 2026-09-19B §4.3）——右列的**唯一**策略开关。</summary>
public enum ChatLoadMode
{
    /// <summary>切到「群聊」页签才准备（项目编辑窗）。</summary>
    LazyOnTab,
    /// <summary>选中项目就准备（列表页，决策 D1）。</summary>
    EagerOnSelect
}

/// <summary>项目右列：群聊 + 文件管理双页签。视图与面板生命周期在此，调度策略由宿主注入（spec §3.2）。</summary>
public partial class ProjectRightColumn : UserControl
{
    private bool _chatAvailable = true;
    private ChatLoadMode _chatMode = ChatLoadMode.LazyOnTab;
    private int _pendingProjectId;            // 当前选中项目（点开页签时要 prepare 的目标）
    private string _pendingProjectName = "";
    private int _preparedProjectId;           // 已 prepare 过的项目（避免重复入群）

    private readonly ProjectChatPanel _chatPanel;
    private readonly ProjectFilePanel _filePanel;

    public ProjectRightColumn() : this(null, null) { }

    /// <summary>可注入两个面板：直测需要观察「是否 prepare / 是否标已读 / 是否退群」，
    /// 不能依赖真实 hub 连接（与 ProjectChatPanel(ChatService?)、
    /// ProjectFilePanel(ChatFileService?, ChatFileService?) 的既有注入风格一致，spec §4.2）。
    /// 两个面板在此**程序化**加入可视树，而不是写在 XAML 里——这样注入真正替换掉
    /// 可视树中的那一个，而不是只换掉一个字段。</summary>
    public ProjectRightColumn(ProjectChatPanel? chatPanel, ProjectFilePanel? filePanel)
    {
        InitializeComponent();

        // 不要设 Grid.SetRow：ChatHostGrid 自身没有 RowDefinitions（只有一行隐式的 row 0），
        // 把子元素放到 row 1 会落进不存在的行 → 面板高度塌成 0。行位置由外层 Grid 的
        // Grid.Row="1" 决定，那是 ChatHostGrid 自己的属性。
        _chatPanel = chatPanel ?? new ProjectChatPanel();
        ChatHostGrid.Children.Add(_chatPanel);

        _filePanel = filePanel ?? new ProjectFilePanel();
        FileHostGrid.Children.Add(_filePanel);

        RightTabControl.SelectedItem = FileTabItem;   // 默认停在文件管理（spec §5 第 1 条）
    }

    /// <summary>文件面板（宿主刷新权限/重拉清单用）。</summary>
    public ProjectFilePanel FilePanel => _filePanel;

    /// <summary>群聊面板（宿主与测试断言用）。</summary>
    public ProjectChatPanel ChatPanel => _chatPanel;

    /// <summary>文件面板写权限回调，透传。</summary>
    public Func<bool>? CanManageResolver
    {
        get => _filePanel.CanManageResolver;
        set => _filePanel.CanManageResolver = value;
    }

    /// <summary>群聊当前是否是选中的页签。</summary>
    public bool IsChatTabSelected => ReferenceEquals(RightTabControl.SelectedItem, ChatTabItem);

    /// <summary>直测锚点：群聊页签是否仍然存在（不可用时只折叠面板，页签保留）。</summary>
    public bool IsChatTabPresentForTest => ChatTabItem != null;

    /// <summary>直测锚点：提示文案。</summary>
    public string ChatHintTextForTest => ChatNotSavedHint.Text;

    /// <summary>直测锚点：模拟用户点开「群聊」页签。</summary>
    public Task OpenChatTabForTestAsync()
    {
        RightTabControl.SelectedItem = ChatTabItem;
        return OpenChatOnTabAsync();
    }

    /// <summary>群聊可用性（项目编辑窗的新建态传 false）。
    /// false 时**页签仍在**，只折叠页签内的面板并显示提示（spec §4.2 / §5 第 2 条）。</summary>
    public void SetChatAvailable(bool available, string hint)
    {
        _chatAvailable = available;
        ChatNotSavedHint.Text = hint;
        ChatNotSavedHint.Visibility = available ? Visibility.Collapsed : Visibility.Visible;
        _chatPanel.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>群聊加载模式（spec §4.3）。</summary>
    public ChatLoadMode ChatLoadMode
    {
        get => _chatMode;
        set => _chatMode = value;
    }

    /// <summary>当前项目（0 = 无）。</summary>
    public int CurrentProjectId => _pendingProjectId;

    /// <summary>项目尚未保存（新建窗口）：文件面板只读并提示（spec §4.2 透传）。</summary>
    public void ShowNotSavedHint() => _filePanel.ShowNotSavedHint();

    /// <summary>切换到某项目：文件清单与群聊在**同一槽位内并发**，跨槽位由宿主用
    /// ProjectContextSwitcher 串行（spec §4.5）。projectId &lt;= 0 等价于 CloseAsync。</summary>
    public async Task SelectProjectAsync(int projectId, string projectName)
    {
        if (projectId <= 0)
        {
            await CloseAsync();
            return;
        }

        _pendingProjectId = projectId;
        _pendingProjectName = projectName;

        var fileTask = _filePanel.LoadAsync(projectId);   // 先起：与群聊并发
        var chatOk = false;
        try
        {
            if (ShouldPrepareOn())
                chatOk = await _chatPanel.PrepareProjectAsync(projectId, projectName);
        }
        finally
        {
            await fileTask;   // 无论群聊成败都等文件清单落地（也避免未观察的异常）
        }
        if (chatOk) _preparedProjectId = projectId;
    }

    /// <summary>释放当前项目：退群 + 退订 + 面板清空（spec §4.2 / §6.6）。</summary>
    public async Task CloseAsync()
    {
        _pendingProjectId = 0;
        _pendingProjectName = "";
        _preparedProjectId = 0;
        await _chatPanel.CloseProjectAsync();
    }

    /// <summary>此刻该不该 prepare：EagerOnSelect 一律；LazyOnTab 仅在群聊页签已被选中时
    /// （否则「停在群聊页签上切行」会因为 SelectionChanged 不再触发而永不 prepare）。</summary>
    private bool ShouldPrepareOn() =>
        _chatAvailable && (_chatMode == ChatLoadMode.EagerOnSelect || IsChatTabSelected);

    private void RightTabControl_SelectionChanged(object sender, TabControlSelectionChangedEventArgs e)
    {
        // 解析期首选不是用户行为（spec §4.4），控件自身的 IsInitialized 即可判定
        if (!IsInitialized) return;
        if (!_chatAvailable) return;
        if (!IsChatTabSelected) return;
        if (_pendingProjectId <= 0) return;
        _ = OpenChatOnTabAsync();
    }

    /// <summary>点开「群聊」页签：必要时此刻才 prepare（LazyOnTab），然后标已读（决策 D2，spec §7.1）。</summary>
    private async Task OpenChatOnTabAsync()
    {
        var projectId = _pendingProjectId;
        var projectName = _pendingProjectName;
        try
        {
            if (_preparedProjectId != projectId)
            {
                if (!await _chatPanel.PrepareProjectAsync(projectId, projectName)) return;
                _preparedProjectId = projectId;
            }
            await _chatPanel.MarkReadCurrentAsync();
        }
        catch (Exception ex)
        {
            // spec §8：不得让页签切换炸掉
            Debug.WriteLine($"打开群聊失败: {ex.Message}");
        }
    }
}
```

- [ ] **Step 4: 运行测试确认通过**

> **实施期修正（Δ，三条——都是本计划的错，不是实现者的）**
>
> **(1) 本步原写「6 个用例全绿」，按 Step 3 的代码达不到。** `OpenChatTabForTestAsync` 既设 `SelectedItem`（**真的会**触发 `SelectionChanged`）**又**直接调 `OpenChatOnTabAsync`，于是第一次模拟点击标了两次已读（实测 `afterOpen == 2`，而用例断言 1）。修法：锚点改为**返回真实 handler 的飞行任务**（`_openOnTabTask`），不再多调一次——生产语义不变，且用例改为验证真实 `SelectionChanged` 路径。**不要**改为「每个项目只标一次」的产品语义：新消息到达后重选页签**必须**重新标记。
>
> **(2) Step 5 原第 3 条是恒等变换，不是有效杠杆。** 「把 `ChatNotSavedHint.Visibility` 与 `_chatPanel.Visibility` 两行对调」= 两条对**不同目标**的独立赋值换序，结果一字不变。应表达为**把三元表达式的两个分支对调**（极性反转）。这与 Task 4 的 `_dirty` 同型：**写变异前先确认它真的改变了行为。**
>
> **(3) Step 1 里的 `IsChatTabPresentForTest` 恒真，钉不住任何东西**（`ChatTabItem` 是 XAML 生成字段，永不为 null）。它本该守的失败恰恰是本设计起草时差点写错的那处——**把页签整个折叠**（正确行为是「页签保留、只折叠页签内的面板」，`ProjectWindow.xaml.cs:116-118`）。已改为断言 `ChatTabItem.Visibility == Visible`，并配一条变异（把页签真折叠 → `TC-PRCOL-04` 必红）。

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectRightColumnTests"`
Expected: PASS，6 个用例全绿。

- [ ] **Step 5: 变异检验**

1. 把 `ShouldPrepareOn()` 里的 `_chatAvailable &&` 删掉 → `TC-PRCOL-05` 必须失败。
2. 把 `OpenChatOnTabAsync` 里的 `await _chatPanel.MarkReadCurrentAsync();` 删掉 → `TC-PRCOL-03` 必须失败。
3. 把 `SetChatAvailable` 里两个三元的**分支对调**（极性反转；**不是**把两行换序——那是恒等变换）→ `TC-PRCOL-04` 必须失败。
4. 在 `SetChatAvailable` 里加 `ChatTabItem.Visibility = Visibility.Collapsed;`（把「折叠页签」这个真实误写做成变异）→ `TC-PRCOL-04` 必须失败，且只有它失败。

三处都改回来，重跑确认全绿。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Controls/ProjectRightColumn.xaml QQCPA/Controls/ProjectRightColumn.xaml.cs QQCPA.UITests/ProjectRightColumnTests.cs
git commit -m "$(cat <<'EOF'
feat(controls): 抽出共用右列 ProjectRightColumn

视图搬自 ProjectWindow.xaml:564-581；页签策略（ChatLoadMode）与
「点开页签才标已读」在此唯一实现，宿主只注入「何时加载哪个项目」。

Co-Authored-By: Claude Code <noreply@anthropic.com>
EOF
)"
```

---

### Task 6: `ProjectWindow` 改走共用右列（行为不变）

**Files:**
- Modify: `QQCPA/Views/ProjectManagement/ProjectWindow.xaml:562-581`
- Modify: `QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs`（`:52-90` 权限属性、`:92-123` 构造器、`:619-626` MountRightColumn、`:843-844`、`:1377-1402`、`:2081`、`:2293-2294`）
- Test: 既有 `QQCPA.UITests/ProjectWindowFilePanelTests.cs`（**不新增用例**，它是本任务的验收证据）

**Interfaces:**
- Consumes: Task 1 的 `ProjectFilePermission.*`；Task 5 的 `ProjectRightColumn` 全部成员。
- Produces: 无新接口（宿主内部改造）。

- [ ] **Step 1: 先记录改造前的回归基线**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectWindowFilePanelTests"`
Expected: PASS（记下通过数，例如 N passed / M skipped）。**这一步必须在本任务任何改动之前跑**——它就是「行为不变」的对照基线。

- [ ] **Step 2: 改 XAML**

把 `QQCPA/Views/ProjectManagement/ProjectWindow.xaml:562-581` 整段（`GridSplitter` 之后那两个 `DXTabControl` 页签及其内容）替换为：

```xml
            <GridSplitter Grid.Column="1" HorizontalAlignment="Stretch" Width="3" VerticalAlignment="Stretch"
                          Background="#FFD0D0D0" ResizeBehavior="PreviousAndNext"/>
            <local:ProjectRightColumn Grid.Column="2" x:Name="RightColumn"/>
```

`xmlns:local="clr-namespace:QQCPA.Controls"`（`:7`）已有，无需新增。

- [ ] **Step 3: 改 code-behind**

（a）三个权限属性改为委托（表达式逐字保留在 `ProjectFilePermission` 里）：

```csharp
    /// <summary>匹配老系统 WebContext.Current.User.isSupperUser（规则见 ProjectFilePermission，spec 2026-09-19B §6.5）。</summary>
    private bool IsSuperUser => ProjectFilePermission.IsSuperUser(_db);

    /// <summary>项目修改特权：超管或拥有 ProjectChangeRoles 中任一角色。</summary>
    private bool IsProjectChangeUser => ProjectFilePermission.IsProjectChangeUser(_db);
```

```csharp
    /// <summary>文件管理面板权限（spec 2026-09-16 §4）：与 CanEditThisProject 同规则、固定基本信息子模块；
    /// 面板在 tab 外不随选中页切换，上传是后台传输、不要求编辑模式。</summary>
    private bool CanManageProjectFiles =>
        ProjectFilePermission.CanManage(_db, _project?.Status, Session.CurrentModuleId + "001");
```

（b）`InitRightColumn`（`:112-123`）改为：

```csharp
    /// <summary>右列的纯视图默认态（不碰数据库，故放构造器而非 Window_Loaded，spec §11.1 T10）。
    /// 默认停在「文件管理」（共用控件构造期已设，spec 2026-09-19B §5 第 1 条）；
    /// 未保存项目折叠群聊面板并提示（§5 第 2 条）。关窗退群的订阅也在这里挂：
    /// 与「不碰数据库」同理，不依赖 Window_Loaded 那一长串可失败的加载。</summary>
    private void InitRightColumn()
    {
        RightColumn.SetChatAvailable(!_isNew && _project.ProjectId > 0, "保存项目后可用");

        // 退订再订阅：本方法在窗口生命周期内只跑一次，但保持与面板内部事件挂接同一路数（幂等）。
        Closed -= Window_Closed;
        Closed += Window_Closed;
    }
```

（c）`MountRightColumn`（`:619-626`）改为：

```csharp
    /// <summary>挂载/刷新右列上下文：权限回调 + 项目加载或未保存提示。
    /// 编辑窗用 LazyOnTab（§5 第 5 条）：构造期默认停在「文件管理」，故 SelectProjectAsync
    /// 只加载文件清单，群聊保持**未加载**，等用户切到群聊页签。</summary>
    private void MountRightColumn()
    {
        RightColumn.CanManageResolver = () => CanManageProjectFiles;
        if (!_isNew && _project.ProjectId > 0)
            _ = RightColumn.SelectProjectAsync(_project.ProjectId, _project.Name ?? "");
        else
            RightColumn.ShowNotSavedHint();
    }
```

（d）删掉 `RightTabControl_SelectionChanged`（`:1377-1386`）与 `OpenChatAsync`（`:1390-1400`）两个方法整体；`Window_Closed`（`:1402`）改为：

```csharp
    private void Window_Closed(object? sender, EventArgs e) => _ = RightColumn.CloseAsync();
```

（e）三处 `FilePanel.*` 调用改为经由右列：

| 位置 | 原 | 新 |
|---|---|---|
| `BtnRefresh_Click` `:843-844` | `FilePanel.RefreshPermissions(); _ = FilePanel.RefreshAsync();` | `RightColumn.FilePanel.RefreshPermissions(); _ = RightColumn.FilePanel.RefreshAsync();` |
| `SetCurrentUserControl` `:2081` | `FilePanel.RefreshPermissions();` | `RightColumn.FilePanel.RefreshPermissions();` |
| `RefreshProjectFromDb` `:2293-2294` | 同上两行 | `RightColumn.FilePanel.*` |

- [ ] **Step 4: 跑回归确认行为不变**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectWindowFilePanelTests"`
Expected: PASS，**通过数与跳过数与 Step 1 的基线完全一致**。少一个就说明改造改变了编辑窗行为，必须查清再继续。

再跑一遍整个右列相关的测试，确认没有连带破坏：

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectFilePanel|FullyQualifiedName~ProjectChatPanel|FullyQualifiedName~ProjectRightColumn"`
Expected: PASS。

- [ ] **Step 5: 手工确认（不可自动化项，如实记录）**

本机为 RDP 会话、无法注入合成输入，故下列各项**不做自动断言**，在任务报告里如实写「未自动验证」：
- 编辑窗打开时默认停在「文件管理」页签；
- 新建项目窗（`_isNew`）群聊页签内是「保存项目后可用」提示且面板折叠；
- 切到群聊页签才入群。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Views/ProjectManagement/ProjectWindow.xaml QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs
git commit -m "$(cat <<'EOF'
refactor(project-window): 右列改走共用 ProjectRightColumn

XAML 18 行换 1 行控件；页签策略与面板生命周期移交共用控件。
权限三属性委托 ProjectFilePermission（规则不变）。
ProjectWindowFilePanelTests 通过数与改造前一致，作为行为不变的证据。

Co-Authored-By: Claude Code <noreply@anthropic.com>
EOF
)"
```

---

### Task 7: `ProjectListPage` 接上右列

**Files:**
- Modify: `QQCPA/Views/ProjectManagement/ProjectListPage.xaml`（`:27-32` 列定义、`:186` 分隔条之后、`:189` 右列之前）
- Modify: `QQCPA/Views/ProjectManagement/ProjectListPage.xaml.cs`（`:42-47` 构造器、`:222-305` `LoadData`、新增 handler）
- Test: `QQCPA.UITests/ProjectListPageRightColumnTests.cs`

**Interfaces:**
- Consumes: Task 1 的 `ProjectFilePermission.CanManage`；Task 5 的 `ProjectRightColumn`；Task 4 的 `ProjectContextSwitcher`；既有 `ProjectListRow`（`ProjectId` / `Name` / `Status`）。
- Produces: 无（终点任务）。

> **实施期修正（Δ，Task 6 执行期间发现）：本任务必须**supersede** `TC-PFWIN-06`。**
> `QQCPA.UITests/ProjectWindowFilePanelTests.cs:198-223` 的 `TC-PFWIN-06`（`ProjectListPage_NoChatPanel`）断言列表页 **`RootColumns == 3` 且 `FindName("ChatPanel") == null`** —— 那是**上一份 spec §5.4「列表页不放群聊」那条决定**的钉子。而本计划 §1.2 **明文取代**了那条决定（列表页重新有右列）。
> 我的预检扫描把 T6↔T7 判成「不同文件、无冲突」，**漏掉了这条跨任务断言冲突**：Task 6 时列表页未动、它仍绿；Task 7 一改列表页它必红——**而且它本来就该红**（它钉的行为已被本次设计作废）。
> 故 Task 7 加一步：把 `TC-PFWIN-06` **改写为新结构的断言**（5 列、右列存在且初始折叠、群聊模式为 `EagerOnSelect`）**或删除并说明由 `TC-PLIST-01` 承接**；**不得**为让它变绿而保留旧断言，也不得改成钉不住新结构的空壳。改/删都要在报告里写明理由，并同步 spec §10 的 TC 清单。

- [ ] **Step 1: 写失败测试**

新建 `QQCPA.UITests/ProjectListPageRightColumnTests.cs`：

```csharp
using QQCPA.Controls;
using QQCPA.Views.ProjectManagement;
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19B §6 / TC-PLIST-*：列表页右列的接线。
/// 列表页构造期就会 LoadData（真库查询），故沿用后端集合串行跑。</summary>
[Collection("QQCPA Backend")]
public class ProjectListPageRightColumnTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(90);

    public ProjectListPageRightColumnTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-PLIST-01 页面构造（离线）不抛，且右列初始折叠、群聊模式为 EagerOnSelect")]
    public void Construct_Offline_DoesNotThrow()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(() =>
        {
            var page = new ProjectListPage();
            return (chatMode: page.RightColumnForTest.ChatLoadMode,
                    visibility: page.RightColumnForTest.Visibility,
                    current: page.RightColumnForTest.CurrentProjectId);
        });

        Assert.Equal(ChatLoadMode.EagerOnSelect, observed.chatMode);
        Assert.Equal(Visibility.Collapsed, observed.visibility);   // 未选中任何行
        Assert.Equal(0, observed.current);
    }

    private T RunOnSta<T>(Func<T> action)
    {
        Exception? error = null;
        T result = default!;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
                var task = Task.FromResult(action());
                var frame = new DispatcherFrame();
                _ = task.ContinueWith(_ => frame.Continue = false, CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                if (!task.IsCompleted) Dispatcher.PushFrame(frame);
                result = task.GetAwaiter().GetResult();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(StaTimeout))
            throw new TimeoutException($"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成");
        if (error is not null) throw new InvalidOperationException("STA 动作抛出", error);
        return result;
    }
}
```

> `page.RightColumnForTest` 是本任务要新加的 **public** 只读视图（`internal` 在测试程序集里编译不过）：
> `public ProjectRightColumn RightColumnForTest => RightColumn;`

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectListPageRightColumnTests"`
Expected: 编译失败 —— `error CS1061: "ProjectListPage"不包含"RightColumnForTest"的定义`。

- [ ] **Step 3: 改 XAML**

`QQCPA/Views/ProjectManagement/ProjectListPage.xaml`：

（a）根元素补命名空间（Task 9 曾把 `xmlns:controls` 删掉，这里以 `local` 别名加回）：

```xml
    xmlns:dxg="http://schemas.devexpress.com/winfx/2008/xaml/grid"
    xmlns:dxe="http://schemas.devexpress.com/winfx/2008/xaml/editors"
    xmlns:dx="http://schemas.devexpress.com/winfx/2008/xaml/core"
    xmlns:local="clr-namespace:QQCPA.Controls"
```

（b）列定义 `:28-32` 由 3 列改为 5 列：

```xml
        <Grid.ColumnDefinitions>
            <ColumnDefinition Width="Auto"/>
            <ColumnDefinition Width="Auto"/>
            <ColumnDefinition Width="*"/>
            <ColumnDefinition Width="Auto"/>
            <ColumnDefinition Width="Auto"/>
        </Grid.ColumnDefinitions>
```

（c）在 `:189` 的 `<!-- Right data panel -->` 那个 `<Grid Grid.Column="2">` **之前**插入右列与分隔条：

```xml
        <!-- 右侧：选中项目的群聊 / 文件管理（spec 2026-09-19B §6.1）。未选中行时整列折叠 -->
        <GridSplitter Grid.Column="3" x:Name="RightSplitter" Width="3" Visibility="Collapsed"
                      VerticalAlignment="Stretch" Background="#FFD0D0D0" ResizeBehavior="PreviousAndNext"/>
        <local:ProjectRightColumn Grid.Column="4" x:Name="RightColumn"
                                  Width="300" MinWidth="220" Visibility="Collapsed"/>
```

（d）把底部 `BusyIndicator` 那个 `<StackPanel Grid.Column="0" Grid.ColumnSpan="3" …>` 的 `Grid.ColumnSpan` 由 `3` 改为 `5`。

- [ ] **Step 4: 改 code-behind**

（a）字段与构造器（`:42-47`）。**`InitRightColumn()` 必须在 `LoadData()` 之前**——`LoadData` 会触发焦点事件，handler 里要用到切换器：

```csharp
    private ProjectContextSwitcher? _switcher;
    private int _selectedProjectId;   // 右列当前显示的项目（0 = 无）

    /// <summary>直测用只读视图（必须是 public：本仓没有 InternalsVisibleTo）。</summary>
    public ProjectRightColumn RightColumnForTest => RightColumn;

    public ProjectListPage()
    {
        InitializeComponent();
        InitializeSearchControls();
        InitRightColumn();     // 必须早于 LoadData：LoadData 的焦点事件要用到切换器
        LoadData();
    }

    /// <summary>右列接线（spec 2026-09-19B §6）。切换到某项目由宿主注入：
    /// activate 走共用控件，deactivate 释放当前项目。两者都在 UI 线程上被调用
    /// （FocusedRowChanged / Page_Loaded 本就在 UI 线程），切换器因此把整条链留在 UI 上下文（§4.5）。</summary>
    private void InitRightColumn()
    {
        RightColumn.SetChatAvailable(true, "");
        RightColumn.ChatLoadMode = ChatLoadMode.EagerOnSelect;   // 决策 D1：选中即加载
        RightColumn.CanManageResolver = () => CanManageProjectFiles;
        _switcher = new ProjectContextSwitcher(
            activate: ActivateProjectAsync,
            deactivate: _ => RightColumn.CloseAsync());
    }

    /// <summary>文件面板写权限：用行上已有的 Status（无需为右列触发 Model 懒加载，spec §6.5）。</summary>
    private bool CanManageProjectFiles =>
        ProjectGrid.GetFocusedRow() is ProjectListRow row
        && ProjectFilePermission.CanManage(_db, row.Status, Session.CurrentModuleId + "001");

    private Task ActivateProjectAsync(int projectId)
    {
        var name = (ProjectGrid.ItemsSource as IEnumerable<ProjectListRow>)
            ?.FirstOrDefault(r => r.ProjectId == projectId)?.Name ?? "";
        return RightColumn.SelectProjectAsync(projectId, name);
    }
```

（b）新增焦点 handler（放在 `ProjectGrid_MouseDoubleClick` `:713` 旁边）：

```csharp
    /// <summary>选中行 → 右列显示该项目的群聊与文件管理（spec 2026-09-19B §6.2）。
    /// 跟随**焦点行**，不跟 IsSelected 复选框列。IsInitialized 守卫是解析期陷阱（§4.4）。</summary>
    private void ProjectGridView_FocusedRowChanged(object sender, DevExpress.Xpf.Grid.FocusedRowChangedEventArgs e)
    {
        if (!IsInitialized) return;

        if (ProjectGrid.GetFocusedRow() is not ProjectListRow row)
        {
            _selectedProjectId = 0;
            RightSplitter.Visibility = Visibility.Collapsed;
            RightColumn.Visibility = Visibility.Collapsed;
            _ = _switcher!.CloseAsync();
            return;
        }

        _selectedProjectId = row.ProjectId;
        RightSplitter.Visibility = Visibility.Visible;
        RightColumn.Visibility = Visibility.Visible;
        _ = _switcher!.SelectAsync(row.ProjectId);
    }
```

（c）XAML 里给视图挂上事件（`:399-409` 的 `<dxg:TableView x:Name="ProjectGridView" …>`）：

```xml
                    <dxg:TableView x:Name="ProjectGridView"
                                   FocusedRowChanged="ProjectGridView_FocusedRowChanged"
                                   AutoWidth="False"
```

（d）`LoadData`（`:222-305`）加 `finally` 做重载恢复（**不能**写在方法末尾：`:261` 那条空结果分支会提前 `return`）：

```csharp
    private async void LoadData()
    {
        try
        {
            // …原样不动…
        }
        catch (Exception ex)
        {
            BusyIndicator.Visibility = Visibility.Collapsed;
            MessageBox.Show($"加载项目列表失败: {ex.Message}\n{ex.InnerException?.Message}",
                "数据加载错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            RestoreRightColumnAfterReload();
        }
    }
```

```csharp
    /// <summary>重载后恢复右列（spec 2026-09-19B §6.4）：行仍在则重新聚焦
    /// （同项目被切换器去重 → 零重载、不闪，§6.3），行已消失则关闭右列。
    /// 额外重拉一次文件清单：页面级「刷新」/搜索/从编辑窗返回都走这里，
    /// 否则用户按下「刷新」而右列纹丝不动，是明显的期望落差。</summary>
    private void RestoreRightColumnAfterReload()
    {
        var rows = (ProjectGrid.ItemsSource as IEnumerable<ProjectListRow>)?.ToList();
        var index = _selectedProjectId > 0 && rows != null
            ? rows.FindIndex(r => r.ProjectId == _selectedProjectId)
            : -1;

        if (index >= 0)
        {
            // 「列表索引 → 行句柄」后聚焦。**本仓此前没有任何按行聚焦的先例**，故此调用必须编译期确认：
            // 若 DevExpress 26.1 上 ProjectGridView 没有 GetRowHandleByListIndex，
            // 改用 ProjectGridView.DataControl.GetRowHandleByListIndex(index)（同一语义）。
            // 注意不能用「行句柄 == 列表索引」代替：用户对列排序后二者不再相同。
            ProjectGridView.FocusedRowHandle = ProjectGridView.GetRowHandleByListIndex(index);
            _ = RightColumn.FilePanel.RefreshAsync();
        }
        else
        {
            ProjectGridView.FocusedRowHandle = -1;
            _selectedProjectId = 0;
            RightSplitter.Visibility = Visibility.Collapsed;
            RightColumn.Visibility = Visibility.Collapsed;
            _ = _switcher!.CloseAsync();
        }
    }
```

（e）`Page_Loaded`（`:49-52`）补重挂（spec §6.6：**不**挂 `Unloaded`）：

```csharp
    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        SetToolbar();
        // spec 2026-09-19B §6.6：页面被卸载又重新可见时保持一致。
        // 刻意不挂 Unloaded 退群：DXTabControl 切页签会卸载内容，挂上去会反复入退群。
        if (_selectedProjectId > 0)
            _ = _switcher!.SelectAsync(_selectedProjectId);   // 同项目被去重吸收，不重载
    }
```

（f）构造函数用到的 `using` 补 `QQCPA.Services;`（`ProjectContextSwitcher` / `ProjectFilePermission`；`ChatLoadMode` 在 `QQCPA.Controls`，`ProjectListPage` 已有 `using QQCPA.Controls;` 则不必重复）。

- [ ] **Step 5: 运行测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectListPageRightColumnTests"`
Expected: PASS，1 个用例绿。

- [ ] **Step 6: 全量回归**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj`
Expected: 全绿（既有用例一个不许红；`Skip` 的条数与改造前一致）。

- [ ] **Step 7: 提交**

```bash
git add QQCPA/Views/ProjectManagement/ProjectListPage.xaml QQCPA/Views/ProjectManagement/ProjectListPage.xaml.cs QQCPA.UITests/ProjectListPageRightColumnTests.cs
git commit -m "$(cat <<'EOF'
feat(project-list): 选中行即显示该项目的群聊与文件管理

右列接在表格右侧（5 列布局），FocusedRowChanged → ProjectContextSwitcher
串行切入；选中即加载两者（D1），点开群聊页签才标已读（D2）。
LoadData 的 finally 里按 ProjectId 复位焦点，切页签不被 Unloaded 打断（§6.6）。

Co-Authored-By: Claude Code <noreply@anthropic.com>
EOF
)"
```

---

### Task 8: 收尾（文档回填 + 全量回归 + 遗留记录）

**Files:**
- Modify: `docs/superpowers/specs/2026-09-19-project-list-right-column-design.md`（只在确有必要时追加 `## 13. 实施期修正（Δ）`，与上一份 spec 同格式）

**Interfaces:**
- Consumes: 前 7 个任务的全部产出。
- Produces: 无。

- [ ] **Step 1: 全量回归**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj`
Expected: 全绿；记录 `passed / failed / skipped` 三个数。

- [ ] **Step 2: 核对每条 TC 都被实现**

逐条对照 spec §10：`TC-PFP-01..07`、`TC-CHAT-01..03`、`TC-PCLIFE-04..06`、`TC-PSWITCH-01..06`、`TC-PRCOL-01..06`、`TC-PLIST-01`，以及回归项 `TC-PFWIN-01..07`。任何一条没落地，补上或在此如实写明原因。

Run: `grep -rn "TC-PSWITCH-\|TC-PRCOL-\|TC-PLIST-\|TC-PFP-\|TC-CHAT-" QQCPA.UITests/ | grep -oE "TC-[A-Z]+-[0-9]+" | sort -u`

- [ ] **Step 3: 变异检验汇总复核**

确认 Task 1/2/3/4/5 各步的变异检验都真的做过并咬住了（每条在报告里写明「改了哪一行 → 哪个用例失败 → 已改回」）。这是本轮唯一的「测试真能失败」证据。

- [ ] **Step 4: 回填 spec 的实施期修正**

把实施期与计划不符之处（改动的文件、变更的签名、裁定）追加为 spec 的 `## 13. 实施期修正（Δ）`，逐条写「计划怎么写 → 实际怎么做 → 为什么」。**没有偏差就不加这一节**，不要为凑格式硬写。

- [ ] **Step 5: 提交**

```bash
git add -A
git commit -m "$(cat <<'EOF'
docs(project-list): 回填列表页右列的实施期修正

Co-Authored-By: Claude Code <noreply@anthropic.com>
EOF
)"
```

---

## Self-Review

**1. Spec coverage**

| spec 章节 | 落地任务 |
|---|---|
| §3.1 组件改动表 | Task 1–7 逐一对应 |
| §4.2 控件契约 | Task 5（含 `ShowNotSavedHint` 透传、`IsChatTabPresentForTest` 等直测锚点） |
| §4.3 `ChatLoadMode` | Task 5 Step 3 `ShouldPrepareOn()` + `TC-PRCOL-01/02` |
| §4.4 解析期陷阱 | Task 5 `IsInitialized` 守卫（解析期命中时 `_pendingProjectId` 必为 0，故它是**纵深防御**，失败态被第二道判断掩盖，**没有**专门的用例——如实记录，不假装覆盖）。可测的那一半由 `TC-PRCOL-01` 承担：解析期 DXTabControl 会选中第一个页签（群聊），断言构造后落在「文件管理」即钉住了构造器的显式改回 |
| §4.5 线程约束 | Task 4 实现注释 + Task 7 `InitRightColumn` 注释（activate 在 UI 线程被调用） |
| §5 行为不变清单 7 条 | Task 6（验收证据 = 既有 `TC-PFWIN-01..07` 通过数与基线一致） |
| §5.1 三处有意变化 | Task 6（接线搬家、面板拆分、权限外提） |
| §6.1 布局与空态 | Task 7 Step 3（5 列 + `Visibility="Collapsed"` 初值） |
| §6.2 选中信号 | Task 7 Step 4(b) |
| §6.3 调度语义 5 条 | Task 4（`TC-PSWITCH-01..06`） |
| §6.4 重载恢复 4 条 | Task 7 Step 4(d) |
| §6.5 权限来源 | Task 1 + Task 7 `CanManageProjectFiles` |
| §6.6 生命周期 / R1 | Task 7 Step 4(e) |
| §7.1 拆分契约 | Task 3 |
| §7.2 `ChatService` 修复 | Task 2 |
| §8 错误处理 | Task 5 `OpenChatOnTabAsync` 的 catch + `SelectProjectAsync` 的 `finally`；其余为既有分支，不动 |
| §9.1/9.2 契约面 | Task 1/2/3/4/5 |
| §10.1–10.3 测试 | Task 1–7 的测试文件 |
| §12 R1 与代价 | R1 见 Task 7 Step 4(e) 注释；代价**不需要代码**，故无任务（正确） |

**2. Placeholder scan**

- 无 TBD / TODO /「类似 Task N」/「自行补充」/「由实现者择一」。
- Task 5 的注入手段**已裁定并写死**：`ProjectRightColumn(ProjectChatPanel?, ProjectFilePanel?)` 注入重载 + 两个面板程序化加入可视树（`ChatHostGrid` / `FileHostGrid`）。初稿曾在此处留了 (a)/(b)/(c) 三个选项与一句 `Assert.NotNull(panel)` 占位，已删除——那正是本清单要消灭的东西。
- Task 6 Step 5 与 Task 8 Step 3 要求「如实记录未自动验证项」，不是要求实现者补齐自动化；它们是**如实标注**义务，不是缺口。

**3. Type consistency**

- `PrepareProjectAsync` 全程 `Task<bool>`（Task 3 定义、Task 5 消费 `chatOk`）✓
- `ProjectChatPanel.MarkReadCurrentAsync()` 无参 ✓（Task 3 定义、Task 5 调用）
- `ChatLoadMode` 两个取值名 `LazyOnTab` / `EagerOnSelect` 在 Task 5 定义、Task 6/7 消费一致 ✓
- `ProjectContextSwitcher` 构造参数名 `activate` / `deactivate`，类型 `Func<int, Task>`，在 Task 4 定义、Task 7 消费一致 ✓
- `ProjectFilePermission.CanManage(db, short?, string)` 在 Task 1 定义、Task 6/7 消费的实参类型一致（`_project?.Status` 与 `row.Status` 都是 `short?`/`short`→隐式转 `short?`）✓
- `ProjectRightColumn` 的 XAML 元素名 `_chatPanel` / `_filePanel` **刻意**避开公开属性名 `ChatPanel` / `FilePanel`（否则 XAML 生成字段与属性同名会编译不过）✓
