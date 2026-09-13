# 项目群聊 · 文件夹上传重构（单条消息 + 进度条 + 跨重启断点续传）Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 上传文件夹时群聊只产生**一条** `MessageType=2` 文件夹消息，上传过程中在面板内显示进度条，并在断网 / FileServer 停机 / 应用被杀后自动续传未完成的文件。

**Architecture:** 新增单例 `ChatUploadManager` 作为「文件夹怎么续传」的唯一认知：它持有全局串行 worker、退避唤醒信号、任务生命周期落盘（`Proj_UploadTask`）与进度计算；「哪些文件已完成」不落盘，而是每轮由**服务端文件存在性派生**（新增 `POST /api/chat/upload/exists` 批量端点）。`ProjectChatPanel` 退化为视图 + 发起方：选目录交给 Manager，订阅事件画进度区；新增 `MessageType=2` 文件夹气泡（可展开清单、逐个下载）。

**Tech Stack:** WPF (net9.0-windows, DevExpress 26.1), EF Core 9 + SQL Server, ASP.NET Core Minimal API + SignalR (net9.0), xUnit（`QQCPA.UITests` 后端直测）。

**Spec:** `docs/superpowers/specs/2026-09-13-chat-folder-upload-design.md`

## Global Constraints

- 数据库：`Server=localhost;Database=sagelightdb;User Id=sa;Password=1qaz!QAZ;TrustServerCertificate=True`。执行 SQL 用 `sqlcmd -S localhost -U sa -P "1qaz!QAZ" -d sagelightdb`。
- 分支：`feat/chat-folder-upload-resume`（当前分支，所有 commit 在此）。
- 目标项目 `ProjectId = 52987`；测试账号 `liujw / 961217`（`BackendSession.LoginAsTestUser()`）。
- 分块大小固定 4MB（`ChatFileService.ChunkSize = 4194304`）。
- 聊天文件根：`C:\QQCPA_ChatFiles\{projectId}\{relativePath}`；临时分片：`C:\QQCPA_ChatFiles\_temp\{uploadId}.part`。
- `MessageType` 语义：`0=文本, 1=文件（历史数据，保持兼容）, 2=文件夹`。
- 相对路径一律经 `SanitizeRelativePath` 规范化（统一 `/`、去空段与 `.`、拒绝 `..`）；客户端与服务端必须使用同一规范化，否则 `uploadId` 分叉。
- 服务端 HTTP 监听 `http://0.0.0.0:5000`（`UseUrls` 硬编码在 `Program.cs`）。
- 代码风格跟随现有代码：中文 `/// <summary>` 注释，`QQCPA` 项目 `Nullable=disable`，`QQCPA.UITests` 为 `Nullable=enable`。
- **`dotnet test` 运行前必须没有 `QQCPA.exe` 在跑**：`AppFixture` 启动的应用进程同样以 liujw 登录并持有 `ChatUploadManager`，会与测试进程抢同一个 `Proj_UploadTask` 行（两个进程同时给同一个 `.part` 追加分片会触发 `AppendChunkAsync` 的偏移冲突）。新增测试集合 `QQCPA Backend` 用 `DisableParallelization = true` 与 `QQCPA App` 集合互斥。
- 本机（RDP 会话）**无法注入合成输入**（`SendInput` 被拒、`SetCursorPos` 返回 False），且折叠的 WPF 容器在 UIA 树中是无子元素的空壳。凡是需要点击「上传文件夹」按钮 / 驱动原生文件夹对话框 / 展开清单的 UI 用例，写成 `[Fact(Skip = "…原因…")]`，**不假装跑通**。

### 与设计文档的修正（Δ）

以下 7 点是对 spec 的实现期修正，Task 1 会把它们追加进 spec 的 `## 15. 实现期修正（Δ）` 一节：

1. **任务表访问不 marshal 到 UI 线程**：spec §4.3 的意图是避免长生命周期 `DbContext` 跨线程。任务表每次操作**新建** `SageLightDbContext`（独立连接、无共享状态）并用 `_dbGate` 串行化，等价安全且无需 Dispatcher；消息落库仍经 `ChatService` 的共享上下文，因此仍 marshal 回 UI 线程（无 `Application.Current` 时内联执行，供后端直测使用）。
2. **去掉 spec §8.3.3 的 10 秒定时进度补落盘**：每完成一个文件已经写库，该定时器不提供额外信息。兜底改由 worker 等待信号的 30 秒超时承担（顺带做离线重试）。
3. **新增全局 `_networkDown` 停靠**：spec §8.1 只说「1 → 0 后等恢复信号」。若不加停靠，worker 取回任务后会立刻再次失败，形成紧循环打服务端。改为：网络类异常 → `_networkDown = true` → worker 停靠，由 `OnNetworkRecoveredAsync()` 或 30 秒超时解除。
4. **`ChatUploadManager` 可注入依赖**：`public ChatUploadManager(ChatFileService? fileService = null, ChatService? chatService = null)`，`Instance` 为单例。测试需要把 `ChatFileService` 指向一个死端口来构造「服务端不可用」场景。
5. **新增 `QQCPA/Helpers/SizeText.cs`**：进度文本（`5.7/23.1 MB`）与气泡文件大小（`5.7 MB`）原本会在两处各写一份格式化逻辑。
6. **新增测试集合 `QQCPA Backend`**（`DisableParallelization = true`）：见上面 Global Constraints 的进程互斥说明。
7. **`ChatUploadManager` 实现 `IDisposable`**（spec §7.2 未列）：应用里的单例随进程存活、无需释放，但直测必须在用例结束停止 worker——否则每个用例留下的 worker 会继续轮询 `Proj_UploadTask`，抢走后续用例创建的任务，制造随机失败。

## File Structure

| 文件 | 动作 | 职责 |
|---|---|---|
| `database/project-chat-upload-task.sql` | 新建 | `Proj_UploadTask` 建表 + `Proj_ChatMessage.FileCount` 加列（幂等） |
| `database/project-chat-create.sql` | 修改 | 全新建库时 `Proj_ChatMessage` 直接带 `FileCount` |
| `QQCPA/Helpers/SizeText.cs` | 新建 | 字节数 → 人类可读文本（进度区与气泡共用） |
| `QQCPA/Models/ProjUploadTask.cs` | 新建 | 上传任务持久化实体 |
| `QQCPA/Models/ProjChatMessage.cs` | 修改 | 加 `FileCount` |
| `QQCPA/Data/SageLightDbContext.cs` | 修改 | `ProjUploadTasks` DbSet + 映射 |
| `QQCPA.FileServer/ChatUploadService.cs` | 修改 | `GetExisting` / `ListFiles` + 3 个结果 record |
| `QQCPA.FileServer/Program.cs` | 修改 | `POST /api/chat/upload/exists`、`GET /api/chat/upload/folder` |
| `QQCPA/Services/ChatFileService.cs` | 修改 | 新增 `GetExistingAsync` / `ListFolderFilesAsync`；**删除** `UploadFolderAsync` |
| `QQCPA/Services/ChatService.cs` | 修改 | 新增 `AddFolderMessageAsync` / `FolderMessageExists` |
| `QQCPA/Services/UploadTaskSnapshot.cs` | 新建 | 状态枚举 + 只读快照（含进度文本） |
| `QQCPA/Services/ChatUploadManager.cs` | 新建 | 队列、串行 worker、一轮续传算法、控制面、落盘 |
| `QQCPA/Controls/ChatMessageVm.cs` | 修改 | `INotifyPropertyChanged`、`FileCount`、清单与展开态 |
| `QQCPA/Controls/ChatFileItemVm.cs` | 新建 | 清单行视图模型 |
| `QQCPA/Controls/ProjectChatPanel.xaml(.cs)` | 修改 | 进度区、文件夹气泡、上传改走 Manager |
| `QQCPA/MainWindow.xaml.cs` | 修改 | `MainWindow_Loaded` 里 `ScanAndResumeAsync()` |
| `QQCPA.UITests/ProjUploadTaskMappingTests.cs` | 新建 | Task 2 映射直测 |
| `QQCPA.UITests/ChatUploadEndpointTests.cs` | 新建 | Task 3 两个端点直测 |
| `QQCPA.UITests/ChatFileServiceTests.cs` | 新建 | Task 4 客户端两个方法直测 |
| `QQCPA.UITests/ChatFolderMessageTests.cs` | 新建 | Task 5 文件夹消息直测 |
| `QQCPA.UITests/BackendCollection.cs` | 新建 | `[CollectionDefinition("QQCPA Backend", DisableParallelization = true)]` |
| `QQCPA.UITests/ChatUploadManagerTests.cs` | 新建 | Task 6/7 管理器直测（F01–F06） |
| `QQCPA.UITests/ProjectChatUploadTests.cs` | **删除** | 测的是被删除的「逐文件发消息」行为 |
| `QQCPA.UITests/ChatFolderUploadE2ETests.cs` | 新建 | Task 10 端到端（T1/T4）+ UI 层 Skip 用例 |

---

## Task 1: 数据库（建表 + 加列 + 前置清理 + Δ 回写 spec）

**Files:**
- Create: `database/project-chat-upload-task.sql`
- Modify: `database/project-chat-create.sql:20-39`
- Modify: `docs/superpowers/specs/2026-09-13-chat-folder-upload-design.md`（追加 §15）

**Interfaces:**
- Produces: SQL Server 表 `Proj_UploadTask`（列与 EF 模型 `ProjUploadTask` 对齐）；`Proj_ChatMessage.FileCount INT NULL`。

- [ ] **Step 1: 写 DDL 脚本**

`database/project-chat-upload-task.sql`（写法沿用 `project-chat-create.sql`：`IF OBJECT_ID/COL_LENGTH` 幂等、无物理外键、列注释）：

```sql
-- 项目群聊「文件夹上传任务」数据库结构（2026-09-13）
-- 对应 EF 模型 ProjUploadTask；并给 Proj_ChatMessage 加 FileCount（MessageType=2 文件夹消息用）。
-- 表/列不存在才创建或添加（幂等），列与模型 [Table]/[Column] 一致。
-- 物理外键有意省略：与 DB-first 惯例一致，本特性仅 INSERT/UPDATE/SELECT/DELETE、无级联依赖。

IF OBJECT_ID(N'dbo.Proj_UploadTask', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Proj_UploadTask (
        UploadTaskID INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ProjectID    INT NOT NULL,              -- 即群组 GroupID
        SenderID     INT NOT NULL,              -- 发起人：只有本人能续传/暂停/取消
        FolderName   NVARCHAR(200) NOT NULL,    -- 相对路径前缀，如 AnimeProductionStudio
        SourcePath   NVARCHAR(500) NOT NULL,    -- 本地绝对路径（续传靠它重新枚举）
        Status       INT NOT NULL,              -- 0待传 1上传中 2暂停 3完成 4失败 5取消
        TotalFiles   INT NULL,
        TotalBytes   BIGINT NULL,
        DoneFiles    INT NULL,                  -- 由服务端文件存在性派生，不累加
        DoneBytes    BIGINT NULL,
        FailCount    INT NULL,                  -- 连续零进展轮数
        LastError    NVARCHAR(1000) NULL,
        CreateTime   DATETIME NOT NULL,
        UpdateTime   DATETIME NULL
    );
    CREATE NONCLUSTERED INDEX IX_Proj_UploadTask_Pending ON dbo.Proj_UploadTask (SenderID, Status);
END
GO

IF COL_LENGTH(N'dbo.Proj_ChatMessage', N'FileCount') IS NULL
    ALTER TABLE dbo.Proj_ChatMessage ADD FileCount INT NULL;   -- MessageType=2 文件夹消息的文件数
GO
```

- [ ] **Step 2: 执行脚本并核对结构**

```bash
sqlcmd -S localhost -U sa -P "1qaz!QAZ" -d sagelightdb -i database/project-chat-upload-task.sql
sqlcmd -S localhost -U sa -P "1qaz!QAZ" -d sagelightdb -W -Q "SELECT name FROM sys.tables WHERE name='Proj_UploadTask'"
sqlcmd -S localhost -U sa -P "1qaz!QAZ" -d sagelightdb -W -Q "SELECT COLUMN_NAME, DATA_TYPE, IS_NULLABLE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME='Proj_UploadTask' ORDER BY ORDINAL_POSITION"
sqlcmd -S localhost -U sa -P "1qaz!QAZ" -d sagelightdb -W -Q "SELECT COLUMN_NAME, DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME='Proj_ChatMessage' AND COLUMN_NAME='FileCount'"
```

Expected: 表存在；15 列齐全（`UploadTaskID` 到 `UpdateTime`）；`FileCount int YES`。

- [ ] **Step 3: 全新建库路径同步加列**

`database/project-chat-create.sql` 的 `CREATE TABLE dbo.Proj_ChatMessage` 里，把

```sql
        FileSize       BIGINT NULL,        -- 文件大小（字节）
```

改成

```sql
        FileSize       BIGINT NULL,        -- 文件大小（字节）
        FileCount      INT NULL,           -- MessageType=2 文件夹消息：文件数量
```

把该脚本的注释 `-- 0=文本, 1=文件` 改成 `-- 0=文本, 1=文件, 2=文件夹`。

- [ ] **Step 4: 前置清理（把上一轮实测的 694 条逐文件消息与落盘清掉）**

spec §11 的一次性清理。先确认将删除的行数，再删：

```bash
sqlcmd -S localhost -U sa -P "1qaz!QAZ" -d sagelightdb -W -Q "SELECT COUNT(*) AS legacy FROM Proj_ChatMessage WHERE GroupID=52987 AND FilePath LIKE 'AnimeProductionStudio%'"
```

Expected: 694（或含文件夹消息时为 695）。随后：

```bash
sqlcmd -S localhost -U sa -P "1qaz!QAZ" -d sagelightdb -Q "DELETE FROM Proj_MessageReadStatus WHERE GroupID=52987; DELETE FROM Proj_ChatMessage WHERE GroupID=52987 AND FilePath LIKE 'AnimeProductionStudio%';"
rm -rf "/c/QQCPA_ChatFiles/52987/AnimeProductionStudio"
rm -f "/c/QQCPA_ChatFiles/_temp/"*.part
sqlcmd -S localhost -U sa -P "1qaz!QAZ" -d sagelightdb -W -Q "SELECT COUNT(*) AS remain FROM Proj_ChatMessage WHERE GroupID=52987 AND FilePath LIKE 'AnimeProductionStudio%'"
```

Expected: `remain` 为 0。

- [ ] **Step 5: 把 Δ 修正追加进 spec**

在 `docs/superpowers/specs/2026-09-13-chat-folder-upload-design.md` 末尾追加一节，标题为 `## 15. 实现期修正（Δ）`，内容为上面 Global Constraints 里「与设计文档的修正（Δ）」的 7 条原文（逐条复制，不要改写），并注明「以本计划为准」。

- [ ] **Step 6: 提交**

