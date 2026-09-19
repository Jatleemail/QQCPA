# 群聊迁入项目编辑窗口 + 聊天文件并入文件管理面板 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把项目群聊面板从项目列表页迁入项目编辑窗口（与文件管理以双页签分开放置），并让文件管理面板把群聊里发送的文件/文件夹一并列出、可下钻、可下载，来源列注明。

**Architecture:** 群聊面板本身已自包含（唯一入口 `OpenProjectAsync`），迁移只涉及宿主与生命周期；文件面板新增一条**跨存储根**的数据通路——在根层把「管理文件（`/api/projectfiles/*`）+ 历史文件（`File_Management`）+ 聊天文件（`Proj_ChatMessage` + `/api/chat/*`）」合成一份清单，靠行上的 `Domain` 标记路由下钻与下载。权限规则从 `ChatService` 提取为 `ProjectChatAccess`，供文件面板复用。

**Tech Stack:** .NET 9 (`net9.0-windows`) / WPF / DevExpress 26.1（`DXTabControl`、`GridControl`）/ EF Core（`SageLightDbContext`）/ SignalR / xUnit 2.9.3 / FlaUI 5.0.0

**Spec:** `docs/superpowers/specs/2026-09-19-project-chat-in-window-design.md`

## Global Constraints

- 目标框架 `net9.0-windows`，`UseWPF=true`；测试工程 `QQCPA.UITests/QQCPA.UITests.csproj` 引用主工程 `..\QQCPA\QQCPA.csproj`。
- **后端/数据库相关测试类必须标 `[Collection("QQCPA Backend")]`**（`DisableParallelization = true`，避免与 AppFixture 启动的 `QQCPA.exe` 抢同一 `Proj_UploadTask` 行）；纯函数测试类**不加**该 attribute。
- 每个后端测试类的构造函数调用 `TestConfigBootstrap.Ensure()`（注入连接串；testhost 下 `ConfigurationManager` 读不到被测程序集的 `.config`）。
- DbContext 一律 `using var db = new SageLightDbContext();`；测试数据用**探针命名**（前缀 + Guid），`finally` 里用 `ExecuteDelete()` / `Directory.Delete` 清理；只断言自己的探针行（库里可能有真实数据）。
- 固定测试项目 `ProjectId = 52987`。
- **环境前置三条**（沿用既有 spec §11.3）：① FileServer 运行时全解决方案构建必失败（锁自身 exe）→ 构建前先停；② 跑后端测试前不能有 `QQCPA.exe` 在跑；③ 传输类测试前**手动启动** FileServer（应用不会自动拉起）。
- 需要真实文件服务的测试，开头调用本计划各测试文件内的 `RequireServer()`（命中 `http://localhost:5000/healthz`）。
- 本机不可自动化的 UI 用例：`[Fact(Skip = "本机为 RDP 会话，无法注入合成输入（SendInput 被拒/SetCursorPos 返回 False）…；需交互式桌面会话执行。", DisplayName = "TC-…")]` + **空方法体**，如实标注，不假装跑通。
- 命名沿用仓库风格：中文 XML 注释，注释里带 spec 章节号；测试 `DisplayName = "TC-XXX-NN 中文描述"`。
- 提交信息结尾必须有 `Co-Authored-By: Claude Code <noreply@anthropic.com>`。

---

## File Structure

| 文件 | 动作 | 职责 |
|---|---|---|
| `QQCPA/Services/ProjectChatAccess.cs` | 新建 | 「谁能看这个项目的群聊」规则唯一一份 |
| `QQCPA/Services/ChatService.cs` | 改 2 处 | `EnsureMembersAsync` / `CanAccessProjectChat` 委托给 `ProjectChatAccess` |
| `QQCPA/Services/ProjectChatFiles.cs` | 新建 | 纯函数：`ProjChatMessage` → 根层聊天行 |
| `QQCPA/Controls/ProjectFilePanel.xaml.cs` | 大改 | 域路由、导航栈、根层合成、只读门控 |
| `QQCPA/Controls/ProjectChatPanel.xaml.cs` | 小改 | 幂等 `OpenProjectAsync`、新增 `CloseProjectAsync`、`Panel_Unloaded` 去掉 Leave |
| `QQCPA/Views/ProjectManagement/ProjectWindow.xaml` | 中改 | Row3 右列换双页签 `DXTabControl` |
| `QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs` | 中改 | `MountRightColumn`、群聊页签惰性打开、`Window_Closed` |
| `QQCPA/Views/ProjectManagement/ProjectListPage.xaml` | 中改 | 删第 4/5 列与群聊面板 |
| `QQCPA/Views/ProjectManagement/ProjectListPage.xaml.cs` | 中改 | 删群聊驱动 handler 与订阅 |
| `QQCPA.UITests/ProjectChatAccessTests.cs` | 新建 | T2 |
| `QQCPA.UITests/ProjectChatFilesTests.cs` | 新建 | T1 |
| `QQCPA.UITests/ProjectFileDomainTests.cs` | 新建 | 域路由纯规则 + 根层面板断言 |
| `QQCPA.UITests/ProjectChatFileRowsTests.cs` | 新建 | T3/T4/T5/T7/T8 |
| `QQCPA.UITests/ProjectChatPanelLifecycleTests.cs` | 新建 | T9 |
| `QQCPA.UITests/ProjectWindowFilePanelTests.cs` | 改 | T10（右列双页签） |

---

## Task 1: 提取 `ProjectChatAccess`（纯重构，行为零变化）

**Files:**
- Create: `QQCPA/Services/ProjectChatAccess.cs`
- Modify: `QQCPA/Services/ChatService.cs:95-145`
- Test: `QQCPA.UITests/ProjectChatAccessTests.cs`

**Interfaces:**
- Consumes: `SageLightDbContext`（`QQCPA.Data`）、`Session.CurrentUser` / `Session.HasPermission`（`QQCPA.Helpers`）、`ProjGroupMember` / `ProjBaseInfo`（`QQCPA.Models`）
- Produces:
  - `public static Task ProjectChatAccess.EnsureMembersAsync(SageLightDbContext db, int projectId)`
  - `public static bool ProjectChatAccess.CanAccess(SageLightDbContext db, int projectId)`

- [ ] **Step 1: 写失败测试**

创建 `QQCPA.UITests/ProjectChatAccessTests.cs`：

```csharp
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19 §3.1/§10.1：权限规则提取到 ProjectChatAccess 后，
/// 行为必须与改前的 ChatService 一致（同数据集断言）。</summary>
[Collection("QQCPA Backend")]
public class ProjectChatAccessTests
{
    public ProjectChatAccessTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-PCACC-01 admin 直通：不看权限、不看成员表")]
    public void CanAccess_AdminBypass()
    {
        var saved = Session.CurrentUser;
        try
        {
            Session.CurrentUser = new SysUser { UserId = -1, LoginName = "admin" };
            using var db = new SageLightDbContext();
            Assert.True(ProjectChatAccess.CanAccess(db, -999));   // 连不存在的项目都直通
        }
        finally { Session.CurrentUser = saved; }
    }

    [Fact(DisplayName = "TC-PCACC-02 无模块 003 权限 → false")]
    public void CanAccess_WithoutModulePermission_False()
    {
        var savedUser = Session.CurrentUser;
        var savedScope = BackendSession.EnterRestrictedScope();
        try
        {
            Session.CurrentUser = new SysUser { UserId = 1, LoginName = "liujw" };
            using var db = new SageLightDbContext();
            Assert.False(ProjectChatAccess.CanAccess(db, 52987));
        }
        finally
        {
            BackendSession.RestoreScope(savedScope);
            Session.CurrentUser = savedUser;
        }
    }

    [Fact(DisplayName = "TC-PCACC-03 EnsureMembersAsync 补齐成员表后 CanAccess 为 true")]
    public async Task EnsureMembers_ThenCanAccess_True()
    {
        var user = BackendSession.LoginAsTestUser();
        var probe = new ProjBaseInfo
        {
            Name = "pcacc-" + Guid.NewGuid().ToString("N").Substring(0, 8),
            SalesUserId = user.UserId,
            TransationGuid = Guid.NewGuid().ToString().ToUpper(),
            CreateTime = DateTime.Now,
            BeginTime = DateTime.Now,
            Status = 0,
            CreateUserId = user.UserId,
        };
        try
        {
            using (var db = new SageLightDbContext())
            {
                db.ProjBaseInfos.Add(probe);
                db.SaveChanges();
            }

            using (var db = new SageLightDbContext())
            {
                // 清掉可能残留的成员行，确保是 EnsureMembersAsync 补进去的
                db.ProjGroupMembers.Where(m => m.ProjectId == probe.ProjectId).ExecuteDelete();
                Assert.False(ProjectChatAccess.CanAccess(db, probe.ProjectId));

                await ProjectChatAccess.EnsureMembersAsync(db, probe.ProjectId);
                Assert.True(ProjectChatAccess.CanAccess(db, probe.ProjectId));
            }
        }
        finally
        {
            using var db = new SageLightDbContext();
            db.ProjGroupMembers.Where(m => m.ProjectId == probe.ProjectId).ExecuteDelete();
            db.ProjBaseInfos.Where(p => p.ProjectId == probe.ProjectId).ExecuteDelete();
        }
    }

    [Fact(DisplayName = "TC-PCACC-04 ChatService 委托后与静态规则在同一数据集上一致")]
    public async Task ChatService_DelegatesToStaticRule()
    {
        BackendSession.LoginAsTestUser();
        using var db = new SageLightDbContext();
        var svc = new ChatService();           // 构造只建 HubConnection，不连接
        await svc.EnsureMembersAsync(52987);
        Assert.Equal(ProjectChatAccess.CanAccess(db, 52987), svc.CanAccessProjectChat(52987));
        Assert.Equal(ProjectChatAccess.CanAccess(db, -999), svc.CanAccessProjectChat(-999));
    }

    [Fact(DisplayName = "TC-PCACC-05 不存在的项目：EnsureMembersAsync 静默返回不抛")]
    public async Task EnsureMembers_MissingProject_NoThrow()
    {
        using var db = new SageLightDbContext();
        await ProjectChatAccess.EnsureMembersAsync(db, -999);
    }
}
```

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectChatAccessTests"`
Expected: 编译错误 `CS0103: 名称"ProjectChatAccess"不存在`（类型尚未创建）——这就是本轮的红。

- [ ] **Step 3: 创建 `ProjectChatAccess`**

创建 `QQCPA/Services/ProjectChatAccess.cs`（内容是把 `ChatService.EnsureMembersAsync` / `CanAccessProjectChat` 的两个方法体**原样搬过来**，只把 `_db` 换成参数 `db`）：

```csharp
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace QQCPA.Services;

/// <summary>「谁能看这个项目的群聊」——规则唯一一份（spec 2026-09-19 §3.1）。
/// 从 ChatService 提取，使文件管理面板无需构造一个带 SignalR HubConnection 的 ChatService
/// 就能判定权限；ChatService 的同名方法改为委托本类，行为不变。</summary>
public static class ProjectChatAccess
{
    /// <summary>把项目关联人（业务员/项目经理/助理/读者/编辑）同步进成员表（不存在才插入）。幂等。</summary>
    public static async Task EnsureMembersAsync(SageLightDbContext db, int projectId)
    {
        var project = await db.ProjBaseInfos.AsNoTracking().FirstOrDefaultAsync(p => p.ProjectId == projectId);
        if (project == null) return;

        var userIds = new HashSet<int>();
        void AddUser(int? id) { if (id is > 0) userIds.Add(id.Value); }
        void AddUsers(string? csv)
        {
            if (string.IsNullOrWhiteSpace(csv)) return;
            foreach (var part in csv.Split(',', StringSplitOptions.RemoveEmptyEntries))
                if (int.TryParse(part.Trim(), out var id) && id > 0) userIds.Add(id);
        }
        AddUser(project.SalesUserId);
        AddUser(project.PmuserId);
        AddUsers(project.AssistantUserIds);
        AddUsers(project.ReaderId);
        AddUsers(project.EditorId);

        if (userIds.Count == 0) return;
        var existing = await db.ProjGroupMembers
            .Where(m => m.ProjectId == projectId && userIds.Contains(m.UserId ?? 0))
            .Select(m => m.UserId)
            .ToListAsync();
        var existingSet = existing.Where(x => x.HasValue).Select(x => x!.Value).ToHashSet();

        foreach (var uid in userIds)
        {
            if (existingSet.Contains(uid)) continue;
            db.ProjGroupMembers.Add(new ProjGroupMember
            {
                ProjectId = projectId,
                UserId = uid,
                IsRead = true,
                IsEdit = false
            });
        }
        await db.SaveChangesAsync();
    }

    /// <summary>双重校验：admin 或（模块 003 权限 且 在成员表中）。纯读，同步。</summary>
    public static bool CanAccess(SageLightDbContext db, int projectId)
    {
        var user = Session.CurrentUser;
        if (user == null) return false;
        if (user.LoginName == "admin") return true;
        if (!Session.HasPermission("003")) return false;
        return db.ProjGroupMembers.AsNoTracking()
            .Any(m => m.ProjectId == projectId && m.UserId == user.UserId);
    }
}
```

