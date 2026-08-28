# 项目群聊（类微信）+ 分块断点续传上传 — 设计文档

日期：2026-08-28
状态：已由用户确认（设计分区逐一核准，`继续执行` 表示批准进入实施规划）

## 1. 目标

在 `QQCPA/Views/ProjectManagement/ProjectListPage.xaml` 中，为每个项目提供类似微信的群聊：

1. 点击列表中的一行项目（选中）后，列表**右侧**显示该项目的群聊面板。
2. 每个项目创建后默认有一个聊天群组；**有权限看到该项目的用户**都能参与发言。
3. 群聊模仿微信群聊样式（气泡消息、头像、名字、时间；自己靠右、他人靠左）。
4. 支持文字消息、上传**文件**和**文件夹**（支持拖拽到对话框上传），**不支持语音**。大文件与文件夹自动支持**断点续传**。
5. 聊天文字与文件记录全部**落库**。

## 2. 总体架构

两个进程协作：

| 进程 | 职责 |
|---|---|
| **QQCPA.FileServer**（现有 FTP 服务，改造） | 保留 FTP(21)；新增 **Kestrel HTTP + SignalR**（端口 5000）：分块上传/断点续传端点、文件下载端点、`ProjectChatHub` 推送中心 |
| **QQCPA**（WPF 客户端） | `ProjectListPage` 右侧新增聊天面板；新增 `ChatService`（SignalR 客户端 + 成员/消息读写）与 `ChatFileService`（分块上传客户端）；消息/成员经 `SageLightDbContext` 直接写本地 SQL Server |

**数据写入约定：客户端直接写库。** 沿用现有模式（`FileService.UploadToFolderAsync` 上传后即写 `File_Management`）。服务器端不持有数据库连接。

**消息实时链路（事件通知模式）：**
1. 发送方客户端将消息写入 `Proj_ChatMessage`。
2. 发送方调用 Hub `NotifyNewMessage(projectId, messageId)`。
3. Hub 向组 `project-{projectId}` 广播 `MessageAdded(projectId, messageId)`。
4. 其他在线客户端收到通知后，按 `messageId` 从库读取该消息并追加渲染。

Hub 只作通知中继，不承载消息内容 → 服务器无需数据库、无伪造内容风险（可伪造的仅是"有新消息"信号，接收端仍以库内数据为准）。

## 3. 数据库设计（新建表，DB-first）

当前 `Proj_ChatMessage`、`Proj_GroupMembers`、`Proj_MessageReadStatus` 三张表**在库中不存在**（已实测），EF 模型已存在。需手工 `CREATE TABLE`，并与模型对齐。

### 3.1 Proj_GroupMembers（成员关系，GroupId==ProjectId）

```sql
CREATE TABLE [dbo].[Proj_GroupMembers] (
    [GroupMemberID] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    [ProjectID]     INT NULL,          -- 实际即 GroupId
    [UserID]        INT NULL,
    [IsEdit]        BIT NULL,
    [IsRead]        BIT NULL,
    [RoleID]        INT NULL
);
```

对应 EF 模型 `ProjGroupMember`（`[Table("Proj_GroupMembers")]`，Key=`GroupMemberId`，`[Column("ProjectID")] ProjectId`）。无需改模型。

### 3.2 Proj_ChatMessage（聊天记录，含文件消息）

```sql
CREATE TABLE [dbo].[Proj_ChatMessage] (
    [MessageID]      INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    [GroupID]        INT NULL,          -- 即 ProjectID
    [SenderID]       INT NULL,
    [SenderName]     NVARCHAR(50) NULL,
    [ReceiverID]     INT NULL,
    [MessageContent] NVARCHAR(MAX) NULL, -- 文本消息内容；文件消息可为空
    [MessageType]    INT NULL,           -- 0=文本, 1=文件
    [DateTime]       DATETIME NULL,
    [FileName]       NVARCHAR(500) NULL, -- 文件消息：展示名
    [FilePath]       NVARCHAR(500) NULL, -- 文件消息：服务器相对路径（相对聊天文件根）
    [FileSize]       BIGINT NULL,        -- 新增列：文件大小（字节）
    [IsRead]         BIT NULL,
    [IsDelivered]    BIT NULL
);
```