```bash
git add database/project-chat-upload-task.sql database/project-chat-create.sql docs/superpowers/specs/2026-09-13-chat-folder-upload-design.md
git commit -m "feat(chat): Proj_UploadTask 建表 + Proj_ChatMessage.FileCount 加列，并清理上一轮逐文件消息

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Task 2: EF 模型与映射（ProjUploadTask、ProjChatMessage.FileCount、SizeText）

**Files:**
- Create: `QQCPA/Helpers/SizeText.cs`
- Create: `QQCPA/Models/ProjUploadTask.cs`
- Modify: `QQCPA/Models/ProjChatMessage.cs:43`（`FileSize` 之后加 `FileCount`）
- Modify: `QQCPA/Data/SageLightDbContext.cs:77`（加 DbSet）、`:684` 之后（加映射块）
- Create: `QQCPA.UITests/BackendCollection.cs`
- Test: `QQCPA.UITests/ProjUploadTaskMappingTests.cs`

**Interfaces:**
- Consumes: 无（Task 1 的表结构）。
- Produces:
  - `QQCPA.Models.ProjUploadTask`：`UploadTaskId/ProjectId/SenderId/FolderName/SourcePath/Status/TotalFiles/TotalBytes/DoneFiles/DoneBytes/FailCount/LastError/CreateTime/UpdateTime`。
  - `SageLightDbContext.ProjUploadTasks`（`DbSet<ProjUploadTask>`）。
  - `ProjChatMessage.FileCount`（`int?`）。
  - `QQCPA.Helpers.SizeText.Format(long? bytes) → string`。

- [ ] **Step 1: 建测试集合定义**

新建 `QQCPA.UITests/BackendCollection.cs`（后续所有后端直测用例都挂这个集合）：

```csharp
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 后端直测集合：不需要启动 QQCPA.exe，因此与 "QQCPA App" 集合用的不是同一个 fixture。
/// DisableParallelization = true 是关键：AppFixture 启动的应用进程同样以 liujw 登录并持有
/// ChatUploadManager，两个进程若同时处理同一个 Proj_UploadTask 行，会并发向同一个 .part
/// 追加分片并触发偏移冲突，导致上传用例随机失败。
/// </summary>
[CollectionDefinition("QQCPA Backend", DisableParallelization = true)]
public sealed class BackendCollection { }
```

- [ ] **Step 2: 写失败的测试**

新建 `QQCPA.UITests/ProjUploadTaskMappingTests.cs`：

```csharp
using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// Proj_UploadTask 与 Proj_ChatMessage.FileCount 的 EF 映射直测：
/// 真库写入 → 读回，确认 [Table]/[Column] 与 database/*.sql 的列名一致（拼错列名只有真库才报错）。
/// </summary>
[Collection("QQCPA Backend")]
public class ProjUploadTaskMappingTests
{
    private const int ProjectId = 52987;
    private readonly ITestOutputHelper _out;

    public ProjUploadTaskMappingTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-CHATTASK-01 ProjUploadTask 往返读写与默认值")]
    public void ProjUploadTask_RoundTrip()
    {
        var user = BackendSession.LoginAsTestUser();
        var probe = new ProjUploadTask
        {
            ProjectId = ProjectId,
            SenderId = user.UserId,
            FolderName = "MapProbe",
            SourcePath = @"C:\Work\AnimeProductionStudio",
            Status = 0,
            FailCount = 0,
            CreateTime = DateTime.Now,
            UpdateTime = DateTime.Now
        };

        using (var db = new SageLightDbContext())
        {
            db.ProjUploadTasks.Add(probe);
            db.SaveChanges();
        }
        _out.WriteLine($"插入 UploadTaskID={probe.UploadTaskId}");

        try
        {
            using var db = new SageLightDbContext();
            var back = db.ProjUploadTasks.AsNoTracking().First(t => t.UploadTaskId == probe.UploadTaskId);
            Assert.Equal(ProjectId, back.ProjectId);
            Assert.Equal(user.UserId, back.SenderId);
            Assert.Equal("MapProbe", back.FolderName);
            Assert.Equal(@"C:\Work\AnimeProductionStudio", back.SourcePath);
            Assert.Equal(0, back.Status);
            Assert.Null(back.TotalFiles);
            Assert.Null(back.DoneBytes);
            Assert.Null(back.LastError);
        }
        finally
        {
            using var db = new SageLightDbContext();
            db.ProjUploadTasks.Where(t => t.UploadTaskId == probe.UploadTaskId).ExecuteDelete();
        }
    }

    [Fact(DisplayName = "TC-CHATTASK-02 Proj_ChatMessage.FileCount 往返读写")]
    public void ChatMessage_FileCount_RoundTrip()
    {
        var user = BackendSession.LoginAsTestUser();
        var probe = new ProjChatMessage
        {
            GroupId = ProjectId,
            SenderId = user.UserId,
            SenderName = user.Name,
            MessageType = 2,
            FileName = "MapProbe",
            FilePath = "MapProbe",
            FileSize = 123,
            FileCount = 7,
            DateTime = DateTime.Now,
            IsRead = false,
            IsDelivered = true
        };

        using (var db = new SageLightDbContext())
        {
            db.ProjChatMessages.Add(probe);
            db.SaveChanges();
        }

        try
        {
            using var db = new SageLightDbContext();
            var back = db.ProjChatMessages.AsNoTracking().First(m => m.MessageId == probe.MessageId);
            Assert.Equal(2, back.MessageType);
            Assert.Equal(7, back.FileCount);
        }
        finally
        {
            using var db = new SageLightDbContext();
            db.ProjChatMessages.Where(m => m.MessageId == probe.MessageId).ExecuteDelete();
        }
    }
}
```

- [ ] **Step 3: 运行测试确认失败**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjUploadTaskMappingTests"
```

Expected: 编译失败 `CS0246: 未能找到类型或命名空间名“ProjUploadTask”`。

- [ ] **Step 4: 加 SizeText 帮助类**

`QQCPA/Helpers/SizeText.cs`：

```csharp
namespace QQCPA.Helpers;

/// <summary>字节数 → 人类可读文本。进度区（5.7/23.1 MB）与气泡文件大小（5.7 MB）共用。</summary>
public static class SizeText
{
    public static string Format(long? bytes)
    {
        if (bytes is not long b) return "";
        if (b < 1024) return $"{b} B";
        if (b < 1024 * 1024) return $"{b / 1024.0:F1} KB";
        if (b < 1024L * 1024 * 1024) return $"{b / (1024.0 * 1024):F1} MB";
        return $"{b / (1024.0 * 1024 * 1024):F1} GB";
    }
}
```

- [ ] **Step 5: 加模型**

`QQCPA/Models/ProjUploadTask.cs`：

```csharp
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Models;

/// <summary>
/// 文件夹上传任务（跨应用重启的断点续传）。
/// 「哪些文件已完成」不存本表，而是每轮由服务端文件存在性派生（见 ChatUploadManager）——
/// 单一真相源、无状态漂移、天然幂等。
/// </summary>
[Table("Proj_UploadTask")]
public partial class ProjUploadTask
{
    [Key]
    [Column("UploadTaskID")]
    public int UploadTaskId { get; set; }

    /// <summary>即群组 GroupID</summary>
    [Column("ProjectID")]
    public int ProjectId { get; set; }

    /// <summary>发起人：只有本人能续传/暂停/取消</summary>
    [Column("SenderID")]
    public int SenderId { get; set; }

    /// <summary>相对路径前缀，如 AnimeProductionStudio</summary>
    [StringLength(200)]
    public string FolderName { get; set; }

    /// <summary>本地绝对路径（续传靠它重新枚举）</summary>
    [StringLength(500)]
    public string SourcePath { get; set; }

    /// <summary>0待传 1上传中 2暂停 3完成 4失败 5取消</summary>
    public int Status { get; set; }

    public int? TotalFiles { get; set; }

    public long? TotalBytes { get; set; }

    /// <summary>已完成文件数（由服务端存在性派生，不累加）</summary>
    public int? DoneFiles { get; set; }

    public long? DoneBytes { get; set; }

    /// <summary>连续零进展轮数</summary>
    public int? FailCount { get; set; }

    [StringLength(1000)]
    public string LastError { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime CreateTime { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? UpdateTime { get; set; }
}
```

`QQCPA/Models/ProjChatMessage.cs`，在 `FileSize` 之后插入：

```csharp
    /// <summary>MessageType=2 文件夹消息：文件数量；其它类型为 null</summary>
    public int? FileCount { get; set; }
```

- [ ] **Step 6: 加 DbSet 与映射**

`QQCPA/Data/SageLightDbContext.cs`，在 `ProjMessageReadStatuses` 那一行（第 77 行）之后插入：

```csharp
    public virtual DbSet<ProjUploadTask> ProjUploadTasks { get; set; }
```

在 `modelBuilder.Entity<ProjMessageReadStatus>` 块（到第 684 行的 `});` 为止）之后插入：

```csharp
        modelBuilder.Entity<ProjUploadTask>(entity =>
        {
            entity.ToTable("Proj_UploadTask", tb => tb.HasComment("文件夹上传任务（断点续传）"));

            entity.Property(e => e.FolderName).HasComment("相对路径前缀");
            entity.Property(e => e.SourcePath).HasComment("本地绝对路径（续传靠它重新枚举）");
            entity.Property(e => e.Status).HasComment("0待传 1上传中 2暂停 3完成 4失败 5取消");
            entity.Property(e => e.DoneFiles).HasComment("已完成文件数（由服务端存在性派生）");
            entity.Property(e => e.FailCount).HasComment("连续零进展轮数");
            entity.Property(e => e.LastError).HasComment("最近一次失败原因");
        });
```

- [ ] **Step 7: 运行测试确认通过**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjUploadTaskMappingTests"
```

Expected: 2 passed。

- [ ] **Step 8: 提交**

```bash
git add QQCPA/Helpers/SizeText.cs QQCPA/Models/ProjUploadTask.cs QQCPA/Models/ProjChatMessage.cs QQCPA/Data/SageLightDbContext.cs QQCPA.UITests/ProjUploadTaskMappingTests.cs QQCPA.UITests/BackendCollection.cs
git commit -m "feat(chat): ProjUploadTask 实体与映射 + Proj_ChatMessage.FileCount + SizeText 帮助类

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Task 3: 服务端 exists / folder 端点

**Files:**
- Modify: `QQCPA.FileServer/ChatUploadService.cs:105`（`FileExists` 之后追加）
- Modify: `QQCPA.FileServer/Program.cs:111`（`/api/chat/files/...` 之后追加）
- Test: `QQCPA.UITests/ChatUploadEndpointTests.cs`

**Interfaces:**
- Consumes: `ChatUploadService.SanitizeRelativePath`、`FileExists`、`_chatRoot`。
- Produces:
  - `ChatUploadService.GetExisting(int projectId, IEnumerable<string> relativePaths) → ChatExistsResult`
  - `ChatUploadService.ListFiles(int projectId, string prefix, int max) → ChatFolderListResult`
  - 记录类型：`ChatExistsResult(IReadOnlyList<string> Existing, IReadOnlyList<string> Invalid)`、`ChatFolderFile(string Path, long Size)`、`ChatFolderListResult(IReadOnlyList<ChatFolderFile> Files, bool Truncated)`、`ChatUploadExistsRequest(int ProjectId, List<string> Paths)`
  - HTTP：`POST /api/chat/upload/exists` → `{ existing: string[], invalid: string[] }`；`GET /api/chat/upload/folder?projectId=&prefix=` → `{ files: [{ path, size }], truncated }`

- [ ] **Step 1: 写失败的测试**

新建 `QQCPA.UITests/ChatUploadEndpointTests.cs`（前置：FileServer 在线）：

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 续传所需的两个只读端点直测（真 HTTP，非 mock）。
/// 前置：FileServer 在线（http://localhost:5000/healthz 返回 ok）。
/// </summary>
[Collection("QQCPA Backend")]
public class ChatUploadEndpointTests
{
    private const int ProjectId = 52987;
    private const string ServerChatRoot = @"C:\QQCPA_ChatFiles";
    private static readonly HttpClient Http = new() { BaseAddress = new Uri("http://localhost:5000") };

    private readonly ITestOutputHelper _out;

    public ChatUploadEndpointTests(ITestOutputHelper output) => _out = output;

    private static void RequireServer()
    {
        var resp = Http.GetAsync("/healthz").GetAwaiter().GetResult();
        Assert.True(resp.IsSuccessStatusCode, "FileServer 未在线：先启动 QQCPA.FileServer（http://localhost:5000/healthz）");
    }

    [Fact(DisplayName = "TC-CHATAPI-01 exists 端点只回已存在路径，坏路径进 invalid 且不拖垮整批")]
    public async Task ExistsEndpoint_ReturnsOnlyExisting_SeparatesInvalid()
    {
        RequireServer();

        // 造两个真实文件 + 一个不存在的路径 + 一个非法路径
        var dir = Path.Combine(ServerChatRoot, ProjectId.ToString(), "ExistsProbe");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "a.txt"), "a");
        File.WriteAllText(Path.Combine(dir, "b.txt"), "bb");

        try
        {
            var payload = new
            {
                projectId = ProjectId,
                paths = new[] { "ExistsProbe/a.txt", "ExistsProbe/b.txt", "ExistsProbe/missing.txt", "ExistsProbe/../escape.txt" }
            };
            using var resp = await Http.PostAsJsonAsync("/api/chat/upload/exists", payload);
            resp.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());

            var existing = doc.RootElement.GetProperty("existing").EnumerateArray().Select(e => e.GetString()!).ToList();
            var invalid = doc.RootElement.GetProperty("invalid").EnumerateArray().Select(e => e.GetString()!).ToList();
            _out.WriteLine($"existing={string.Join(",", existing)} invalid={string.Join(",", invalid)}");

            Assert.Equal(new[] { "ExistsProbe/a.txt", "ExistsProbe/b.txt" }, existing.OrderBy(x => x).ToArray());
            Assert.Contains("ExistsProbe/../escape.txt", invalid);
            Assert.DoesNotContain("ExistsProbe/missing.txt", existing);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATAPI-02 folder 端点列举文件与大小，前缀不存在返回空清单而非 404")]
    public async Task FolderEndpoint_ListsFiles_EmptyWhenPrefixMissing()
    {
        RequireServer();

        var dir = Path.Combine(ServerChatRoot, ProjectId.ToString(), "FolderProbe", "sub");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "c.txt"), "ccc");

        try
        {
            using (var resp = await Http.GetAsync($"/api/chat/upload/folder?projectId={ProjectId}&prefix=FolderProbe"))
            {
                resp.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                var files = doc.RootElement.GetProperty("files").EnumerateArray().ToList();
                _out.WriteLine($"files={string.Join(",", files.Select(f => f.GetProperty("path").GetString()))}");
                Assert.Single(files);
                Assert.Equal("FolderProbe/sub/c.txt", files[0].GetProperty("path").GetString());
                Assert.Equal(3, files[0].GetProperty("size").GetInt64());
                Assert.False(doc.RootElement.GetProperty("truncated").GetBoolean());
            }

            using (var resp = await Http.GetAsync($"/api/chat/upload/folder?projectId={ProjectId}&prefix=NoSuchPrefix"))
            {
                Assert.Equal(System.Net.HttpStatusCode.OK, resp.StatusCode);
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                Assert.Empty(doc.RootElement.GetProperty("files").EnumerateArray().ToList());
            }
        }
        finally
        {
            try { Directory.Delete(Path.Combine(ServerChatRoot, ProjectId.ToString(), "FolderProbe"), true); } catch { }
        }
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

先确认服务在线：`curl -s http://localhost:5000/healthz`。不在线则用后台 shell 启动：`dotnet run --project QQCPA.FileServer`，直到控制台出现 `Chat HTTP server listening on`。

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ChatUploadEndpointTests"
```

Expected: 失败于 `resp.EnsureSuccessStatusCode()` → `404 Not Found`（两个端点都还没实现）。

- [ ] **Step 3: 实现 ChatUploadService 的两个方法**

在 `QQCPA.FileServer/ChatUploadService.cs` 的 `FileExists` 方法之后追加：

```csharp
    /// <summary>批量存在性：只回已存在的（规范化后的）相对路径；非法路径原样进 invalid。
    /// 单条坏路径不使整批失败——否则一条坏路径会把「694 个文件的续传判定」整批打成 400 从而卡死续传。</summary>
    public ChatExistsResult GetExisting(int projectId, IEnumerable<string> relativePaths)
    {
        var existing = new List<string>();
        var invalid = new List<string>();
        foreach (var raw in relativePaths)
        {
            string rel;
            try { rel = SanitizeRelativePath(raw); }
            catch (ArgumentException) { invalid.Add(raw); continue; }
            if (rel.Length == 0) { invalid.Add(raw); continue; }
            if (FileExists(projectId, rel)) existing.Add(rel);
        }
        return new ChatExistsResult(existing, invalid);
    }

    /// <summary>列举 chatRoot/&lt;projectId&gt;/&lt;prefix&gt; 下的常规文件（路径升序）。前缀不存在返回空清单，不抛异常。</summary>
    public ChatFolderListResult ListFiles(int projectId, string prefix, int max)
    {
        var rel = SanitizeRelativePath(prefix);
        var root = Path.Combine(_chatRoot, projectId.ToString(), rel);
        if (!Directory.Exists(root))
            return new ChatFolderListResult(Array.Empty<ChatFolderFile>(), false);

        var all = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var prefixPart = rel.Length == 0 ? "" : rel + "/";
        var files = all.Take(max)
            .Select(f => new ChatFolderFile(prefixPart + Path.GetRelativePath(root, f).Replace('\\', '/'),
                new FileInfo(f).Length))
            .ToList();
        return new ChatFolderListResult(files, all.Count > max);
    }