- [ ] **Step 4: 把 `ChatService` 两个方法改为委托**

`QQCPA/Services/ChatService.cs` 中，把 `CanAccessProjectChat`（原 `:95-104`）整体替换为：

```csharp
    /// <summary>双重校验：admin 或（模块 003 权限 且 在成员表中）。规则见 ProjectChatAccess（spec 2026-09-19 §3.1）。</summary>
    public bool CanAccessProjectChat(int projectId) => ProjectChatAccess.CanAccess(_db, projectId);
```

把 `EnsureMembersAsync`（原 `:106-145`）整体替换为：

```csharp
    /// <summary>把项目关联人同步进成员表（不存在才插入）。规则见 ProjectChatAccess（spec 2026-09-19 §3.1）。</summary>
    public Task EnsureMembersAsync(int projectId) => ProjectChatAccess.EnsureMembersAsync(_db, projectId);
```

- [ ] **Step 5: 跑测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectChatAccessTests"`
Expected: 5 passed

- [ ] **Step 6: 跑群聊既有回归**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectChatPanelRenderTests|FullyQualifiedName~ChatUploadOwnershipTests"`
Expected: 全绿（证明委托化未改变群聊行为）

- [ ] **Step 7: 提交**

```bash
git add QQCPA/Services/ProjectChatAccess.cs QQCPA/Services/ChatService.cs QQCPA.UITests/ProjectChatAccessTests.cs
git commit -m "refactor(chat): 权限规则提取为 ProjectChatAccess，ChatService 改为委托

为什么：文件管理面板要判定「谁能看这个项目的群聊」，但不该为此构造一个带
SignalR HubConnection 的 ChatService。规则只保留一份认知（spec §3.1）。

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Task 2: `ProjectChatFiles` 派生纯函数

**Files:**
- Create: `QQCPA/Services/ProjectChatFiles.cs`
- Test: `QQCPA.UITests/ProjectChatFilesTests.cs`

**Interfaces:**
- Consumes: `ProjChatMessage`（`QQCPA.Models`）
- Produces:
  - `public sealed record ChatFileRowItem(string Name, bool IsFolder, long? Size, int? FileCount, DateTime? Time, string SenderName, string RelativePath)`
  - `public static IReadOnlyList<ChatFileRowItem> ProjectChatFiles.LoadRootRows(IReadOnlyList<ProjChatMessage> messages)`
  - `public static string ProjectChatFiles.SourceLabel(string senderName)` —— 空/空白 → `"群聊"`，否则 `"群聊·" + senderName`

约定（重要，后续任务依赖）：`SenderName == ""` 是「组内发送人不唯一」的哨兵值，由 `SourceLabel` 渲染成 `"群聊"`。

- [ ] **Step 1: 写失败测试**

创建 `QQCPA.UITests/ProjectChatFilesTests.cs`（纯函数，**不加** `[Collection]`，不需要 DB）：

```csharp
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19 §7：Proj_ChatMessage → 面板根层聊天行。</summary>
public class ProjectChatFilesTests
{
    private static ProjChatMessage M(int id, int type, string path, string sender = "张三",
        long? size = null, int? count = null, DateTime? time = null, string? name = null) => new()
    {
        MessageId = id,
        MessageType = type,
        FilePath = path,
        FileName = name ?? path,
        SenderName = sender,
        FileSize = size,
        FileCount = count,
        DateTime = time ?? new DateTime(2026, 9, 17, 10, 0, 0),
    };

    [Fact(DisplayName = "TC-PCFILE-01 文件夹消息 → 文件夹行（来源/大小/文件数/时间齐全）")]
    public void LoadRootRows_FolderMessage()
    {
        var t = new DateTime(2026, 9, 16, 8, 30, 0);
        var rows = ProjectChatFiles.LoadRootRows(new List<ProjChatMessage>
        {
            M(1, 2, "现场照片", "张三", 12_000_000, 40, t),
        });

        var r = Assert.Single(rows);
        Assert.Equal("现场照片", r.Name);
        Assert.True(r.IsFolder);
        Assert.Equal(12_000_000, r.Size);
        Assert.Equal(40, r.FileCount);
        Assert.Equal(t, r.Time);
        Assert.Equal("张三", r.SenderName);
        Assert.Equal("现场照片", r.RelativePath);
        Assert.Equal("群聊·张三", ProjectChatFiles.SourceLabel(r.SenderName));
    }

    [Fact(DisplayName = "TC-PCFILE-02 多段文件消息 → 派生文件夹行且不额外成行")]
    public void LoadRootRows_DerivedFolder_NoExtraRow()
    {
        var rows = ProjectChatFiles.LoadRootRows(new List<ProjChatMessage>
        {
            M(1, 1, "Photos/a.jpg", "张三", 100),
            M(2, 1, "Photos/sub/b.jpg", "张三", 200),
        });

        var r = Assert.Single(rows);          // 绝不出现第二行
        Assert.Equal("Photos", r.Name);
        Assert.True(r.IsFolder);
        Assert.Null(r.Size);                  // 大小留给下钻后的服务端清单
        Assert.Null(r.FileCount);
        Assert.Equal("Photos", r.RelativePath);
    }

    [Fact(DisplayName = "TC-PCFILE-03 单段文件消息 → 文件行；同 FilePath 多条取 MessageId 最大")]
    public void LoadRootRows_SingleSegmentFile()
    {
        var rows = ProjectChatFiles.LoadRootRows(new List<ProjChatMessage>
        {
            M(1, 1, "说明.docx", "李四", 20_000),
            M(7, 1, "说明.docx", "李四", 20_000),
        });

        var r = Assert.Single(rows);
        Assert.Equal("说明.docx", r.Name);
        Assert.False(r.IsFolder);
        Assert.Equal(20_000, r.Size);
        Assert.Equal("说明.docx", r.RelativePath);
    }

    [Fact(DisplayName = "TC-PCFILE-04 组内发送人不唯一 → SenderName 为空，来源退化为「群聊」")]
    public void LoadRootRows_MixedSenders_DegradesLabel()
    {
        var rows = ProjectChatFiles.LoadRootRows(new List<ProjChatMessage>
        {
            M(1, 1, "Photos/a.jpg", "张三", 100),
            M(2, 1, "Photos/b.jpg", "李四", 200),
        });

        var r = Assert.Single(rows);
        Assert.Equal("", r.SenderName);
        Assert.Equal("群聊", ProjectChatFiles.SourceLabel(r.SenderName));
    }

    [Fact(DisplayName = "TC-PCFILE-05 空/非法 FilePath 与文本消息一律跳过，不抛")]
    public void LoadRootRows_SkipsBadPathsAndText()
    {
        var rows = ProjectChatFiles.LoadRootRows(new List<ProjChatMessage>
        {
            M(1, 0, "", "张三"),                  // 文本消息
            M(2, 1, "", "张三"),                  // 空路径
            M(3, 1, "   ", "张三"),               // 空白路径
            M(4, 2, "///", "张三"),               // 归一化后为空
            M(5, 1, "ok.txt", "张三", 1),
        });

        var r = Assert.Single(rows);
        Assert.Equal("ok.txt", r.Name);
    }

    [Fact(DisplayName = "TC-PCFILE-06 路径归一化：反斜杠与前导/尾部斜杠等价")]
    public void LoadRootRows_NormalizesBackslashes()
    {
        var rows = ProjectChatFiles.LoadRootRows(new List<ProjChatMessage>
        {
            M(1, 1, @"Photos\a.jpg", "张三", 100),
            M(2, 1, "/Photos/b.jpg/", "张三", 200),
        });

        var r = Assert.Single(rows);
        Assert.Equal("Photos", r.Name);
        Assert.Equal("Photos", r.RelativePath);
    }

    [Fact(DisplayName = "TC-PCFILE-07 排序：文件夹在前、名称忽略大小写升序")]
    public void LoadRootRows_FoldersFirstThenNameAsc()
    {
        var rows = ProjectChatFiles.LoadRootRows(new List<ProjChatMessage>
        {
            M(1, 1, "zeta.txt", "张三", 1),
            M(2, 2, "beta", "张三", 1, 1),
            M(3, 1, "alpha.txt", "张三", 1),
            M(4, 2, "Alpha", "张三", 1, 1),
        });

        Assert.Equal(new[] { "Alpha", "beta", "alpha.txt", "zeta.txt" },
            rows.Select(r => r.Name).ToArray());
    }

    [Fact(DisplayName = "TC-PCFILE-08 SourceLabel：有发送人带人名，空值退化「群聊」")]
    public void SourceLabel_Rule()
    {
        Assert.Equal("群聊·张三", ProjectChatFiles.SourceLabel("张三"));
        Assert.Equal("群聊", ProjectChatFiles.SourceLabel(""));
        Assert.Equal("群聊", ProjectChatFiles.SourceLabel("   "));
    }
}
```

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectChatFilesTests"`
Expected: 编译错误 `CS0246: 找不到类型"ProjectChatFiles"`

- [ ] **Step 3: 实现 `ProjectChatFiles`**

创建 `QQCPA/Services/ProjectChatFiles.cs`：

```csharp
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

/// <summary>文件管理面板根层的一行「聊天行」（spec 2026-09-19 §7）。</summary>
public sealed record ChatFileRowItem(
    string Name, bool IsFolder, long? Size, int? FileCount,
    DateTime? Time, string SenderName, string RelativePath);

/// <summary>Proj_ChatMessage → 面板根层聊天行（纯函数，ProjectHistoricalFiles 的同构体）。
/// 聊天根与管理根物理隔离，故聊天行只在面板根层出现；下钻由 ChatFileService(routePrefix:"chat")
/// 按前缀派生，与既有 FolderLevelBuilder 同一套哲学。SenderName 为空串表示「组内发送人不唯一」。</summary>
public static class ProjectChatFiles
{
    public static IReadOnlyList<ChatFileRowItem> LoadRootRows(IReadOnlyList<ProjChatMessage> messages)
    {
        var norm = new List<(ProjChatMessage Msg, string Path)>();
        foreach (var m in messages)
        {
            if (m.MessageType is not (1 or 2)) continue;   // 0=文本，不参与
            var p = Normalize(m.FilePath);
            if (p.Length == 0) continue;                   // 空/非法路径跳过，不抛
            norm.Add((m, p));
        }

        var rows = new List<ChatFileRowItem>();
        foreach (var group in norm.GroupBy(x => FirstSegment(x.Path), StringComparer.OrdinalIgnoreCase))
        {
            var seg = group.Key;
            var list = group.ToList();

            // ① 该前缀本身就是一条文件夹消息（判重键保证同前缀至多一条）
            var folderMsg = list
                .Where(x => x.Msg.MessageType == 2 &&
                            string.Equals(x.Path, seg, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Msg.MessageId)
                .Select(x => x.Msg)
                .FirstOrDefault();
            if (folderMsg is not null)
            {
                rows.Add(new ChatFileRowItem(seg, true, folderMsg.FileSize, folderMsg.FileCount,
                    folderMsg.DateTime, folderMsg.SenderName ?? "", seg));
                continue;
            }

            // ② 组内有多段路径 → 由路径蕴含的文件夹行（大小/文件数留给下钻后的服务端清单）
            if (list.Any(x => x.Path.Contains('/')))
            {
                var latest = list.OrderByDescending(x => x.Msg.DateTime)
                                 .ThenByDescending(x => x.Msg.MessageId).First();
                var senders = list.Select(x => x.Msg.SenderName ?? "").Distinct().ToList();
                rows.Add(new ChatFileRowItem(seg, true, null, null, latest.Msg.DateTime,
                    senders.Count == 1 ? senders[0] : "", seg));
                continue;
            }

            // ③ 单段路径的文件消息 → 文件行（同 FilePath 取 MessageId 最大）
            var fileMsg = list.OrderByDescending(x => x.Msg.MessageId).First();
            rows.Add(new ChatFileRowItem(seg, false, fileMsg.Msg.FileSize, null,
                fileMsg.Msg.DateTime, fileMsg.Msg.SenderName ?? "", fileMsg.Path));
        }

        // 文件夹在前、名称忽略大小写升序（与 FolderLevelBuilder 同规则，Explorer 默认）
        return rows.OrderBy(r => r.IsFolder ? 0 : 1)
                   .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                   .ToList();
    }

    /// <summary>来源列文案（spec §7.1）：根层带发送人；空值表示不唯一或无记录 → 退化为「群聊」。</summary>
    public static string SourceLabel(string senderName) =>
        string.IsNullOrWhiteSpace(senderName) ? "群聊" : "群聊·" + senderName;

    private static string Normalize(string? path) => (path ?? "").Replace('\\', '/').Trim('/');

    private static string FirstSegment(string path)
    {
        var i = path.IndexOf('/');
        return i < 0 ? path : path.Substring(0, i);
    }
}
```

