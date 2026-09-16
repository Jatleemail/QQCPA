# 项目群聊 · 文件夹上传重构（单条消息 + 进度条 + 跨重启断点续传）— 设计文档

日期：2026-09-13
状态：已由用户确认（架构 / 状态机与续传算法 / 契约与测试 三节逐一核准）
前置文档：`docs/superpowers/specs/2026-08-28-project-chat-design.md`（项目群聊原始设计）

## 1. 目标

现状（2026-09-13 实测）：在 `ProjectListPage` 右侧群聊面板点「上传文件夹」上传 `C:\Work\AnimeProductionStudio`（694 文件 / 23.07 MB），
会为**每个文件**写一条 `Proj_ChatMessage(MessageType=1)`，产生 694 条消息；上传过程中无进度显示；
中断后需重新点一次上传，且没有任何续传编排。

本次改动要解决三点：

1. 上传文件夹时，群聊里**只产生一条**文件夹消息，不再逐文件发消息。
2. 上传过程中在面板内显示**进度条**。
3. 上传支持**断点续传**：意外中断（断网 / FileServer 不可用 / 应用被杀）后，网络恢复即**自动**继续上传未完成的文件。

## 2. 已确认的产品决策

| 议题 | 决策 | 理由 |
|---|---|---|
| 续传的存活边界 | **跨应用重启**都要自动续传 | 用户明确要求；因此需要持久化任务表 |
| 进度可见范围 | **仅上传者可见**；文件夹消息在**全部传完时**才落库广播 | 其他成员不必看到中间态；无新增进度广播事件 |
| 单个文件的下载入口 | 文件夹气泡内**可展开文件清单，逐个下载** | 保留现状能力，避免功能回退；复用现有下载端点 |
| 续传触发时机 | **登录后全局扫描** + **面板内显示进度** | 用户要求最完整形态；进度需要面板承载 |
| 停止的口子 | 面板内提供**暂停 / 继续 / 取消**（失败态另有「重试」） | 后台自动重试的任务必须可控 |
| 全局并发 | 同一时刻只跑**一个**上传任务，其余排队 | 避免带宽争抢，进度展示简单 |
| 续传真相源 | **服务端文件存在性派生**（方案 C） | 单一真相源、无状态漂移、天然幂等，见 §8 |

## 3. 关键约束（无法绕过，需在 UI 上向用户说明）

1. **续传必须在同一台机器的同一路径下进行**。任务记录里存的是本地绝对路径 `SourcePath`，本地文件无法被自动搬运。
   换机器、或源文件夹被改名/删除 → 任务转 `失败` 并在 `LastError` 中给出明确路径。
2. **不做多机协作**：任务归属发起人（`SenderID`），只有发起人本人登录后才续传。
3. **不做多任务并发**：串行执行，排队中的任务状态为 `待传`。

## 4. 总体架构

### 4.1 改动前的问题（职责散落三处）

「文件夹上传」的认知散落在三处：`ProjectChatPanel.UploadPathsAsync`（判断路径类型）、
`ChatFileService.UploadFolderAsync`（遍历上传）、`ProjectChatPanel.AddFolderMessagesAsync`（逐文件写消息）。
三者互相不知道对方，导致“逐文件发消息”这种行为无从收敛，也无处安放续传状态。

### 4.2 改动后