```

`ChatUploadService.cs` 顶部需要 `using System.Collections.Generic;`（已有 `System.Security.Cryptography`/`System.Text`；`System.IO`/`System.Linq` 走隐式 using，确认文件首行补上缺失的 using）。

在同文件底部（`ChatUploadCompleteResult` 之后）追加记录类型：

```csharp
/// <summary>exists 请求体（camelCase：projectId/paths）</summary>
public record ChatUploadExistsRequest(int ProjectId, List<string> Paths);

/// <summary>exists 响应（camelCase：existing/invalid）</summary>
public record ChatExistsResult(IReadOnlyList<string> Existing, IReadOnlyList<string> Invalid);

/// <summary>文件夹清单一行（camelCase：path/size）</summary>
public record ChatFolderFile(string Path, long Size);

/// <summary>folder 响应（camelCase：files/truncated）</summary>
public record ChatFolderListResult(IReadOnlyList<ChatFolderFile> Files, bool Truncated);
```

- [ ] **Step 4: 加两个端点**

`QQCPA.FileServer/Program.cs`，在 `/api/chat/files/{projectId}/{**path}` 端点之后、`// ---- 项目群聊实时推送 Hub ----` 之前插入：

```csharp
app.MapPost("/api/chat/upload/exists", (ChatUploadExistsRequest req, ChatUploadService svc) =>
{
    if (req.Paths is null || req.Paths.Count == 0)
        return Results.Ok(new ChatExistsResult(Array.Empty<string>(), Array.Empty<string>()));
    if (req.Paths.Count > 20000)
        return Results.BadRequest("paths 超过 20000 条");
    return Results.Ok(svc.GetExisting(req.ProjectId, req.Paths));
});

app.MapGet("/api/chat/upload/folder", (int projectId, string? prefix, ChatUploadService svc) =>
    Results.Ok(svc.ListFiles(projectId, prefix ?? "", 50000)));
```

- [ ] **Step 5: 重启 FileServer 并跑测试**

`curl -s http://localhost:5000/healthz` 需在重启后仍返回 ok（改动只影响服务端进程，重启方式与启动相同）。

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ChatUploadEndpointTests"
```

Expected: 2 passed。

- [ ] **Step 6: 提交**

```bash
git add QQCPA.FileServer/ChatUploadService.cs QQCPA.FileServer/Program.cs QQCPA.UITests/ChatUploadEndpointTests.cs
git commit -m "feat(chat): 服务端新增 /upload/exists 批量存在性与 /upload/folder 列目录只读端点

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Task 4: 客户端 ChatFileService（GetExistingAsync / ListFolderFilesAsync，删掉 UploadFolderAsync）

**Files:**
- Modify: `QQCPA/Services/ChatFileService.cs:89-110`（删除 `UploadFolderAsync`）、文件底部追加两个方法
- Test: `QQCPA.UITests/ChatFileServiceTests.cs`
- **Delete**: `QQCPA.UITests/ProjectChatUploadTests.cs`（见 Step 6 说明）

**Interfaces:**
- Consumes: Task 3 的两个端点。
- Produces:
  - `ChatFileService.ChatUploadExistsResult GetExistingAsync(int projectId, IReadOnlyList<string> relPaths, CancellationToken ct)` — 返回 `ChatUploadExistsResult(HashSet<string> Existing, IReadOnlyList<string> Invalid)`，`Existing` 用 `StringComparer.OrdinalIgnoreCase`。
  - `ChatFileService.ListFolderFilesAsync(int projectId, string prefix, CancellationToken ct) → Task<ChatFolderFilesResult>`，`ChatFolderFilesResult(IReadOnlyList<ChatFolderFileItem> Files, bool Truncated)`、`ChatFolderFileItem(string Path, long Size)`
  - `ChatFileService(string? serverUrl = null)`（构造器加可选参数，测试可指向死端口）

- [ ] **Step 1: 写失败的测试**

新建 `QQCPA.UITests/ChatFileServiceTests.cs`：

```csharp
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>续传客户端两个方法的直测。前置：FileServer 在线。</summary>
[Collection("QQCPA Backend")]
public class ChatFileServiceTests
{
    private const int ProjectId = 52987;
    private const string ServerChatRoot = @"C:\QQCPA_ChatFiles";
    private readonly ITestOutputHelper _out;

    public ChatFileServiceTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-CHATFS-01 GetExistingAsync 命中已存在文件并隔离非法路径")]
    public async Task GetExistingAsync_ReturnsExistingAndInvalid()
    {
        var dir = Path.Combine(ServerChatRoot, ProjectId.ToString(), "FsProbe");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "x.txt"), "x");

        try
        {
            var svc = new ChatFileService();
            var res = await svc.GetExistingAsync(ProjectId,
                new[] { "FsProbe/x.txt", "FsProbe/nothere.txt", "FsProbe/../../evil.txt" });

            Assert.Contains("FsProbe/x.txt", res.Existing);
            Assert.DoesNotContain("FsProbe/nothere.txt", res.Existing);
            Assert.Contains("FsProbe/../../evil.txt", res.Invalid);
            _out.WriteLine($"Existing={res.Existing.Count} Invalid={res.Invalid.Count}");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATFS-02 ListFolderFilesAsync 返回相对路径与大小，缺失前缀返回空")]
    public async Task ListFolderFilesAsync_ReturnsFiles_EmptyWhenMissing()
    {
        var dir = Path.Combine(ServerChatRoot, ProjectId.ToString(), "FsProbe2", "deep");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "y.txt"), "yy");

        try
        {
            var svc = new ChatFileService();
            var res = await svc.ListFolderFilesAsync(ProjectId, "FsProbe2");
            Assert.Single(res.Files);
            Assert.Equal("FsProbe2/deep/y.txt", res.Files[0].Path);
            Assert.Equal(2, res.Files[0].Size);
            Assert.False(res.Truncated);

            var missing = await svc.ListFolderFilesAsync(ProjectId, "FsProbe2Missing");
            Assert.Empty(missing.Files);
            Assert.False(missing.Truncated);
        }
        finally
        {
            try { Directory.Delete(Path.Combine(ServerChatRoot, ProjectId.ToString(), "FsProbe2"), true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATFS-03 可指向自定义服务器地址（离线停靠场景的测试缝）")]
    public async Task Constructor_AcceptsExplicitServerUrl()
    {
        var dead = new ChatFileService("http://localhost:59999");
        await Assert.ThrowsAnyAsync<Exception>(
            () => dead.GetExistingAsync(ProjectId, new[] { "a/b.txt" }));
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ChatFileServiceTests"
```

Expected: 编译失败 `CS1729: “ChatFileService”不包含采用 1 个参数的构造函数` 与 `CS1061: "ChatFileService"未包含"GetExistingAsync"的定义`。

- [ ] **Step 3: 实现（含删除 UploadFolderAsync）**

`QQCPA/Services/ChatFileService.cs`：

1. 构造器改为：

```csharp
    public ChatFileService(string? serverUrl = null)
    {
        var url = serverUrl ?? ConfigurationManager.AppSettings["ChatServerUrl"] ?? "http://localhost:5000";
        _http = new HttpClient { BaseAddress = new Uri(url), Timeout = TimeSpan.FromMinutes(30) };
    }
```

2. **整块删除** `UploadFolderAsync`（第 89–110 行，连同其上方的 `/// <summary>上传整个文件夹…</summary>`）：文件夹编排搬到 `ChatUploadManager`。删除后仓库内不得再有 `UploadFolderAsync` 调用点（Step 6 处理旧测试）。

3. 在 `DownloadAsync` 之前插入：

```csharp
    /// <summary>批量询问服务端哪些相对路径已存在——续传的唯一真相源（派生而非累加，天然幂等）。
    /// 服务端拒绝的非法路径不参与判定、原样回传，调用方记为单文件失败。</summary>
    public async Task<ChatUploadExistsResult> GetExistingAsync(int projectId, IReadOnlyList<string> relPaths,
        CancellationToken ct = default)
    {
        if (relPaths.Count == 0)
            return new ChatUploadExistsResult(new HashSet<string>(StringComparer.OrdinalIgnoreCase), Array.Empty<string>());

        var payload = JsonSerializer.Serialize(new { projectId, paths = relPaths });
        using var resp = await _http.PostAsync("/api/chat/upload/exists",
            new StringContent(payload, System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in doc.RootElement.GetProperty("existing").EnumerateArray())
            existing.Add(e.GetString()!);
        var invalid = doc.RootElement.GetProperty("invalid").EnumerateArray()
            .Select(e => e.GetString()!).ToList();
        return new ChatUploadExistsResult(existing, invalid);
    }

    /// <summary>拉取文件夹气泡要展示的文件清单（相对路径 + 字节数），按服务端返回顺序。
    /// 服务端上限 5 万条，超出时 Truncated=true，由面板提示「仅显示前 5 万个文件」。</summary>
    public async Task<ChatFolderFilesResult> ListFolderFilesAsync(int projectId, string prefix,
        CancellationToken ct = default)
    {
        var escaped = string.Join("/", (prefix ?? "").Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.EscapeDataString));
        using var resp = await _http.GetAsync($"/api/chat/upload/folder?projectId={projectId}&prefix={escaped}", ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        var list = new List<ChatFolderFileItem>();
        foreach (var f in doc.RootElement.GetProperty("files").EnumerateArray())
            list.Add(new ChatFolderFileItem(f.GetProperty("path").GetString()!, f.GetProperty("size").GetInt64()));
        return new ChatFolderFilesResult(list, doc.RootElement.GetProperty("truncated").GetBoolean());
    }
```

4. 在类之外（`namespace` 内）追加：

```csharp
/// <summary>批量存在性结果：Existing 为服务端确认已存在的规范化相对路径；Invalid 为服务端拒绝的非法路径。</summary>
public sealed record ChatUploadExistsResult(HashSet<string> Existing, IReadOnlyList<string> Invalid);

/// <summary>文件夹清单一行。</summary>
public sealed record ChatFolderFileItem(string Path, long Size);

/// <summary>文件夹清单结果。Truncated 表示服务端只回了前 5 万条。</summary>
public sealed record ChatFolderFilesResult(IReadOnlyList<ChatFolderFileItem> Files, bool Truncated);
```

- [ ] **Step 4: 运行新测试确认通过**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ChatFileServiceTests"
```

Expected: 3 passed。

- [ ] **Step 5: 从旧路径发消息的残留认知里清掉调用点**

```bash
grep -rn "UploadFolderAsync" --include=*.cs QQCPA QQCPA.FileServer QQCPA.UITests
```

Expected: 只剩 `QQCPA.UITests/ProjectChatUploadTests.cs` 里的 3 处（第 23、87、135 行附近）。

- [ ] **Step 6: 删除已失效的旧用例文件**

```bash
git rm --cached QQCPA.UITests/ProjectChatUploadTests.cs 2>/dev/null
rm -f QQCPA.UITests/ProjectChatUploadTests.cs
```

该文件测的是本次被删除的行为（「逐文件写 `MessageType=1` 消息」+ `UploadFolderAsync`），它断言的核心事实与新设计相反，必须删除而不是改写。**替代覆盖在 Task 10**（`ChatFolderUploadE2ETests` 承接同一套「上传 → 落盘逐字节比对 → 落库 → 往返下载 → 幂等」断言，但断言对象换成「恰好 1 条 `MessageType=2`」），因此此处不是覆盖率损失，是覆盖迁移。

- [ ] **Step 7: 提交**

```bash
git add -A QQCPA/Services/ChatFileService.cs QQCPA.UITests/ChatFileServiceTests.cs QQCPA.UITests/ProjectChatUploadTests.cs
git commit -m "feat(chat): ChatFileService 新增批量存在性与列目录；删除逐文件编排的 UploadFolderAsync

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Task 5: ChatService 文件夹消息（AddFolderMessageAsync / FolderMessageExists）

**Files:**
- Modify: `QQCPA/Services/ChatService.cs:223`（`AddFileMessageAsync` 之后）
- Test: `QQCPA.UITests/ChatFolderMessageTests.cs`

**Interfaces:**
- Consumes: `ProjChatMessage.FileCount`（Task 2）。
- Produces:
  - `ChatService.AddFolderMessageAsync(int projectId, string folderName, string relativePrefix, long totalSize, int fileCount) → Task<ProjChatMessage>`
  - `ChatService.FolderMessageExists(int projectId, string relativePrefix) → bool`

- [ ] **Step 1: 写失败的测试**

新建 `QQCPA.UITests/ChatFolderMessageTests.cs`：

```csharp
using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>MessageType=2 文件夹消息的落库与幂等判据直测。</summary>
[Collection("QQCPA Backend")]
public class ChatFolderMessageTests
{
    private const int ProjectId = 52987;
    private const string Prefix = "MsgProbe";
    private readonly ITestOutputHelper _out;

    public ChatFolderMessageTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-CHATMSG-01 AddFolderMessageAsync 落库字段齐全且幂等判据可查")]
    public async Task AddFolderMessage_WritesFieldsAndExistenceProbe()
    {
        var user = BackendSession.LoginAsTestUser();
        var chat = new ChatService();

        using (var db = new SageLightDbContext())
            db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath == Prefix).ExecuteDelete();

        try
        {
            Assert.False(chat.FolderMessageExists(ProjectId, Prefix));
            var msg = await chat.AddFolderMessageAsync(ProjectId, Prefix, Prefix, 4096, 12);

            using (var db = new SageLightDbContext())
            {
                var row = db.ProjChatMessages.AsNoTracking().First(m => m.MessageId == msg.MessageId);
                Assert.Equal(2, row.MessageType);
                Assert.Null(row.MessageContent);
                Assert.Equal(Prefix, row.FileName);
                Assert.Equal(Prefix, row.FilePath);
                Assert.Equal(4096, row.FileSize);
                Assert.Equal(12, row.FileCount);
                Assert.Equal(user.UserId, row.SenderId);
            }

            Assert.True(chat.FolderMessageExists(ProjectId, Prefix));
            _out.WriteLine($"MessageID={msg.MessageId}");
        }
        finally
        {
            using var db = new SageLightDbContext();
            db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath == Prefix).ExecuteDelete();
        }
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ChatFolderMessageTests"
```

Expected: 编译失败 `CS1061: "ChatService"未包含"FolderMessageExists"的定义`。

- [ ] **Step 3: 实现**

`QQCPA/Services/ChatService.cs`，在 `AddFileMessageAsync` 之后插入：

```csharp
    /// <summary>文件夹上传完成时写**唯一一条** MessageType=2 消息（上传过程中不写任何消息）。</summary>
    public async Task<ProjChatMessage> AddFolderMessageAsync(int projectId, string folderName,
        string relativePrefix, long totalSize, int fileCount)
    {
        var user = Session.CurrentUser ?? throw new InvalidOperationException("未登录");
        var msg = new ProjChatMessage
        {
            GroupId = projectId,
            SenderId = user.UserId,
            SenderName = user.Name,
            MessageContent = null,
            MessageType = 2,
            FileName = folderName,
            FilePath = relativePrefix,
            FileSize = totalSize,
            FileCount = fileCount,
            DateTime = DateTime.Now,
            IsRead = false,
            IsDelivered = true
        };
        _db.ProjChatMessages.Add(msg);
        await _db.SaveChangesAsync();
        return msg;
    }

    /// <summary>该文件夹是否已发过消息（GroupID + MessageType=2 + FilePath=前缀）。
    /// 用于消息幂等：暂停后重跑、多轮收尾竞态都不得写出第二条。</summary>
    public bool FolderMessageExists(int projectId, string relativePrefix) =>
        _db.ProjChatMessages.AsNoTracking()
            .Any(m => m.GroupId == projectId && m.MessageType == 2 && m.FilePath == relativePrefix);
```