对应 EF 模型 `ProjChatMessage`。**需在模型中新增**：

```csharp
/// <summary>文件消息大小（字节），文本消息为 null</summary>
public long? FileSize { get; set; }
```

其余属性与模型一致，无其他改动。

### 3.3 Proj_MessageReadStatus（已读记录）

```sql
CREATE TABLE [dbo].[Proj_MessageReadStatus] (
    [MessageReadStatusID] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    [MessageID]           INT NULL,
    [GroupID]             INT NULL,
    [UserID]              INT NULL,
    [ReadAtTime]          DATETIME NULL
);
```

对应 EF 模型 `ProjMessageReadStatus`。无需改模型。

> 建表脚本落地位置：仓库新增 `database/project-chat-create.sql`（参考仓库既有脚本约定；如无目录则新建）。不接入 EF 迁移。

## 4. 服务器端：QQCPA.FileServer 改造

### 4.1 宿主改造

`Program.cs` 从 `Host.CreateDefaultBuilder`（Generic Host）改为 **ASP.NET Core `WebApplication`**，同一进程内同时运行：

- **FTP 服务**：FubarDev 注册方式不变，启动时手动 `IFtpServerHost.StartAsync()`（Kestrel 启动前或启动中拉起，端口 21）。
- **Kestrel**：`builder.WebHost.UseUrls("http://0.0.0.0:5000")`。
- **SignalR**：`builder.Services.AddSignalR()` + CORS 允许任意来源（内网工具，WPF 客户端不受 CORS 限制，仅预留）。

新增 NuGet：`Microsoft.AspNetCore.SignalR`（`WebApplication`/Minimal API 由 `Microsoft.NET.Sdk.Web` 提供）。

`QQCPA.FileServer.csproj` 的 `<Project Sdk>` 改为 `Microsoft.NET.Sdk.Web`（`OutputType` 保持 Exe 亦可，Web SDK 自动输出可执行）。

### 4.2 聊天文件存储

根目录 `C:\QQCPA_ChatFiles\{projectId}\{relativePath}`（相对路径含子目录层级）。文件落盘后不写 `File_Management`（聊天文件记录在 `Proj_ChatMessage`），与知识库 `File_Management` 解耦。

### 4.3 分块上传端点（Minimal API）

`uploadId` 采用**确定性**算法：`SHA256(projectId|relativePath|totalSize)` 的十六进制前 32 位。同一文件重传映射同一 `uploadId` → 断点续传跨客户端重启仍有效。

临时文件：`{chatRoot}\_temp\{uploadId}.part`。

| 端点 | 请求 | 响应 | 说明 |
|---|---|---|---|
| `POST /api/chat/upload/init` | JSON `{projectId, relativePath, fileName, totalSize}` | `{uploadId, tempSize}` | 幂等。若已存在 `.part` 且大小合理则复用；否则重建。`tempSize`=已传字节数 |
| `GET /api/chat/upload/status?uploadId=` | — | `{uploadId, tempSize, totalSize, complete}` | 断点续传查询起点 |
| `POST /api/chat/upload/chunk` | 表单 `uploadId, offset` + 原始字节 | `{received}` | 追加到 `{uploadId}.part`；`offset` 为起始字节偏移（校验 = 当前文件大小，防乱序/重复） |
| `POST /api/chat/upload/complete` | JSON `{uploadId, projectId, relativePath}` | `{path, size}` | 校验 `.part` 大小 == `totalSize` → 移动到 `C:\QQCPA_ChatFiles\{projectId}\{relativePath}`（自动建子目录），返回 `path`（**相对聊天文件根的相对路径**，即 `relativePath`）；大小不符则 400 |
| `GET /api/chat/files/{projectId}/{**path}` | — | 文件流 | 下载端点，`path` 为文件相对路径 |

边界处理：
- `init` 时若 `.part` 已存在但文件已损坏/超长，删除重建（以 `totalSize` 为准）。
- `complete` 后删除 `.part`；启动/定时清理孤儿 `.part`（可后续补充，不在首版强制）。
- 上传端点不做身份校验（内网信任，与 FTP 固定账号同策略）；可选后续加共享密钥。