| 组件 | 类型 | 职责 |
|---|---|---|
| `QQCPA/Services/ChatUploadManager.cs` | 新增，单例 | **唯一**懂“文件夹怎么续传”的地方：任务队列、串行执行、退避重试、进度计算、生命周期落盘 |
| `QQCPA/Models/ProjUploadTask.cs` | 新增 | 任务持久化实体 + `SageLightDbContext` 映射 |
| `database/project-chat-upload-task.sql` | 新增 | 建 `Proj_UploadTask`；给 `Proj_ChatMessage` 加 `FileCount` 列（幂等脚本） |
| `QQCPA/Controls/ProjectChatPanel.xaml(.cs)` | 改动 | 退化为**视图 + 发起**：选目录 → 交给 Manager；订阅事件画进度条与暂停/继续/取消；新增 `MessageType=2` 气泡模板 |
| `QQCPA/Services/ChatFileService.cs` | 改动 | 移出文件夹编排循环；新增 `GetExistingAsync`、`ListFolderFilesAsync` |
| `QQCPA/MainWindow.xaml.cs` | 改动 | 在 `MainWindow_Loaded`（`Loaded += MainWindow_Loaded`）里调 `ChatUploadManager.ScanAndResumeAsync()`——登录成功即 `new MainWindow(); main.Show()`，这是当前会话已就绪的最早稳定点 |
| `QQCPA.FileServer/Program.cs`、`ChatUploadService.cs` | 改动 | 新增 2 个只读端点（批量存在性、列目录文件） |

### 4.3 依赖方向与线程约定

```
ProjectChatPanel ──► ChatUploadManager ──► { ChatFileService, ChatService, SageLightDbContext }
```

- Manager **不引用任何 WPF 控件类型**，通过事件与面板解耦；面板按 `projectId` 过滤事件。
- HTTP 走异步线程；**延续仓库既有约定，DbContext 访问 marshal 回 UI 线程**（`Application.Current.Dispatcher.InvokeAsync`），
  只有落盘的短写入回 UI 线程，且仅在“每完成一个文件 / 状态变更”时发生。

## 5. 数据库设计（DB-first，幂等脚本）

脚本：`database/project-chat-upload-task.sql`，写法沿用 `database/project-chat-create.sql`（`IF OBJECT_ID(...) IS NULL`、无物理外键、列注释）。

### 5.1 Proj_UploadTask（新建）

```sql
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
        DoneFiles    INT NULL,
        DoneBytes    BIGINT NULL,
        FailCount    INT NULL,                  -- 连续零进展轮数
        LastError    NVARCHAR(1000) NULL,
        CreateTime   DATETIME NOT NULL,
        UpdateTime   DATETIME NULL
    );
    CREATE NONCLUSTERED INDEX IX_Proj_UploadTask_Pending ON dbo.Proj_UploadTask (SenderID, Status);
END
GO
```

### 5.2 Proj_ChatMessage 加列

```sql
IF COL_LENGTH(N'dbo.Proj_ChatMessage', N'FileCount') IS NULL
    ALTER TABLE dbo.Proj_ChatMessage ADD FileCount INT NULL;   -- MessageType=2 文件夹消息用
GO
```

`MessageType` 语义扩展为 `0=文本, 1=文件（历史数据）, 2=文件夹`。

## 6. 服务端改动（QQCPA.FileServer）

### 6.1 `ChatUploadService` 新增两个只读方法

- `IReadOnlyList<string> GetExisting(int projectId, IEnumerable<string> relPaths)` — 逐条判定最终文件是否存在。
- `IReadOnlyList<(string Path, long Size)> ListFiles(int projectId, string prefix, int max)` — 列举 `chatRoot/<projectId>/<prefix>/**` 下的常规文件。

### 6.2 新增端点

| 端点 | 请求 | 响应 | 说明 |
|---|---|---|---|
| `POST /api/chat/upload/exists` | `{ projectId, paths[] }` | `{ existing[], invalid[] }` | **只回已存在的路径**，响应体小。非法路径（`SanitizeRelativePath` 抛异常）不参与判定、原样进 `invalid` 并返回 200——避免一条坏路径把整批打成 400 从而卡死续传；客户端把 `invalid` 记为单文件失败。`paths` 超 20000 条 → 400 |
| `GET /api/chat/upload/folder?projectId=&prefix=` | — | `{ files: [{ path, size }], truncated }` | 供文件夹气泡展开文件清单。前缀不存在 → `files: []`（**不返回 404**，面板处理更简单）。上限 50000 条，超出 `truncated=true` |

两个端点均复用 `ChatUploadService.SanitizeRelativePath`，`..` 段被拒 → 目录穿越防护与现有端点一致。

## 7. 客户端 API

### 7.1 `ChatFileService`