- [ ] **Step 4: 运行测试确认通过**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ChatFolderMessageTests"
```

Expected: 1 passed。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/ChatService.cs QQCPA.UITests/ChatFolderMessageTests.cs
git commit -m "feat(chat): ChatService 支持 MessageType=2 文件夹消息与幂等判据

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Task 6: ChatUploadManager 核心（队列、串行 worker、一轮续传、收尾单条消息）

**Files:**
- Create: `QQCPA/Services/UploadTaskSnapshot.cs`
- Create: `QQCPA/Services/ChatUploadManager.cs`
- Test: `QQCPA.UITests/ChatUploadManagerTests.cs`

**Interfaces:**
- Consumes: `ChatFileService.GetExistingAsync/UploadFileAsync`（Task 4）、`ChatService.AddFolderMessageAsync/FolderMessageExists/NotifyNewMessageAsync/ConnectAsync/Reconnected`（Task 5）、`ProjUploadTask`（Task 2）、`SizeText`（Task 2）。
- Produces（后续任务依赖的精确签名）：
  - `enum UploadTaskStatus { Pending=0, Uploading=1, Paused=2, Completed=3, Failed=4, Canceled=5 }`
  - `sealed record UploadTaskSnapshot(int TaskId, int ProjectId, string FolderName, string SourcePath, UploadTaskStatus Status, int TotalFiles, long TotalBytes, int DoneFiles, long DoneBytes, double Percent, string? LastError, bool NetworkDown)`，含 `string DisplayText { get; }`
  - `ChatUploadManager(ChatFileService? fileService = null, ChatService? chatService = null)`；`static ChatUploadManager Instance { get; }`
  - `event Action<int>? ProgressChanged` / `event Action<int>? TaskStateChanged`（参数为 taskId）
  - `int Enqueue(int projectId, string sourcePath)`
  - `UploadTaskSnapshot? GetSnapshot(int taskId)`、`IReadOnlyList<UploadTaskSnapshot> GetTasksFor(int projectId)`
  - （Task 7 产出 `ScanAndResumeAsync/Pause/Resume/Cancel/Retry/OnNetworkRecoveredAsync`）

- [ ] **Step 1: 写失败的测试**

新建 `QQCPA.UITests/ChatUploadManagerTests.cs`：

```csharp
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// ChatUploadManager 直测。前置：FileServer 在线、**没有 QQCPA.exe 在跑**
/// （应用进程同样以 liujw 登录并持有同一个 Manager，会抢同一个上传任务：两进程并发向同一个
/// .part 追加分片会触发服务端偏移冲突）。
/// </summary>
[Collection("QQCPA Backend")]
public class ChatUploadManagerTests
{
    private const int ProjectId = 52987;
    private const string ServerChatRoot = @"C:\QQCPA_ChatFiles";
    private static readonly TimeSpan Terminal = TimeSpan.FromMinutes(10);

    private readonly ITestOutputHelper _out;

    public ChatUploadManagerTests(ITestOutputHelper output) => _out = output;

    /// <summary>应用进程在跑就直接失败：否则失败现象是难以定位的分片偏移冲突。</summary>
    internal static void RequireNoAppProcess()
    {
        var running = Process.GetProcessesByName("QQCPA");
        Assert.True(running.Length == 0,
            $"检测到 {running.Length} 个 QQCPA.exe 在运行：请先关闭被测程序再跑上传用例（两个进程会抢同一个 Proj_UploadTask）");
    }

    /// <summary>造一个临时源文件夹，返回 (根路径, 文件夹名, 文件数, 总字节)。</summary>
    internal static (string Path, string Name, int Files, long Bytes) MakeSourceFolder(string name, int fileCount, int sizeEach)
    {
        var root = Path.Combine(Path.GetTempPath(), "qqcpa-chatup-src", name);
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(Path.Combine(root, "sub"));
        for (var i = 0; i < fileCount; i++)
        {
            var target = i % 2 == 0 ? Path.Combine(root, $"f{i:D2}.txt") : Path.Combine(root, "sub", $"f{i:D2}.txt");
            File.WriteAllBytes(target, new byte[sizeEach]);
        }
        return (root, name, fileCount, (long)fileCount * sizeEach);
    }