- [ ] **Step 4: 跑测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectChatFilesTests"`
Expected: 8 passed

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/ProjectChatFiles.cs QQCPA.UITests/ProjectChatFilesTests.cs
git commit -m "feat(file-panel): ProjectChatFiles——群聊消息派生面板根层聊天行

按 FilePath 首段归并去重：文件夹消息 / 由多段路径蕴含的文件夹 / 单段文件行。
来源标签「群聊·发送人」，组内发送人不唯一时退化为「群聊」。

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Task 3: 文件面板域基础设施（纯重构，行为零变化）

本任务只把「单一域」的结构改成「可承载两域」的结构：`_path` 变带域的导航栈、两个 `ChatFileService`、下载与删除按**行**的域路由、导航方法公开化以便无窗口直测。**此时没有任何聊天行**，故所有既有行为必须不变。

**Files:**
- Modify: `QQCPA/Controls/ProjectFilePanel.xaml.cs:20-36`（`FilePanelItemVm`）、`:44-81`（字段与构造）、`:95-118`（`RefreshAsync`）、`:152-215`（权限与导航）、`:491-538`（`DownloadManagedAsync`）、`:541-582`（`DownloadFolderAsync`）、`:592-610`（删除）、`:614-634`（VM 构造）
- Test: `QQCPA.UITests/ProjectFileDomainTests.cs`

**Interfaces:**
- Consumes: `ChatFileService(string? serverUrl = null, string? routePrefix = null)`、`ChatFolderDownloader(ChatFileService file)`
- Produces（后续任务依赖这些精确名称）：
  - `public enum FileDomain { Managed, Historical, Chat }`
  - `FilePanelItemVm.Domain`（`FileDomain`，默认 `Managed`）；`FilePanelItemVm.IsHistorical` 变为只读计算属性
  - `public FileDomain ProjectFilePanel.CurrentDomain`
  - `public Task ProjectFilePanel.NavigateIntoAsync(FilePanelItemVm vm)`
  - `public Task ProjectFilePanel.GoUpAsync()`
  - `public Task ProjectFilePanel.GoToAsync(int breadcrumbIndex)`
  - `public ProjectFilePanel(ChatFileService? managedService = null, ChatFileService? chatService = null)`
  - `public static bool ProjectFilePanel.CanDownloadRow(FilePanelItemVm? vm)`
  - `public static bool ProjectFilePanel.CanDeleteRow(FilePanelItemVm? vm, bool canManage)`
  - `public static bool ProjectFilePanel.CanUploadHere(bool canManage, FileDomain domain)`

- [ ] **Step 1: 写失败测试**

创建 `QQCPA.UITests/ProjectFileDomainTests.cs`：

```csharp
using QQCPA.Controls;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19 §6/§8：行的域决定可做的操作；导航栈带域。</summary>
[Collection("QQCPA Backend")]
public class ProjectFileDomainTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(60);

    public ProjectFileDomainTests() => TestConfigBootstrap.Ensure();

    // ---------- 纯规则（无 UI、无 DB） ----------

    [Fact(DisplayName = "TC-PFDOM-01 下载可用性：仅历史行不可下载（含未选中）")]
    public void CanDownloadRow_Rule()
    {
        Assert.False(ProjectFilePanel.CanDownloadRow(null));                                   // 未选中
        Assert.True(ProjectFilePanel.CanDownloadRow(Vm(FileDomain.Managed)));
        Assert.True(ProjectFilePanel.CanDownloadRow(Vm(FileDomain.Chat)));
        Assert.False(ProjectFilePanel.CanDownloadRow(Vm(FileDomain.Historical)));
    }

    [Fact(DisplayName = "TC-PFDOM-02 删除可用性：仅管理行 + 有权限（含未选中）")]
    public void CanDeleteRow_Rule()
    {
        Assert.False(ProjectFilePanel.CanDeleteRow(null, true));                               // 未选中
        Assert.True(ProjectFilePanel.CanDeleteRow(Vm(FileDomain.Managed), true));
        Assert.False(ProjectFilePanel.CanDeleteRow(Vm(FileDomain.Managed), false));
        Assert.False(ProjectFilePanel.CanDeleteRow(Vm(FileDomain.Chat), true));                // 聊天行只读
        Assert.False(ProjectFilePanel.CanDeleteRow(Vm(FileDomain.Historical), true));
    }

    [Fact(DisplayName = "TC-PFDOM-03 上传门控：聊天域不可上传，即使有权限")]
    public void CanUploadHere_Rule()
    {
        Assert.True(ProjectFilePanel.CanUploadHere(true, FileDomain.Managed));
        Assert.False(ProjectFilePanel.CanUploadHere(false, FileDomain.Managed));
        Assert.False(ProjectFilePanel.CanUploadHere(true, FileDomain.Chat));
        Assert.False(ProjectFilePanel.CanUploadHere(true, FileDomain.Historical));
    }

    [Fact(DisplayName = "TC-PFDOM-04 IsHistorical 由 Domain 派生")]
    public void IsHistorical_DerivesFromDomain()
    {
        Assert.True(Vm(FileDomain.Historical).IsHistorical);
        Assert.False(Vm(FileDomain.Managed).IsHistorical);
        Assert.False(Vm(FileDomain.Chat).IsHistorical);
    }

    // ---------- 面板默认态（无窗口直测） ----------

    [Fact(DisplayName = "TC-PFDOM-05 新建面板默认域为 Managed、返回上级禁用")]
    public void FreshPanel_DefaultsToManaged()
    {
        var state = RunOnSta(() =>
        {
            var panel = new ProjectFilePanel();
            return (panel.CurrentDomain,
                    ((FrameworkElement)panel.FindName("UpBtn")).IsEnabled,
                    ((System.Windows.Controls.ItemsControl)panel.FindName("Breadcrumb")).Items.Count);
        });

        Assert.Equal(FileDomain.Managed, state.Item1);
        Assert.False(state.Item2);
        Assert.Equal(1, state.Item3);   // 只有「项目根」一段
    }

    private static FilePanelItemVm Vm(FileDomain domain) => new()
    {
        Name = "x", RelativePath = "x", Domain = domain, FileSize = 1,
    };

    /// <summary>STA 线程 + DispatcherSynchronizationContext（与 ProjectWindowFilePanelTests 同构，同步动作版）。</summary>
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
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(dispatcher));
                result = action();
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

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectFileDomainTests"`
Expected: 编译错误 `CS0117: "FilePanelItemVm"未包含"Domain"的定义` 与 `CS0246: 找不到"FileDomain"`

- [ ] **Step 3: `FilePanelItemVm` 加域、`IsHistorical` 改派生**

`QQCPA/Controls/ProjectFilePanel.xaml.cs:20-36`，在 `FilePanelItemVm` 类之前加枚举，并把类内 `IsHistorical` 改为计算属性：

```csharp
/// <summary>文件面板行的存储域（spec 2026-09-19 §6.1）：决定下钻用哪个服务、能做什么操作。</summary>
public enum FileDomain { Managed, Historical, Chat }

/// <summary>面板行条目（刷新即整表重建，无需 INotifyPropertyChanged）。</summary>
public class FilePanelItemVm
{
    public string Icon { get; set; } = "📄";
    public string Name { get; set; } = "";
    public bool IsFolder { get; set; }
    /// <summary>来源标注：历史文件（基本信息 / 报告信息·#xx）与聊天行（群聊·发送人）有值。</summary>
    public string SourceLabel { get; set; } = "";
    public string SizeText { get; set; } = "";
    public string MtimeText { get; set; } = "";
    /// <summary>服务端相对路径（管理文件/文件夹、聊天文件/文件夹）。</summary>
    public string RelativePath { get; set; } = "";
    /// <summary>历史文件（File_Management）本地路径。</summary>
    public string FullPath { get; set; } = "";
    /// <summary>行的存储域（spec 2026-09-19 §6.1）；默认管理域。</summary>
    public FileDomain Domain { get; set; } = FileDomain.Managed;
    public bool IsHistorical => Domain == FileDomain.Historical;
    public long FileSize { get; set; }
}
```

同时把 `VmFromHistorical`（`:625-634`）里的 `IsHistorical = true` 改为 `Domain = FileDomain.Historical`。

- [ ] **Step 4: 字段、可注入构造器、导航栈**

替换 `QQCPA/Controls/ProjectFilePanel.xaml.cs:46-69` 的字段与构造器：

```csharp
    private readonly ChatFileService _file;
    private readonly ChatFileService _chatFile;
    private readonly ChatUploadManager _uploads = ChatUploadManager.Instance;
    private readonly ChatFolderDownloader _downloader;
    private readonly ChatFolderDownloader _chatDownloader;
    private readonly ObservableCollection<FilePanelItemVm> _items = new();
    /// <summary>面包屑层级（当前目录相对前缀 = string.Join("/", _path.Select(l => l.Name))）。</summary>
    private readonly List<NavLevel> _path = new();
    private readonly List<HistoricalFileItem> _historical = new();
    private CancellationTokenSource? _downloadCts;
    private CancellationTokenSource? _inlineUploadCts;
    private int _projectId;
    private bool _projectLoaded;
    private Func<bool>? _canManage;
    private bool _renderQueued;
    private bool _refreshQueued;
    private bool _inlineUploading;
    private int _activeTaskId;

    /// <summary>一层导航：名称 + 所属存储域（spec 2026-09-19 §6.1）。</summary>
    private sealed record NavLevel(string Name, FileDomain Domain);

    public ProjectFilePanel() : this(null, null) { }

    /// <summary>服务可注入：测试把 ChatFileService 指向死端口构造「服务端不可用」场景
    /// （与 ChatUploadManager 同一做法，spec §11.1 T8）。</summary>
    public ProjectFilePanel(ChatFileService? managedService, ChatFileService? chatService)
    {
        InitializeComponent();
        _file = managedService ?? new ChatFileService(null, "projectfiles");
        _chatFile = chatService ?? new ChatFileService(null, "chat");
        _downloader = new ChatFolderDownloader(_file);
        _chatDownloader = new ChatFolderDownloader(_chatFile);
        FileGrid.ItemsSource = _items;
        RenderBreadcrumb();
    }
```

把 `CurrentPrefix` / `CanManage`（`:79-80`）替换为：

```csharp
    /// <summary>当前目录相对前缀（各层名称拼接）。同名跨域是合法的：域由栈顶决定，不靠前缀区分。</summary>
    private string CurrentPrefix => string.Join("/", _path.Select(l => l.Name));

    /// <summary>当前浏览域的公开只读视图（spec §6.1）。</summary>
    public FileDomain CurrentDomain => _path.Count == 0 ? FileDomain.Managed : _path[^1].Domain;

    /// <summary>当前层清单该找哪个服务：聊天域走 /api/chat/*，其余走 /api/projectfiles/*。</summary>
    private ChatFileService ActiveFile => CurrentDomain == FileDomain.Chat ? _chatFile : _file;

    private bool CanManage => _projectLoaded && _canManage?.Invoke() == true;
```