### 4.4 SignalR Hub：`ProjectChatHub`

| 方法（客户端→服务器） | 参数 | 行为 |
|---|---|---|
| `JoinProject` | `int projectId` | `Groups.AddToGroupAsync(ConnectionId, "project-"+projectId)` |
| `LeaveProject` | `int projectId` | 移出组 |
| `NotifyNewMessage` | `(int projectId, int messageId)` | 广播 `MessageAdded(projectId, messageId)` 给组内全部连接（含发送方） |

- 组名 `project-{projectId}`，即客户端先 Join 再收广播。
- Hub 不写库、不校验成员（成员校验在客户端；见 §6）。

## 5. 客户端：分块上传（ChatFileService）

新增 `QQCPA/Services/ChatFileService.cs`，封装 HTTP 上传。核心逻辑：

```
UploadFileAsync(projectId, relativePath, localPath, progress, ct):
  totalSize = FileInfo.Length
  uploadId = sha256(projectId|relativePath|totalSize)
  status   = GET status(uploadId)          # 断点续传：已传字节数
  offset   = status.tempSize
  循环 [offset, totalSize) 每次取 min(4MB, 剩余):
     POST chunk(uploadId, offset, bytes)
     offset += n; progress(offset/totalSize)
  path = POST complete(uploadId, projectId, relativePath)   # path == relativePath
  落库 Proj_ChatMessage(type=1, FileName, FilePath=path, FileSize, ...)  # FilePath 存相对路径
  hub.NotifyNewMessage(projectId, messageId)
```

- **分块大小**：4MB（对齐 `File_ChunkSize`=4194304）。
- **文件夹**：递归枚举文件，每个文件 `relativePath` = 相对文件夹根的路径（含子目录），独立走上传链路，各自成为一条文件消息。
- **进度**：`IProgress<(int currentFile, int totalFiles, double percent)>`，UI 绑定进度条/百分比。
- **取消/失败**：`CancellationToken` 支持；任一分块失败抛出，已传部分保留在服务器 `.part`，下次重传自动续传。
- 上传完成后本地打开文件消息卡片，可触发下载（`GET /api/chat/files/...` → `SaveFileDialog`）。

## 6. 客户端：成员与权限（双重校验 + 自动同步）

**自动同步**：首次打开某项目群聊时，把项目关联人写入 `Proj_GroupMembers`（不存在才插入）：

- 来源字段：`ProjBaseInfo.SalesUserId`（业务员，int?）、`PmuserId`（项目经理，int?）、`AssistantUserIds`（助理，string，逗号分隔多值）、`ReaderId`（读者，string，可能逗号分隔多值）、`EditorId`（编辑，string，可能逗号分隔多值）。字符串字段按逗号拆分后逐个转 int，跳过非数字段。
- 角色映射 `RoleId`：有则复用项目成员既有 RoleId 语义；无特别要求时可为空。

**双重校验**（决定是否允许进入群聊）：

```
可进群聊 = (isAdmin = LoginName=="admin") ||
           (Session.HasPermission("003") 且 当前用户在 Proj_GroupMembers 中)
```

不满足 → 面板显示"您没有该项目的群聊权限"，不加载消息、不连 Hub。

## 7. 客户端：聊天面板 UI

### 7.1 布局接入（ProjectListPage.xaml）

根 Grid（现有 3 列 `Auto/Auto/*`）右侧追加：

```xml
<ColumnDefinition Width="Auto"/>   <!-- GridSplitter -->
<ColumnDefinition Width="380" MinWidth="300" MaxWidth="700"/>  <!-- 聊天面板 -->
```

- `GridSplitter`（竖线，可拖拽调宽）。
- **显示时机**：面板常驻右侧；选中项目行后加载该项目的聊天（`CurrentItemChanged` 事件挂到 `ProjectGridView`）。未选中/无权限时显示占位提示。
- 聊天面板用 `Visibility` 控制；默认隐藏，选中项目后显示。

### 7.2 面板结构（新 UserControl：`ProjectChatPanel`）