```csharp
Task<HashSet<string>> GetExistingAsync(int projectId, IReadOnlyList<string> relPaths, CancellationToken ct)
Task<List<(string Path, long Size)>> ListFolderFilesAsync(int projectId, string prefix, CancellationToken ct)
```

- **删除** `UploadFolderAsync`：文件夹编排搬到 Manager。仓库内唯一调用方是面板，一并改掉，不留双份认知。
- `UploadFileAsync` 保持不变（已含 init → status → 分片 → complete 的**单文件**断点续传，`ct` 已贯穿）。

### 7.2 `ChatUploadManager`（单例）

```csharp
event Action<int> ProgressChanged;     // taskId
event Action<int> TaskStateChanged;    // taskId

void Enqueue(int projectId, string sourcePath);      // 去重键 (ProjectID, SenderID, FolderName)
Task ScanAndResumeAsync();                           // 登录后调用
void Pause(int taskId);  void Resume(int taskId);  void Cancel(int taskId);  void Retry(int taskId);
Task OnNetworkRecoveredAsync();                      // ChatService.Reconnected → 这里
IReadOnlyList<UploadTaskSnapshot> GetTasksFor(int projectId);
```

`Enqueue` 去重语义：若已存在同键的**非终态**任务，不新建，直接复用它并置 `0 待传`（用户重复点“上传文件夹”不会产生第二条任务，也不会产生第二条消息）。

## 8. 任务状态机与续传算法

### 8.1 状态机

| 状态 | 含义 | 进入方式 |
|---|---|---|
| `0 待传` | 排队，可被 worker 取走 | `Enqueue`；网络恢复；暂停后「继续」；失败后「重试」；**登录扫描时把 `1` 重置为 `0`**（上次进程被杀的孤儿任务） |
| `1 上传中` | 正被 worker 执行 | worker 取到任务 |
| `2 暂停` | 用户主动，**永不自动恢复** | 面板「暂停」 |
| `3 完成` / `4 失败` / `5 取消` | 终态 | 见 §8.2 收尾 / §8.3 |

- `1 → 0`：服务端不可用（网络断 / FileServer 停机）→ 释放 worker，等恢复信号。
- `1 → 4`：源文件夹不存在或为空；或**连续 3 轮零进展**（`FailCount ≥ 3`）。
- `2 → 0`：用户「继续」。`4 → 0`：用户「重试」。任何非终态 → `5`：用户「取消」。

### 8.2 续传一轮（pass）

1. 校验 `SourcePath`：不存在 → `4 失败`，`LastError=源文件夹不存在或被移动: <path>`；枚举后文件数为 0 → `4 失败`，`LastError=源文件夹为空`。
2. 枚举本地文件：`Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)`，按 `StringComparer.OrdinalIgnoreCase` 排序（与现状一致，保证同一文件夹的处理顺序稳定）。
3. `GetExistingAsync(projectId, paths)` **一次批量请求**问服务端哪些已存在 → `existingSet`。
   响应中的 `invalid` 路径（服务端拒绝的非法相对路径）直接归入本轮失败集（fail-forward），不因此中断整轮。
4. `doneFiles / doneBytes` = `existingSet` 的数量与字节和（**派生，不累加**）→ 落盘。
   派生而非累加的意义：用户中途往源文件夹里加过文件也能正确收敛，且不会因重复计数而漂移。
5. `pending = 本地文件 − existingSet`；为空 → 直接跳到第 7 步收尾。
6. 逐个上传 `pending`：
   - 每个文件调 `UploadFileAsync`（自带分片级续传：半个文件也能接着传）。
   - 每完成一个文件：`doneFiles++ / doneBytes += size` 并**落一次盘**（单行 `UPDATE`，694 次可接受）。
   - **网络类异常**（`HttpRequestException` / 请求超时）→ 立刻**中止本轮**，任务回 `0 待传`，已完成的进度已落盘。
   - **其它异常**（IO / 权限 / 磁盘满 / 服务端 4xx）→ 记入本轮失败集，**继续下一个文件**（fail-forward：不因一个坏文件卡死整个文件夹）。
   - 每个文件之间检查暂停 / 取消标志 → 协作式退出。