- [ ] **Step 5: 导航方法公开化 + 面包屑适配**

把 `RenderBreadcrumb`（`:170-177`）里的 `_path[i]` 换成 `_path[i].Name`；把 `UpBtn_Click` / `BreadcrumbSegment_Click`（`:179-194`）改为委托新公开方法：

```csharp
    /// <summary>下钻一层（双击文件夹行的逻辑，抽为公开方法以便无窗口直测，spec §11.1 T4/T5）。</summary>
    public async Task NavigateIntoAsync(FilePanelItemVm vm)
    {
        if (!vm.IsFolder) return;
        _path.Add(new NavLevel(vm.Name, vm.Domain));   // 子层继承父层域
        RenderBreadcrumb();
        await RefreshAsync();
    }

    /// <summary>返回上级。</summary>
    public async Task GoUpAsync()
    {
        if (_path.Count == 0) return;
        _path.RemoveAt(_path.Count - 1);
        RenderBreadcrumb();
        await RefreshAsync();
    }

    /// <summary>跳回面包屑第 index 段（-1 = 项目根）。</summary>
    public async Task GoToAsync(int index)
    {
        if (index < 0) _path.Clear();
        else if (index < _path.Count) _path.RemoveRange(index + 1, _path.Count - index - 1);
        RenderBreadcrumb();
        await RefreshAsync();
    }

    private void UpBtn_Click(object sender, RoutedEventArgs e) => _ = GoUpAsync();

    private void BreadcrumbSegment_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not int index) return;
        _ = GoToAsync(index);
    }
```

`FileGridView_RowDoubleClick`（`:198-215`）的分支改为：

```csharp
    private void FileGridView_RowDoubleClick(object sender, DevExpress.Xpf.Grid.RowDoubleClickEventArgs e)
    {
        if (FileGrid.SelectedItem is not FilePanelItemVm vm) return;
        if (vm.IsFolder)
        {
            _ = NavigateIntoAsync(vm);
        }
        else if (vm.Domain == FileDomain.Historical)
        {
            OpenHistorical(vm);
        }
        else
        {
            _ = DownloadSingleAsync(vm);   // 管理与聊天都走单文件下载，内部按行的域选服务
        }
    }
```

- [ ] **Step 6: `RefreshAsync` 用 `ActiveFile`，`VmFromEntry` 带域**

`RefreshAsync`（`:95-118`）里 `var listing = await _file.ListFolderFilesAsync(...)` 改为 `var listing = await ActiveFile.ListFolderFilesAsync(_projectId, CurrentPrefix);`，并把 `VmFromEntry(e)` 改为 `VmFromEntry(e)`（方法本体见下）。

`VmFromEntry`（`:614-623`）从 `static` 改为**实例方法**并带域：

```csharp
    private FilePanelItemVm VmFromEntry(FolderLevelEntry e) => new()
    {
        Name = e.Name,
        IsFolder = e.IsFolder,
        Icon = e.IsFolder ? "📁" : "📄",
        // 聊天域下钻层的来源统一显示「群聊」（spec §7.1）：文件级归属在数据模型里不存在
        // （Proj_ChatMessage 只记文件夹消息的发送人），不臆造人名。
        SourceLabel = CurrentDomain == FileDomain.Chat ? "群聊" : "",
        SizeText = SizeText.Format(e.Size),
        MtimeText = e.Mtime?.ToLocalTime().ToString("MM-dd HH:mm") ?? "",
        RelativePath = e.RelativePath,
        FileSize = e.Size,
        Domain = CurrentDomain,
    };
```

- [ ] **Step 7: 下载与删除按行的域路由**

把 `DownloadManagedAsync` 重命名为 `DownloadSingleAsync`（`:497` 起），并把服务选择改为按行域：

```csharp
    /// <summary>单文件：.part + Range 续传，长度与清单校验一致后原子改名就位（spec 2026-09-16 §4）。
    /// 服务按**行的域**选，而不是当前浏览域——根层点一个聊天文件时两者不同（spec 2026-09-19 §8）。</summary>
    private async Task DownloadSingleAsync(FilePanelItemVm vm)
    {
        var svc = vm.Domain == FileDomain.Chat ? _chatFile : _file;

        var dlg = new SaveFileDialog { FileName = vm.Name };
        if (dlg.ShowDialog() != true) return;

        _downloadCts = new CancellationTokenSource();
        DownloadPanel.Visibility = Visibility.Visible;
        DownloadProgress.Value = 0;
        DownloadText.Text = $"{vm.Name} · 下载中…";
        var progress = new Progress<long>(written =>
        {
            DownloadProgress.Value = vm.FileSize > 0 ? written * 100 / vm.FileSize : 0;
            DownloadText.Text = $"{vm.Name} · {SizeText.Format(written)}/{SizeText.Format(vm.FileSize)}";
        });

        try
        {
            var part = dlg.FileName + ChatFolderDownloader.PartSuffix;
            var n = await svc.DownloadToFileAsync(_projectId, vm.RelativePath, part, progress, _downloadCts.Token);
            if (n != vm.FileSize)
            {
                TryDelete(part);
                throw new IOException($"长度不一致（期望 {vm.FileSize}，实际 {n}），已重置，请重试");
            }
            File.Move(part, dlg.FileName, true);
            MessageBox.Show("下载完成", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (OperationCanceledException)
        {
            ShowStatus("已取消下载：再点一次「下载」选同一位置即续传");
        }
        catch (Exception ex)
        {
            MessageBox.Show("下载失败: " + ChatFileErrorText.ToDisplay(ex), "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _downloadCts?.Dispose();
            _downloadCts = null;
            DownloadPanel.Visibility = Visibility.Collapsed;
        }
    }
```

> 注意 `DownloadManagedAsync` → `DownloadSingleAsync` 是**重命名**：除方法名与 `_file` → `svc` 两处外，方法体逐行不变。

```csharp
    private async void DeleteBtn_Click(object sender, RoutedEventArgs e)
    {
        if (FileGrid.SelectedItem is not FilePanelItemVm vm) return;
        if (vm.Domain != FileDomain.Managed) return;   // 历史与聊天行只读（按钮已禁用，防御）
        var kind = vm.IsFolder ? "文件夹（含全部子内容）" : "文件";
        var result = MessageBox.Show($"确认删除{kind} \"{vm.Name}\"？", "确认删除",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;
        try
        {
            await _file.DeleteAsync(_projectId, vm.RelativePath);
            ShowStatus($"已删除 {vm.Name}");
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show("删除失败: " + ChatFileErrorText.ToDisplay(ex), "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
```

`DownloadFolderAsync`（`:541`）里 `await _downloader.RunAsync(...)` 改为：

```csharp
        var downloader = vm.Domain == FileDomain.Chat ? _chatDownloader : _downloader;
        var res = await downloader.RunAsync(_projectId, vm.RelativePath, targetRoot, progress, _downloadCts.Token);
```

`DownloadBtn_Click`（`:489-494`）与 `DeleteBtn_Click`（`:592-595`）的守卫改为：

```csharp
    private async void DownloadBtn_Click(object sender, RoutedEventArgs e)
    {
        if (FileGrid.SelectedItem is not FilePanelItemVm vm) return;
        if (vm.Domain == FileDomain.Historical) return;   // 历史条目只读（按钮已禁用，防御）
        if (vm.IsFolder) await DownloadFolderAsync(vm);
        else await DownloadSingleAsync(vm);
    }
```

- [ ] **Step 8: 权限纯规则 + 门控接线**

`ApplyPermission`（`:152-158`）与 `ApplySelectionPermission`（`:161-166`）替换为：

```csharp
    /// <summary>行级规则（公开静态，便于无 UI 直测；spec 2026-09-19 §8）。
    /// 必须用 is { ... } 属性模式：未选中时 vm 为 null，属性模式不匹配 → 保持禁用。</summary>
    public static bool CanDownloadRow(FilePanelItemVm? vm) => vm is { Domain: not FileDomain.Historical };

    public static bool CanDeleteRow(FilePanelItemVm? vm, bool canManage) =>
        canManage && vm is { Domain: FileDomain.Managed };

    /// <summary>上传门控：聊天域只读，不允许往聊天根上传（会产生聊天里看不见的孤儿文件）。</summary>
    public static bool CanUploadHere(bool canManage, FileDomain domain) =>
        canManage && domain == FileDomain.Managed;

    private void ApplyPermission()
    {
        var can = CanUploadHere(CanManage, CurrentDomain);
        UploadFileBtn.IsEnabled = can;
        UploadFolderBtn.IsEnabled = can;
        ApplySelectionPermission();
    }

    private void ApplySelectionPermission()
    {
        var vm = FileGrid.GetFocusedRow() as FilePanelItemVm;
        DownloadBtn.IsEnabled = CanDownloadRow(vm);
        DeleteBtn.IsEnabled = CanDeleteRow(vm, CanManage);
    }
```

- [ ] **Step 9: 跑新测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectFileDomainTests"`
Expected: 5 passed

- [ ] **Step 10: 跑既有面板回归（零行为变化）**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectFilePanelRenderTests"`
Expected: 全绿（重构未改变任何既有断言）

- [ ] **Step 11: 提交**

```bash
git add QQCPA/Controls/ProjectFilePanel.xaml.cs QQCPA.UITests/ProjectFileDomainTests.cs
git commit -m "refactor(file-panel): 导航栈带域、双服务可注入、下载与删除按行域路由

纯重构、行为零变化：此时尚无聊天行，CurrentDomain 恒为 Managed。
为下一任务（根层聊天行）准备 FileDomain/NavLevel/ActiveFile 与
公开的 NavigateIntoAsync/GoUpAsync/GoToAsync（便于无窗口直测）。

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Task 4: 根层聊天行合成 + 权限门控 + 刷新联动

**Files:**
- Modify: `QQCPA/Controls/ProjectFilePanel.xaml.cs`（`LoadAsync`、`RefreshAsync`、`OnUploadEvent`、新增 `LoadChatAccessAsync` / `LoadChatRows` / `VmFromChat`）
- Test: `QQCPA.UITests/ProjectChatFileRowsTests.cs`

**Interfaces:**
- Consumes: `ProjectChatAccess.EnsureMembersAsync` / `CanAccess`（Task 1）、`ProjectChatFiles.LoadRootRows` / `SourceLabel` / `ChatFileRowItem`（Task 2）、`ProjectFilePanel(ChatFileService?, ChatFileService?)`（Task 3）、`CurrentDomain`（Task 3）
- Produces: 根层行集合里出现 `Domain == FileDomain.Chat`、`SourceLabel == "群聊·…"` 的行；`ProjectFilePanel._canSeeChatRows`（私有）

- [ ] **Step 1: 写失败测试**

创建 `QQCPA.UITests/ProjectChatFileRowsTests.cs`：

```csharp
using Microsoft.EntityFrameworkCore;
using QQCPA.Controls;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19 §6.2/§6.3/§8.1/§9：文件管理面板根层把群聊文件一并列出。
/// 数据全部走**探针**（前缀 + Guid），finally 清理 DB 行与聊天根目录。</summary>
[Collection("QQCPA Backend")]
public class ProjectChatFileRowsTests
{
    private const int ProjectId = 52987;
    private const string ChatRoot = @"C:\QQCPA_ChatFiles";
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(120);

    public ProjectChatFileRowsTests()
    {
        TestConfigBootstrap.Ensure();
        ChatUploadManagerTests.RequireNoAppProcess();
    }