```
┌────────────────────────────────────────┐
│ 头部：项目名称 + 成员数  ▲ 收起按钮        │
├────────────────────────────────────────┤
│ 消息列表（ScrollViewer，自动滚到底）      │
│  ├ 气泡(他人): [头像首字] 名字  时间     │
│  │             白色气泡「消息内容/文件卡」│
│  └ 气泡(自己):  时间  名字 [头像首字]     │
│                 蓝色气泡「消息内容/文件卡」│
├────────────────────────────────────────┤
│ 输入区：多行 TextBox + [发送] 按钮        │
│        [上传文件] [上传文件夹]            │
└────────────────────────────────────────┘
```

- **消息渲染**：`ItemsControl` + `DataTemplate`，绑定 `ObservableCollection<ChatMessageVm>`；用转换器（发送者==当前用户 → 靠右/蓝泡，否则靠左/白泡）。
- **头像**：圆形 `Border` + 姓名首字（不加载图片头像，简化）。
- **文件消息**：文件卡片（类型图标 + 文件名 + 相对路径 + 大小 + "下载" 按钮）。
- **拖拽上传**：面板 `AllowDrop=true`，`DragEnter` 显示拖拽覆盖层，`Drop` 解析 `e.Data.GetData(DataFormats.FileDrop)` 得到文件/文件夹列表 → 文件夹递归、文件直传，全部进 `ChatFileService` 队列（并发上限 2，避免打满）。
- **分页**：首次加载最近 50 条；滚动到顶部触发加载更早 50 条（`MessageID` 倒序）。
- **已读**：打开面板时把他人消息写 `Proj_MessageReadStatus`（`ReadAtTime=now`），简单去重（同 message+user 不重复插）。
- **实时**：`ChatService` 连接 `http://localhost:5000/chatHub`，进入当前项目组，收到 `MessageAdded` → 按 messageId 查库追加（按 MessageId 去重）。

### 7.3 服务类

- `ChatService`（单例/页面级）：Hub 连接管理（重连策略）、`EnsureMember(projectId)`、`LoadMessages(projectId, page)`、`SendText(...)`、`MarkRead(...)`、成员计数。
- `ChatFileService`：§5 分块上传客户端。
- 配置：`App.config` `<add key="ChatServerUrl" value="http://localhost:5000"/>`。

### 7.4 新增依赖

- `QQCPA.csproj`：`Microsoft.AspNetCore.SignalR.Client`。
- `QQCPA.FileServer.csproj`：`Microsoft.AspNetCore.SignalR`；SDK 改 `Microsoft.NET.Sdk.Web`。

## 8. 消息类型与数据库落库字段

| MessageType | 内容 | MessageContent | FileName/FilePath/FileSize |
|---|---|---|---|
| 0 | 文本 | 文本内容 | 空 |
| 1 | 文件/文件夹内文件 | 空 | 文件名 / 服务器相对路径 / 字节数 |

文件夹上传不额外建"文件夹消息"——每个文件独立成一条 type=1 消息，文件卡展示 `relativePath`（含子目录）即可呈现目录结构。

## 9. 实时性（SignalR 流程）

1. 面板加载项目 → `JoinProject(projectId)`。
2. 发送文本/文件：本地写库 → 本地追加渲染 → `NotifyNewMessage(projectId, messageId)`。
3. 其他在线成员收到 `MessageAdded` → 按 messageId 从库读取（含文件元数据）→ 追加渲染。
4. 连接断开：Hub 自动重连（`WithAutomaticReconnect`），重连后重新 `JoinProject` 并增量拉取漏掉的消息（以本地最大 MessageId 为起点拉取）。
5. 离线成员下次打开面板时从库加载最近消息，天然一致（消息库为唯一事实源）。

## 10. 错误处理与边界