7. 收尾：
   - `pending` 全部成功 → 写**唯一一条** `MessageType=2` 消息 → `NotifyNewMessageAsync` 广播 → `3 完成`。
   - 有失败**但有进展** → `FailCount = 0`，回 `0 待传`，立刻排下一轮继续传剩下的。
   - **零进展**（`doneFiles` 未变）→ `FailCount++`，满 3 次转 `4 失败`（`LastError` 记前 5 个失败文件与原因）。

### 8.3 三个必须做对的细节

1. **消息幂等**：写文件夹消息前，先查 `Proj_ChatMessage` 是否已有 `GroupID + MessageType=2 + FilePath=<文件夹前缀>` 的行，有则跳过。
   防御「暂停后重跑」「多轮竞态」写出两条。
2. **进度语义**：`Percent = (doneBytes + 当前文件已传字节) / totalBytes`。
   若续传时发现源文件夹总字节已变（用户增删过文件），用本轮重算值**覆盖** `TotalBytes`，保证百分比不越界。
   面板文案：`AnimeProductionStudio · 173/694 个文件 · 5.7/23.1 MB (25%)`。
3. **恢复信号两条腿**：
   - 主路：`ChatService.Reconnected`（已有无限重连策略）→ `manager.OnNetworkRecoveredAsync()`。
   - 兜底：每 30 秒检查一次「存在 `0 待传` 任务 且 当前无运行任务」才启动。不做高频轮询。
   - 进度双态：运行态在 Manager 内存（含**当前文件已传字节**，用于平滑百分比）；持久态在任务表。
     持久态**只记已完成文件**的 `DoneFiles/DoneBytes`——每完成一个文件落一次盘，另有 10 秒定时器把最新已完成计数补落一次；
     当前文件的 in-flight 字节**只存在于内存**，不写库（即使写了，下一轮第 4 步也会用服务端存在性重新派生覆盖）。
     重启后面板显示的是持久态，不会跳回 0，也不会显示超出实际完成量的进度。

## 9. 消息与 UI

### 9.1 `MessageType=2` 文件夹消息字段

| 列 | 值 |
|---|---|
| `GroupID` | projectId |
| `SenderID` / `SenderName` | 发起人（与文本消息一致） |
| `MessageType` | `2` |
| `MessageContent` | `null` |
| `FileName` | 文件夹名，如 `AnimeProductionStudio` |
| `FilePath` | 文件夹相对前缀，如 `AnimeProductionStudio`（**不带尾部斜杠**） |
| `FileSize` | 文件夹总字节 |
| `FileCount` | 文件数量（新列） |
| `DateTime` / `IsRead` / `IsDelivered` | 与文本消息一致 |

### 9.2 面板 UI

- **进度区**（输入区上方，`ChatUploadManager` 事件驱动）：
  进度条 + `文件夹名 · 173/694 个文件 · 5.7/23.1 MB (25%)` + 按钮「暂停」「取消」；
  暂停态显示「继续」「取消」；失败态显示原因 + 「重试」「取消」。
  网络不可用时叠加一行「网络中断，等待恢复…」（**不弹窗**，后台任务不打扰）。
- **文件夹气泡模板**（`MessageType=2`，左右两侧各一份，与现有 `MineTemplate`/`TheirsTemplate` 同构）：
  显示文件夹名、`N 个文件`、总大小；「查看文件」展开后按需调 `ListFolderFilesAsync` 拉清单，
  每行列 `相对路径 + 大小 + 下载`（复用现有 `DownloadAsync` 与 `DownloadBtn_Click`）；清单一次取回（无分页），
  超过服务端上限时按 §6.2 的 `truncated` 提示“仅显示前 5 万个文件”。
- 面板打开时：`manager.GetTasksFor(projectId)` 有非终态任务 → 直接渲染进度区（**重开面板能接上后台任务**）。
- 历史 `MessageType=1` 消息的气泡与下载保持不变（向后兼容）。