    [Fact(DisplayName = "TC-PCROWS-01 根层同时出现管理行、历史行与聊天行；聊天行带来源标签")]
    public void RootLevel_MergesChatRows()
    {
        var user = BackendSession.LoginAsTestUser();
        var tag = "pfrows" + Guid.NewGuid().ToString("N").Substring(0, 6);
        var folder = tag + "-现场照片";
        var fileRel = tag + "-说明.docx";

        InsertChat(folder, 2, user, 12_000, 40);
        InsertChat(fileRel, 1, user, 20_000, null);

        try
        {
            var state = RunOnSta(async () =>
            {
                var panel = new ProjectFilePanel { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                var items = Items(panel);
                return new
                {
                    Folder = items.FirstOrDefault(x => x.Name == folder),
                    File = items.FirstOrDefault(x => x.Name == fileRel),
                    ChatCount = items.Count(x => x.Domain == FileDomain.Chat),
                };
            });

            Assert.NotNull(state.Folder);
            Assert.True(state.Folder!.IsFolder);
            Assert.Equal(FileDomain.Chat, state.Folder.Domain);
            Assert.Equal("群聊·" + user.Name, state.Folder.SourceLabel);

            Assert.NotNull(state.File);
            Assert.False(state.File!.IsFolder);
            Assert.Equal(FileDomain.Chat, state.File.Domain);
            Assert.Equal(fileRel, state.File.RelativePath);

            Assert.Equal(2, state.ChatCount);   // 两个探针各一行，不多不少
        }
        finally
        {
            CleanupChat(tag);
        }
    }

    [Fact(DisplayName = "TC-PCROWS-02 无群聊权限时不显示聊天行")]
    public void NoChatPermission_HidesChatRows()
    {
        var user = BackendSession.LoginAsTestUser();
        var tag = "pfrows" + Guid.NewGuid().ToString("N").Substring(0, 6);
        InsertChat(tag + "-hidden", 1, user, 10, null);

        var savedScope = BackendSession.EnterRestrictedScope();   // 抹掉 003 权限
        try
        {
            var count = RunOnSta(async () =>
            {
                var panel = new ProjectFilePanel { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                return Items(panel).Count(x => x.Domain == FileDomain.Chat);
            });
            Assert.Equal(0, count);
        }
        finally
        {
            BackendSession.RestoreScope(savedScope);
            BackendSession.LoginAsTestUser();
            CleanupChat(tag);
        }
    }

    [Fact(DisplayName = "TC-PCROWS-03 FileServer 停机：管理行清空但聊天行仍在（来自 DB）")]
    public void ServerDown_ChatRowsStillShown()
    {
        var user = BackendSession.LoginAsTestUser();
        var tag = "pfrows" + Guid.NewGuid().ToString("N").Substring(0, 6);
        var fileRel = tag + "-offline.txt";
        InsertChat(fileRel, 1, user, 10, null);

        try
        {
            var state = RunOnSta(async () =>
            {
                // 死端口：模拟 FileServer 不可用（spec §11.1 T8）
                var dead = new ChatFileService("http://localhost:59999", "projectfiles");
                var panel = new ProjectFilePanel(dead, dead) { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                var items = Items(panel);
                return new
                {
                    ChatRow = items.FirstOrDefault(x => x.Name == fileRel) != null,
                    ManagedCount = items.Count(x => x.Domain == FileDomain.Managed),
                    Status = ((System.Windows.Controls.TextBlock)panel.FindName("StatusText")).Text,
                };
            });

            Assert.True(state.ChatRow, "聊天行来自数据库，不应因文件服务停机而消失");
            Assert.Equal(0, state.ManagedCount);
            Assert.Contains("文件服务未连接", state.Status);
        }
        finally
        {
            CleanupChat(tag);
        }
    }

    [Fact(DisplayName = "TC-PCROWS-04 根层刷新重查聊天行：加载后新到的群聊文件点刷新即出现")]
    public void RootRefresh_ReQueriesChatRows()
    {
        BackendSession.LoginAsTestUser();
        var tag = "pfrows" + Guid.NewGuid().ToString("N").Substring(0, 6);
        var fileRel = tag + "-late.txt";

        try
        {
            var state = RunOnSta(async () =>
            {
                var panel = new ProjectFilePanel { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                var before = Items(panel).Count(x => x.Name == fileRel);

                // 加载后群里又传了文件（他人上传 / 本机聊天域任务完成都会写 MessageType 消息）
                InsertChat(fileRel, 1, BackendSession.LoginAsTestUser(), 10, null);
                await panel.RefreshAsync();
                var after = Items(panel).Count(x => x.Name == fileRel);
                return (before, after);
            });

            Assert.Equal(0, state.before);
            Assert.Equal(1, state.after);   // 根层刷新重查 DB（spec §6.2）
        }
        finally
        {
            CleanupChat(tag);
        }
    }

    // ---------- 辅助 ----------

    private static ObservableCollection<FilePanelItemVm> Items(ProjectFilePanel panel) =>
        (ObservableCollection<FilePanelItemVm>)
        ((DevExpress.Xpf.Grid.GridControl)panel.FindName("FileGrid")).ItemsSource!;

    private static void InsertChat(string relPath, int messageType, SysUser user, long? size, int? count)
    {
        using var db = new SageLightDbContext();
        db.ProjChatMessages.Add(new ProjChatMessage
        {
            GroupId = ProjectId,
            SenderId = user.UserId,
            SenderName = user.Name,
            MessageType = messageType,
            FileName = relPath,
            FilePath = relPath,
            FileSize = size,
            FileCount = count,
            DateTime = DateTime.Now,
            IsRead = false,
            IsDelivered = true,
        });
        db.SaveChanges();
    }

    private static void CleanupChat(string tag)
    {
        using (var db = new SageLightDbContext())
            db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath.StartsWith(tag))
                               .ExecuteDelete();

        // 探针目录可能不存在（本任务的用例不真上传文件），容错删除
        var dir = Path.Combine(ChatRoot, ProjectId.ToString());
        if (!Directory.Exists(dir)) return;
        foreach (var d in Directory.GetDirectories(dir, tag + "*"))
            try { Directory.Delete(d, true); } catch { /* 清理尽力而为 */ }
        foreach (var f in Directory.GetFiles(dir, tag + "*"))
            try { File.Delete(f); } catch { /* 清理尽力而为 */ }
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
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(dispatcher));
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
            throw new TimeoutException($"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成（疑似卡在模态框）");
        if (error is not null) throw new InvalidOperationException("STA 动作抛出", error);
        return result;
    }
}
```

> **实现提示（实现者必读）**：TC-PCROWS-01/02/03/04 只插 DB 消息、不真上传文件，因此**不依赖 FileServer 在线**（TC-PCROWS-03 反而依赖它离线/指向死端口）。TC-PCROWS-01 只断言聊天行本身，不断言管理行的存在性，所以 FileServer 是否在跑都不影响它。
>
> TC-PCROWS-04 钉的是「根层刷新重查 DB」这条决策（spec §6.2）。`ChatUploadManager.TaskStateChanged` 无法在无任务时合成，所以 `OnUploadEvent` 那行条件改造（Step 4）**不由此用例驱动**——真实事件链路由既有 `ProjectFileManageE2ETests`（ProjectFiles 域）与手工验证（Chat 域）覆盖。这是有意的取舍，不要为了让这个用例「更完整」而伪造 Manager 事件。

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectChatFileRowsTests"`
Expected: TC-PCROWS-01 FAIL（根层没有聊天行）；TC-PCROWS-03 FAIL（聊天行为 false）

- [ ] **Step 3: `LoadAsync` 加权限判定，`RefreshAsync` 加聊天行**

`LoadAsync`（`:83-92`）：在 `LoadHistorical();` 之后插入 `await LoadChatAccessAsync();`。

新增两个方法：

```csharp
    /// <summary>群聊可见性判定：先幂等补齐成员表再查（spec 2026-09-19 §6.3）。
    /// EnsureMembers 是写库，故只在 LoadAsync 跑一次，RefreshAsync 只读这个缓存布尔。</summary>
    private async Task LoadChatAccessAsync()
    {
        _canSeeChatRows = false;
        if (_projectId <= 0) return;
        try
        {
            using var db = new SageLightDbContext();
            await ProjectChatAccess.EnsureMembersAsync(db, _projectId);
            _canSeeChatRows = ProjectChatAccess.CanAccess(db, _projectId);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"加载群聊文件权限失败: {ex.Message}");
        }
    }

    /// <summary>根层聊天行：每次根层刷新重查 DB（别人刚在群里传的文件点刷新即可见），
    /// 与 _historical 的「只在 LoadAsync 查一次」有意不同（spec §6.2）。</summary>
    private List<ChatFileRowItem> LoadChatRows()
    {
        try
        {
            using var db = new SageLightDbContext();
            var msgs = db.ProjChatMessages.AsNoTracking()
                .Where(m => m.GroupId == _projectId && (m.MessageType == 1 || m.MessageType == 2))
                .ToList();
            return ProjectChatFiles.LoadRootRows(msgs).ToList();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"加载群聊文件失败: {ex.Message}");
            return new List<ChatFileRowItem>();
        }
    }
```

`RefreshAsync`（`:95-118`）根层分支改为：

```csharp
            if (_path.Count == 0)
            {
                foreach (var h in _historical)
                    _items.Add(VmFromHistorical(h));
                if (_canSeeChatRows)
                    foreach (var c in LoadChatRows())
                        _items.Add(VmFromChat(c));
            }
```

新增 `VmFromChat`（放在 `VmFromHistorical` 之后）：

```csharp
    private static FilePanelItemVm VmFromChat(ChatFileRowItem c) => new()
    {
        Name = c.Name,
        IsFolder = c.IsFolder,
        Icon = c.IsFolder ? "📁" : "📄",
        SourceLabel = ProjectChatFiles.SourceLabel(c.SenderName),
        SizeText = c.Size.HasValue ? SizeText.Format(c.Size) : "",
        MtimeText = c.Time?.ToString("MM-dd HH:mm") ?? "",
        RelativePath = c.RelativePath,
        FileSize = c.Size ?? 0,
        Domain = FileDomain.Chat,
    };
```

并在字段区加 `private bool _canSeeChatRows;`。

- [ ] **Step 4: 刷新联动改为「任一域完成」**

`OnUploadEvent`（`:391-399`）的条件改为：

```csharp
        // 任一域的本项目任务完成 → 重拉清单：
        // 文件管理域完成要出现新文件；聊天域完成会产生新的 MessageType=2 消息，根层要多出一行（spec §8.1）
        if (snap is { Status: UploadTaskStatus.Completed } && snap.ProjectId == _projectId)
            QueueRefresh();
```

- [ ] **Step 5: 跑测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectChatFileRowsTests"`
Expected: 4 passed

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Controls/ProjectFilePanel.xaml.cs QQCPA.UITests/ProjectChatFileRowsTests.cs
git commit -m "feat(file-panel): 根层合成群聊文件行 + 权限门控 + 任一域完成即刷新

聊天行来自 Proj_ChatMessage（不依赖 FileServer），故停机时仍在显示。
可见性走 ProjectChatAccess（admin / 003 / 成员表），EnsureMembers 只在
LoadAsync 跑一次以避免高频刷新反复写库。

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Task 5: 下钻域路由（同名跨域互不串）

**Files:**
- Test: `QQCPA.UITests/ProjectChatFileRowsTests.cs`（追加 2 个用例）
- Modify: 预期**无改动**——若这两个用例失败，说明 Task 3 的域路由或 Task 4 的合成有 bug，须修 `ProjectFilePanel.xaml.cs`。

**Interfaces:**
- Consumes: `NavigateIntoAsync` / `GoUpAsync` / `CurrentDomain`（Task 3）、根层聊天行（Task 4）、`ChatFileService` / `FolderLevelBuilder`

- [ ] **Step 1: 写失败/通过测试（补两个高价值用例）**

在 `QQCPA.UITests/ProjectChatFileRowsTests.cs` 追加：

```csharp
    [Fact(DisplayName = "TC-PCNAV-01 下钻聊天文件夹：走 /api/chat 清单，返回上级回根层")]
    public async Task DrillIntoChatFolder_UsesChatRoute()
    {
        RequireServer();
        var user = BackendSession.LoginAsTestUser();
        var tag = "pfnav" + Guid.NewGuid().ToString("N").Substring(0, 6);
        var folder = tag + "-folder";

        // 真上传两个文件到聊天根的该前缀下（下钻才有内容可断言）
        var chat = new ChatFileService(null, "chat");
        var tmp = Path.Combine(Path.GetTempPath(), tag + "-src");
        Directory.CreateDirectory(tmp);
        try
        {
            for (var i = 1; i <= 2; i++)
            {
                var local = Path.Combine(tmp, $"f{i}.bin");
                await File.WriteAllBytesAsync(local, new byte[1024 * i]);
                await chat.UploadFileAsync(ProjectId, $"{folder}/f{i}.bin", local);
            }
            InsertChat(folder, 2, user, 3072, 2);

            var state = RunOnSta(async () =>
            {
                var panel = new ProjectFilePanel { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                var row = Items(panel).FirstOrDefault(x => x.Name == folder);
                Assert.NotNull(row);

                await panel.NavigateIntoAsync(row!);
                var inside = Items(panel).Select(x => x.Name).OrderBy(x => x).ToArray();
                var domainInside = panel.CurrentDomain;

                await panel.GoUpAsync();
                var backToRoot = panel.CurrentDomain;
                var rowStillThere = Items(panel).Any(x => x.Name == folder);

                return (inside, domainInside, backToRoot, rowStillThere);
            });

            Assert.Equal(new[] { "f1.bin", "f2.bin" }, state.inside);
            Assert.Equal(FileDomain.Chat, state.domainInside);      // 子层继承聊天域
            Assert.Equal(FileDomain.Managed, state.backToRoot);     // 返回上级回管理域（根层）
            Assert.True(state.rowStillThere);
        }
        finally
        {
            CleanupChat(tag);
            try { Directory.Delete(tmp, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-PCNAV-02 同名跨域：管理 Photos 与聊天 Photos 各自下钻互不串")]
    public async Task SameNameAcrossDomains_DoNotCross()
    {
        RequireServer();
        var user = BackendSession.LoginAsTestUser();
        var tag = "pfnav" + Guid.NewGuid().ToString("N").Substring(0, 6);
        var shared = tag + "-Photos";

        var managed = new ChatFileService(null, "projectfiles");
        var chat = new ChatFileService(null, "chat");
        var tmp = Path.Combine(Path.GetTempPath(), tag + "-src");
        Directory.CreateDirectory(tmp);
        try
        {
            var managedFile = Path.Combine(tmp, "managed.txt");
            var chatFile = Path.Combine(tmp, "chat.txt");
            await File.WriteAllTextAsync(managedFile, "managed");
            await File.WriteAllTextAsync(chatFile, "chat");

            await managed.UploadFileAsync(ProjectId, $"{shared}/managed.txt", managedFile);
            await chat.UploadFileAsync(ProjectId, $"{shared}/chat.txt", chatFile);
            InsertChat(shared, 2, user, new FileInfo(chatFile).Length, 1);

            var state = RunOnSta(async () =>
            {
                var panel = new ProjectFilePanel { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                var sameName = Items(panel).Where(x => x.Name == shared).ToList();

                var managedRow = sameName.First(x => x.Domain == FileDomain.Managed);
                await panel.NavigateIntoAsync(managedRow);
                var managedInside = Items(panel).Select(x => x.Name).ToArray();

                await panel.GoUpAsync();
                var chatRow = Items(panel).First(x => x.Name == shared && x.Domain == FileDomain.Chat);
                await panel.NavigateIntoAsync(chatRow);
                var chatInside = Items(panel).Select(x => x.Name).ToArray();

                return (sameNameCount: sameName.Count, managedInside, chatInside);
            });

            Assert.Equal(2, state.sameNameCount);
            Assert.Equal(new[] { "managed.txt" }, state.managedInside);
            Assert.Equal(new[] { "chat.txt" }, state.chatInside);
        }
        finally
        {
            CleanupChat(tag);
            CleanupProjectFiles(tag);
            try { Directory.Delete(tmp, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-PCNAV-03 聊天消息还在但服务端文件已被删：行保留、下钻为空且不抛")]
    public async Task ChatFileMissingOnServer_RowKeptDrillEmpty()
    {
        RequireServer();
        var user = BackendSession.LoginAsTestUser();
        var tag = "pfnav" + Guid.NewGuid().ToString("N").Substring(0, 6);
        var folder = tag + "-gone";

        InsertChat(folder, 2, user, 100, 1);   // 只写消息，故意不落任何服务端文件

        try
        {
            var state = RunOnSta(async () =>
            {
                var panel = new ProjectFilePanel { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                var row = Items(panel).FirstOrDefault(x => x.Name == folder);
                Assert.NotNull(row);

                await panel.NavigateIntoAsync(row!);          // 清单为空，但不抛
                var inside = Items(panel).Count;
                var status = ((System.Windows.Controls.TextBlock)panel.FindName("StatusText")).Text;
                return (inside, status);
            });

            Assert.Equal(0, state.inside);
            Assert.Contains("群聊文件（只读）", state.status);   // 状态栏仍正常，未被异常冲掉
        }
        finally
        {
            CleanupChat(tag);
        }
    }
```

同时在该测试类内补三个辅助（`RequireServer`、`CleanupProjectFiles`；`RequireNoAppProcess` 沿用既有 helper）：

```csharp
    private const string ProjectFilesRoot = @"C:\QQCPA_ProjectFiles";

    private static void RequireServer()
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        try
        {
            var r = http.GetAsync("http://localhost:5000/healthz").GetAwaiter().GetResult();
            if (!r.IsSuccessStatusCode)
                throw new InvalidOperationException($"FileServer 健康检查返回 {r.StatusCode}");
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                "FileServer 未就绪（测试前置：先手动启动 QQCPA.FileServer，应用不会自动拉起）", ex);
        }
    }

    private static void CleanupProjectFiles(string tag)
    {
        var dir = Path.Combine(ProjectFilesRoot, ProjectId.ToString());
        if (Directory.Exists(dir))
            foreach (var d in Directory.GetDirectories(dir, tag + "*"))
                try { Directory.Delete(d, true); } catch { }
    }
```

- [ ] **Step 2: 跑测试**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectChatFileRowsTests"`
Expected: 7 passed。若 TC-PCNAV-02 失败，修 `ProjectFilePanel` 的 `NavigateIntoAsync`（域必须继承）、`ActiveFile`（按栈顶域选服务）、`VmFromEntry`（`Domain = CurrentDomain`）三处中的对应缺陷。

- [ ] **Step 3: 提交**

```bash
git add QQCPA.UITests/ProjectChatFileRowsTests.cs
git commit -m "test(file-panel): 钉住下钻域路由与同名跨域互不串

管理 Photos 与聊天 Photos 在根层是两行同名，各自下钻必须只看到自己域的内容
——这是本次最容易写错的地方。真实文件走 /api/chat 与 /api/projectfiles 上传。

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Task 6: 只读门控接线（上传 / 拖拽 / 状态栏提示）

**Files:**
- Modify: `QQCPA/Controls/ProjectFilePanel.xaml.cs`（`UploadPathsAsync` 入口拦截、`Panel_DragEnter`、`RefreshAsync` 状态栏、`GoToAsync`/`GoUpAsync` 后刷新状态）
- Test: `QQCPA.UITests/ProjectChatFileRowsTests.cs`（追加 1 个用例）

**Interfaces:**
- Consumes: `CanUploadHere`、`CurrentDomain`（Task 3）、聊天域导航（Task 5）
- Produces: 聊天域内状态栏常驻 `"群聊文件（只读）"`；上传/拖拽在聊天域被拒

- [ ] **Step 1: 写失败测试**

在 `QQCPA.UITests/ProjectChatFileRowsTests.cs` 追加：

```csharp
    [Fact(DisplayName = "TC-PCRO-01 聊天域内：上传按钮禁用、状态栏提示只读")]
    public async Task ChatDomain_ReadOnlyGating()
    {
        RequireServer();
        var user = BackendSession.LoginAsTestUser();
        var tag = "pfro" + Guid.NewGuid().ToString("N").Substring(0, 6);
        var folder = tag + "-ro";

        var chat = new ChatFileService(null, "chat");
        var tmp = Path.Combine(Path.GetTempPath(), tag + "-src");
        Directory.CreateDirectory(tmp);
        try
        {
            var local = Path.Combine(tmp, "a.txt");
            await File.WriteAllTextAsync(local, "a");
            await chat.UploadFileAsync(ProjectId, $"{folder}/a.txt", local);
            InsertChat(folder, 2, user, 1, 1);

            var state = RunOnSta(async () =>
            {
                var panel = new ProjectFilePanel { CanManageResolver = () => true };   // 有权限
                await panel.LoadAsync(ProjectId);
                var rootUploadEnabled = ((System.Windows.Controls.Button)panel.FindName("UploadFileBtn")).IsEnabled;

                var row = Items(panel).First(x => x.Name == folder);
                await panel.NavigateIntoAsync(row);

                return new
                {
                    RootUploadEnabled = rootUploadEnabled,
                    UploadEnabled = ((System.Windows.Controls.Button)panel.FindName("UploadFileBtn")).IsEnabled,
                    UploadFolderEnabled = ((System.Windows.Controls.Button)panel.FindName("UploadFolderBtn")).IsEnabled,
                    Status = ((System.Windows.Controls.TextBlock)panel.FindName("StatusText")).Text,
                };
            });

            Assert.True(state.RootUploadEnabled, "根层（管理域）仍应可上传");
            Assert.False(state.UploadEnabled);
            Assert.False(state.UploadFolderEnabled);
            Assert.Contains("群聊文件（只读）", state.Status);
        }
        finally
        {
            CleanupChat(tag);
            try { Directory.Delete(tmp, true); } catch { }
        }
    }
```

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~TC-PCRO-01"`
Expected: FAIL —— `UploadEnabled` 为 true（门控尚未接线）、`Status` 不含「群聊文件（只读）」

- [ ] **Step 3: 接线**

`RefreshAsync`（`:95-118`）末尾的状态栏一行改为按域提示：

```csharp
            var hint = listing.Truncated
                ? "文件超过 5 万个，仅显示前 5 万个"
                : CurrentDomain == FileDomain.Chat ? "群聊文件（只读）" : "";
            ShowStatus(hint);
```

`UploadPathsAsync`（`:272-280`）在权限判断之前插入：

```csharp
        if (CurrentDomain == FileDomain.Chat)
        {
            ShowStatus("群聊文件只读，不能在此上传");
            return;
        }
```

`Panel_DragEnter`（`:239-243`）改为：

```csharp
    private void Panel_DragEnter(object sender, DragEventArgs e)
    {
        var allowed = e.Data.GetDataPresent(DataFormats.FileDrop)
                      && CanUploadHere(CanManage, CurrentDomain);
        e.Effects = allowed ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }
```

- [ ] **Step 4: 跑测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectChatFileRowsTests"`
Expected: 8 passed

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Controls/ProjectFilePanel.xaml.cs QQCPA.UITests/ProjectChatFileRowsTests.cs
git commit -m "feat(file-panel): 聊天域只读门控——上传/拖拽拒绝 + 状态栏提示

往聊天根上传会产生聊天里看不见的孤儿文件，故聊天域内不提供写入口；
状态栏常驻「群聊文件（只读）」比改面包屑更能解释按钮为何变灰。

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Task 7: `ProjectChatPanel` 生命周期改造

**Files:**
- Modify: `QQCPA/Controls/ProjectChatPanel.xaml.cs:36-44`（字段）、`:61-104`（Loaded/Unloaded/OpenProjectAsync）
- Test: `QQCPA.UITests/ProjectChatPanelLifecycleTests.cs`

**Interfaces:**
- Consumes: 无
- Produces:
  - `public async Task ProjectChatPanel.CloseProjectAsync()`
  - `OpenProjectAsync(int, string)` 变为同项目幂等

- [ ] **Step 1: 写失败测试**

创建 `QQCPA.UITests/ProjectChatPanelLifecycleTests.cs`：

```csharp
using QQCPA.Controls;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19 §5.2：生命周期从 Loaded/Unloaded 搬到显式方法。
/// 切页签不再 Leave 群组（Loaded/Unloaded 只订阅/退订 Manager 事件），窗口关闭才 Close。</summary>
[Collection("QQCPA Backend")]
public class ProjectChatPanelLifecycleTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(60);

    public ProjectChatPanelLifecycleTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-PCLIFE-01 Unloaded 不再退群（切页签不会断群组）")]
    public void Unloaded_DoesNotLeaveProject()
    {
        BackendSession.LoginAsTestUser();
        var leftWhenUnloaded = RunOnSta(async () =>
        {
            var panel = new ProjectChatPanel();
            await panel.OpenProjectAsync(52987, "生命周期探针");
            var joined = panel.CurrentProjectIdForTest;
            panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
            // 退群是异步 fire-and-forget，等一拍再读
            await Task.Delay(300);
            return (joined, panel.CurrentProjectIdForTest);
        });

        Assert.Equal(52987, leftWhenUnloaded.Item1);
        Assert.Equal(52987, leftWhenUnloaded.Item2);   // Unloaded 后仍停留在该项目
    }

    [Fact(DisplayName = "TC-PCLIFE-02 同项目二次 OpenProjectAsync 不清空已加载消息（幂等）")]
    public void OpenProjectAsync_Idempotent()
    {
        BackendSession.LoginAsTestUser();
        var counts = RunOnSta(async () =>
        {
            var panel = new ProjectChatPanel();
            await panel.OpenProjectAsync(52987, "生命周期探针");
            var first = panel.LoadedMessageCountForTest;
            var firstStamp = panel.LoadStampForTest;

            await panel.OpenProjectAsync(52987, "生命周期探针");
            return (first, firstStamp, panel.LoadedMessageCountForTest, panel.LoadStampForTest);
        });

        Assert.Equal(counts.Item1, counts.Item3);
        Assert.Equal(counts.Item2, counts.Item4);   // 未重新加载
    }

    [Fact(DisplayName = "TC-PCLIFE-03 CloseProjectAsync 退出项目上下文")]
    public async Task CloseProjectAsync_LeavesProject()
    {
        BackendSession.LoginAsTestUser();
        var after = RunOnSta(async () =>
        {
            var panel = new ProjectChatPanel();
            await panel.OpenProjectAsync(52987, "生命周期探针");
            await panel.CloseProjectAsync();
            return panel.CurrentProjectIdForTest;
        });

        Assert.Equal(0, after);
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
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(dispatcher));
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
}
```

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectChatPanelLifecycleTests"`
Expected: 编译错误 `CS1061: "ProjectChatPanel"未包含"CloseProjectAsync"` / `CurrentProjectIdForTest`

- [ ] **Step 3: 改造面板**

`QQCPA/Controls/ProjectChatPanel.xaml.cs` 字段区（`:36-44`）新增：

```csharp
    private int _openedProjectId;      // 幂等守卫：同一项目二次打开直接返回
    private long _loadStamp;           // 每次真正重载自增，供直测判定「是否重载过」

    /// <summary>直测用只读视图：当前挂着的项目（CloseProjectAsync 后为 0）。</summary>
    public int CurrentProjectIdForTest => _projectId;
    /// <summary>直测用只读视图：本次加载的消息条数。</summary>
    public int LoadedMessageCountForTest => _messages.Count;
    /// <summary>直测用只读视图：加载序号（幂等命中时不增长）。</summary>
    public long LoadStampForTest => _loadStamp;
```

`Panel_Unloaded`（`:70-75`）删掉最后一行 `LeaveProjectAsync`：

```csharp
    /// <summary>只退订 Manager 事件。**不退群**：切页签（DXTabControl 可能卸载内容）不应断掉群组，
    /// 退群移交 CloseProjectAsync（spec 2026-09-19 §5.2）。</summary>
    private void Panel_Unloaded(object sender, RoutedEventArgs e)
    {
        _uploads.ProgressChanged -= OnUploadProgressChanged;
        _uploads.TaskStateChanged -= OnUploadTaskStateChanged;
    }
```

`OpenProjectAsync`（`:78-104`）替换为（**只在开头插入幂等守卫与加载戳，原有方法体逐行不变**）：

```csharp
    /// <summary>打开某项目群聊（窗口切到「群聊」页签时调用）。同项目重复调用是幂等的（spec §5.2）。</summary>
    public async Task OpenProjectAsync(int projectId, string projectName)
    {
        // 幂等守卫：同一项目已打开且有权 → 直接返回，不清空消息、不重置滚动、不重复标已读（spec §5.2）
        if (_openedProjectId == projectId && _projectId == projectId && _canChat) return;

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
            return;
        }
        SetInputEnabled(true);
        MemberCountText.Text = $"成员 {_chat.MemberCount(projectId)}";
        await _chat.MarkReadAsync(projectId);
        await _chat.JoinProjectAsync(projectId);
        if (!_chat.IsConnected)
            ShowStatus("聊天服务未连接，仅查看历史消息");

        LoadInitial();
        RenderUploadArea();   // 重开面板能接上后台任务
    }
```

新增 `CloseProjectAsync`（放在 `OpenProjectAsync` 之后）：

```csharp
    /// <summary>窗口关闭时调用：退订本面板挂在单例/服务上的全部事件并退出群组（spec §5.2）。</summary>
    public async Task CloseProjectAsync()
    {
        _uploads.ProgressChanged -= OnUploadProgressChanged;
        _uploads.TaskStateChanged -= OnUploadTaskStateChanged;
        _chat.MessageReceived -= OnMessageReceived;
        _chat.ConnectionLost -= OnConnectionLost;
        _chat.Reconnected -= OnReconnected;

        var id = _projectId;
        _projectId = 0;
        _openedProjectId = 0;
        _messages.Clear();
        if (id > 0) await _chat.LeaveProjectAsync(id);
    }
```

> 注意：`CloseProjectAsync` 之后该面板实例不可再 `OpenProjectAsync`（`ChatService` 事件已退订且未提供重订阅入口）。`ProjectWindow` 每个实例只打开一个项目且关闭后即销毁，故这是可接受的——**实现时不要**在 `OpenProjectAsync` 里重新订阅，避免事件被挂两次。

- [ ] **Step 4: 跑测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectChatPanelLifecycleTests"`
Expected: 3 passed

- [ ] **Step 5: 跑群聊面板回归**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectChatPanelRenderTests|FullyQualifiedName~ChatFolderUploadE2ETests|FullyQualifiedName~ChatFolderDownloadTests"`
Expected: 全绿

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Controls/ProjectChatPanel.xaml.cs QQCPA.UITests/ProjectChatPanelLifecycleTests.cs
git commit -m "refactor(chat): 面板生命周期改为显式 Open/Close，Unloaded 不再退群

为什么：面板要挂进 ProjectWindow 的页签。DXTabControl 切页签是否卸载内容
仓库内无证据，若 Panel_Unloaded 里的 LeaveProjectAsync 被页签切换触发，
切走再切回就永久收不到广播、也没有代码会重新 Join。改为窗口关闭时显式 Close。
另加同项目幂等，避免每次切回页签都清空消息、重置滚动、重复标已读。

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Task 8: `ProjectWindow` 右列双页签 + 惰性打开群聊

**Files:**
- Modify: `QQCPA/Views/ProjectManagement/ProjectWindow.xaml:564`（`<local:ProjectFilePanel …/>` → 双页签 `DXTabControl`）、`QQCPA/Views/ProjectManagement/ProjectWindow.xaml:108-113`（列宽注释可留）
- Modify: `QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs:112`（`MountFilePanel` 改名）、`:597-605`、`:1318-1354`（新增「群聊」分支）、`:106-135`（`Window_Loaded` 末尾订阅 `Closed`）
- Test: `QQCPA.UITests/ProjectWindowFilePanelTests.cs`（追加用例）

**Interfaces:**
- Consumes: `ProjectChatPanel.OpenProjectAsync` / `CloseProjectAsync`（Task 7）、`ProjectFilePanel.LoadAsync` / `ShowNotSavedHint`（既有）
- Produces: 窗口内两个命名元素 `ChatPanel`、`FilePanel`，以及群聊未保存提示元素 `ChatNotSavedHint`

- [ ] **Step 1: 写失败测试**

在 `QQCPA.UITests/ProjectWindowFilePanelTests.cs` 追加：

```csharp
    [Fact(DisplayName = "TC-PFWIN-02 右列为双页签：群聊 + 文件管理，且默认停在文件管理")]
    public void Window_RightColumn_HasTwoTabs()
    {
        BackendSession.LoginAsTestUser();
        ProjBaseInfo project;
        using (var db = new SageLightDbContext())
            project = db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == ProjectId);

        var state = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            var window = new ProjectWindow(project);
            var tabs = (DevExpress.Xpf.Core.DXTabControl)window.FindName("RightTabControl");
            var headers = tabs.Items.OfType<DevExpress.Xpf.Core.DXTabItem>()
                .Select(t => t.Header?.ToString()).ToArray();
            return new
            {
                Headers = headers,
                Selected = (tabs.SelectedItem as DevExpress.Xpf.Core.DXTabItem)?.Header?.ToString(),
                ChatPanel = window.FindName("ChatPanel") is ProjectChatPanel,
                FilePanel = window.FindName("FilePanel") is ProjectFilePanel,
            };
        });

        Assert.Equal(new[] { "群聊", "文件管理" }, state.Headers);
        Assert.Equal("文件管理", state.Selected);
        Assert.True(state.ChatPanel, "窗口未挂载 ProjectChatPanel");
        Assert.True(state.FilePanel, "窗口未挂载 ProjectFilePanel");
    }

    [Fact(DisplayName = "TC-PFWIN-03 新建未保存项目：群聊页签显示提示且面板折叠")]
    public void Window_NewProject_ShowsChatNotSavedHint()
    {
        var state = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            var window = new ProjectWindow();          // 无参构造 = 新建
            return new
            {
                Hint = ((FrameworkElement)window.FindName("ChatNotSavedHint")).Visibility,
                Panel = ((FrameworkElement)window.FindName("ChatPanel")).Visibility,
            };
        });

        Assert.Equal(Visibility.Visible, state.Hint);
        Assert.Equal(Visibility.Collapsed, state.Panel);
    }
```

（若该文件尚未 `using System.Windows;`，补齐；`ProjectId` 常量沿用该文件既有定义。）

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectWindowFilePanelTests"`
Expected: FAIL —— `FindName("RightTabControl")` 返回 null（`NullReferenceException` 或断言失败）

- [ ] **Step 3: 改 XAML**

`QQCPA/Views/ProjectManagement/ProjectWindow.xaml:564`，把

```xml
            <local:ProjectFilePanel Grid.Column="2" x:Name="FilePanel"/>
```

替换为：

```xml
            <dx:DXTabControl Grid.Column="2" x:Name="RightTabControl"
                             SelectionChanged="RightTabControl_SelectionChanged">
                <dx:DXTabItem Header="群聊">
                    <Grid>
                        <Grid.RowDefinitions>
                            <RowDefinition Height="Auto"/>
                            <RowDefinition Height="*"/>
                        </Grid.RowDefinitions>
                        <TextBlock Grid.Row="0" x:Name="ChatNotSavedHint" Margin="8"
                                   Text="保存项目后可用" Foreground="#FF808080"
                                   Visibility="Collapsed"/>
                        <local:ProjectChatPanel Grid.Row="1" x:Name="ChatPanel"/>
                    </Grid>
                </dx:DXTabItem>
                <dx:DXTabItem Header="文件管理" x:Name="FileTabItem">
                    <local:ProjectFilePanel x:Name="FilePanel"/>
                </dx:DXTabItem>
            </dx:DXTabControl>
```

两处设计要点：
- 「群聊」页签内 `ChatNotSavedHint` 与 `ChatPanel` 上下两行、`Visibility` **互斥**——未保存项目无法定位群组，折叠面板并显示提示（spec §5.3）。提示不放进 `ProjectChatPanel` 内部，避免改动那个结构复杂的面板。
- 「文件管理」页签命名为 `FileTabItem`，供 Step 4 把默认选中项指过去。

- [ ] **Step 4: 改 code-behind**

**关键**：右列的默认选中项与群聊可见性是**纯视图状态、不碰数据库**，必须放在**构造器**而不是 `Window_Loaded`——直测只构造不 `Show()`，`Loaded` 不会触发（既有 `ProjectWindowFilePanelTests` 的注释明确如此），放 `Window_Loaded` 里会导致 T10 的两个用例永远失败。

两个构造器（`:91-103`）改为：

```csharp
    public ProjectWindow()
    {
        _isNew = true;
        _project = new ProjBaseInfo();
        InitializeComponent();
        InitRightColumn();
    }

    public ProjectWindow(ProjBaseInfo project)
    {
        _isNew = false;
        _project = project;
        InitializeComponent();
        InitRightColumn();
    }

    /// <summary>右列的纯视图默认态（不碰数据库，故放构造器而非 Window_Loaded，spec §11.1 T10）。
    /// 默认停在「文件管理」：打开窗口不碰聊天（spec §5.1）；未保存项目折叠群聊并提示（spec §5.3）。</summary>
    private void InitRightColumn()
    {
        RightTabControl.SelectedItem = FileTabItem;

        var canOpenChat = !_isNew && _project.ProjectId > 0;
        ChatPanel.Visibility = canOpenChat ? Visibility.Visible : Visibility.Collapsed;
        ChatNotSavedHint.Visibility = canOpenChat ? Visibility.Collapsed : Visibility.Visible;
    }
```

`MountFilePanel`（`:597-605`）改名为 `MountRightColumn`，**只保留文件面板部分**：

```csharp
    /// <summary>挂载/刷新文件面板上下文：权限回调 + 项目加载或未保存提示。
    /// 群聊保持**未加载**（惰性，spec §5.1）——它的可见性由 InitRightColumn 定。</summary>
    private void MountRightColumn()
    {
        FilePanel.CanManageResolver = () => CanManageProjectFiles;
        if (!_isNew && _project.ProjectId > 0)
            _ = FilePanel.LoadAsync(_project.ProjectId);
        else
            FilePanel.ShowNotSavedHint();
    }
```

`Window_Loaded`（`:106-135`）里：`MountFilePanel();` 改为 `MountRightColumn();`，并在方法**末尾**加：

```csharp
        Closed += Window_Closed;   // 窗口关闭时才退群（spec §5.2）
```

新增两个 handler（放在 `ProjectTabControl_SelectionChanged` 所在 region 内）：

```csharp
    private void RightTabControl_SelectionChanged(object sender, DevExpress.Xpf.Core.TabControlSelectionChangedEventArgs e)
    {
        // 解析期首选同样不是用户行为（与 ProjectTabControl 同一坑），直接忽略
        if (!IsInitialized) return;
        if (RightTabControl.SelectedItem is not DXTabItem tab) return;
        if (tab.Header?.ToString() != "群聊") return;
        if (_isNew || _project.ProjectId <= 0) return;

        _ = OpenChatAsync();
    }

    /// <summary>惰性打开群聊：首次切到「群聊」页签才 Join + 拉消息 + 标已读（spec §5.1）。
    /// 面板内已有同项目幂等守卫，重复切换不会重复加载。</summary>
    private async Task OpenChatAsync()
    {
        try
        {
            await ChatPanel.OpenProjectAsync(_project.ProjectId, _project.Name);
        }
        catch (Exception ex)
        {
            MessageBox.Show("打开群聊失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Window_Closed(object? sender, EventArgs e) => _ = ChatPanel.CloseProjectAsync();
```

- [ ] **Step 5: 跑测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectWindowFilePanelTests"`
Expected: 该文件全部用例 passed（含既有 TC-PFWIN-01，它断言 `FindName("FilePanel") is ProjectFilePanel` —— 新布局仍满足）

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Views/ProjectManagement/ProjectWindow.xaml QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs QQCPA.UITests/ProjectWindowFilePanelTests.cs
git commit -m "feat(project-window): 右列改双页签「群聊 / 文件管理」，群聊惰性打开

打开窗口默认停在文件管理、不连 SignalR、不标已读；切到群聊页签才
OpenProjectAsync（面板内幂等）；窗口 Closed 时 CloseProjectAsync 退群。
未保存项目折叠群聊面板并提示。

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Task 9: `ProjectListPage` 移除群聊右列

**Files:**
- Modify: `QQCPA/Views/ProjectManagement/ProjectListPage.xaml:29-35`（列定义）、`:417-419`（Slider + Panel）
- Modify: `QQCPA/Views/ProjectManagement/ProjectListPage.xaml.cs:42-48`（构造订阅）、`:719-737`（handler）
- Test: `QQCPA.UITests/ProjectManagementNavTests.cs`（若无相关断言则只需回归）

**Interfaces:**
- Consumes: 无
- Produces: 列表页不再有 `ChatPanel` 元素

- [ ] **Step 1: 写失败测试**

在 `QQCPA.UITests/ProjectWindowFilePanelTests.cs` 末尾追加（该文件已是 WPF 直测的归宿）：

```csharp
    [Fact(DisplayName = "TC-PFWIN-04 项目列表页不再挂群聊面板，表格占据原右列宽度")]
    public void ProjectListPage_NoChatPanel()
    {
        var state = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            var page = new QQCPA.Views.ProjectManagement.ProjectListPage();
            return new
            {
                ChatPanel = page.FindName("ChatPanel"),
                RootColumns = ((System.Windows.Controls.Grid)page.FindName("RootGrid"))
                    .ColumnDefinitions.Count,
            };
        });

        Assert.Null(state.ChatPanel);
        Assert.Equal(3, state.RootColumns);   // 原 5 列 → 3 列
    }
```

> 实现提示：`ProjectListPage.xaml:28` 的顶层 `<Grid>` 目前无 `x:Name`。Step 3 里给它加 `x:Name="RootGrid"`——这是本用例唯一的 XAML 前提。

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~TC-PFWIN-04"`
Expected: FAIL —— `FindName("RootGrid")` 为 null

- [ ] **Step 3: 改 XAML**

`ProjectListPage.xaml:28` 的 `<Grid>` 改为 `<Grid x:Name="RootGrid">`。

列定义（`:29-35`）删到 3 列：

```xml
        <Grid.ColumnDefinitions>
            <ColumnDefinition Width="Auto"/>
            <ColumnDefinition Width="Auto"/>
            <ColumnDefinition Width="*"/>
        </Grid.ColumnDefinitions>
```

删除 `:417-419`：

```xml
        <!-- 右侧项目群聊面板 -->
        <GridSplitter Grid.Column="3" Width="4" VerticalAlignment="Stretch" Background="#FFD0D0D0"/>
        <controls:ProjectChatPanel x:Name="ChatPanel" Grid.Column="4" Visibility="Collapsed"/>
```

（连同上面那行注释一起删。）

- [ ] **Step 4: 改 code-behind**

删掉 `ProjectListPage.xaml.cs:45` 的 `ProjectGrid.CurrentItemChanged += ProjectGridView_CurrentItemChanged;`，并删除 `ProjectGridView_CurrentItemChanged` 方法整体（`:719-737`）。删除后若 `using` 里出现未使用的项（如 `DevExpress.Xpf.Grid` 仅为此 handler 引入）保持不动，避免无关改动。

- [ ] **Step 5: 跑测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~TC-PFWIN-04"`
Expected: PASS

- [ ] **Step 6: 跑列表页回归**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectManagementNavTests|FullyQualifiedName~ProjectCrudTests"`
Expected: 全绿

- [ ] **Step 7: 提交**

```bash
git add QQCPA/Views/ProjectManagement/ProjectListPage.xaml QQCPA/Views/ProjectManagement/ProjectListPage.xaml.cs QQCPA.UITests/ProjectWindowFilePanelTests.cs
git commit -m "feat(project-list): 移除列表页群聊右列，表格全宽

单一入口：群聊只在项目编辑窗口。避免两个面板同时监听同一 SignalR 群组、
重复处理消息与 LeaveProject 时序问题（spec §2/§5.4）。
列表页因此不再有未读感知入口——已明确接受（spec §12）。

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Task 10: FlaUI 渲染用例与不可自动化项标注

**Files:**
- Test: `QQCPA.UITests/ProjectWindowFilePanelTests.cs`（新增 Skip 用例）

**Interfaces:**
- Consumes: Task 8 的两个页签、Task 6 的只读门控
- Produces: 如实标注的盲区清单

- [ ] **Step 1: 补 Skip 用例与可自动化渲染断言**

在 `QQCPA.UITests/ProjectWindowFilePanelTests.cs` 追加：

```csharp
    [Fact(DisplayName = "TC-PFWIN-05 群聊页签内面板与提示互斥存在（渲染层）")]
    public void Window_ChatTab_HasPanelAndHint()
    {
        BackendSession.LoginAsTestUser();
        ProjBaseInfo project;
        using (var db = new SageLightDbContext())
            project = db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == ProjectId);

        var state = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            var window = new ProjectWindow(project);
            return new
            {
                Panel = window.FindName("ChatPanel") is ProjectChatPanel,
                Hint = window.FindName("ChatNotSavedHint") is System.Windows.Controls.TextBlock,
                PanelVis = ((FrameworkElement)window.FindName("ChatPanel")).Visibility,
            };
        });

        Assert.True(state.Panel);
        Assert.True(state.Hint);
        Assert.Equal(Visibility.Visible, state.PanelVis);   // 已保存项目：面板可见
    }

    [Fact(Skip = "本机为 RDP 会话，无法注入合成输入（SendInput 被拒/SetCursorPos 返回 False），" +
                 "且折叠的 WPF 容器在 UIA 树中是无子元素的空壳，无法点击页签或双击下钻；需交互式桌面会话执行。",
          DisplayName = "TC-PFWIN-UI1 切到「群聊」页签 → 面板 Join 并显示最近消息 → 标已读")]
    public void UI1_SwitchToChatTab_LazyLoads() { }

    [Fact(Skip = "双击下钻需要合成鼠标输入（RDP 会话下 SendInput 被拒）；需交互式桌面会话执行。",
          DisplayName = "TC-PFWIN-UI2 双击聊天文件夹 → 下钻 → 面包屑出现该层 → 文件可下载")]
    public void UI2_DrillIntoChatFolder() { }

    [Fact(Skip = "拖拽与原生文件对话框无法在 RDP 会话下驱动；需交互式桌面会话执行。",
          DisplayName = "TC-PFWIN-UI3 聊天域内拖拽被拒绝且状态栏提示「群聊文件只读」")]
    public void UI3_DragRejectedInChatDomain() { }