- **FileServer 未启动**：Hub 连接失败 / 上传请求超时 → 面板顶部横幅提示"聊天服务未连接"，上传按钮禁用；不崩溃。
- **上传中断**：任一分块失败 → 抛异常、UI 显示失败文件；服务端 `.part` 保留，重试自动断点续传。
- **成员为空/无权限**：面板占位提示，不加载聊天。
- **消息顺序**：以 `DateTime`/`MessageId` 排序；实时追加按 MessageId 去重，防重复渲染。
- **并发上传**：客户端上传队列并发上限 2。
- **文件过大**：FileSize 用 `long`（BIGINT），支持 >2GB 文件（修复 FileService 中 int 溢出问题在聊天链路上的重演）。
- **SQL 注入/路径穿越**：下载与上传的 `relativePath` 服务端做路径规范化校验（拒绝 `..`、非法字符），仅允许落在 `C:\QQCPA_ChatFiles\{projectId}\` 下。

## 11. 配置清单

| 位置 | 项 | 值 |
|---|---|---|
| QQCPA/App.config | `ChatServerUrl` | `http://localhost:5000` |
| QQCPA.FileServer/appsettings.json | `Chat:RootPath` | `C:\QQCPA_ChatFiles` |
| QQCPA.FileServer/appsettings.json | `Kestrel`/URLs | `http://0.0.0.0:5000` |
| QQCPA.FileServer/appsettings.json | `FtpServer:*` | 不变 |

## 12. 测试与验证

1. **建表**：执行 `database/project-chat-create.sql`，`sqlcmd` 验证 3 表存在、列对齐 EF 模型。
2. **FileServer**：启动后验证 FTP(21) 仍可用、`GET /api/chat/upload/status` 探活；用 `curl` 跑 init→chunk→complete 冒烟。
3. **断点续传**：上传一个大文件（>8MB，跨多个 4MB 块），中途终止客户端进程，重启后重传同一文件，确认 `tempSize` 非 0 且续传成功、`complete` 后文件校验一致（SHA256 比对）。
4. **文件夹上传**：拖入含子目录的文件夹，确认每条文件消息的 `relativePath` 正确、服务器目录结构一致。
5. **UI**：`admin/Eqqcpa165` 登录（模块 003 权限 + 系统管理员），选中项目行 → 右侧面板出现；发文字、传文件、拖拽文件夹，气泡样式与微信一致；双客户端互发确认实时性。
6. **权限**：用仅模块 003 权限、但不属于该项目成员的账号验证"无权限"提示；用项目关联账号验证自动进成员。
7. **回归**：`dotnet build QQCPA/QQCPA.csproj` 0 错误；既有 UI 自动化冒烟（见记忆 [[qqcpa-ui-verification]]：admin/Eqqcpa165、模块 003→003002）确保 ProjectListPage 原有功能不回归。

## 13. 非目标（YAGNI）

- 不做语音、图片/表情/视频消息（仅文本+文件）。
- 不做文件打包下载（zip）——每个文件独立下载。
- 不做未读红点/角标（仅记录已读时间）。
- 上传端点不做复杂鉴权（内网信任，同 FTP 策略）。
- 不做消息撤回/编辑/@提醒/搜索。

## 14. 涉及文件清单

| 文件 | 动作 |
|---|---|
| `database/project-chat-create.sql` | 新增（3 张表 + FileSize 列） |
| `QQCPA/Models/ProjChatMessage.cs` | 修改（加 `FileSize` 属性） |
| `QQCPA.FileServer/QQCPA.FileServer.csproj` | 修改（SDK→Web，加 SignalR 包） |
| `QQCPA.FileServer/Program.cs` | 改造（WebApplication 宿主 + 端点 + Hub） |
| `QQCPA.FileServer/appsettings.json` | 修改（Chat:RootPath、URLs） |
| `QQCPA.FileServer/ProjectChatHub.cs` | 新增 |
| `QQCPA/Services/ChatService.cs` | 新增 |
| `QQCPA/Services/ChatFileService.cs` | 新增 |
| `QQCPA/Controls/ProjectChatPanel.xaml(.cs)` | 新增（聊天面板 UserControl） |
| `QQCPA/Views/ProjectManagement/ProjectListPage.xaml(.cs)` | 修改（右侧面板布局 + 选中事件 + 接入服务） |
| `QQCPA/App.config` | 修改（ChatServerUrl） |
| `QQCPA/QQCPA.csproj` | 修改（SignalR.Client 包） |