## 10. 错误处理与用户可见性

| 情形 | 表现 |
|---|---|
| 网络中断 | 进度区「网络中断，等待恢复…」，任务留 `0 待传`，恢复后自动继续，不弹窗 |
| 任务失败 | 进度区显示「上传失败：<LastError>」+「重试」「取消」 |
| 部分文件失败但有进展 | 不打扰，收尾显示「N 个文件失败」（清单 = 服务端差集，运行时算） |
| 暂停 / 继续 / 取消 | 状态落盘；暂停与取消**重启后不自动复活** |
| 源文件夹被删/改名 | `4 失败` + `LastError` 指明路径 |
| 用户取消 | 不产生文件夹消息；**已上传到服务端的正式文件保留**（不删）；`_temp` 分片保留（见 §13） |

## 11. 前置清理（实施前一次性执行）

上次测试（2026-09-13）写入的 694 条逐文件消息与落盘文件需先清掉，让后续“落盘一致性”断言从干净基线开始：

```sql
DELETE FROM Proj_ChatMessage WHERE GroupID = 52987 AND FilePath LIKE 'AnimeProductionStudio/%';
DELETE FROM Proj_MessageReadStatus WHERE GroupID = 52987;   -- 连带已读记录
```

并删除目录 `C:\QQCPA_ChatFiles\52987\AnimeProductionStudio` 与 `C:\QQCPA_ChatFiles\_temp\*.part`。

## 12. 测试与验证

仓库无单元测试项目，验证沿用既有两种手段（见 `QQCPA.UITests/`）。

### 12.1 后端直测（xUnit + `BackendSession`，主战场）

| 用例 | 断言 |
|---|---|
| **T1 单条消息** | 上传 694 文件 → 该群新增**恰好 1 条** `MessageType=2`，`FileCount=694`、`FileSize`=源总字节；服务端落盘逐文件、逐字节与源一致（复用上一轮已验证的比对方式） |
| **T2 续传** | 进度到第 200 个文件时在 `ProgressChanged` 回调里调 `Pause` → 断言 `2 暂停` 且 `DoneFiles=200`；`Resume` → 自动续到完成；**已传文件未被重传**（抽样比对服务端文件 `LastWriteTime` 未变） |
| **T3 断网恢复** | FileServer 停机 → `Enqueue` → 任务静默停在 `0 待传`、不抛异常、无消息产生 → 起服务 → `OnNetworkRecoveredAsync` → 完成 |
| **T4 幂等** | 完成后再 `Enqueue` 同文件夹 → `/exists` 全命中、零上传、**不新增第二条消息** |
| **T5 暂停 / 取消** | 暂停后 `DoneFiles` 不再增长且不自动恢复；取消后状态=5 且不产生文件夹消息 |
| **T6 失败路径** | 源文件夹改名 → `4 失败` 且 `LastError` 含该路径；空文件夹 → `4 失败` |
| **T7 重启模拟** | 中途把 `Status` 强改为 `1`（模拟进程被杀）→ `ScanAndResumeAsync` → 重置为 `0` 并续传到完成 |
| **T8 兼容** | 历史 `MessageType=1` 消息仍能正常渲染与下载（`DownloadAsync` 路径未变） |

T1 的 694 文件端到端已在上一次验证中跑通（4 秒 / 无残留分片 / 无目录穿越），本次沿用同一套比对断言。

### 12.2 UI 层（FlaUI）— 能力边界需如实标注

本机（RDP 会话）**无法注入合成输入**（`SendInput` 被拒、`SetCursorPos` 返回 False），且折叠的 WPF 容器在 UIA 树中是无子元素的空壳
（实测 `SearchPanel`、`ProjectChatPanel` 均如此），因此：

- **可自动化**：面板打开后能查到进度区元素、`MessageType=2` 气泡模板已实例化。
- **本机不可自动化（需交互式桌面会话执行）**：点「上传文件夹」按钮、驱动原生文件夹对话框、展开文件清单。
  这些写成用例并在测试文件中以 `Skip` + 原因标注，**不假装跑通**。