```

若该文件未 `using QQCPA.Controls;`，补齐。

- [ ] **Step 2: 跑该文件**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectWindowFilePanelTests"`
Expected: 实施的用例全 passed；3 个 `UI*` 用例显示为 Skipped（**不是** passed）

- [ ] **Step 3: 跑全量（构建前先停 FileServer）**

Run:
```bash
# 先确认 FileServer 已停止（全解决方案构建会被它锁住 exe）
dotnet test QQCPA.sln
```
Expected: 无 FAIL。若出现 `ProjectFileManageE2ETests` / `ChatFolderUploadE2ETests` 失败，先按 Global Constraints 第 2 条确认没有 `QQCPA.exe` 在跑、第 5 条确认 FileServer 已启动，再复跑。

- [ ] **Step 4: 提交**

```bash
git add QQCPA.UITests/ProjectWindowFilePanelTests.cs
git commit -m "test(project-window): 群聊页签渲染断言 + 不可自动化项如实标 Skip

本机 RDP 会话无法注入合成输入、折叠 WPF 容器在 UIA 树是空壳，
页签切换/双击下钻/拖拽写成 Skip + 原因，不假装跑通。

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## 完成标准

- [ ] `ProjectListPage` 不再有群聊面板；`ProjectWindow` 右列是「群聊 / 文件管理」双页签，默认停在文件管理。
- [ ] 打开编辑窗口不连 SignalR、不标已读；切到「群聊」页签才 Join + 标已读；切走不退群；关窗退群。
- [ ] 文件面板根层同时列出管理文件、历史文件、聊天文件/文件夹；聊天行来源列显示 `群聊·<发送人>`（发送人不唯一时 `群聊`）。
- [ ] 聊天文件夹可下钻、可逐个下载、可整包下载；聊天行不可删除、聊天域内不可上传/拖拽。
- [ ] 同名跨域（管理 `Photos` / 聊天 `Photos`）各自下钻互不串。
- [ ] FileServer 停机时聊天行仍在显示。
- [ ] `dotnet test QQCPA.sln` 无 FAIL；不可自动化的 UI 用例以 `Skip` + 原因呈现。