    /// <summary>清掉某文件夹前缀在本项目的全部痕迹：消息、任务行、服务端落盘、临时分片。</summary>
    internal static void ResetFolder(string prefix)
    {
        using (var db = new SageLightDbContext())
        {
            db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath != null
                                          && m.FilePath.StartsWith(prefix)).ExecuteDelete();
            db.ProjUploadTasks.Where(t => t.ProjectId == ProjectId && t.FolderName == prefix).ExecuteDelete();
        }
        try { Directory.Delete(Path.Combine(ServerChatRoot, ProjectId.ToString(), prefix), true); } catch { }
        var tempDir = Path.Combine(ServerChatRoot, "_temp");
        if (Directory.Exists(tempDir))
            foreach (var p in Directory.EnumerateFiles(tempDir, "*.part"))
                try { File.Delete(p); } catch { }
    }

    internal static async Task<UploadTaskSnapshot> WaitTerminalAsync(ChatUploadManager m, int taskId, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            var s = m.GetSnapshot(taskId);
            if (s is not null && s.Status is UploadTaskStatus.Completed or UploadTaskStatus.Failed or UploadTaskStatus.Canceled)
                return s;
            await Task.Delay(100);
        }
        throw new TimeoutException($"任务 {taskId} 未在 {timeout} 内到达终态，当前={m.GetSnapshot(taskId)?.Status}");
    }

    [Fact(DisplayName = "TC-CHATUP-F01 小文件夹上传：恰好一条 MessageType=2，落盘逐字节一致")]
    public async Task Pass_WritesExactlyOneFolderMessage_AndAllBytesOnServer()
    {
        RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        var (src, name, fileCount, bytes) = MakeSourceFolder("ManagerProbeA", 3, 1024);
        ResetFolder(name);

        try
        {
            using var manager = new ChatUploadManager();
            var taskId = manager.Enqueue(ProjectId, src);
            var done = await WaitTerminalAsync(manager, taskId, Terminal);

            Assert.Equal(UploadTaskStatus.Completed, done.Status);
            Assert.Equal(fileCount, done.DoneFiles);
            Assert.Equal(bytes, done.DoneBytes);
            Assert.Equal(1.0, done.Percent, 3);

            using (var db = new SageLightDbContext())
            {
                var folderMsgs = db.ProjChatMessages.AsNoTracking()
                    .Where(m => m.GroupId == ProjectId && m.MessageType == 2 && m.FilePath == name).ToList();
                Assert.Single(folderMsgs);
                Assert.Equal(fileCount, folderMsgs[0].FileCount);
                Assert.Equal(bytes, folderMsgs[0].FileSize);

                var fileMsgs = db.ProjChatMessages.AsNoTracking()
                    .Count(m => m.GroupId == ProjectId && m.MessageType == 1 && m.FilePath.StartsWith(name));
                Assert.Equal(0, fileMsgs);
            }

            var dest = Path.Combine(ServerChatRoot, ProjectId.ToString(), name);
            var destFiles = Directory.EnumerateFiles(dest, "*", SearchOption.AllDirectories).ToList();
            Assert.Equal(fileCount, destFiles.Count);
            Assert.Equal(bytes, destFiles.Sum(f => new FileInfo(f).Length));
            _out.WriteLine($"落盘 {destFiles.Count} 个文件 / {bytes} 字节");
        }
        finally
        {
            ResetFolder(name);
            try { Directory.Delete(src, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATUP-F02 Enqueue 去重：同 (项目,用户,文件夹) 的非终态任务复用同一条")]
    public async Task Enqueue_ReusesNonTerminalTask()
    {
        RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        var (src, name, _, _) = MakeSourceFolder("ManagerProbeB", 2, 512);
        ResetFolder(name);

        try
        {
            // 用死端口把任务钉在待传状态，避免它在我们断言前就跑完
            using var blocked = new ChatUploadManager(new ChatFileService("http://localhost:59999"));
            var first = blocked.Enqueue(ProjectId, src);
            var second = blocked.Enqueue(ProjectId, src);
            Assert.Equal(first, second);

            using (var db = new SageLightDbContext())
                Assert.Equal(1, db.ProjUploadTasks.Count(t => t.ProjectId == ProjectId && t.FolderName == name));
        }
        finally
        {
            ResetFolder(name);
            try { Directory.Delete(src, true); } catch { }
        }
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ChatUploadManagerTests"
```

Expected: 编译失败 `CS0246: 未能找到类型或命名空间名“ChatUploadManager”`。

- [ ] **Step 3: 写 UploadTaskSnapshot.cs**

```csharp
using QQCPA.Helpers;

namespace QQCPA.Services;

/// <summary>任务状态：与 Proj_UploadTask.Status 一一对应。</summary>
public enum UploadTaskStatus
{
    Pending = 0,
    Uploading = 1,
    Paused = 2,
    Completed = 3,
    Failed = 4,
    Canceled = 5
}

/// <summary>上传任务的只读快照（UI 渲染用，不暴露 EF 实体）。</summary>
/// <param name="Percent">(doneBytes + 当前文件已传字节) / totalBytes，已裁剪到 [0,1]</param>
/// <param name="NetworkDown">网络不可用导致任务停靠等待恢复</param>
public sealed record UploadTaskSnapshot(
    int TaskId,
    int ProjectId,
    string FolderName,
    string SourcePath,
    UploadTaskStatus Status,
    int TotalFiles,
    long TotalBytes,
    int DoneFiles,
    long DoneBytes,
    double Percent,
    string? LastError,
    bool NetworkDown)
{
    public bool IsTerminal => Status is UploadTaskStatus.Completed or UploadTaskStatus.Failed or UploadTaskStatus.Canceled;

    /// <summary>进度区文案：AnimeProductionStudio · 173/694 个文件 · 5.7/23.1 MB (25%)</summary>
    public string DisplayText => Status switch
    {
        UploadTaskStatus.Failed => $"上传失败：{LastError}",
        UploadTaskStatus.Completed => $"{FolderName} · 已完成 {DoneFiles}/{TotalFiles} 个文件 · {SizeText.Format(DoneBytes)}",
        UploadTaskStatus.Paused => $"{FolderName} · 已暂停 · {DoneFiles}/{TotalFiles} 个文件 · {SizeText.Format(DoneBytes)}/{SizeText.Format(TotalBytes)} ({Percent:P0})",
        UploadTaskStatus.Canceled => $"{FolderName} · 已取消",
        _ when NetworkDown => $"{FolderName} · 网络中断，等待恢复…",
        _ => $"{FolderName} · {DoneFiles}/{TotalFiles} 个文件 · {SizeText.Format(DoneBytes)}/{SizeText.Format(TotalBytes)} ({Percent:P0})"
    };

    /// <summary>进度条取值（0–100）。</summary>
    public double Percent100 => Percent * 100;
}
```

- [ ] **Step 4: 写 ChatUploadManager.cs 的核心部分**

```csharp
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace QQCPA.Services;

/// <summary>
/// 文件夹上传的**唯一**编排者：任务队列、全局串行执行、续传一轮算法、进度计算、生命周期落盘。
///
/// 三条不变量：
/// 1. 「哪些文件已完成」不落盘累加，每轮由服务端文件存在性派生（幂等、无状态漂移）。
/// 2. 群聊里只在**全部传完**时写一条 MessageType=2 消息；上传过程中不写任何消息。
/// 3. 同一时刻只有一个任务在跑（串行），因此进度与 _currentFileBytes 无需按任务区分。
///
/// 线程约定：任务表每次操作新建 SageLightDbContext（独立上下文，线程安全）并用 _dbGate 串行化；
/// 消息落库经 ChatService 的共享上下文，因此 marshal 回 UI 线程（无 Application 时内联，供后端直测）。
///
/// 写法约定：WithDb 有 Action 与 Func&lt;T&gt; 两个重载，**表达式体 lambda 会同时匹配两者产生 CS0121 歧义**。
/// 因此调用点一律写成带花括号的语句块：Action 版块内无 return，Func 版块内显式 return。
/// </summary>
public class ChatUploadManager : IDisposable
{
    /// <summary>登录扫描时由 MainWindow 调用的全局单例（随进程存活，不释放）。</summary>
    public static ChatUploadManager Instance { get; } = new();

    /// <summary>进度变化（含当前文件已传字节），参数为 taskId。</summary>
    public event Action<int>? ProgressChanged;

    /// <summary>状态 / 落盘计数变化，参数为 taskId。</summary>
    public event Action<int>? TaskStateChanged;

    private readonly ChatFileService _file;
    private readonly ChatService _chat;
    private readonly object _dbGate = new();
    private readonly object _workerGate = new();
    private readonly SemaphoreSlim _wake = new(0, int.MaxValue);
    private readonly CancellationTokenSource _shutdown = new();
    private readonly HashSet<int> _stopRequested = new();
    private Task? _worker;
    private long _currentFileBytes;
    private volatile bool _networkDown;
    private volatile bool _disposed;

    public ChatUploadManager(ChatFileService? fileService = null, ChatService? chatService = null)
    {
        _file = fileService ?? new ChatFileService();
        _chat = chatService ?? new ChatService();
        _chat.Reconnected += OnChatReconnected;
    }

    // ---------- 队列 ----------

    /// <summary>把文件夹排进上传队列。去重键 (ProjectID, SenderID, FolderName)：已有同键非终态任务则复用，
    /// 用户重复点「上传文件夹」不会产生第二条任务、也不会产生第二条消息。</summary>
    public int Enqueue(int projectId, string sourcePath)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(ChatUploadManager));
        if (projectId <= 0) throw new ArgumentException("projectId 无效", nameof(projectId));
        var userId = Session.CurrentUser?.UserId ?? throw new InvalidOperationException("未登录");
        var full = Path.GetFullPath(sourcePath).TrimEnd('\\', '/');
        if (!Directory.Exists(full)) throw new DirectoryNotFoundException("文件夹不存在: " + full);
        var folderName = Path.GetFileName(full);

        var taskId = WithDb(db =>
        {
            var existing = db.ProjUploadTasks
                .Where(t => t.ProjectId == projectId && t.SenderId == userId && t.FolderName == folderName
                            && t.Status != (int)UploadTaskStatus.Completed
                            && t.Status != (int)UploadTaskStatus.Failed
                            && t.Status != (int)UploadTaskStatus.Canceled)
                .OrderBy(t => t.UploadTaskId)
                .FirstOrDefault();
            if (existing is not null)
            {
                existing.Status = (int)UploadTaskStatus.Pending;
                existing.UpdateTime = DateTime.Now;
                db.SaveChanges();
                _stopRequested.Remove(existing.UploadTaskId);
                return existing.UploadTaskId;
            }

            var t = new ProjUploadTask
            {
                ProjectId = projectId,
                SenderId = userId,
                FolderName = folderName,
                SourcePath = full,
                Status = (int)UploadTaskStatus.Pending,
                FailCount = 0,
                CreateTime = DateTime.Now,
                UpdateTime = DateTime.Now
            };
            db.ProjUploadTasks.Add(t);
            db.SaveChanges();
            return t.UploadTaskId;
        });

        EnsureWorker();
        _wake.Release();
        TaskStateChanged?.Invoke(taskId);
        return taskId;
    }

    public UploadTaskSnapshot? GetSnapshot(int taskId)
    {
        var row = WithDb(db =>
        {
            return db.ProjUploadTasks.AsNoTracking().FirstOrDefault(t => t.UploadTaskId == taskId);
        });
        return row is null ? null : SnapshotOf(row);
    }

    /// <summary>本项目下的任务快照（Uploading 优先，其次按 TaskId 升序）。</summary>
    public IReadOnlyList<UploadTaskSnapshot> GetTasksFor(int projectId)
    {
        var rows = WithDb(db =>
        {
            return db.ProjUploadTasks.AsNoTracking()
                .Where(t => t.ProjectId == projectId)
                .OrderBy(t => t.Status == (int)UploadTaskStatus.Uploading ? 0 : 1)
                .ThenBy(t => t.UploadTaskId)
                .ToList();
        });
        return rows.Select(SnapshotOf).ToList();
    }

    private UploadTaskSnapshot SnapshotOf(ProjUploadTask t)
    {
        var status = (UploadTaskStatus)t.Status;
        var totalBytes = t.TotalBytes ?? 0;
        var doneBytes = t.DoneBytes ?? 0;
        var inFlight = status == UploadTaskStatus.Uploading ? Interlocked.Read(ref _currentFileBytes) : 0;
        var percent = totalBytes > 0 ? Math.Clamp((doneBytes + inFlight) / (double)totalBytes, 0, 1) : 0;
        return new UploadTaskSnapshot(t.UploadTaskId, t.ProjectId, t.FolderName, t.SourcePath, status,
            t.TotalFiles ?? 0, totalBytes, t.DoneFiles ?? 0, doneBytes, percent, t.LastError,
            _networkDown && status == UploadTaskStatus.Pending);
    }

    // ---------- worker ----------

    private void EnsureWorker()
    {
        if (_disposed || _worker is not null) return;
        lock (_workerGate)
        {
            if (_disposed || _worker is not null) return;
            _ = _chat.ConnectAsync();
            _worker = Task.Run(() => WorkerLoopAsync(_shutdown.Token));
        }
    }

    /// <summary>停止 worker。应用里的单例随进程存活、无需释放；测试必须释放，
    /// 否则每个用例留下的 worker 会继续轮询数据库并抢走后续用例创建的任务。</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _shutdown.Cancel();   // 取消信号本身就会让 _wake.WaitAsync(timeout, ct) 抛出并退出
        _wake.Release();      // 兜底唤醒
    }

    /// <summary>只有一个 worker：串行执行保证同一时刻只跑一个任务（避免带宽争抢，进度展示简单）。</summary>
    private async Task WorkerLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var taskId = TakeNextPending();
            if (taskId == 0)
            {
                var signaled = false;
                try { signaled = await _wake.WaitAsync(TimeSpan.FromSeconds(30), ct); }
                catch (OperationCanceledException) { return; }
                // 30 秒兜底：既覆盖「别处改库产生的待传任务」，也是离线状态的重试节拍
                if (!signaled) _networkDown = false;
                continue;
            }

            try { await RunPassAsync(taskId, ct); }
            catch (Exception ex) { Fail(taskId, "未预期错误: " + ex.Message); }
        }
    }

    private int TakeNextPending()
    {
        if (_networkDown) return 0;
        var userId = Session.CurrentUser?.UserId;
        if (userId is null or <= 0) return 0;
        return WithDb(db =>
        {
            return db.ProjUploadTasks.AsNoTracking()
                .Where(t => t.SenderId == userId && t.Status == (int)UploadTaskStatus.Pending)
                .OrderBy(t => t.UploadTaskId)
                .Select(t => t.UploadTaskId)
                .FirstOrDefault();
        });
    }

    // ---------- 续传一轮 ----------

    private sealed record LocalFile(string FullPath, string Rel, long Size);

    private static List<LocalFile> EnumerateLocal(string folderPath) =>
        Directory.EnumerateFiles(folderPath, "*", SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .Select(f => new LocalFile(f, Path.GetRelativePath(folderPath, f).Replace('\\', '/'), new FileInfo(f).Length))
            .ToList();

    private async Task RunPassAsync(int taskId, CancellationToken ct)
    {
        var task = WithDb(db =>
        {
            return db.ProjUploadTasks.AsNoTracking().FirstOrDefault(t => t.UploadTaskId == taskId);
        });
        if (task is null || task.Status != (int)UploadTaskStatus.Pending) return;

        // 1) 校验源文件夹
        if (!Directory.Exists(task.SourcePath)) { Fail(taskId, "源文件夹不存在或被移动: " + task.SourcePath); return; }
        var local = EnumerateLocal(task.SourcePath);
        if (local.Count == 0) { Fail(taskId, "源文件夹为空"); return; }

        // 条件更新：状态已不是「待传」（用户在窗口期按了暂停/取消）就不要抢
        if (!TryMarkUploading(taskId)) return;

        using var progressDb = new SageLightDbContext();
        var row = progressDb.ProjUploadTasks.First(t => t.UploadTaskId == taskId);
        Interlocked.Exchange(ref _currentFileBytes, 0);
        ProgressChanged?.Invoke(taskId);

        void SaveProgress(int doneFiles, long doneBytes)
        {
            row.TotalFiles = local.Count;
            row.TotalBytes = local.Sum(f => f.Size);
            row.DoneFiles = doneFiles;
            row.DoneBytes = doneBytes;
            row.UpdateTime = DateTime.Now;
            progressDb.SaveChanges();
        }

        var totalBytes = local.Sum(f => f.Size);
        var paths = local.Select(f => task.FolderName + "/" + f.Rel).ToList();

        // 3) 批量存在性：一次请求问服务端哪些已存在（续传真相源）
        ChatUploadExistsResult exists;
        try
        {
            exists = await _file.GetExistingAsync(task.ProjectId, paths, ct);
        }
        catch (Exception ex) when (IsNetworkError(ex, ct))
        {
            ParkForNetwork(taskId);
            return;
        }
        catch (Exception ex)
        {
            Fail(taskId, "查询服务端文件失败: " + ex.Message);
            return;
        }

        // 4) doneFiles/doneBytes 由存在性派生（不累加）：用户中途往源文件夹加过文件也能正确收敛
        var doneFiles = local.Count(f => exists.Existing.Contains(task.FolderName + "/" + f.Rel));
        var doneBytes = local.Where(f => exists.Existing.Contains(task.FolderName + "/" + f.Rel)).Sum(f => f.Size);
        SaveProgress(doneFiles, doneBytes);
        TaskStateChanged?.Invoke(taskId);

        var pending = local.Where(f => !exists.Existing.Contains(task.FolderName + "/" + f.Rel)).ToList();
        var failures = new List<string>(exists.Invalid);   // 服务端拒绝的非法路径直接算本轮失败
        var startDone = doneFiles;

        foreach (var f in pending)
        {
            // 协作式退出：暂停/取消由控制面先写状态与内存标记，这里在文件边界收手
            if (_stopRequested.Contains(taskId))
            {
                _stopRequested.Remove(taskId);
                Interlocked.Exchange(ref _currentFileBytes, 0);
                SaveProgress(doneFiles, doneBytes);
                return;
            }

            var relPath = task.FolderName + "/" + f.Rel;
            var size = f.Size;
            try
            {
                await _file.UploadFileAsync(task.ProjectId, relPath, f.FullPath,
                    new SyncProgress<double>(frac =>
                    {
                        Interlocked.Exchange(ref _currentFileBytes, (long)(frac * size));
                        ProgressChanged?.Invoke(taskId);
                    }), ct);
                doneFiles++;
                doneBytes += size;
                SaveProgress(doneFiles, doneBytes);   // 每完成一个文件落一次盘
                Interlocked.Exchange(ref _currentFileBytes, 0);
                ProgressChanged?.Invoke(taskId);
            }
            catch (Exception ex) when (IsNetworkError(ex, ct))
            {
                // 网络类：立刻中止本轮，任务回待传并进入离线停靠，已完成的进度已落盘
                Interlocked.Exchange(ref _currentFileBytes, 0);
                SaveProgress(doneFiles, doneBytes);
                ParkForNetwork(taskId);
                return;
            }
            catch (Exception ex)
            {
                // fail-forward：一个坏文件不卡死整个文件夹
                failures.Add(relPath + " -> " + ex.Message);
            }
        }

        Interlocked.Exchange(ref _currentFileBytes, 0);
        SaveProgress(doneFiles, doneBytes);

        // 7) 收尾
        if (failures.Count == 0)
        {
            await FinishAsync(task, local.Count, totalBytes);
            return;
        }

        if (doneFiles > startDone)
        {
            // 有失败但有进展：清零连续零进展计数，回待传，worker 立刻排下一轮
            SetFailCount(taskId, 0);
            SetStatus(taskId, UploadTaskStatus.Pending);
        }
        else
        {
            var failCount = BumpFailCount(taskId);
            if (failCount >= 3)
                Fail(taskId, $"连续 {failCount} 轮零进展，失败文件示例：{string.Join("; ", failures.Take(5))}");
            else
                BackToPending(taskId);
        }
    }

    /// <summary>全部传完：写唯一一条 MessageType=2 消息 → 广播 → 完成。</summary>
    private async Task FinishAsync(ProjUploadTask task, int totalFiles, long totalBytes)
    {
        await OnUiAsync(async () =>
        {
            if (!_chat.FolderMessageExists(task.ProjectId, task.FolderName))
            {
                var msg = await _chat.AddFolderMessageAsync(task.ProjectId, task.FolderName, task.FolderName,
                    totalBytes, totalFiles);
                await _chat.NotifyNewMessageAsync(task.ProjectId, msg.MessageId);
            }
        });
        SetFailCount(task.UploadTaskId, 0);
        SetStatus(task.UploadTaskId, UploadTaskStatus.Completed);
    }

    // ---------- 状态写库 ----------

    /// <summary>0 待传 → 1 上传中，条件更新；返回 false 表示状态已被别处改掉（暂停/取消）。</summary>
    private bool TryMarkUploading(int taskId)
    {
        return WithDb(db =>
        {
            return db.ProjUploadTasks
                .Where(t => t.UploadTaskId == taskId && t.Status == (int)UploadTaskStatus.Pending)
                .ExecuteUpdate(s => s.SetProperty(t => t.Status, (int)UploadTaskStatus.Uploading)
                                     .SetProperty(t => t.UpdateTime, DateTime.Now)) > 0;
        });
    }

    private void SetStatus(int taskId, UploadTaskStatus status, string? error = null)
    {
        WithDb(db =>
        {
            var t = db.ProjUploadTasks.FirstOrDefault(x => x.UploadTaskId == taskId);
            if (t is null) return;
            t.Status = (int)status;
            t.LastError = error;
            t.UpdateTime = DateTime.Now;
            db.SaveChanges();
        });
        TaskStateChanged?.Invoke(taskId);
    }

    private void SetFailCount(int taskId, int value)
    {
        WithDb(db =>
        {
            db.ProjUploadTasks
                .Where(t => t.UploadTaskId == taskId)
                .ExecuteUpdate(s => s.SetProperty(t => t.FailCount, value));
        });
    }

    private int BumpFailCount(int taskId)
    {
        var row = WithDb(db =>
        {
            return db.ProjUploadTasks.First(t => t.UploadTaskId == taskId);
        });
        var next = (row.FailCount ?? 0) + 1;
        SetFailCount(taskId, next);
        return next;
    }

    private void Fail(int taskId, string error)
    {
        Interlocked.Exchange(ref _currentFileBytes, 0);
        _stopRequested.Remove(taskId);
        SetStatus(taskId, UploadTaskStatus.Failed, error);
    }

    private void BackToPending(int taskId)
    {
        SetStatus(taskId, UploadTaskStatus.Pending);
        _wake.Release();
    }

    /// <summary>服务端不可用：任务回待传并让 worker 停靠，等 OnNetworkRecoveredAsync 或 30 秒兜底。
    /// 不停靠的话 worker 会在下一轮立刻再次失败，形成打服务端的紧循环。</summary>
    private void ParkForNetwork(int taskId)
    {
        _networkDown = true;
        BackToPending(taskId);
    }

    private void OnChatReconnected() => _ = OnNetworkRecoveredAsync();

    /// <summary>网络恢复信号（ChatService.Reconnected → 这里）：解除离线停靠并立刻唤醒 worker。</summary>
    public Task OnNetworkRecoveredAsync()
    {
        _networkDown = false;
        _wake.Release();
        return Task.CompletedTask;
    }

    /// <summary>网络类异常 = 传输层失败或 HttpClient 超时。**不能**把 IOException 归进来：
    /// ChatFileService.PostChunkAsync 对分片偏移冲突（HTTP 409）抛的就是 IOException，
    /// 那是数据状态冲突，应记为单文件失败（fail-forward），而不是整个任务停靠重试。</summary>
    private static bool IsNetworkError(Exception ex, CancellationToken ct) =>
        !ct.IsCancellationRequested && (ex is HttpRequestException || ex is TaskCanceledException);

    // ---------- 基础设施 ----------

    /// <summary>任务表访问：每次新开上下文（无共享状态、线程安全），_dbGate 串行化并发的短写入。</summary>
    private void WithDb(Action<SageLightDbContext> work)
    {
        lock (_dbGate)
        {
            using var db = new SageLightDbContext();
            work(db);
        }
    }

    private T WithDb<T>(Func<SageLightDbContext, T> work)
    {
        lock (_dbGate)
        {
            using var db = new SageLightDbContext();
            return work(db);
        }
    }

    /// <summary>ChatService 持有长生命周期 DbContext，按仓库约定 marshal 回 UI 线程；
    /// 后端直测进程没有 WPF Application（Application.Current == null），此时内联执行。</summary>
    private static async Task OnUiAsync(Func<Task> work)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess()) { await work(); return; }
        await await dispatcher.InvokeAsync(work);
    }

    /// <summary>同步回调的 IProgress：默认的 Progress&lt;T&gt; 会 post 到线程池，
    /// 使状态更新脱离 worker 线程；这里保持同步，状态更新留在 worker 线程上。</summary>
    private sealed class SyncProgress<T> : IProgress<T>
    {
        private readonly Action<T> _handler;
        public SyncProgress(Action<T> handler) => _handler = handler;
        public void Report(T value) => _handler(value);
    }
}
```

（`System.IO` 仍需 using：`Path`/`Directory`/`FileInfo` 用到。）

- [ ] **Step 5: 运行测试确认通过**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ChatUploadManagerTests"
```

Expected: 2 passed（F01 小 3 文件约数秒；F02 用死端口只写库）。若报分片偏移冲突，说明有 QQCPA.exe 在跑 —— `RequireNoAppProcess` 会先失败并给出原因。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Services/UploadTaskSnapshot.cs QQCPA/Services/ChatUploadManager.cs QQCPA.UITests/ChatUploadManagerTests.cs
git commit -m "feat(chat): ChatUploadManager 核心——串行队列、服务端存在性派生续传、单条文件夹消息收尾

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Task 7: ChatUploadManager 控制面（暂停/继续/取消/重试、离线停靠）+ 登录扫描续传

**Files:**
- Modify: `QQCPA/Services/ChatUploadManager.cs`（追加控制面方法）
- Modify: `QQCPA/MainWindow.xaml.cs:78-86`（`MainWindow_Loaded` 里扫描续传）
- Test: `QQCPA.UITests/ChatUploadManagerTests.cs`（追加 F03–F07）

**Interfaces:**
- Consumes: Task 6 的 `RunPassAsync`/`SetStatus`/`_stopRequested`/`_wake`/`TakeNextPending`。
- Produces（面板依赖的精确签名）：
  - `Task ScanAndResumeAsync()`
  - `void Pause(int taskId)`、`void Resume(int taskId)`、`void Cancel(int taskId)`、`void Retry(int taskId)`

- [ ] **Step 1: 写失败的测试**

追加到 `QQCPA.UITests/ChatUploadManagerTests.cs` 类中：