## 13. 非目标（YAGNI）

- 打包 zip 下载整个文件夹。（**2026-09-16 追记**：整文件夹下载已以**目录**形态落地——保留相对路径结构、
  文件级与文件内续传，见 §16 与 §14.5–§14.7；**zip 形态仍不做**，理由是断点续传要求打包产物在服务端可寻址，
  要么物化到磁盘（双倍占用 + 需清理策略），要么每次 Range 请求重打包（顺序不确定，zip 元数据会漂移）。）
- 多机 / 多人协同续传（任务严格归属发起人，且依赖本地路径）。
- 多任务并发上传（全局串行）。
- 上传任务的优先级、限速、断点分片的自动过期清理。
- 群聊内文件夹消息的“删除/重命名”等管理操作。

## 14. 已知遗留问题

1. `_temp/*.part` 临时分片不会自动过期清理：被取消或长期失败的任务会留下分片占磁盘。需要时另做清理策略（或服务端定时任务）。
2. 源文件夹在本机路径固定：换机器登录同一账号时任务会转失败并提示，需用户重新发起。
3. `Proj_UploadTask` 无“归档”机制：终态任务行会累积（单行很小，暂不处理）。
4. **同名文件夹会合并，第二个文件夹不产生气泡**：文件夹在项目内以**前缀**（`FilePath` = 文件夹名）标识，
   消息判重也因此只认 `GroupID + MessageType=2 + FilePath`（**不含 `SenderID`**，见 §8.3.1），
   而任务去重键是 `(ProjectID, SenderID, FolderName)`（§7 / `Enqueue`）——两者的粒度不一致。
   因此上传**第二个源路径不同、叶子名相同**的文件夹时（同一用户：`D:\A\Photos` 传过之后再传 `E:\B\Photos`；
   跨用户同理，用户 B 在同一个项目里传同名文件夹），服务端按前缀合并进同一个目录，`FinishAsync`
   查到该前缀已有消息便跳过 → **一条新气泡都不产生**，而文件已经并进第一个文件夹的气泡里，上传者不会被告知。
   这与服务端按前缀存盘的布局（`C:\QQCPA_ChatFiles\{projectId}\{prefix}`）是一致的，故**不打算改判重键**：
   任何基于任务键的判重都会让“重复上传同一个文件夹”再写一条消息，破坏 §12 的幂等要求。
   需要在 UI 上规避时，让用户先把源文件夹改名再传（改名即换前缀，会得到独立的气泡与目录）。
5. **下载的「已完成」只比长度、不比内容哈希**：目标目录里若已有一个与服务端清单**同名同长**的文件，
   会被判为已完成而跳过。服务端文件被同名同长内容替换过时（例如重新上传了一份长度恰好相同的不同内容），
   本地会留下旧内容且永远不刷新。与上传侧 `exists` 判定（同样只认路径、不认内容）是同一取舍；
   要根治需引入内容摘要（服务端清单加哈希字段），当前不做。
6. **下载中断后 `.part` 留在目标目录**：与上传侧第 1 条（`_temp/*.part` 不自动清理）同类。
   下载侧的 `.part` 放在目标目录内（`<文件全名>.part`）而非集中临时目录，好处是续传状态与成果同处一地、
   用户直接删掉即从头再来；代价是中断过的目录里会看到半截文件。不做自动过期清理。
7. **文件内续传依赖服务端开 Range**：`enableRangeProcessing` 未开时，服务端会忽略 `Range` 而回 200 全量。
   客户端据此判定「服务端不支持续传」并**截断重写**该文件（而不是追加），因此**不会写坏文件，但会退化成
   整文件重下**；**文件级跳过不受影响**（那一步根本不发请求）。这条降级路径有专门用例覆盖
   （客户端三个响应分支各一条），避免"服务端换回旧版本"时静默产生内容错乱的文件。

## 15. 实现期修正（Δ）

1. **任务表访问不 marshal 到 UI 线程**：spec §4.3 的意图是避免长生命周期 `DbContext` 跨线程。任务表每次操作**新建** `SageLightDbContext`（独立连接、无共享状态）并用 `_dbGate` 串行化，等价安全且无需 Dispatcher；消息落库仍经 `ChatService` 的共享上下文，因此仍 marshal 回 UI 线程（无 `Application.Current` 时内联执行，供后端直测使用）。
2. **去掉 spec §8.3.3 的 10 秒定时进度补落盘**：每完成一个文件已经写库，该定时器不提供额外信息。兜底改由 worker 等待信号的 30 秒超时承担（顺带做离线重试）。
3. **新增全局 `_networkDown` 停靠**：spec §8.1 只说「1 → 0 后等恢复信号」。若不加停靠，worker 取回任务后会立刻再次失败，形成紧循环打服务端。改为：网络类异常 → `_networkDown = true` → worker 停靠，由 `OnNetworkRecoveredAsync()` 或 30 秒超时解除。
4. **`ChatUploadManager` 可注入依赖**：`public ChatUploadManager(ChatFileService? fileService = null, ChatService? chatService = null)`，`Instance` 为单例。测试需要把 `ChatFileService` 指向一个死端口来构造「服务端不可用」场景。
5. **新增 `QQCPA/Helpers/SizeText.cs`**：进度文本（`5.7/23.1 MB`）与气泡文件大小（`5.7 MB`）原本会在两处各写一份格式化逻辑。
6. **新增测试集合 `QQCPA Backend`**（`DisableParallelization = true`）：见上面 Global Constraints 的进程互斥说明。
7. **`ChatUploadManager` 实现 `IDisposable`**（spec §7.2 未列）：应用里的单例随进程存活、无需释放，但直测必须在用例结束停止 worker——否则每个用例留下的 worker 会继续轮询 `Proj_UploadTask`，抢走后续用例创建的任务，制造随机失败。

以本计划为准

## 16. 后续追加：文件夹整体下载（2026-09-16）

本节在原计划实施完成后追加，描述与上传侧对称的反向能力。

文件夹气泡（`MessageType=2`，左右两侧模板均有）标题行新增「下载」按钮：选一个目标目录后按原相对路径
整包落盘到 `<所选目录>/<文件夹名>/...`，支持断点续传。实现沿用上传侧的哲学——**「哪些已完成」不落库、
每轮从目标目录派生**：长度与清单一致的文件直接跳过（不发请求），半截文件走 `.part` + HTTP Range 续传，
校验长度无误后原子改名就位，故目标目录下要么没有该文件、要么是完整文件。

因此**没有**暂停/继续按钮与任务落库：中断（取消 / 断网 / 关掉应用）后再点一次「下载」选同一目录即续上。
这与上传侧形成有意的不对称——上传任务需要跨重启自动接上（长耗时且发起人有预期），下载则由用户手势触发即可。

配套要点：

- 进度区与上传区同处第 3 行的 `ProgressArea` 容器内，可同时显示、互不挤占。`Grid.Row` 由该容器承担：
  `StackPanel` 忽略子元素的 `Grid.Row`，把行号留在子元素上是无意义的（渲染用例 `TC-PANEL-R10`/`TC-PANEL-R01`
  覆盖了这一契约）。
- 服务端 `/api/chat/files/{projectId}/{**path}` 开了 `enableRangeProcessing`，这是文件内续传的前提；
  缺失时的降级行为见 §14.7。
- 同一 `(目标目录, 前缀)` 的并发下载由下载器内的静态守卫拒绝并抛 `InvalidOperationException`，
  守卫在 `finally` 释放（**含取消路径**）。必要性：面板每次导航都会重建，同一目录可能被先后两个面板各点
  一次，两个 run 同时写同一个 `.part` 会写出坏文件。
- 目标路径解析由客户端独立再判一次越界（`..`、盘符段、并兜底校验结果仍在目标目录之下）。清单虽已由服务端
  `SanitizeRelativePath` 处理过，本机落盘不把安全托付给对端。