```csharp
    [Fact(DisplayName = "TC-CHATUP-F03 第 8 个文件时暂停：状态=暂停、进度不再增长，继续后自动续到完成且不重传")]
    public async Task Pause_StopsAtFileBoundary_ResumeContinuesWithoutReupload()
    {
        RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        var (src, name, fileCount, bytes) = MakeSourceFolder("ManagerProbeC", 20, 64 * 1024);
        ResetFolder(name);

        try
        {
            using var manager = new ChatUploadManager();
            var taskId = manager.Enqueue(ProjectId, src);

            // 在进度回调里按暂停（回调在 worker 线程上同步触发）
            var pauseRequested = false;
            manager.ProgressChanged += id =>
            {
                if (id != taskId || pauseRequested) return;
                var s = manager.GetSnapshot(taskId);
                if (s is not null && s.Status == UploadTaskStatus.Uploading && s.DoneFiles >= 8)
                {
                    pauseRequested = true;
                    manager.Pause(taskId);
                }
            };

            await WaitForAsync(() => manager.GetSnapshot(taskId)?.Status == UploadTaskStatus.Paused, TimeSpan.FromMinutes(2));
            var paused = manager.GetSnapshot(taskId)!;
            _out.WriteLine($"暂停于 {paused.DoneFiles}/{paused.TotalFiles}");
            Assert.True(paused.DoneFiles is >= 8 and < 20, $"暂停点应在 8..19，实际 {paused.DoneFiles}");

            // 暂停后进度不得再增长（也不得自动恢复）
            var snapshotAtPause = paused.DoneFiles;
            await Task.Delay(1500);
            Assert.Equal(UploadTaskStatus.Paused, manager.GetSnapshot(taskId)!.Status);
            Assert.Equal(snapshotAtPause, manager.GetSnapshot(taskId)!.DoneFiles);

            // 记下一个已上传文件的落盘时间，用于断言「未重传」
            var destDir = Path.Combine(ServerChatRoot, ProjectId.ToString(), name);
            var already = Directory.EnumerateFiles(destDir, "*", SearchOption.AllDirectories).First();
            var writeTimeBefore = File.GetLastWriteTimeUtc(already);

            manager.Resume(taskId);
            var done = await WaitTerminalAsync(manager, taskId, Terminal);
            Assert.Equal(UploadTaskStatus.Completed, done.Status);
            Assert.Equal(fileCount, done.DoneFiles);
            Assert.Equal(bytes, done.DoneBytes);
            Assert.Equal(writeTimeBefore, File.GetLastWriteTimeUtc(already));   // 已传文件未被重传

            using (var db = new SageLightDbContext())
                Assert.Equal(1, db.ProjChatMessages.Count(m => m.GroupId == ProjectId && m.MessageType == 2 && m.FilePath == name));
        }
        finally
        {
            ResetFolder(name);
            try { Directory.Delete(src, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATUP-F04 取消：状态=取消、不再增长、不产生文件夹消息")]
    public async Task Cancel_StopsAndWritesNoFolderMessage()
    {
        RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        var (src, name, _, _) = MakeSourceFolder("ManagerProbeD", 20, 64 * 1024);
        ResetFolder(name);

        try
        {
            using var manager = new ChatUploadManager();
            var taskId = manager.Enqueue(ProjectId, src);
            await WaitForAsync(() => (manager.GetSnapshot(taskId)?.DoneFiles ?? 0) >= 4, TimeSpan.FromMinutes(2));

            manager.Cancel(taskId);
            await WaitForAsync(() => manager.GetSnapshot(taskId)?.Status == UploadTaskStatus.Canceled, TimeSpan.FromSeconds(30));

            var atCancel = manager.GetSnapshot(taskId)!.DoneFiles;
            await Task.Delay(1200);
            Assert.Equal(atCancel, manager.GetSnapshot(taskId)!.DoneFiles);

            using var db = new SageLightDbContext();
            Assert.Equal(0, db.ProjChatMessages.Count(m => m.GroupId == ProjectId && m.MessageType == 2 && m.FilePath == name));
        }
        finally
        {
            ResetFolder(name);
            try { Directory.Delete(src, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATUP-F05 失败路径：源文件夹不存在 / 为空 / 改名")]
    public async Task FailurePaths_SourceMissingOrEmpty()
    {
        RequireNoAppProcess();
        BackendSession.LoginAsTestUser();

        // (a) 存在的空文件夹
        var emptyName = "ManagerProbeE";
        var emptyRoot = Path.Combine(Path.GetTempPath(), "qqcpa-chatup-src", emptyName);
        ResetFolder(emptyName);
        try
        {
            if (Directory.Exists(emptyRoot)) Directory.Delete(emptyRoot, true);
            Directory.CreateDirectory(emptyRoot);
            using var manager = new ChatUploadManager();
            var taskId = manager.Enqueue(ProjectId, emptyRoot);
            var done = await WaitTerminalAsync(manager, taskId, TimeSpan.FromMinutes(2));
            Assert.Equal(UploadTaskStatus.Failed, done.Status);
            Assert.Contains("为空", done.LastError);
        }
        finally
        {
            ResetFolder(emptyName);
            try { Directory.Delete(emptyRoot, true); } catch { }
        }

        // (b) 改名模拟：Enqueue 后把源文件夹移走，任务转失败且 LastError 指明路径
        var (src, name, _, _) = MakeSourceFolder("ManagerProbeF", 2, 512);
        ResetFolder(name);
        var moved = src + "_moved";
        try
        {
            using var blocked = new ChatUploadManager(new ChatFileService("http://localhost:59999"));
            var taskId = blocked.Enqueue(ProjectId, src);
            await WaitForAsync(() => blocked.GetSnapshot(taskId)?.NetworkDown == true, TimeSpan.FromSeconds(30));
            Directory.Move(src, moved);

            using var live = new ChatUploadManager();
            var done = await WaitTerminalAsync(live, taskId, TimeSpan.FromMinutes(2));
            Assert.Equal(UploadTaskStatus.Failed, done.Status);
            Assert.Contains(name, done.LastError);
        }
        finally
        {
            ResetFolder(name);
            try { Directory.Delete(moved, true); } catch { }
            try { Directory.Delete(src, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATUP-F06 重启模拟：Status 强改为 1 的孤儿任务被 ScanAndResumeAsync 重置并续传到完成")]
    public async Task ScanAndResume_ResetsOrphanedUploadingTaskAndCompletes()
    {
        RequireNoAppProcess();
        var user = BackendSession.LoginAsTestUser();
        var (src, name, fileCount, bytes) = MakeSourceFolder("ManagerProbeG", 4, 1024);
        ResetFolder(name);

        try
        {
            // 手工写一行 Status=1（模拟上次进程被杀留下的孤儿任务），完全不经过 Enqueue，避免 worker 抢跑
            int taskId;
            using (var db = new SageLightDbContext())
            {
                var t = new QQCPA.Models.ProjUploadTask
                {
                    ProjectId = ProjectId, SenderId = user.UserId, FolderName = name, SourcePath = src,
                    Status = (int)UploadTaskStatus.Uploading, FailCount = 0,
                    CreateTime = DateTime.Now, UpdateTime = DateTime.Now
                };
                db.ProjUploadTasks.Add(t);
                db.SaveChanges();
                taskId = t.UploadTaskId;
            }

            using var manager = new ChatUploadManager();
            Assert.Equal(UploadTaskStatus.Uploading, manager.GetSnapshot(taskId)!.Status);

            await manager.ScanAndResumeAsync();
            var done = await WaitTerminalAsync(manager, taskId, Terminal);

            Assert.Equal(UploadTaskStatus.Completed, done.Status);
            Assert.Equal(fileCount, done.DoneFiles);
            Assert.Equal(bytes, done.DoneBytes);
            using (var db = new SageLightDbContext())
                Assert.Equal(1, db.ProjChatMessages.Count(m => m.GroupId == ProjectId && m.MessageType == 2 && m.FilePath == name));
        }
        finally
        {
            ResetFolder(name);
            try { Directory.Delete(src, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATUP-F07 断网：静默停在待传且无消息；服务恢复后续传到完成")]
    public async Task Offline_ParksSilently_ThenCompletesAfterRecovery()
    {
        RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        var (src, name, fileCount, bytes) = MakeSourceFolder("ManagerProbeH", 3, 1024);
        ResetFolder(name);

        try
        {
            // 死端口 Manager 代表「FileServer 停机」（测试进程里无法真的停掉在线服务）
            using var offline = new ChatUploadManager(new ChatFileService("http://localhost:59999"));
            var taskId = offline.Enqueue(ProjectId, src);
            await WaitForAsync(() => offline.GetSnapshot(taskId)?.NetworkDown == true, TimeSpan.FromSeconds(30));

            // 停在那里：不抛异常、状态仍是待传、不产生任何消息
            await Task.Delay(1500);
            var parked = offline.GetSnapshot(taskId)!;
            Assert.Equal(UploadTaskStatus.Pending, parked.Status);
            Assert.True(parked.NetworkDown);
            Assert.Contains("网络中断", parked.DisplayText);
            using (var db = new SageLightDbContext())
                Assert.Equal(0, db.ProjChatMessages.Count(m => m.GroupId == ProjectId && m.FilePath == name && m.MessageType == 2));

            // 服务端仍不可用时：恢复信号本身不得抛，也不得让任务「跑起来」
            await offline.OnNetworkRecoveredAsync();
            await Task.Delay(1000);
            Assert.Equal(UploadTaskStatus.Pending, offline.GetSnapshot(taskId)!.Status);

            // 服务恢复（新 Manager 接管同一任务行）→ 续传到完成，只写一条消息
            using var live = new ChatUploadManager();
            await live.OnNetworkRecoveredAsync();
            var done = await WaitTerminalAsync(live, taskId, Terminal);

            Assert.Equal(UploadTaskStatus.Completed, done.Status);
            Assert.Equal(fileCount, done.DoneFiles);
            Assert.Equal(bytes, done.DoneBytes);
            using (var db = new SageLightDbContext())
                Assert.Equal(1, db.ProjChatMessages.Count(m => m.GroupId == ProjectId && m.MessageType == 2 && m.FilePath == name));
        }
        finally
        {
            ResetFolder(name);
            try { Directory.Delete(src, true); } catch { }
        }
    }
```

同文件追加一个测试用的小工具（放在类内部，紧邻 `WaitTerminalAsync`）：

```csharp
    internal static async Task WaitForAsync(Func<bool> cond, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            if (cond()) return;
            await Task.Delay(50);
        }
        throw new TimeoutException($"条件未在 {timeout} 内成立");
    }
```

- [ ] **Step 2: 运行测试确认失败**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ChatUploadManagerTests"
```

Expected: 编译失败 `CS1061: "ChatUploadManager"未包含"Pause"的定义` / `"ScanAndResumeAsync"`。

- [ ] **Step 3: 实现控制面**

在 `QQCPA/Services/ChatUploadManager.cs` 的 `OnNetworkRecoveredAsync` 之前插入：

```csharp
    // ---------- 控制面 ----------

    /// <summary>登录后的全局扫描：把上次进程被杀留下的「1 上传中」孤儿任务重置为「0 待传」并唤醒 worker。
    /// 在 MainWindow_Loaded 调用 —— 登录成功即 new MainWindow()/Show()，这是当前会话已就绪的最早稳定点。</summary>
    public Task ScanAndResumeAsync()
    {
        EnsureWorker();
        var userId = Session.CurrentUser?.UserId;
        if (userId is null or <= 0) return Task.CompletedTask;

        WithDb(db =>
        {
            db.ProjUploadTasks
                .Where(t => t.SenderId == userId && t.Status == (int)UploadTaskStatus.Uploading)
                .ExecuteUpdate(s => s.SetProperty(t => t.Status, (int)UploadTaskStatus.Pending)
                                     .SetProperty(t => t.LastError, (string?)null)
                                     .SetProperty(t => t.UpdateTime, DateTime.Now));
        });

        _wake.Release();
        return Task.CompletedTask;
    }

    /// <summary>用户主动暂停：永不自动恢复。已传文件保留在服务端，续传时靠存在性跳过。</summary>
    public void Pause(int taskId)
    {
        var status = CurrentStatus(taskId);
        if (status is not (UploadTaskStatus.Pending or UploadTaskStatus.Uploading)) return;
        _stopRequested.Add(taskId);   // 先立内存标记，避免边界检查错过
        SetStatus(taskId, UploadTaskStatus.Paused);
    }

    /// <summary>暂停 → 待传并立刻唤醒 worker。</summary>
    public void Resume(int taskId)
    {
        _stopRequested.Remove(taskId);
        if (!TrySetStatus(taskId, UploadTaskStatus.Paused, UploadTaskStatus.Pending)) return;
        _wake.Release();
        TaskStateChanged?.Invoke(taskId);
    }

    /// <summary>失败 → 待传，并清零连续零进展计数。</summary>
    public void Retry(int taskId)
    {
        _stopRequested.Remove(taskId);
        if (!TrySetStatus(taskId, UploadTaskStatus.Failed, UploadTaskStatus.Pending)) return;
        SetFailCount(taskId, 0);
        _wake.Release();
        TaskStateChanged?.Invoke(taskId);
    }

    /// <summary>任何非终态 → 取消。不产生文件夹消息；已上传到服务端的正式文件保留（不删）。</summary>
    public void Cancel(int taskId)
    {
        var status = CurrentStatus(taskId);
        if (status is null or UploadTaskStatus.Completed or UploadTaskStatus.Failed or UploadTaskStatus.Canceled) return;
        _stopRequested.Add(taskId);
        SetStatus(taskId, UploadTaskStatus.Canceled);
    }

    /// <summary>任务不存在时返回 null。投影成 int 再在内存里转枚举：EF 不保证能翻译枚举转换。</summary>
    private UploadTaskStatus? CurrentStatus(int taskId)
    {
        var raw = WithDb(db =>
        {
            return db.ProjUploadTasks.AsNoTracking()
                .Where(t => t.UploadTaskId == taskId)
                .Select(t => (int?)t.Status)
                .FirstOrDefault();
        });
        return raw is null ? null : (UploadTaskStatus)raw.Value;
    }

    /// <summary>只有当前状态等于 expected 才改（避免与 worker 的边界收手互相覆盖）。</summary>
    private bool TrySetStatus(int taskId, UploadTaskStatus expected, UploadTaskStatus next)
    {
        return WithDb(db =>
        {
            return db.ProjUploadTasks
                .Where(t => t.UploadTaskId == taskId && t.Status == (int)expected)
                .ExecuteUpdate(s => s.SetProperty(t => t.Status, (int)next)
                                     .SetProperty(t => t.UpdateTime, DateTime.Now)) > 0;
        });
    }
```

- [ ] **Step 4: 应用接线**

`QQCPA/MainWindow.xaml.cs` 的 `MainWindow_Loaded`，在 `BuildMenuTree();` 之后追加：

```csharp
        // 登录后全局扫描：续传上次进程被杀时留下的上传任务（跨应用重启的断点续传）
        _ = ChatUploadManager.Instance.ScanAndResumeAsync();
```

同文件顶部确认已有 `using QQCPA.Services;`（`AuthService` 已在用，否则补上）。

- [ ] **Step 5: 运行测试确认通过**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ChatUploadManagerTests"
```

Expected: 7 passed（F01–F07）。F03 会真实上传约 1.3 MB / 20 个文件，耗时数十秒。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Services/ChatUploadManager.cs QQCPA/MainWindow.xaml.cs QQCPA.UITests/ChatUploadManagerTests.cs
git commit -m "feat(chat): 上传任务暂停/继续/取消/重试 + 登录扫描续传 + MainWindow 接线

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Task 8: 面板进度区 + 上传文件夹改走 Manager

**Files:**
- Modify: `QQCPA/Controls/ProjectChatPanel.xaml:108-157`（加一行网格 + 进度区）
- Modify: `QQCPA/Controls/ProjectChatPanel.xaml.cs`（订阅 Manager、渲染进度区、Enqueue 取代直传）

**Interfaces:**
- Consumes: `ChatUploadManager.Instance`、`UploadTaskSnapshot`、`UploadTaskStatus`（Task 6/7）。
- Produces: 面板内的进度区（进度条 + 文案 + 暂停/继续/重试/取消按钮）。

- [ ] **Step 1: 加进度区 XAML**

`ProjectChatPanel.xaml` 的 `<Grid.RowDefinitions>` 改成 5 行：

```xml
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
        </Grid.RowDefinitions>
```

在消息列表 `ScrollViewer`（`Grid.Row="2"`）之后、输入区 `Grid` 之前插入：

```xml
        <!-- 上传进度区（仅上传者可见：由 ChatUploadManager 事件驱动） -->
        <Border x:Name="UploadPanel" Grid.Row="3" Background="#FFEDF5FF" BorderBrush="#FFC6DDF5"
                BorderThickness="0,1,0,1" Padding="8,6" Visibility="Collapsed">
            <StackPanel>
                <TextBlock x:Name="UploadText" FontSize="12" Foreground="#FF2E4E6E" TextWrapping="Wrap"/>
                <ProgressBar x:Name="UploadProgress" Height="8" Margin="0,5,0,0" Minimum="0" Maximum="100"/>
                <StackPanel Orientation="Horizontal" Margin="0,6,0,0">
                    <Button x:Name="UploadPauseBtn" Content="暂停" Click="UploadPauseBtn_Click" Padding="10,1" FontSize="11"/>
                    <Button x:Name="UploadResumeBtn" Content="继续" Click="UploadResumeBtn_Click" Padding="10,1" FontSize="11" Margin="6,0,0,0" Visibility="Collapsed"/>
                    <Button x:Name="UploadRetryBtn" Content="重试" Click="UploadRetryBtn_Click" Padding="10,1" FontSize="11" Margin="6,0,0,0" Visibility="Collapsed"/>
                    <Button x:Name="UploadCancelBtn" Content="取消" Click="UploadCancelBtn_Click" Padding="10,1" FontSize="11" Margin="6,0,0,0"/>
                </StackPanel>
            </StackPanel>
        </Border>
```

同时把输入区 `Grid` 的 `Grid.Row="3"` 改为 `Grid.Row="4"`。

- [ ] **Step 2: 接线（订阅、渲染、Enqueue）**

`ProjectChatPanel.xaml.cs`：

1. 字段区（`private bool _canChat;` 之后）追加：

```csharp
    private readonly ChatUploadManager _uploads = ChatUploadManager.Instance;
    private int _activeTaskId;
    private bool _renderQueued;
```

2. 构造器（`_chat.Reconnected += OnReconnected;` 之后）追加：

```csharp
        _uploads.ProgressChanged += OnUploadProgressChanged;
        _uploads.TaskStateChanged += OnUploadTaskStateChanged;
```

3. `OpenProjectAsync` 末尾（`LoadInitial();` 之后）追加：

```csharp
        RenderUploadArea();   // 重开面板能接上后台任务
```

4. 新增事件与渲染：

```csharp
    private void OnUploadProgressChanged(int taskId) => QueueUploadRender();

    private void OnUploadTaskStateChanged(int taskId) => QueueUploadRender();

    /// <summary>上传事件来自后台线程，且每 4MB 会触发一次；合并成一次 BeginInvoke，避免刷爆 UI 线程。</summary>
    private void QueueUploadRender()
    {
        if (_renderQueued) return;
        _renderQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            _renderQueued = false;
            RenderUploadArea();
        }));
    }

    /// <summary>进度区显示本项目第一个未终结的任务（全局串行 ⇒ 最多一个在跑）。</summary>
    private void RenderUploadArea()
    {
        if (_projectId <= 0 || !_canChat)
        {
            UploadPanel.Visibility = Visibility.Collapsed;
            _activeTaskId = 0;
            return;
        }

        var task = _uploads.GetTasksFor(_projectId).FirstOrDefault(t => !t.IsTerminal);
        if (task is null)
        {
            UploadPanel.Visibility = Visibility.Collapsed;
            _activeTaskId = 0;
            return;
        }

        _activeTaskId = task.TaskId;
        UploadPanel.Visibility = Visibility.Visible;
        UploadText.Text = task.DisplayText;
        UploadProgress.Value = task.Percent100;

        var uploading = task.Status == UploadTaskStatus.Uploading;
        var paused = task.Status == UploadTaskStatus.Paused;
        var failed = task.Status == UploadTaskStatus.Failed;
        UploadPauseBtn.Visibility = uploading ? Visibility.Visible : Visibility.Collapsed;
        UploadResumeBtn.Visibility = paused ? Visibility.Visible : Visibility.Collapsed;
        UploadRetryBtn.Visibility = failed ? Visibility.Visible : Visibility.Collapsed;
        UploadCancelBtn.Visibility = failed ? Visibility.Collapsed : Visibility.Visible;
    }

    private void UploadPauseBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTaskId > 0) _uploads.Pause(_activeTaskId);
        RenderUploadArea();
    }

    private void UploadResumeBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTaskId > 0) _uploads.Resume(_activeTaskId);
        RenderUploadArea();
    }

    private void UploadRetryBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTaskId > 0) _uploads.Retry(_activeTaskId);
        RenderUploadArea();
    }

    private void UploadCancelBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTaskId > 0) _uploads.Cancel(_activeTaskId);
        RenderUploadArea();
    }
```

（需要 `using System.Linq;` —— 已有。）

5. `UploadPathsAsync` 改成：文件夹交给 Manager，单文件保持原路：

```csharp
    private async Task UploadPathsAsync(List<string> paths)
    {
        if (_projectId <= 0 || !_canChat || paths.Count == 0) return;
        try
        {
            foreach (var p in paths)
            {
                if (Directory.Exists(p))
                {
                    _uploads.Enqueue(_projectId, p);   // 只写一条任务与一条消息，进度由事件驱动
                    RenderUploadArea();
                }
                else if (File.Exists(p))
                {
                    var name = Path.GetFileName(p);
                    ShowStatus($"上传 {name} ...");
                    await UploadSingleAsync(p, name, name);
                }
            }
            ShowStatus("");
        }
        catch (Exception ex)
        {
            ShowStatus("上传失败: " + ex.Message);
        }
    }
```

6. **删除** `AddFolderMessagesAsync`（第 250–262 行）：逐文件写消息的认知已在 Manager 里收敛，仓库内不得再留第二份。

7. `Panel_Unloaded` 不解绑 Manager 事件（面板与进程同生命周期，且退订会让重开面板丢掉正在跑的任务进度）。

- [ ] **Step 3: 编译并确认没有遗留调用**

```bash
dotnet build QQCPA.sln -v q --nologo
grep -rn "AddFolderMessagesAsync\|UploadFolderAsync" --include=*.cs QQCPA QQCPA.UITests
```

Expected: 构建成功；grep 无输出。

- [ ] **Step 4: 手工冒烟（本机可做的部分）**

启动应用 → 登录 liujw → 项目管理 → 选中一行 → 右侧群聊面板显示。
面板可见性/进度区渲染属折叠容器，本机 UIA 抓不到，因此这一条只做「构建通过 + 启动不崩」的验证：

```bash
"/c/Work/Project/QQCPA/QQCPA/bin/Debug/net9.0-windows/QQCPA.exe" &
sleep 8
tasklist //FI "IMAGENAME eq QQCPA.exe" | head -5
```

Expected: 进程存在（无启动异常对话框）。随后关掉该进程（后续 Task 10 的用例要求没有 QQCPA.exe 在跑）：

```bash
taskkill //IM QQCPA.exe //F
```

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Controls/ProjectChatPanel.xaml QQCPA/Controls/ProjectChatPanel.xaml.cs
git commit -m "feat(chat): 面板新增上传进度区（暂停/继续/取消/重试），上传文件夹改走 ChatUploadManager

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Task 9: 文件夹气泡（MessageType=2）+ 展开文件清单 + 逐个下载

**Files:**
- Create: `QQCPA/Controls/ChatFileItemVm.cs`
- Modify: `QQCPA/Controls/ChatMessageVm.cs`（INPC、`FileCount`、清单与展开态、`FormatSize` 改为委托 `SizeText`）
- Modify: `QQCPA/Controls/ProjectChatPanel.xaml`（两个模板各加一个 `FolderCard`）
- Modify: `QQCPA/Controls/ProjectChatPanel.xaml.cs`（两个按钮处理器）

**Interfaces:**
- Consumes: `ChatFileService.ListFolderFilesAsync/DownloadAsync`（Task 4）。
- Produces: `ChatMessageVm.FolderFiles`（`ObservableCollection<ChatFileItemVm>`）、`IsFolderExpanded`、`FolderFilesVisibility`、`FolderToggleText`、`FolderSummaryText`、`IsFolder`；`ChatFileItemVm.RelativePath/Size/SizeText`。

- [ ] **Step 1: 加 ChatFileItemVm**

`QQCPA/Controls/ChatFileItemVm.cs`：

```csharp
using QQCPA.Helpers;

namespace QQCPA.Controls;

/// <summary>文件夹气泡展开后的清单行。</summary>
public class ChatFileItemVm
{
    public string RelativePath { get; set; } = "";
    public long Size { get; set; }
    public string SizeText => SizeText.Format(Size);
}
```

（`QQCPA.Helpers.SizeText.Format` 接受 `long?`，`long` 隐式转换。）

- [ ] **Step 2: 扩展 ChatMessageVm**

`QQCPA/Controls/ChatMessageVm.cs` 整体替换为：

```csharp
using QQCPA.Helpers;
using QQCPA.Models;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace QQCPA.Controls;

/// <summary>群聊气泡视图模型。文件夹气泡的展开态需要通知 UI，故实现 INotifyPropertyChanged。</summary>
public class ChatMessageVm : INotifyPropertyChanged
{
    public int MessageId { get; set; }
    public bool IsMine { get; set; }
    public string SenderName { get; set; } = "";
    public string Avatar { get; set; } = "?";
    public string TimeText { get; set; } = "";
    public int MessageType { get; set; }     // 0=文本, 1=文件（历史）, 2=文件夹
    public string Content { get; set; } = "";
    public string FileName { get; set; } = "";
    public string FileRelativePath { get; set; } = "";
    public long? FileSize { get; set; }
    public string FileSizeText { get; set; } = "";
    public int? FileCount { get; set; }

    /// <summary>文件夹清单（首次展开时按需拉取，一次取回）。</summary>
    public ObservableCollection<ChatFileItemVm> FolderFiles { get; } = new();

    public bool IsFolder => MessageType == 2;

    /// <summary>文件夹气泡副标题：N 个文件 · 5.7 MB</summary>
    public string FolderSummaryText => $"{FileCount ?? 0} 个文件 · {FileSizeText}";

    private bool _isFolderExpanded;
    public bool IsFolderExpanded
    {
        get => _isFolderExpanded;
        set
        {
            if (_isFolderExpanded == value) return;
            _isFolderExpanded = value;
            Raise(nameof(IsFolderExpanded));
            Raise(nameof(FolderToggleText));
        }
    }

    public string FolderToggleText => _isFolderExpanded ? "收起文件" : "查看文件";

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Raise([CallerMemberName] string name = "") =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public static ChatMessageVm From(ProjChatMessage m, int? currentUserId)
    {
        var senderName = m.SenderName ?? "";
        return new ChatMessageVm
        {
            MessageId = m.MessageId,
            IsMine = currentUserId.HasValue && m.SenderId == currentUserId,
            SenderName = senderName,
            Avatar = senderName.Length > 0 ? senderName.Substring(0, 1) : "?",
            TimeText = m.DateTime?.ToString("MM-dd HH:mm") ?? "",
            MessageType = m.MessageType ?? 0,
            Content = m.MessageContent ?? "",
            FileName = m.FileName ?? "",
            FileRelativePath = m.FilePath ?? "",
            FileSize = m.FileSize,
            FileSizeText = SizeText.Format(m.FileSize),
            FileCount = m.FileCount
        };
    }
}
```

两点说明：
- 私有方法 `FormatSize` 被删除，改由 `QQCPA.Helpers.SizeText.Format` 承担（Task 2 建立的唯一实现）。
- 视图模型**不引用 `System.Windows`**：展开态只暴露 `bool IsFolderExpanded`，显隐交给 XAML 已有的 `dx:BooleanToVisibilityConverter`（资源键 `BoolToVis`）。

- [ ] **Step 3: 加气泡 XAML**

`ProjectChatPanel.xaml`：在 `MineTemplate` 与 `TheirsTemplate` 的 `FileCard` 之后各插入一份 `FolderCard`（两份内容相同，只跟随各自的对齐/底色），并给两份模板各加一个 `MessageType=2` 的 `DataTrigger`。

以 `MineTemplate` 为例，在 `</Grid>`（`FileCard` 的结束标签）之后、`</StackPanel>` 之前插入：

```xml
                            <Grid x:Name="FolderCard" Visibility="Collapsed">
                                <Grid.RowDefinitions>
                                    <RowDefinition Height="Auto"/>
                                    <RowDefinition Height="Auto"/>
                                    <RowDefinition Height="Auto"/>
                                </Grid.RowDefinitions>
                                <StackPanel Orientation="Horizontal" Grid.Row="0">
                                    <TextBlock Text="📁" FontSize="13" Margin="0,0,4,0"/>
                                    <TextBlock Text="{Binding FileName}" FontWeight="SemiBold"
                                               MaxWidth="180" TextTrimming="CharacterEllipsis"/>
                                </StackPanel>
                                <TextBlock Grid.Row="1" Text="{Binding FolderSummaryText}" FontSize="11"
                                           Foreground="#888" Margin="2,2,0,0"/>
                                <StackPanel Grid.Row="2" Margin="0,4,0,0">
                                    <Button Content="{Binding FolderToggleText}" Tag="{Binding}"
                                            Click="FolderToggleBtn_Click" Padding="6,1" FontSize="11"
                                            HorizontalAlignment="Left"/>
                                    <ScrollViewer MaxHeight="180" VerticalScrollBarVisibility="Auto"
                                                  Margin="0,4,0,0"
                                                  Visibility="{Binding IsFolderExpanded, Converter={StaticResource BoolToVis}}">
                                        <ItemsControl ItemsSource="{Binding FolderFiles}">
                                            <ItemsControl.ItemTemplate>
                                                <DataTemplate>
                                                    <Grid Margin="0,1">
                                                        <Grid.ColumnDefinitions>
                                                            <ColumnDefinition Width="*"/>
                                                            <ColumnDefinition Width="Auto"/>
                                                            <ColumnDefinition Width="Auto"/>
                                                        </Grid.ColumnDefinitions>
                                                        <TextBlock Grid.Column="0" Text="{Binding RelativePath}" FontSize="11"
                                                                   MaxWidth="150" TextTrimming="CharacterEllipsis"/>
                                                        <TextBlock Grid.Column="1" Text="{Binding SizeText}" FontSize="10"
                                                                   Foreground="#999" Margin="6,0" VerticalAlignment="Center"/>
                                                        <Button Grid.Column="2" Content="下载" Tag="{Binding}"
                                                                Click="FolderFileDownloadBtn_Click"
                                                                Padding="5,0" FontSize="10"/>
                                                    </Grid>
                                                </DataTemplate>
                                            </ItemsControl.ItemTemplate>
                                        </ItemsControl>
                                    </ScrollViewer>
                                </StackPanel>
                            </Grid>
```

两份模板的 `DataTemplate.Triggers` 都改成：

```xml
            <DataTemplate.Triggers>
                <DataTrigger Binding="{Binding MessageType}" Value="1">
                    <Setter TargetName="Txt" Property="Visibility" Value="Collapsed"/>
                    <Setter TargetName="FileCard" Property="Visibility" Value="Visible"/>
                </DataTrigger>
                <DataTrigger Binding="{Binding MessageType}" Value="2">
                    <Setter TargetName="Txt" Property="Visibility" Value="Collapsed"/>
                    <Setter TargetName="FolderCard" Property="Visibility" Value="Visible"/>
                </DataTrigger>
            </DataTemplate.Triggers>
```

- [ ] **Step 4: 加按钮处理器**

`ProjectChatPanel.xaml.cs`，在 `DownloadBtn_Click` 之后追加：

```csharp
    /// <summary>展开/收起文件夹清单：首次展开按需拉取一次（服务端上限 5 万条，超出由服务端截断）。</summary>
    private async void FolderToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not ChatMessageVm vm) return;
        if (vm.IsFolderExpanded) { vm.IsFolderExpanded = false; return; }

        if (vm.FolderFiles.Count == 0)
        {
            try
            {
                var res = await _file.ListFolderFilesAsync(_projectId, vm.FileRelativePath);
                foreach (var f in res.Files)
                    vm.FolderFiles.Add(new ChatFileItemVm { RelativePath = f.Path, Size = f.Size });
                if (res.Files.Count == 0)
                    vm.FolderFiles.Add(new ChatFileItemVm { RelativePath = "（服务端无文件）", Size = 0 });
                if (res.Truncated)
                    vm.FolderFiles.Add(new ChatFileItemVm { RelativePath = "（仅显示前 5 万个文件）", Size = 0 });
            }
            catch (Exception ex)
            {
                ShowStatus("拉取文件清单失败: " + ex.Message);
                return;
            }
        }
        vm.IsFolderExpanded = true;
    }

    private async void FolderFileDownloadBtn_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not ChatFileItemVm item) return;
        var dlg = new SaveFileDialog { FileName = Path.GetFileName(item.RelativePath) };
        if (dlg.ShowDialog() != true) return;
        try
        {
            await _file.DownloadAsync(_projectId, item.RelativePath, dlg.FileName);
            MessageBox.Show("下载完成", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("下载失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
```

- [ ] **Step 5: 编译**

```bash
dotnet build QQCPA.sln -v q --nologo
```

Expected: 构建成功，无 XAML 绑定/XAML 名称错误。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Controls/ChatFileItemVm.cs QQCPA/Controls/ChatMessageVm.cs QQCPA/Controls/ProjectChatPanel.xaml QQCPA/Controls/ProjectChatPanel.xaml.cs
git commit -m "feat(chat): MessageType=2 文件夹气泡——可展开清单与逐个下载；气泡兼容历史文件消息

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Task 10: 端到端用例（694 文件单条消息 + 幂等 + 兼容）与 UI 层用例

**Files:**
- Test: `QQCPA.UITests/ChatFolderUploadE2ETests.cs`

**Interfaces:**
- Consumes: Task 3–9 的全部产出；`ChatUploadManagerTests` 的 `RequireNoAppProcess/MakeSourceFolder/ResetFolder/WaitTerminalAsync`（同命名空间 `internal static`，直接调用）。

- [ ] **Step 1: 写端到端用例**

新建 `QQCPA.UITests/ChatFolderUploadE2ETests.cs`：

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QQCPA.Controls;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 文件夹上传端到端：源文件夹 → ChatUploadManager → FileServer 落盘 → 群聊恰好一条 MessageType=2 → 往返下载。
///
/// 前置：FileServer 在线、没有 QQCPA.exe 在跑（见 ChatUploadManagerTests.RequireNoAppProcess 的原因）。
/// 副作用：向项目 52987 的群聊写入 1 条文件夹消息并在 C:\QQCPA_ChatFiles\52987\ 下落盘；用例自带清理。
/// </summary>
[Collection("QQCPA Backend")]
public class ChatFolderUploadE2ETests
{
    private const int ProjectId = 52987;
    private const string BigFolderName = "AnimeProductionStudio";
    private const string BigFolder = @"C:\Work\" + BigFolderName;
    private const string ServerChatRoot = @"C:\QQCPA_ChatFiles";
    private static readonly TimeSpan Terminal = TimeSpan.FromMinutes(10);

    private readonly ITestOutputHelper _out;

    public ChatFolderUploadE2ETests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-CHATUP-T1 上传 694 文件：恰好 1 条 MessageType=2，落盘逐字节一致，往返下载一致")]
    public async Task T1_FullFolder_ProducesExactlyOneMessage()
    {
        ChatUploadManagerTests.RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        Assert.True(Directory.Exists(BigFolder), $"源文件夹不存在：{BigFolder}");

        var files = Directory.EnumerateFiles(BigFolder, "*", SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        var srcBytes = files.Sum(f => new FileInfo(f).Length);
        _out.WriteLine($"源：{files.Count} 个文件 / {srcBytes} 字节");

        ChatUploadManagerTests.ResetFolder(BigFolderName);

        // 保留落盘结果供 T4 与手工冒烟复用；每条用例开头都会 ResetFolder，因此不需要 finally 清理
        var chat = new ChatService();
        await chat.EnsureMembersAsync(ProjectId);
        Assert.True(chat.CanAccessProjectChat(ProjectId), "liujw 对项目 52987 无群聊权限");
        await chat.JoinProjectAsync(ProjectId);

        using var manager = new ChatUploadManager();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var taskId = manager.Enqueue(ProjectId, BigFolder);
        var progressLog = new List<int>();
        manager.ProgressChanged += id =>
        {
            var s = manager.GetSnapshot(taskId);
            if (s is not null && s.DoneFiles > 0 && s.DoneFiles % 100 == 0 && !progressLog.Contains(s.DoneFiles))
                progressLog.Add(s.DoneFiles);
        };

        var done = await ChatUploadManagerTests.WaitTerminalAsync(manager, taskId, Terminal);
        _out.WriteLine($"完成于 {sw.Elapsed:mm\\:ss}，状态={done.Status}，进度采样={string.Join(",", progressLog)}");

        Assert.Equal(UploadTaskStatus.Completed, done.Status);
        Assert.Equal(files.Count, done.TotalFiles);
        Assert.Equal(srcBytes, done.TotalBytes);
        Assert.Equal(files.Count, done.DoneFiles);

        // 消息：新增恰好 1 条 MessageType=2，且不产生任何 MessageType=1
        using (var db = new SageLightDbContext())
        {
            var folderMsgs = db.ProjChatMessages.AsNoTracking()
                .Where(m => m.GroupId == ProjectId && m.MessageType == 2 && m.FilePath == BigFolderName).ToList();
            Assert.Single(folderMsgs);
            Assert.Equal(files.Count, folderMsgs[0].FileCount);
            Assert.Equal(srcBytes, folderMsgs[0].FileSize);
            Assert.Null(folderMsgs[0].MessageContent);
            Assert.Equal(BigFolderName, folderMsgs[0].FileName);
            Assert.Equal(0, db.ProjChatMessages.AsNoTracking()
                .Count(m => m.GroupId == ProjectId && m.MessageType == 1 && m.FilePath.StartsWith(BigFolderName)));
        }

        // 服务端落盘：文件清单与总字节与源完全一致
        var destRoot = Path.Combine(ServerChatRoot, ProjectId.ToString(), BigFolderName);
        var destFiles = Directory.EnumerateFiles(destRoot, "*", SearchOption.AllDirectories).ToList();
        static string Rel(string root, string full) => Path.GetRelativePath(root, full).Replace('\\', '/');
        Assert.Equal(
            files.Select(f => Rel(BigFolder, f)).OrderBy(x => x, StringComparer.Ordinal).ToList(),
            destFiles.Select(f => Rel(destRoot, f)).OrderBy(x => x, StringComparer.Ordinal).ToList());
        Assert.Equal(srcBytes, destFiles.Sum(f => new FileInfo(f).Length));

        // 往返下载：挑嵌套最深的文件逐字节比对
        var deepest = files.Select(f => Rel(BigFolder, f))
            .OrderByDescending(p => p.Count(c => c == '/')).First();
        var srcPath = Path.Combine(BigFolder, deepest.Replace('/', Path.DirectorySeparatorChar));
        var tmp = Path.Combine(Path.GetTempPath(), "qqcpa-chatup-" + Guid.NewGuid().ToString("N"),
            Path.GetFileName(deepest));
        await new ChatFileService().DownloadAsync(ProjectId, BigFolderName + "/" + deepest, tmp);
        Assert.True(File.ReadAllBytes(tmp).SequenceEqual(File.ReadAllBytes(srcPath)),
            $"下载内容与源文件不一致：{deepest}");
        try { Directory.Delete(Path.GetDirectoryName(tmp)!, true); } catch { }
    }

    [Fact(DisplayName = "TC-CHATUP-T4 幂等：完成后再 Enqueue 同文件夹 → 零上传、不新增第二条消息")]
    public async Task T4_ReEnqueue_IsIdempotent()
    {
        ChatUploadManagerTests.RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        Assert.True(Directory.Exists(BigFolder), $"源文件夹不存在：{BigFolder}");

        var files = Directory.EnumerateFiles(BigFolder, "*", SearchOption.AllDirectories).ToList();
        var srcBytes = files.Sum(f => new FileInfo(f).Length);

        // 先跑到「已完成」状态（若服务端已完整存在，这一轮就是零上传的快速收尾）
        using var manager = new ChatUploadManager();
        var first = await ChatUploadManagerTests.WaitTerminalAsync(manager, manager.Enqueue(ProjectId, BigFolder), Terminal);
        Assert.Equal(UploadTaskStatus.Completed, first.Status);
        Assert.Equal(files.Count, first.DoneFiles);

        using (var db = new SageLightDbContext())
            Assert.Equal(1, db.ProjChatMessages.Count(m => m.GroupId == ProjectId && m.MessageType == 2 && m.FilePath == BigFolderName));

        // 抽样记下服务端落盘时间，用于断言「未重传」
        var destRoot = Path.Combine(ServerChatRoot, ProjectId.ToString(), BigFolderName);
        var sample = Directory.EnumerateFiles(destRoot, "*", SearchOption.AllDirectories).First();
        var before = File.GetLastWriteTimeUtc(sample);

        var second = await ChatUploadManagerTests.WaitTerminalAsync(manager, manager.Enqueue(ProjectId, BigFolder), Terminal);
        _out.WriteLine($"第二轮状态={second.Status} DoneFiles={second.DoneFiles}/{second.TotalFiles}");

        Assert.Equal(UploadTaskStatus.Completed, second.Status);
        Assert.Equal(files.Count, second.DoneFiles);
        Assert.Equal(srcBytes, second.DoneBytes);
        Assert.Equal(before, File.GetLastWriteTimeUtc(sample));   // 未重传
        using (var db = new SageLightDbContext())
            Assert.Equal(1, db.ProjChatMessages.Count(m => m.GroupId == ProjectId && m.MessageType == 2 && m.FilePath == BigFolderName));
    }

    [Fact(DisplayName = "TC-CHATUP-T8 兼容：历史 MessageType=1 消息仍可渲染与下载")]
    public async Task T8_LegacyFileMessage_StillRendersAndDownloads()
    {
        BackendSession.LoginAsTestUser();
        const string prefix = "LegacyCompat";
        var dir = Path.Combine(ServerChatRoot, ProjectId.ToString(), prefix);
        Directory.CreateDirectory(dir);
        var rel = prefix + "/legacy.txt";
        var body = System.Text.Encoding.UTF8.GetBytes("legacy");   // 6 字节
        File.WriteAllBytes(Path.Combine(dir, "legacy.txt"), body);

        var chat = new ChatService();
        using (var db = new SageLightDbContext())
            db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath == rel).ExecuteDelete();

        try
        {
            var msg = await chat.AddFileMessageAsync(ProjectId, "legacy.txt", rel, body.Length);
            var vm = ChatMessageVm.From(msg, Session.CurrentUser!.UserId);
            Assert.Equal(1, vm.MessageType);
            Assert.False(vm.IsFolder);
            Assert.Equal("legacy.txt", vm.FileName);
            Assert.Equal("6 B", vm.FileSizeText);

            var tmp = Path.Combine(Path.GetTempPath(), "qqcpa-chatup-legacy-" + Guid.NewGuid().ToString("N"), "legacy.txt");
            await new ChatFileService().DownloadAsync(ProjectId, rel, tmp);
            Assert.True(File.ReadAllBytes(tmp).SequenceEqual(body));
            try { Directory.Delete(Path.GetDirectoryName(tmp)!, true); } catch { }
        }
        finally
        {
            using (var db = new SageLightDbContext())
                db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath == rel).ExecuteDelete();
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    // ---- UI 层：本机不可自动化，如实标注 Skip（不假装跑通） ----

    [Fact(Skip = "本机为 RDP 会话，无法注入合成输入（SendInput 被拒/SetCursorPos 返回 False），" +
                 "且 ProjectChatPanel 初始 Visibility=Collapsed 时在 UIA 树中是无子元素的空壳，" +
                 "无法点「上传文件夹」按钮或驱动原生文件夹对话框；需交互式桌面会话执行。",
          DisplayName = "TC-CHATUP-UI1 点「上传文件夹」→ 进度区出现 → 传完出现单条文件夹气泡")]
    public void UI1_UploadFolderButton_ShowsProgressThenSingleBubble() { }

    [Fact(Skip = "同上：文件夹气泡的「查看文件」展开与逐行下载均需要点击，本机无法注入合成输入；" +
                 "需交互式桌面会话执行。",
          DisplayName = "TC-CHATUP-UI2 文件夹气泡「查看文件」展开清单并逐个下载")]
    public void UI2_FolderBubble_ExpandAndDownload() { }
}
```

- [ ] **Step 2: 运行端到端用例**

```bash
taskkill //IM QQCPA.exe //F 2>/dev/null; curl -s http://localhost:5000/healthz
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ChatFolderUploadE2ETests" -l "console;verbosity=detailed"
```

Expected: `TC-CHATUP-T1` / `T4` / `T8` 通过，`UI1` / `UI2` 显示为 skipped。
T1 输出里记录耗时（预期 10–60 秒；每完成一个文件一次单行 UPDATE 是主要开销）。

- [ ] **Step 3: 跑一遍全部新增后端用例，确认互不干扰**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~Chat|FullyQualifiedName~ProjUploadTaskMapping"
```

Expected: 全部通过（`ProjUploadTaskMappingTests` 2 + `ChatUploadEndpointTests` 2 + `ChatFileServiceTests` 3 + `ChatFolderMessageTests` 1 + `ChatUploadManagerTests` 7 + `ChatFolderUploadE2ETests` 3 通过 + 2 skipped）。

- [ ] **Step 4: 跑完整测试套件，确认与应用夹具集合互不干扰**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj -l "console;verbosity=normal"
```

Expected: 无新增失败；`QQCPA Backend` 与 `QQCPA App` 集合不同时运行（`DisableParallelization = true`）。
若出现分片偏移冲突之类的偶发失败，说明两个集合并行跑了 —— 此时追加 `QQCPA.UITests/xunit.runner.json`：

```json
{
  "$schema": "https://xunit.net/schema/current/xunit.runner.schema.json",
  "parallelizeTestCollections": false
}
```

并在 `QQCPA.UITests.csproj` 里加：

```xml
  <ItemGroup>
    <None Include="xunit.runner.json" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
```

- [ ] **Step 5: 提交**

```bash
git add QQCPA.UITests/ChatFolderUploadE2ETests.cs
git commit -m "test(chat): 文件夹上传端到端——694 文件单条消息、幂等、历史文件消息兼容 + UI 层 Skip 用例

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## 完成后的手工验证清单（交互式桌面会话）

自动化覆盖不到的部分，交给人在有物理桌面/非 RDP 会话时确认：

1. 登录 liujw → 项目管理 → 选中项目 → 右侧出现群聊面板。
2. 点「上传文件夹」选 `C:\Work\AnimeProductionStudio`：面板下方出现进度区，文案形如 `AnimeProductionStudio · 173/694 个文件 · 5.7/23.1 MB (25%)`，进度条随之上行。
3. 上传中点「暂停」→ 文案变「已暂停」、按钮变「继续/取消」；点「继续」→ 续到完成，**已传文件不重传**。
4. 传完后群聊里出现**一条** 📁 气泡，标题 `AnimeProductionStudio`、副标题 `694 个文件 · 23.1 MB`；点「查看文件」展开清单，逐行「下载」可用。
5. 上传中途把 FileServer 停掉 → 进度区显示「网络中断，等待恢复…」，不弹窗；重新起服务 → 自动续传完成。
6. 上传中途强杀 QQCPA.exe → 重开应用并登录 → 进度区自动接上上次进度并续传完成。
