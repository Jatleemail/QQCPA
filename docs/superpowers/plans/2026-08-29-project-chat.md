# 项目群聊 + 分块断点续传上传 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在 ProjectListPage 中为每个项目提供类微信群聊（文字 + 文件/文件夹拖拽上传 + 断点续传），聊天与文件记录落库，并支持实时推送。

**Architecture:** 两个进程协作。QQCPA.FileServer（FTP 服务）改造为同时承载 Kestrel HTTP + SignalR：提供分块上传/断点续传/下载端点与 `ProjectChatHub` 推送中心。WPF 客户端 `ProjectListPage` 右侧新增聊天面板，消息/成员经 `SageLightDbContext` 直接写本地 SQL Server；发送方落库后经 Hub 广播通知，接收方按 messageId 从库增量读取。成员采用"项目关联人自动同步 + 模块 003 权限"双重校验。

**Tech Stack:** WPF (net9.0-windows, DevExpress 26.1), EF Core 9 + SQL Server, ASP.NET Core Minimal API + SignalR (net9.0), FluentFTP (保留), FubarDev.FtpServer 3.1.2。

**Spec:** `docs/superpowers/specs/2026-08-28-project-chat-design.md`

## Global Constraints

- 数据库连接：`Server=localhost;Database=sagelightdb;User Id=sa;Password=1qaz!QAZ;TrustServerCertificate=True`（App.config 与 FileServer 需可访问）。
- 验证方式遵循仓库既有惯例：`dotnet build` + `sqlcmd` + `curl` + 手动/FlaUI 冒烟。**仓库无单元测试项目，不新建测试项目**。
- 分支：`fix/system-mgmt-p0-alignment`（当前分支，所有 commit 在此）。
- 分块大小固定 4MB（`ChatFileService.ChunkSize` / `4194304`）。
- 聊天文件根：`C:\QQCPA_ChatFiles\{projectId}\{relativePath}`；临时分片：`C:\QQCPA_ChatFiles\_temp\{uploadId}.part`。
- 服务端 HTTP 监听 `http://0.0.0.0:5000`；FTP 保持端口 21。
- 消息类型：`MessageType` 0=文本, 1=文件。
- 路径安全：所有相对路径经 `SanitizeRelativePath` 规范化（拒绝 `..`），仅允许落在聊天根内。
- 命名/注释风格跟随现有代码（中文注释，`/// <summary>`）。

## File Structure

| 文件 | 动作 | 职责 |
|---|---|---|
| `database/project-chat-create.sql` | 新建 | 3 张表 DDL |
| `QQCPA/Models/ProjChatMessage.cs` | 修改 | 新增 `FileSize` 属性 |
| `QQCPA.FileServer/QQCPA.FileServer.csproj` | 修改 | SDK→Web，加 SignalR 包 |
| `QQCPA.FileServer/Program.cs` | 改写 | WebApplication 宿主 + 端点 + Hub 映射 |
| `QQCPA.FileServer/appsettings.json` | 修改 | 加 `Chat:RootPath` |
| `QQCPA.FileServer/ChatUploadService.cs` | 新建 | 分块上传存储逻辑（与 HTTP 解耦） |
| `QQCPA.FileServer/ProjectChatHub.cs` | 新建 | SignalR Hub（入组/通知） |
| `QQCPA/Services/ChatService.cs` | 新建 | 成员/消息/已读/Hub 客户端 |
| `QQCPA/Services/ChatFileService.cs` | 新建 | 分块上传/下载 HTTP 客户端 |
| `QQCPA/Controls/ChatMessageVm.cs` | 新建 | 气泡视图模型 + 模板选择器 |
| `QQCPA/Controls/ProjectChatPanel.xaml` | 新建 | 群聊面板 XAML |
| `QQCPA/Controls/ProjectChatPanel.xaml.cs` | 新建 | 面板逻辑（消息/上传/拖拽/实时） |
| `QQCPA/Views/ProjectManagement/ProjectListPage.xaml` | 修改 | 加右侧列 + GridSplitter + 面板 |
| `QQCPA/Views/ProjectManagement/ProjectListPage.xaml.cs` | 修改 | 选中事件接入面板 |
| `QQCPA/App.config` | 修改 | 加 `ChatServerUrl` |
| `QQCPA/QQCPA.csproj` | 修改 | 加 SignalR.Client 包 |

---

## Task 1: 数据库建表（proj 群聊 3 张表）

**Files:**
- Create: `database/project-chat-create.sql`

**Interfaces:**
- Produces: SQL Server 表 `Proj_GroupMembers`, `Proj_ChatMessage`, `Proj_MessageReadStatus`（列与 EF 模型 `ProjGroupMember`/`ProjChatMessage`/`ProjMessageReadStatus` 对齐，`Proj_ChatMessage` 含新增 `FileSize BIGINT`）。

- [ ] **Step 1: 创建 `database/` 目录并写入 DDL 脚本**

```sql
-- 项目群聊 数据库结构（2026-08-29）
-- 对应 EF 模型 ProjGroupMember / ProjChatMessage / ProjMessageReadStatus
-- 表不存在才创建（幂等），列与模型 [Table]/[Column] 一致。

IF OBJECT_ID(N'dbo.Proj_GroupMembers', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Proj_GroupMembers (
        GroupMemberID INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ProjectID     INT NULL,          -- 实际即 GroupId
        UserID        INT NULL,
        IsEdit        BIT NULL,
        IsRead        BIT NULL,
        RoleID        INT NULL
    );
    CREATE NONCLUSTERED INDEX IX_Proj_GroupMembers_Project ON dbo.Proj_GroupMembers (ProjectID, UserID);
END
GO

IF OBJECT_ID(N'dbo.Proj_ChatMessage', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Proj_ChatMessage (
        MessageID      INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        GroupID        INT NULL,          -- 即 ProjectID
        SenderID       INT NULL,
        SenderName     NVARCHAR(50) NULL,
        ReceiverID     INT NULL,
        MessageContent NVARCHAR(MAX) NULL, -- 文本消息内容；文件消息为空
        MessageType    INT NULL,           -- 0=文本, 1=文件
        [DateTime]     DATETIME NULL,
        FileName       NVARCHAR(500) NULL, -- 文件消息：展示名
        FilePath       NVARCHAR(500) NULL, -- 文件消息：相对聊天文件根的相对路径
        FileSize       BIGINT NULL,        -- 文件大小（字节）
        IsRead         BIT NULL,
        IsDelivered    BIT NULL
    );
    CREATE NONCLUSTERED INDEX IX_Proj_ChatMessage_GroupID ON dbo.Proj_ChatMessage (GroupID, MessageID);
END
GO

IF OBJECT_ID(N'dbo.Proj_MessageReadStatus', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Proj_MessageReadStatus (
        MessageReadStatusID INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        MessageID           INT NULL,
        GroupID             INT NULL,
        UserID              INT NULL,
        ReadAtTime          DATETIME NULL
    );
    CREATE NONCLUSTERED INDEX IX_Proj_MessageReadStatus_Group ON dbo.Proj_MessageReadStatus (GroupID, UserID);
END
GO
```

- [ ] **Step 2: 执行脚本并验证表存在**

Run:
```bash
cd "C:/Work/Project/QQCPA"
sqlcmd -S localhost -U sa -P "1qaz!QAZ" -d sagelightdb -i database/project-chat-create.sql
sqlcmd -S localhost -U sa -P "1qaz!QAZ" -d sagelightdb -Q "SELECT name FROM sys.tables WHERE name IN ('Proj_GroupMembers','Proj_ChatMessage','Proj_MessageReadStatus') ORDER BY name"
```
Expected: 三行表名，无报错。

- [ ] **Step 3: 验证 `Proj_ChatMessage` 含 `FileSize` 列**

Run:
```bash
sqlcmd -S localhost -U sa -P "1qaz!QAZ" -d sagelightdb -Q "SELECT COLUMN_NAME, DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME='Proj_ChatMessage' AND COLUMN_NAME='FileSize'"
```
Expected: 一行 `FileSize  bigint`。

- [ ] **Step 4: Commit**

```bash
cd "C:/Work/Project/QQCPA"
git add database/project-chat-create.sql
git commit -m "db(chat): 新增项目群聊 3 张表（Proj_GroupMembers/Proj_ChatMessage/Proj_MessageReadStatus）"
```

---

## Task 2: EF 模型 `ProjChatMessage` 加 `FileSize`

**Files:**
- Modify: `QQCPA/Models/ProjChatMessage.cs`

**Interfaces:**
- Consumes: Task 1 建表（含 `FileSize BIGINT` 列）。
- Produces: `ProjChatMessage.FileSize`（`long?`）供 ChatService 写入文件消息。

- [ ] **Step 1: 新增 `FileSize` 属性**

在 `ProjChatMessage.cs` 的 `FilePath` 属性（第 40 行附近）后新增：

```csharp
    [StringLength(500)]
    public string FilePath { get; set; }

    /// <summary>文件消息大小（字节），文本消息为 null</summary>
    public long? FileSize { get; set; }
```

- [ ] **Step 2: 构建验证**

Run:
```bash
cd "C:/Work/Project/QQCPA"
dotnet build QQCPA/QQCPA.csproj -c Debug
```
Expected: Build succeeded, 0 errors。

- [ ] **Step 3: Commit**

```bash
cd "C:/Work/Project/QQCPA"
git add QQCPA/Models/ProjChatMessage.cs
git commit -m "model(chat): ProjChatMessage 增加 FileSize 属性（对齐新表列）"
```

---

## Task 3: FileServer 改为 WebApplication 宿主（FTP + Kestrel + 健康检查）

**Files:**
- Modify: `QQCPA.FileServer/QQCPA.FileServer.csproj`
- Modify: `QQCPA.FileServer/Program.cs`
- Modify: `QQCPA.FileServer/appsettings.json`

**Interfaces:**
- Consumes: Task 1（无需）；现有 `CustomMembershipProvider`（`QQCPA.FileServer` 命名空间）。
- Produces: 端口 5000 的 HTTP 服务（`GET /healthz` 返回 200），FTP 21 仍可用。为 Task 4/5 提供宿主骨架。

- [ ] **Step 1: csproj 改用 Web SDK 并加 SignalR 包**

将 `QQCPA.FileServer.csproj` 中 `<Project Sdk="Microsoft.NET.Sdk">` 改为 `<Project Sdk="Microsoft.NET.Sdk.Web">`，并在 ItemGroup 中加入：

```xml
<PackageReference Include="Microsoft.AspNetCore.SignalR" Version="9.0.*" />
```

- [ ] **Step 2: 改写 `Program.cs` 为 WebApplication 宿主**

完整替换 `QQCPA.FileServer/Program.cs`：

```csharp
using FubarDev.FtpServer;
using FubarDev.FtpServer.AccountManagement;
using FubarDev.FtpServer.FileSystem.DotNet;
using Microsoft.AspNetCore.Http;
using QQCPA.FileServer;

var builder = WebApplication.CreateBuilder(args);

// ---- FTP 服务（配置与原 Generic Host 版本一致） ----
var ftpUser = builder.Configuration.GetValue<string>("FtpServer:Username") ?? "qqcpa";
var ftpPass = builder.Configuration.GetValue<string>("FtpServer:Password") ?? "qqcpa123";
var ftpRoot = builder.Configuration.GetValue<string>("FtpServer:RootPath") ?? "C:\\QQCPA_Files";
var ftpPort = builder.Configuration.GetValue<int>("FtpServer:Port", 21);

builder.Services.AddSingleton<IMembershipProvider>(_ => new CustomMembershipProvider(ftpUser, ftpPass));
builder.Services.Configure<DotNetFileSystemOptions>(opt => opt.RootPath = ftpRoot);
builder.Services.AddFtpServer(sb => sb.UseDotNetFileSystem());
builder.Services.Configure<FtpServerOptions>(opt =>
{
    opt.ServerAddress = "0.0.0.0";
    opt.Port = ftpPort;
});

// ---- HTTP + SignalR ----
builder.WebHost.UseUrls("http://0.0.0.0:5000");
builder.Services.AddSignalR();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .AllowAnyHeader().AllowAnyMethod()
    .SetIsOriginAllowed(_ => true)
    .AllowCredentials()));

var chatRoot = builder.Configuration.GetValue<string>("Chat:RootPath") ?? "C:\\QQCPA_ChatFiles";
Directory.CreateDirectory(chatRoot);
builder.Services.AddSingleton(new ChatUploadService(chatRoot));

var app = builder.Build();
app.UseCors();

// 健康检查（探活）
app.MapGet("/healthz", () => Results.Ok(new { status = "ok" }));

// 创建 FTP 知识库基础目录（对齐老系统）
Directory.CreateDirectory(Path.Combine(ftpRoot, "Knowledge", "File", "ServiceSystem"));

// ---- 启动 FTP（FubarDev 不随宿主自动监听，需显式 StartAsync） ----
var ftpServerHost = app.Services.GetRequiredService<IFtpServerHost>();
await ftpServerHost.StartAsync(CancellationToken.None);
Console.WriteLine($"FTP server listening on port {ftpPort}.");
Console.WriteLine($"Chat HTTP server listening on http://0.0.0.0:5000 (root: {chatRoot})");

await app.RunAsync();
```

> 注意：`ChatUploadService` 尚未创建，Task 3 会编译失败 —— 先把占位类加在同一命名空间，Task 4 填充实现：

- [ ] **Step 3: 创建 `ChatUploadService.cs` 骨架（仅占位，Task 4 填充）**

创建 `QQCPA.FileServer/ChatUploadService.cs`：

```csharp
namespace QQCPA.FileServer;

/// <summary>聊天文件分块上传的服务端存储逻辑，与 HTTP 层解耦。Task 4 填充实现。</summary>
public class ChatUploadService
{
    private readonly string _chatRoot;

    public ChatUploadService(string chatRoot)
    {
        _chatRoot = chatRoot;
        Directory.CreateDirectory(Path.Combine(_chatRoot, "_temp"));
    }
}
```

- [ ] **Step 4: appsettings.json 加 Chat 配置**

在 `QQCPA.FileServer/appsettings.json` 末尾（`FtpServer` 对象之后）追加：

```json
,
  "Chat": {
    "RootPath": "C:\\QQCPA_ChatFiles"
  }
```

最终文件应为：
```json
{
  "FtpServer": {
    "Port": 21,
    "RootPath": "C:\\QQCPA_Files",
    "Username": "qqcpa",
    "Password": "qqcpa123"
  },
  "Chat": {
    "RootPath": "C:\\QQCPA_ChatFiles"
  }
}
```

- [ ] **Step 5: 构建 FileServer**

Run:
```bash
cd "C:/Work/Project/QQCPA"
dotnet build QQCPA.FileServer/QQCPA.FileServer.csproj -c Debug
```
Expected: Build succeeded, 0 errors。

- [ ] **Step 6: 运行并验证 FTP + HTTP 同时在线**

Run（后台启动，稍后停止）:
```bash
cd "C:/Work/Project/QQCPA"
dotnet run --project QQCPA.FileServer/QQCPA.FileServer.csproj --no-build > /tmp/fileserver.log 2>&1 &
sleep 8
curl -s http://localhost:5000/healthz
echo
grep -i "listening" /tmp/fileserver.log
```
Expected: `{"status":"ok"}`；日志含 `FTP server listening on port 21.` 与 `Chat HTTP server listening on http://0.0.0.0:5000`。

> 若端口被占用，先 `netstat -ano | findstr :5000` 找到并 `taskkill //PID <pid> //F`。测试完成后可暂不停止（后续 Task 复用它）；若停止，用 `jobs -p | xargs kill` 或记录 PID。

- [ ] **Step 7: Commit**

```bash
cd "C:/Work/Project/QQCPA"
git add QQCPA.FileServer/QQCPA.FileServer.csproj QQCPA.FileServer/Program.cs QQCPA.FileServer/appsettings.json QQCPA.FileServer/ChatUploadService.cs
git commit -m "feat(fileserver): 改造为 WebApplication 宿主，FTP+Kestrel+SignalR 同进程运行"
```

---

## Task 4: 分块上传/下载端点（断点续传）

**Files:**
- Modify: `QQCPA.FileServer/ChatUploadService.cs`（填充实现）
- Modify: `QQCPA.FileServer/Program.cs`（映射端点）

**Interfaces:**
- Consumes: Task 3 宿主与 `ChatUploadService` 骨架。
- Produces:
  - `static string ChatUploadService.ComputeUploadId(int projectId, string relativePath, long totalSize)`
  - `static string ChatUploadService.SanitizeRelativePath(string relativePath)`
  - `string ChatUploadService.GetTempPath(string uploadId)`
  - `ChatUploadInitResult ChatUploadService.Init(int projectId, string relativePath, long totalSize)`
  - `long ChatUploadService.GetTempSize(string uploadId)`
  - `Task<long> ChatUploadService.AppendChunkAsync(string uploadId, long offset, Stream body)`
  - `ChatUploadCompleteResult ChatUploadService.Complete(string uploadId, int projectId, string relativePath, long totalSize)`
  - `string ChatUploadService.GetFileFullPath(int projectId, string relativePath)`
  - `bool ChatUploadService.FileExists(int projectId, string relativePath)`
  - HTTP 端点：`POST /api/chat/upload/init`、`GET /api/chat/upload/status?uploadId=`、`POST /api/chat/upload/chunk?uploadId=&offset=`（body 为原始字节）、`POST /api/chat/upload/complete`、`GET /api/chat/files/{projectId}/{**path}`。

- [ ] **Step 1: 填充 `ChatUploadService.cs`**

完整替换 `QQCPA.FileServer/ChatUploadService.cs`：

```csharp
using System.Security.Cryptography;
using System.Text;

namespace QQCPA.FileServer;

/// <summary>聊天文件分块上传的服务端存储逻辑，与 HTTP 层解耦。</summary>
public class ChatUploadService
{
    private readonly string _chatRoot;

    public ChatUploadService(string chatRoot)
    {
        _chatRoot = chatRoot;
        Directory.CreateDirectory(Path.Combine(_chatRoot, "_temp"));
    }

    /// <summary>确定性 uploadId：同 projectId+相对路径+大小 → 同 uploadId（断点续传依赖）。</summary>
    public static string ComputeUploadId(int projectId, string relativePath, long totalSize)
    {
        var input = $"{projectId}|{relativePath}|{totalSize}";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes)[..32].ToLowerInvariant();
    }

    /// <summary>规范化相对路径：统一 /、去空段、拒绝 ..。</summary>
    public static string SanitizeRelativePath(string relativePath)
    {
        var parts = (relativePath ?? "").Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries);
        var clean = parts.Where(p => p != "." && p != "..").ToArray();
        return string.Join('/', clean);
    }

    public string GetTempPath(string uploadId) =>
        Path.Combine(_chatRoot, "_temp", uploadId + ".part");

    /// <summary>初始化上传：返回 uploadId 与已传字节数（用于续传）。tempSize>totalSize 视为损坏并重建。</summary>
    public ChatUploadInitResult Init(int projectId, string relativePath, long totalSize)
    {
        var rel = SanitizeRelativePath(relativePath);
        var uploadId = ComputeUploadId(projectId, rel, totalSize);
        var tempPath = GetTempPath(uploadId);
        var tempSize = File.Exists(tempPath) ? new FileInfo(tempPath).Length : 0;
        if (tempSize > totalSize)
        {
            File.Delete(tempPath);
            tempSize = 0;
        }
        return new ChatUploadInitResult(uploadId, tempSize, totalSize, tempSize == totalSize);
    }

    public long GetTempSize(string uploadId)
    {
        var tempPath = GetTempPath(uploadId);
        return File.Exists(tempPath) ? new FileInfo(tempPath).Length : 0;
    }

    /// <summary>追加分片到临时文件。offset 必须等于当前大小（防乱序/重复）。</summary>
    public async Task<long> AppendChunkAsync(string uploadId, long offset, Stream body)
    {
        var tempPath = GetTempPath(uploadId);
        if (!File.Exists(tempPath))
            throw new FileNotFoundException();
        await using var stream = new FileStream(tempPath, FileMode.Open, FileAccess.Write);
        if (stream.Length != offset)
            throw new InvalidOperationException(stream.Length.ToString());
        await body.CopyToAsync(stream);
        return stream.Length;
    }

    /// <summary>校验完整性后移动临时文件到最终路径，返回相对路径与大小。</summary>
    public ChatUploadCompleteResult Complete(string uploadId, int projectId, string relativePath, long totalSize)
    {
        var rel = SanitizeRelativePath(relativePath);
        var tempPath = GetTempPath(uploadId);
        if (!File.Exists(tempPath))
            throw new FileNotFoundException();
        var info = new FileInfo(tempPath);
        if (info.Length != totalSize)
            throw new InvalidDataException($"expected={totalSize}, actual={info.Length}");
        var destDir = Path.Combine(_chatRoot, projectId.ToString());
        var destPath = Path.Combine(destDir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        File.Move(tempPath, destPath, overwrite: true);
        return new ChatUploadCompleteResult(rel, info.Length);
    }

    public string GetFileFullPath(int projectId, string relativePath) =>
        Path.Combine(_chatRoot, projectId.ToString(), SanitizeRelativePath(relativePath));

    public bool FileExists(int projectId, string relativePath) =>
        File.Exists(GetFileFullPath(projectId, relativePath));
}

/// <summary>init 请求体</summary>
public record ChatUploadInitRequest(int ProjectId, string RelativePath, string FileName, long TotalSize);

/// <summary>complete 请求体</summary>
public record ChatUploadCompleteRequest(string UploadId, int ProjectId, string RelativePath, long TotalSize);

/// <summary>init 响应（System.Text.Json camelCase：uploadId/tempSize/totalSize/complete）</summary>
public record ChatUploadInitResult(string UploadId, long TempSize, long TotalSize, bool Complete);

/// <summary>complete 响应（camelCase：path/size）</summary>
public record ChatUploadCompleteResult(string Path, long Size);
```

- [ ] **Step 2: `Program.cs` 映射上传/下载端点**

在 `Program.cs` 的 `app.UseCors();` 之后、健康检查之后追加：

```csharp
// ---- 分块上传/下载端点 ----
app.MapPost("/api/chat/upload/init", (ChatUploadInitRequest req, ChatUploadService svc) =>
    Results.Ok(svc.Init(req.ProjectId, req.RelativePath, req.TotalSize)));

app.MapGet("/api/chat/upload/status", (string uploadId, ChatUploadService svc) =>
{
    var tempSize = svc.GetTempSize(uploadId);
    return Results.Ok(new { uploadId, tempSize });
});

app.MapPost("/api/chat/upload/chunk", async (HttpRequest request, ChatUploadService svc) =>
{
    var uploadId = request.Query["uploadId"].ToString();
    if (!long.TryParse(request.Query["offset"], out var offset) || string.IsNullOrEmpty(uploadId))
        return Results.BadRequest("uploadId 与 offset 必填");
    try
    {
        var received = await svc.AppendChunkAsync(uploadId, offset, request.Body);
        return Results.Ok(new { received });
    }
    catch (FileNotFoundException)
    {
        return Results.NotFound("分片不存在，请先 init");
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { current = long.Parse(ex.Message) });
    }
});

app.MapPost("/api/chat/upload/complete", (ChatUploadCompleteRequest req, ChatUploadService svc) =>
{
    try
    {
        var result = svc.Complete(req.UploadId, req.ProjectId, req.RelativePath, req.TotalSize);
        return Results.Ok(result);
    }
    catch (FileNotFoundException)
    {
        return Results.NotFound("未找到分片文件");
    }
    catch (InvalidDataException ex)
    {
        return Results.BadRequest(ex.Message);
    }
});

app.MapGet("/api/chat/files/{projectId}/{**path}", (int projectId, string path, ChatUploadService svc) =>
{
    var rel = ChatUploadService.SanitizeRelativePath(path);
    var fullPath = svc.GetFileFullPath(projectId, rel);
    if (!File.Exists(fullPath))
        return Results.NotFound();
    return Results.File(fullPath, "application/octet-stream", Path.GetFileName(rel));
});
```

- [ ] **Step 3: 构建**

Run:
```bash
cd "C:/Work/Project/QQCPA"
dotnet build QQCPA.FileServer/QQCPA.FileServer.csproj -c Debug
```
Expected: Build succeeded, 0 errors。

- [ ] **Step 4: 重启 FileServer 并跑 curl 冒烟（init→chunk→complete→download）**

若旧实例仍在运行，先停掉再启动：
```bash
cd "C:/Work/Project/QQCPA"
jobs -p 2>/dev/null | xargs -r kill
dotnet run --project QQCPA.FileServer/QQCPA.FileServer.csproj --no-build > /tmp/fileserver.log 2>&1 &
sleep 8
```
然后：
```bash
# 10MB 测试文件
dd if=/dev/urandom of=/tmp/chat_test.bin bs=1M count=10 2>/dev/null
SIZE=$(stat -c%s /tmp/chat_test.bin)
echo "size=$SIZE"
# init
RESP=$(curl -s -X POST http://localhost:5000/api/chat/upload/init -H "Content-Type: application/json" -d "{\"projectId\":1,\"relativePath\":\"folder1/chat_test.bin\",\"fileName\":\"chat_test.bin\",\"totalSize\":$SIZE}")
echo "init: $RESP"
ID=$(echo "$RESP" | sed -E 's/.*"uploadId":"([0-9a-f]+)".*/\1/')
echo "uploadId=$ID"
# status（应为 0）
curl -s "http://localhost:5000/api/chat/upload/status?uploadId=$ID"; echo
# 分块上传（每次 4MB）
OFF=0
while [ $OFF -lt $SIZE ]; do
  dd if=/tmp/chat_test.bin of=/tmp/chunk.bin bs=1 skip=$OFF count=4194304 2>/dev/null
  curl -s -X POST "http://localhost:5000/api/chat/upload/chunk?uploadId=$ID&offset=$OFF" --data-binary @/tmp/chunk.bin; echo
  OFF=$((OFF + 4194304))
done
# complete
curl -s -X POST http://localhost:5000/api/chat/upload/complete -H "Content-Type: application/json" -d "{\"uploadId\":\"$ID\",\"projectId\":1,\"relativePath\":\"folder1/chat_test.bin\",\"totalSize\":$SIZE}"; echo
# download 并校验 SHA256
curl -s http://localhost:5000/api/chat/files/1/folder1/chat_test.bin -o /tmp/chat_test.download.bin
sha256sum /tmp/chat_test.bin /tmp/chat_test.download.bin
```
Expected: init 返回 `"tempSize":0,"complete":false`；status 返回 `"tempSize":0`；每个 chunk 返回 `{"received":<递增>}`；complete 返回 `{"path":"folder1/chat_test.bin","size":10485760}`；两个 sha256sum 一致。

- [ ] **Step 5: 断点续传验证（上传一半后 status 应返回非 0，续传成功）**

```bash
# 新文件，只传第一块（4MB）后中断
SIZE2=8388608
dd if=/dev/urandom of=/tmp/chat_test2.bin bs=1 count=$SIZE2 2>/dev/null
RESP2=$(curl -s -X POST http://localhost:5000/api/chat/upload/init -H "Content-Type: application/json" -d "{\"projectId\":1,\"relativePath\":\"resume_test.bin\",\"fileName\":\"resume_test.bin\",\"totalSize\":$SIZE2}")
ID2=$(echo "$RESP2" | sed -E 's/.*"uploadId":"([0-9a-f]+)".*/\1/')
dd if=/tmp/chat_test2.bin of=/tmp/chunk2.bin bs=1 count=4194304 2>/dev/null
curl -s -X POST "http://localhost:5000/api/chat/upload/chunk?uploadId=$ID2&offset=0" --data-binary @/tmp/chunk2.bin > /dev/null
# 模拟重启后重新 init + status → tempSize 应为 4194304
RESP3=$(curl -s -X POST http://localhost:5000/api/chat/upload/init -H "Content-Type: application/json" -d "{\"projectId\":1,\"relativePath\":\"resume_test.bin\",\"fileName\":\"resume_test.bin\",\"totalSize\":$SIZE2}")
echo "re-init: $RESP3"
# 期望 "tempSize":4194304 → 从该偏移继续
curl -s "http://localhost:5000/api/chat/upload/status?uploadId=$ID2"; echo
dd if=/tmp/chat_test2.bin of=/tmp/chunk3.bin bs=1 skip=4194304 count=4194304 2>/dev/null
curl -s -X POST "http://localhost:5000/api/chat/upload/chunk?uploadId=$ID2&offset=4194304" --data-binary @/tmp/chunk3.bin; echo
curl -s -X POST http://localhost:5000/api/chat/upload/complete -H "Content-Type: application/json" -d "{\"uploadId\":\"$ID2\",\"projectId\":1,\"relativePath\":\"resume_test.bin\",\"totalSize\":$SIZE2}"; echo
curl -s http://localhost:5000/api/chat/files/1/resume_test.bin -o /tmp/chat_test2.download.bin
sha256sum /tmp/chat_test2.bin /tmp/chat_test2.download.bin
```
Expected: re-init 的 `"tempSize":4194304`；续传 chunk 返回 `{"received":8388608}`；complete 成功；两个 sha256sum 一致。

- [ ] **Step 6: Commit**

```bash
cd "C:/Work/Project/QQCPA"
git add QQCPA.FileServer/ChatUploadService.cs QQCPA.FileServer/Program.cs
git commit -m "feat(fileserver): 分块上传/断点续传/下载端点（init/status/chunk/complete/files）"
```

---

## Task 5: SignalR Hub（ProjectChatHub）

**Files:**
- Create: `QQCPA.FileServer/ProjectChatHub.cs`
- Modify: `QQCPA.FileServer/Program.cs`

**Interfaces:**
- Consumes: Task 3 宿主（`AddSignalR` 已注册）。
- Produces:
  - Hub 路径 `/chatHub`
  - 客户端方法：`JoinProject(int projectId)`、`LeaveProject(int projectId)`、`NotifyNewMessage(int projectId, int messageId)`
  - 服务端广播：`MessageAdded(int projectId, int messageId)` 发给组 `project-{projectId}`。

- [ ] **Step 1: 创建 `ProjectChatHub.cs`**

```csharp
using Microsoft.AspNetCore.SignalR;

namespace QQCPA.FileServer;

/// <summary>项目群聊推送中心：入组/退组/新消息通知（只做中继，不写库）。</summary>
public class ProjectChatHub : Hub
{
    public async Task JoinProject(int projectId) =>
        await Groups.AddToGroupAsync(Context.ConnectionId, "project-" + projectId);

    public async Task LeaveProject(int projectId) =>
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, "project-" + projectId);

    public async Task NotifyNewMessage(int projectId, int messageId) =>
        await Clients.Group("project-" + projectId).SendAsync("MessageAdded", projectId, messageId);
}
```

- [ ] **Step 2: Program.cs 映射 Hub**

在 `Program.cs` 中，`app.UseCors();` 之后加一行：

```csharp
app.MapHub<ProjectChatHub>("/chatHub");
```

- [ ] **Step 3: 构建并重启验证 Hub 可连接**

Run:
```bash
cd "C:/Work/Project/QQCPA"
dotnet build QQCPA.FileServer/QQCPA.FileServer.csproj -c Debug
jobs -p 2>/dev/null | xargs -r kill
dotnet run --project QQCPA.FileServer/QQCPA.FileServer.csproj --no-build > /tmp/fileserver.log 2>&1 &
sleep 8
grep -i "chat http server listening" /tmp/fileserver.log
curl -s http://localhost:5000/healthz
```
Expected: 日志行存在；`{"status":"ok"}`。Hub 本身无 HTTP 探活端点（SignalR 需 WebSocket/长轮询握手），此处通过 build + 后续 Task 8 客户端连接验证；确保日志无异常。

- [ ] **Step 4: Commit**

```bash
cd "C:/Work/Project/QQCPA"
git add QQCPA.FileServer/ProjectChatHub.cs QQCPA.FileServer/Program.cs
git commit -m "feat(fileserver): ProjectChatHub 群聊实时推送中心"
```

---

## Task 6: 客户端依赖与配置

**Files:**
- Modify: `QQCPA/QQCPA.csproj`
- Modify: `QQCPA/App.config`

**Interfaces:**
- Produces: `QQCPA` 可引用 `Microsoft.AspNetCore.SignalR.Client`；`ConfigurationManager.AppSettings["ChatServerUrl"]` 可用。

- [ ] **Step 1: csproj 加 SignalR.Client 包**

在 `QQCPA/QQCPA.csproj` 的现有 ItemGroup（PackageReference 块）中加入：

```xml
<PackageReference Include="Microsoft.AspNetCore.SignalR.Client" Version="9.0.*" />
```

- [ ] **Step 2: App.config 加 ChatServerUrl**

在 `QQCPA/App.config` 的 `<appSettings>` 末尾（`FtpPassword` 之后）追加：

```xml
<add key="ChatServerUrl" value="http://localhost:5000"/>
```

- [ ] **Step 3: 构建**

Run:
```bash
cd "C:/Work/Project/QQCPA"
dotnet build QQCPA/QQCPA.csproj -c Debug
```
Expected: Build succeeded, 0 errors（SignalR.Client 包恢复成功）。

- [ ] **Step 4: Commit**

```bash
cd "C:/Work/Project/QQCPA"
git add QQCPA/QQCPA.csproj QQCPA/App.config
git commit -m "feat(chat): 客户端引入 SignalR.Client 并配置 ChatServerUrl"
```

---

## Task 7: 客户端 ChatService（成员/消息/已读/Hub）

**Files:**
- Create: `QQCPA/Services/ChatService.cs`

**Interfaces:**
- Consumes: Task 6 配置；`Session`（`Helpers/Session.cs`：`CurrentUser`、`HasPermission`）、`SageLightDbContext`（DbSet `ProjChatMessages`/`ProjGroupMembers`/`ProjMessageReadStatuses`/`ProjBaseInfos`）、`ProjChatMessage.FileSize`（Task 2）。
- Produces（供 Task 9/10 使用）：
  - `event Action<int, int>? MessageReceived` — (projectId, messageId)
  - `Task ConnectAsync()` / `bool IsConnected`
  - `Task JoinProjectAsync(int projectId)` / `Task LeaveProjectAsync(int projectId)`
  - `Task NotifyNewMessageAsync(int projectId, int messageId)`
  - `bool CanAccessProjectChat(int projectId)`
  - `Task EnsureMembersAsync(int projectId)`
  - `int MemberCount(int projectId)`
  - `List<ProjChatMessage> LoadMessages(int projectId, int count = 50)`
  - `List<ProjChatMessage> LoadOlder(int projectId, int beforeMessageId, int count = 50)`
  - `ProjChatMessage? GetMessage(int messageId)`
  - `bool FileMessageExists(int projectId, string relativePath)`
  - `Task<ProjChatMessage> SendTextAsync(int projectId, string content)`
  - `Task<ProjChatMessage> AddFileMessageAsync(int projectId, string fileName, string relativePath, long size)`
  - `Task MarkReadAsync(int projectId)`

- [ ] **Step 1: 创建 `ChatService.cs`**

```csharp
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;
using System.Threading.Tasks;

namespace QQCPA.Services;

/// <summary>
/// 项目群聊客户端服务：成员同步/双重校验、消息落库读取、已读、SignalR 实时推送。
/// 约定：所有 DbContext 访问都在 WPF UI 线程（Dispatcher）上进行。
/// </summary>
public class ChatService
{
    private readonly SageLightDbContext _db = new();
    private readonly HubConnection _hub;
    private int _currentProjectId;

    /// <summary>收到服务器广播（projectId, messageId）时触发。</summary>
    public event Action<int, int>? MessageReceived;

    public ChatService()
    {
        var serverUrl = ConfigurationManager.AppSettings["ChatServerUrl"] ?? "http://localhost:5000";
        _hub = new HubConnectionBuilder()
            .WithUrl(serverUrl + "/chatHub")
            .WithAutomaticReconnect()
            .Build();
        _hub.On<int, int>("MessageAdded", (projectId, messageId) => MessageReceived?.Invoke(projectId, messageId));
    }

    public bool IsConnected => _hub.State == HubConnectionState.Connected;

    public async Task ConnectAsync()
    {
        if (_hub.State == HubConnectionState.Disconnected)
        {
            try { await _hub.StartAsync(); }
            catch { /* 服务未启动时保持断开，UI 显示离线横幅 */ }
        }
    }

    public async Task JoinProjectAsync(int projectId)
    {
        await ConnectAsync();
        if (!IsConnected) return;
        if (_currentProjectId > 0 && _currentProjectId != projectId)
            await LeaveProjectAsync(_currentProjectId);
        await _hub.InvokeAsync("JoinProject", projectId);
        _currentProjectId = projectId;
    }

    public async Task LeaveProjectAsync(int projectId)
    {
        if (!IsConnected) return;
        try { await _hub.InvokeAsync("LeaveProject", projectId); }
        catch { }
        if (_currentProjectId == projectId) _currentProjectId = 0;
    }

    public async Task NotifyNewMessageAsync(int projectId, int messageId)
    {
        if (!IsConnected) return;
        try { await _hub.InvokeAsync("NotifyNewMessage", projectId, messageId); }
        catch { }
    }

    /// <summary>双重校验：admin 或（模块 003 权限 且 在成员表中）。</summary>
    public bool CanAccessProjectChat(int projectId)
    {
        var user = Session.CurrentUser;
        if (user == null) return false;
        if (user.LoginName == "admin") return true;
        if (!Session.HasPermission("003")) return false;
        return _db.ProjGroupMembers.AsNoTracking()
            .Any(m => m.ProjectId == projectId && m.UserId == user.UserId);
    }

    /// <summary>把项目关联人（业务员/项目经理/助理/读者/编辑）同步进成员表（不存在才插入）。</summary>
    public async Task EnsureMembersAsync(int projectId)
    {
        var project = await _db.ProjBaseInfos.AsNoTracking().FirstOrDefaultAsync(p => p.ProjectId == projectId);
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
        var existing = await _db.ProjGroupMembers
            .Where(m => m.ProjectId == projectId && userIds.Contains(m.UserId ?? 0))
            .Select(m => m.UserId)
            .ToListAsync();
        var existingSet = existing.Where(x => x.HasValue).Select(x => x!.Value).ToHashSet();

        foreach (var uid in userIds)
        {
            if (existingSet.Contains(uid)) continue;
            _db.ProjGroupMembers.Add(new ProjGroupMember
            {
                ProjectId = projectId,
                UserId = uid,
                IsRead = true,
                IsEdit = false
            });
        }
        await _db.SaveChangesAsync();
    }

    public int MemberCount(int projectId) =>
        _db.ProjGroupMembers.AsNoTracking().Count(m => m.ProjectId == projectId);

    /// <summary>最近 count 条消息（MessageID 升序返回）。</summary>
    public List<ProjChatMessage> LoadMessages(int projectId, int count = 50) =>
        _db.ProjChatMessages.AsNoTracking()
            .Where(m => m.GroupId == projectId)
            .OrderByDescending(m => m.MessageId)
            .Take(count)
            .OrderBy(m => m.MessageId)
            .ToList();

    /// <summary>更早的消息（比 beforeMessageId 更小）。</summary>
    public List<ProjChatMessage> LoadOlder(int projectId, int beforeMessageId, int count = 50) =>
        _db.ProjChatMessages.AsNoTracking()
            .Where(m => m.GroupId == projectId && m.MessageId < beforeMessageId)
            .OrderByDescending(m => m.MessageId)
            .Take(count)
            .OrderBy(m => m.MessageId)
            .ToList();

    public ProjChatMessage? GetMessage(int messageId) =>
        _db.ProjChatMessages.AsNoTracking().FirstOrDefault(m => m.MessageId == messageId);

    /// <summary>同一项目下同相对路径的文件消息已存在？用于拖拽重复上传去重。</summary>
    public bool FileMessageExists(int projectId, string relativePath) =>
        _db.ProjChatMessages.AsNoTracking()
            .Any(m => m.GroupId == projectId && m.FilePath == relativePath);

    public async Task<ProjChatMessage> SendTextAsync(int projectId, string content)
    {
        var user = Session.CurrentUser ?? throw new InvalidOperationException("未登录");
        var msg = new ProjChatMessage
        {
            GroupId = projectId,
            SenderId = user.UserId,
            SenderName = user.Name,
            MessageContent = content,
            MessageType = 0,
            DateTime = DateTime.Now,
            IsRead = false,
            IsDelivered = true
        };
        _db.ProjChatMessages.Add(msg);
        await _db.SaveChangesAsync();
        return msg;
    }

    public async Task<ProjChatMessage> AddFileMessageAsync(int projectId, string fileName, string relativePath, long size)
    {
        var user = Session.CurrentUser ?? throw new InvalidOperationException("未登录");
        var msg = new ProjChatMessage
        {
            GroupId = projectId,
            SenderId = user.UserId,
            SenderName = user.Name,
            MessageContent = null,
            MessageType = 1,
            FileName = fileName,
            FilePath = relativePath,
            FileSize = size,
            DateTime = DateTime.Now,
            IsRead = false,
            IsDelivered = true
        };
        _db.ProjChatMessages.Add(msg);
        await _db.SaveChangesAsync();
        return msg;
    }

    /// <summary>把本项目内他人发来的消息记入已读表（去重，幂等）。</summary>
    public async Task MarkReadAsync(int projectId)
    {
        var userId = Session.CurrentUser?.UserId;
        if (userId == null) return;
        var unreadIds = await _db.ProjChatMessages.AsNoTracking()
            .Where(m => m.GroupId == projectId && m.SenderId != userId)
            .Select(m => m.MessageId)
            .ToListAsync();
        if (unreadIds.Count == 0) return;
        var existing = await _db.ProjMessageReadStatuses.AsNoTracking()
            .Where(r => r.GroupId == projectId && r.UserId == userId)
            .Select(r => r.MessageId)
            .ToListAsync();
        var existingSet = existing.Where(x => x.HasValue).Select(x => x!.Value).ToHashSet();
        foreach (var mid in unreadIds)
        {
            if (existingSet.Contains(mid)) continue;
            _db.ProjMessageReadStatuses.Add(new ProjMessageReadStatus
            {
                MessageId = mid,
                GroupId = projectId,
                UserId = userId,
                ReadAtTime = DateTime.Now
            });
        }
        await _db.SaveChangesAsync();
    }
}
```

- [ ] **Step 2: 构建验证**

Run:
```bash
cd "C:/Work/Project/QQCPA"
dotnet build QQCPA/QQCPA.csproj -c Debug
```
Expected: Build succeeded, 0 errors。

- [ ] **Step 3: Commit**

```bash
cd "C:/Work/Project/QQCPA"
git add QQCPA/Services/ChatService.cs
git commit -m "feat(chat): ChatService 成员同步/消息落库/已读/SignalR 客户端"
```

---

## Task 8: 客户端 ChatFileService（分块上传/断点续传/文件夹/下载）

**Files:**
- Create: `QQCPA/Services/ChatFileService.cs`

**Interfaces:**
- Consumes: Task 6 配置；服务端端点（Task 4）。
- Produces（供 Task 9/10 使用）：
  - `const int ChunkSize = 4194304`
  - `static string ComputeUploadId(int projectId, string relativePath, long totalSize)`（与服务端算法一致）
  - `Task<(string Rel, long Size)> UploadFileAsync(int projectId, string relativePath, string localPath, IProgress<double>? progress = null, CancellationToken ct = default)`
  - `Task UploadFolderAsync(int projectId, string folderPath, IProgress<(string Name, int Index, int Total, double Percent)>? progress = null, CancellationToken ct = default)`
  - `Task DownloadAsync(int projectId, string relativePath, string savePath, CancellationToken ct = default)`

- [ ] **Step 1: 创建 `ChatFileService.cs`**

```csharp
using System;
using System.Collections.Generic;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace QQCPA.Services;

/// <summary>
/// 聊天文件分块上传/下载 HTTP 客户端（断点续传）。只负责字节传输，
/// 落库与消息通知由调用方 ChatService/面板负责。
/// </summary>
public class ChatFileService
{
    public const int ChunkSize = 4194304; // 4MB，对齐 File_ChunkSize

    private readonly HttpClient _http;
    private readonly string _serverUrl;

    public ChatFileService()
    {
        _serverUrl = ConfigurationManager.AppSettings["ChatServerUrl"] ?? "http://localhost:5000";
        _http = new HttpClient { BaseAddress = new Uri(_serverUrl), Timeout = TimeSpan.FromMinutes(30) };
    }

    public static string ComputeUploadId(int projectId, string relativePath, long totalSize)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        var input = $"{projectId}|{relativePath}|{totalSize}";
        var bytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes)[..32].ToLowerInvariant();
    }

    /// <summary>上传单个文件，支持断点续传。返回 (相对路径, 字节数)。</summary>
    public async Task<(string Rel, long Size)> UploadFileAsync(int projectId, string relativePath, string localPath,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        relativePath = relativePath.Replace('\\', '/');
        var totalSize = new FileInfo(localPath).Length;
        var uploadId = ComputeUploadId(projectId, relativePath, totalSize);

        var tempSize = await GetStatusAsync(uploadId, ct);
        if (tempSize > totalSize)
        {
            await InitAsync(projectId, relativePath, totalSize, ct);
            tempSize = 0;
        }
        else if (tempSize == 0)
        {
            await InitAsync(projectId, relativePath, totalSize, ct);
        }

        long offset = tempSize;
        await using (var fs = File.OpenRead(localPath))
        {
            fs.Seek(offset, SeekOrigin.Begin);
            var buffer = new byte[ChunkSize];
            while (offset < totalSize)
            {
                ct.ThrowIfCancellationRequested();
                var toRead = (int)Math.Min(ChunkSize, totalSize - offset);
                var n = await fs.ReadAsync(buffer.AsMemory(0, toRead), ct);
                if (n <= 0) break;
                await PostChunkAsync(uploadId, offset, buffer, n, ct);
                offset += n;
                progress?.Report(offset / (double)totalSize);
            }
        }

        var rel = await CompleteAsync(uploadId, projectId, relativePath, totalSize, ct);
        return (rel, totalSize);
    }

    /// <summary>上传整个文件夹：每个文件以相对路径独立上传。</summary>
    public async Task UploadFolderAsync(int projectId, string folderPath,
        IProgress<(string Name, int Index, int Total, double Percent)>? progress, CancellationToken ct = default)
    {
        var files = Directory.EnumerateFiles(folderPath, "*", SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (files.Count == 0) return;
        var folderName = Path.GetFileName(folderPath.TrimEnd('\\', '/'));
        for (var i = 0; i < files.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var file = files[i];
            var relative = folderName + "/" + Path.GetRelativePath(folderPath, file).Replace('\\', '/');
            var name = Path.GetFileName(file);
            var capturedName = name;
            var capturedIndex = i + 1;
            var capturedTotal = files.Count;
            await UploadFileAsync(projectId, relative, file,
                p => progress?.Report((capturedName, capturedIndex, capturedTotal, p)), ct);
        }
    }

    public async Task DownloadAsync(int projectId, string relativePath, string savePath, CancellationToken ct = default)
    {
        var escaped = string.Join("/", relativePath.Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.EscapeDataString));
        var url = $"/api/chat/files/{projectId}/{escaped}";
        using var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        Directory.CreateDirectory(Path.GetDirectoryName(savePath)!);
        await using var src = await resp.Content.ReadAsStreamAsync(ct);
        await using var dst = File.Create(savePath);
        await src.CopyToAsync(dst, ct);
    }

    private async Task<long> GetStatusAsync(string uploadId, CancellationToken ct)
    {
        var resp = await _http.GetAsync($"/api/chat/upload/status?uploadId={uploadId}", ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("tempSize").GetInt64();
    }

    private async Task InitAsync(int projectId, string relativePath, long totalSize, CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(new { projectId, relativePath, fileName = Path.GetFileName(relativePath), totalSize });
        using var resp = await _http.PostAsync("/api/chat/upload/init",
            new StringContent(payload, System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
    }

    private async Task PostChunkAsync(string uploadId, long offset, byte[] buffer, int count, CancellationToken ct)
    {
        var content = new ByteArrayContent(buffer, 0, count);
        using var resp = await _http.PostAsync($"/api/chat/upload/chunk?uploadId={uploadId}&offset={offset}", content, ct);
        if (resp.StatusCode == System.Net.HttpStatusCode.Conflict)
            throw new IOException("分片偏移冲突，请重试（自动续传）");
        resp.EnsureSuccessStatusCode();
    }

    private async Task<string> CompleteAsync(string uploadId, int projectId, string relativePath, long totalSize, CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(new { uploadId, projectId, relativePath, totalSize });
        using var resp = await _http.PostAsync("/api/chat/upload/complete",
            new StringContent(payload, System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("path").GetString()!;
    }
}
```

- [ ] **Step 2: 构建验证**

Run:
```bash
cd "C:/Work/Project/QQCPA"
dotnet build QQCPA/QQCPA.csproj -c Debug
```
Expected: Build succeeded, 0 errors。

- [ ] **Step 3: Commit**

```bash
cd "C:/Work/Project/QQCPA"
git add QQCPA/Services/ChatFileService.cs
git commit -m "feat(chat): ChatFileService 分块上传/断点续传/文件夹/下载客户端"
```

---

## Task 9: 群聊面板 UI（ProjectChatPanel）

**Files:**
- Create: `QQCPA/Controls/ChatMessageVm.cs`
- Create: `QQCPA/Controls/ProjectChatPanel.xaml`
- Create: `QQCPA/Controls/ProjectChatPanel.xaml.cs`

**Interfaces:**
- Consumes: Task 7 `ChatService`（全部方法）、Task 8 `ChatFileService`（UploadFileAsync/UploadFolderAsync/DownloadAsync）、`Session`、`ProjChatMessage`。
- Produces:
  - `public partial class ProjectChatPanel : UserControl`
  - `Task OpenProjectAsync(int projectId, string projectName)`（页面的选中事件调用）
  - 面板内部消息渲染、拖拽上传、分页加载、实时追加。

- [ ] **Step 1: 创建 `ChatMessageVm.cs`**

```csharp
using QQCPA.Models;
using System;

namespace QQCPA.Controls;

/// <summary>群聊气泡视图模型。</summary>
public class ChatMessageVm
{
    public int MessageId { get; set; }
    public bool IsMine { get; set; }
    public string SenderName { get; set; } = "";
    public string Avatar { get; set; } = "?";
    public string TimeText { get; set; } = "";
    public int MessageType { get; set; }     // 0=文本, 1=文件
    public string Content { get; set; } = "";
    public string FileName { get; set; } = "";
    public string FileRelativePath { get; set; } = "";
    public long? FileSize { get; set; }
    public string FileSizeText { get; set; } = "";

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
            FileSizeText = FormatSize(m.FileSize)
        };
    }

    private static string FormatSize(long? bytes)
    {
        if (bytes is not long b) return "";
        if (b < 1024) return $"{b} B";
        if (b < 1024 * 1024) return $"{b / 1024.0:F1} KB";
        if (b < 1024L * 1024 * 1024) return $"{b / (1024.0 * 1024):F1} MB";
        return $"{b / (1024.0 * 1024 * 1024):F1} GB";
    }
}
```

- [ ] **Step 2: 创建 `ProjectChatPanel.xaml`**

```xml
<UserControl x:Class="QQCPA.Controls.ProjectChatPanel"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:dx="http://schemas.devexpress.com/winfx/2008/xaml/core"
    xmlns:local="clr-namespace:QQCPA.Controls"
    AllowDrop="True"
    DragEnter="Panel_DragEnter" DragOver="Panel_DragOver" DragLeave="Panel_DragLeave" Drop="Panel_Drop"
    Loaded="Panel_Loaded" Unloaded="Panel_Unloaded">
    <UserControl.Resources>
        <dx:BooleanToVisibilityConverter x:Key="BoolToVis"/>

        <!-- 我的消息（右侧、绿色气泡） -->
        <DataTemplate x:Key="MineTemplate">
            <Grid Margin="4,3">
                <Grid.ColumnDefinitions>
                    <ColumnDefinition Width="*"/>
                    <ColumnDefinition Width="Auto"/>
                </Grid.ColumnDefinitions>
                <StackPanel Grid.Column="0" HorizontalAlignment="Right" MaxWidth="300">
                    <TextBlock Text="{Binding SenderName}" FontSize="11" Foreground="#999"
                               HorizontalAlignment="Right" Margin="0,0,4,1"/>
                    <Border Background="#FF95EC69" CornerRadius="6" Padding="8,5">
                        <StackPanel>
                            <TextBlock x:Name="Txt" Text="{Binding Content}" TextWrapping="Wrap"/>
                            <Grid x:Name="FileCard" Visibility="Collapsed">
                                <Grid.RowDefinitions>
                                    <RowDefinition Height="Auto"/>
                                    <RowDefinition Height="Auto"/>
                                </Grid.RowDefinitions>
                                <StackPanel Orientation="Horizontal" Grid.Row="0">
                                    <TextBlock Text="{Binding FileName}" FontWeight="SemiBold"
                                               MaxWidth="180" TextTrimming="CharacterEllipsis"/>
                                    <Button Content="下载" Margin="8,0,0,0" Padding="6,1" FontSize="11"
                                            Tag="{Binding}" Click="DownloadBtn_Click"/>
                                </StackPanel>
                                <TextBlock Grid.Row="1" Text="{Binding FileSizeText}" FontSize="11"
                                           Foreground="#888" Margin="0,2,0,0"/>
                            </Grid>
                        </StackPanel>
                    </Border>
                    <TextBlock Text="{Binding TimeText}" FontSize="10" Foreground="#BBB"
                               HorizontalAlignment="Right" Margin="4,1,0,0"/>
                </StackPanel>
                <Border Grid.Column="1" Width="34" Height="34" CornerRadius="17" Background="#FF7EB9FF"
                        HorizontalAlignment="Right" Margin="6,0,0,0" VerticalAlignment="Top">
                    <TextBlock Text="{Binding Avatar}" Foreground="White" FontSize="14"
                               HorizontalAlignment="Center" VerticalAlignment="Center"/>
                </Border>
            </Grid>
            <DataTemplate.Triggers>
                <DataTrigger Binding="{Binding MessageType}" Value="1">
                    <Setter TargetName="Txt" Property="Visibility" Value="Collapsed"/>
                    <Setter TargetName="FileCard" Property="Visibility" Value="Visible"/>
                </DataTrigger>
            </DataTemplate.Triggers>
        </DataTemplate>

        <!-- 他人消息（左侧、白色气泡） -->
        <DataTemplate x:Key="TheirsTemplate">
            <Grid Margin="4,3">
                <Grid.ColumnDefinitions>
                    <ColumnDefinition Width="Auto"/>
                    <ColumnDefinition Width="*"/>
                </Grid.ColumnDefinitions>
                <Border Grid.Column="0" Width="34" Height="34" CornerRadius="17" Background="#FFA6A6A6"
                        HorizontalAlignment="Left" Margin="0,0,6,0" VerticalAlignment="Top">
                    <TextBlock Text="{Binding Avatar}" Foreground="White" FontSize="14"
                               HorizontalAlignment="Center" VerticalAlignment="Center"/>
                </Border>
                <StackPanel Grid.Column="1" HorizontalAlignment="Left" MaxWidth="300">
                    <TextBlock Text="{Binding SenderName}" FontSize="11" Foreground="#999"
                               HorizontalAlignment="Left" Margin="4,0,0,1"/>
                    <Border Background="White" BorderBrush="#FFE0E0E0" BorderThickness="1"
                            CornerRadius="6" Padding="8,5">
                        <StackPanel>
                            <TextBlock x:Name="Txt" Text="{Binding Content}" TextWrapping="Wrap"/>
                            <Grid x:Name="FileCard" Visibility="Collapsed">
                                <Grid.RowDefinitions>
                                    <RowDefinition Height="Auto"/>
                                    <RowDefinition Height="Auto"/>
                                </Grid.RowDefinitions>
                                <StackPanel Orientation="Horizontal" Grid.Row="0">
                                    <TextBlock Text="{Binding FileName}" FontWeight="SemiBold"
                                               MaxWidth="180" TextTrimming="CharacterEllipsis"/>
                                    <Button Content="下载" Margin="8,0,0,0" Padding="6,1" FontSize="11"
                                            Tag="{Binding}" Click="DownloadBtn_Click"/>
                                </StackPanel>
                                <TextBlock Grid.Row="1" Text="{Binding FileSizeText}" FontSize="11"
                                           Foreground="#888" Margin="0,2,0,0"/>
                            </Grid>
                        </StackPanel>
                    </Border>
                    <TextBlock Text="{Binding TimeText}" FontSize="10" Foreground="#BBB"
                               HorizontalAlignment="Left" Margin="4,1,0,0"/>
                </StackPanel>
            </Grid>
            <DataTemplate.Triggers>
                <DataTrigger Binding="{Binding MessageType}" Value="1">
                    <Setter TargetName="Txt" Property="Visibility" Value="Collapsed"/>
                    <Setter TargetName="FileCard" Property="Visibility" Value="Visible"/>
                </DataTrigger>
            </DataTemplate.Triggers>
        </DataTemplate>

        <local:MessageTemplateSelector x:Key="MsgSelector" Mine="{StaticResource MineTemplate}" Theirs="{StaticResource TheirsTemplate}"/>
    </UserControl.Resources>

    <Grid>
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
        </Grid.RowDefinitions>

        <!-- 标题 -->
        <Border Grid.Row="0" Background="#FF2E2E2E" Padding="10,7">
            <StackPanel Orientation="Horizontal">
                <TextBlock x:Name="TitleText" Foreground="White" FontSize="14" FontWeight="SemiBold" Text="项目群聊"/>
                <TextBlock x:Name="MemberCountText" Foreground="#FFAAAAAA" FontSize="12" Margin="10,0,0,0" VerticalAlignment="Center"/>
            </StackPanel>
        </Border>

        <!-- 状态横幅（离线/权限/上传进度） -->
        <Border x:Name="StatusBar" Grid.Row="1" Background="#FFFFF3CD" Visibility="Collapsed" Padding="6,3">
            <TextBlock x:Name="StatusText" Foreground="#FF8A6D3B" FontSize="12" TextWrapping="Wrap" MaxHeight="40"/>
        </Border>

        <!-- 消息列表 -->
        <ScrollViewer x:Name="MsgScroll" Grid.Row="2" VerticalScrollBarVisibility="Auto"
                      ScrollChanged="MsgScroll_ScrollChanged" Background="White">
            <ItemsControl x:Name="MsgList" ItemTemplateSelector="{StaticResource MsgSelector}" Focusable="False"/>
        </ScrollViewer>

        <!-- 输入区 -->
        <Grid Grid.Row="3" Background="#FFF4F4F4" Margin="0,1,0,0">
            <Grid.RowDefinitions>
                <RowDefinition Height="Auto"/>
                <RowDefinition Height="Auto"/>
            </Grid.RowDefinitions>
            <StackPanel Grid.Row="0" Orientation="Horizontal" Margin="6,4">
                <Button x:Name="UploadFileBtn" Content="上传文件" Click="UploadFileBtn_Click" Padding="10,2" Height="26" Margin="0,0,6,0"/>
                <Button x:Name="UploadFolderBtn" Content="上传文件夹" Click="UploadFolderBtn_Click" Padding="10,2" Height="26"/>
            </StackPanel>
            <Grid Grid.Row="1" Margin="6,0,6,6">
                <Grid.ColumnDefinitions>
                    <ColumnDefinition Width="*"/>
                    <ColumnDefinition Width="Auto"/>
                </Grid.ColumnDefinitions>
                <TextBox x:Name="MsgInput" Grid.Column="0" Height="60" TextWrapping="Wrap"
                         AcceptsReturn="True" VerticalScrollBarVisibility="Auto"
                         KeyDown="MsgInput_KeyDown"/>
                <Button x:Name="SendBtn" Grid.Column="1" Content="发送" Click="SendBtn_Click"
                        Margin="6,0,0,0" Width="64" Height="60" IsEnabled="False"/>
            </Grid>
        </Grid>
    </Grid>
</UserControl>
```

- [ ] **Step 3: 创建 `ProjectChatPanel.xaml.cs`**

```csharp
using Microsoft.Win32;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;

namespace QQCPA.Controls;

/// <summary>群聊气泡模板选择器：IsMine → 自己（右绿泡）/ 他人（左白泡）。</summary>
public class MessageTemplateSelector : DataTemplateSelector
{
    public DataTemplate? Mine { get; set; }
    public DataTemplate? Theirs { get; set; }

    public override DataTemplate SelectTemplate(object item, DependencyObject container) =>
        item is ChatMessageVm vm && vm.IsMine ? Mine! : Theirs!;
}

/// <summary>项目群聊面板：消息列表、文字发送、文件/文件夹上传（拖拽）、断点续传、实时推送。</summary>
public partial class ProjectChatPanel : UserControl
{
    private readonly ChatService _chat = new();
    private readonly ChatFileService _file = new();
    private readonly ObservableCollection<ChatMessageVm> _messages = new();
    private int _projectId;
    private bool _loadingOlder;
    private bool _canChat;

    public ProjectChatPanel()
    {
        InitializeComponent();
        MsgList.ItemsSource = _messages;
        _chat.MessageReceived += OnMessageReceived;
    }

    private void Panel_Loaded(object sender, RoutedEventArgs e) { }

    private void Panel_Unloaded(object sender, RoutedEventArgs e)
    {
        _chat.LeaveProject(_projectId);
    }

    /// <summary>打开某项目群聊（页面选中行时调用）。</summary>
    public async Task OpenProjectAsync(int projectId, string projectName)
    {
        _projectId = projectId;
        TitleText.Text = projectName;
        _messages.Clear();
        StatusBar.Visibility = Visibility.Collapsed;

        _canChat = _chat.CanAccessProjectChat(projectId);
        if (!_canChat)
        {
            ShowStatus("您没有该项目的群聊权限");
            SetInputEnabled(false);
            return;
        }
        SetInputEnabled(true);

        await _chat.EnsureMembersAsync(projectId);
        MemberCountText.Text = $"成员 {_chat.MemberCount(projectId)}";
        await _chat.MarkReadAsync(projectId);
        await _chat.JoinProjectAsync(projectId);
        if (!_chat.IsConnected)
            ShowStatus("聊天服务未连接，仅查看历史消息");

        LoadInitial();
    }

    private void LoadInitial()
    {
        _loadingOlder = true;
        var rows = _chat.LoadMessages(_projectId, 50);
        _messages.Clear();
        foreach (var r in rows) _messages.Add(ChatMessageVm.From(r, Session.CurrentUser?.UserId));
        _loadingOlder = false;
        MsgScroll.ScrollToEnd();
    }

    private void MsgScroll_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (_loadingOlder || _projectId <= 0 || _messages.Count == 0) return;
        if (e.VerticalOffset > 2) return;

        _loadingOlder = true;
        var before = _messages[0].MessageId;
        var older = _chat.LoadOlder(_projectId, before, 50);
        if (older.Count > 0)
        {
            foreach (var r in older.OrderBy(x => x.MessageId))
                _messages.Insert(0, ChatMessageVm.From(r, Session.CurrentUser?.UserId));
            // 尽量保持视口不跳（粗略估算每行高）
            MsgScroll.ScrollToVerticalOffset(e.VerticalOffset + older.Count * 44);
        }
        _loadingOlder = false;
    }

    private async void SendBtn_Click(object sender, RoutedEventArgs e)
    {
        var text = MsgInput.Text?.Trim();
        if (string.IsNullOrEmpty(text)) return;
        MsgInput.Clear();
        try
        {
            var msg = await _chat.SendTextAsync(_projectId, text);
            Append(msg);
            await _chat.NotifyNewMessageAsync(_projectId, msg.MessageId);
        }
        catch (Exception ex)
        {
            ShowStatus("发送失败: " + ex.Message);
        }
    }

    private void MsgInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            e.Handled = true;
            SendBtn_Click(sender, e);
        }
    }

    private void OnMessageReceived(int projectId, int messageId)
    {
        if (projectId != _projectId) return;
        Dispatcher.Invoke(() =>
        {
            if (_messages.Any(m => m.MessageId == messageId)) return; // 去重
            var msg = _chat.GetMessage(messageId);
            if (msg == null) return;
            Append(msg);
        });
    }

    private void Append(ProjChatMessage msg)
    {
        _messages.Add(ChatMessageVm.From(msg, Session.CurrentUser?.UserId));
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(MsgScroll.ScrollToEnd));
    }

    private async void UploadFileBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Multiselect = true };
        if (dlg.ShowDialog() != true) return;
        await UploadPathsAsync(dlg.FileNames.ToList());
    }

    private async void UploadFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "选择要上传的文件夹" };
        if (dlg.ShowDialog() != true) return;
        await UploadPathsAsync(new List<string> { dlg.FolderName });
    }

    private void Panel_DragEnter(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Panel_DragOver(object sender, DragEventArgs e) => Panel_DragEnter(sender, e);

    private async void Panel_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var items = (string[]?)e.Data.GetData(DataFormats.FileDrop) ?? Array.Empty<string>();
        await UploadPathsAsync(items.ToList());
    }

    private async Task UploadPathsAsync(List<string> paths)
    {
        if (_projectId <= 0 || !_canChat || paths.Count == 0) return;
        try
        {
            foreach (var p in paths)
            {
                if (Directory.Exists(p))
                {
                    await _file.UploadFolderAsync(_projectId, p,
                        new Progress<(string Name, int Index, int Total, double Percent)>(pr =>
                            ShowStatus($"上传 {pr.Name} ({pr.Index}/{pr.Total}) {pr.Percent:P0}")));
                    await AddFolderMessagesAsync(p);
                }
                else if (File.Exists(p))
                {
                    var name = Path.GetFileName(p);
                    ShowStatus($"上传 {name} ...");
                    await UploadSingleAsync(p, name, name);
                }
            }
            ShowStatus("上传完成");
        }
        catch (Exception ex)
        {
            ShowStatus("上传失败: " + ex.Message);
        }
    }

    private async Task UploadSingleAsync(string localPath, string displayName, string relativePath)
    {
        if (_chat.FileMessageExists(_projectId, relativePath.Replace('\\', '/')))
            return; // 已存在，防重复消息
        var (rel, size) = await _file.UploadFileAsync(_projectId, relativePath, localPath);
        await AddFileMessageAsync(displayName, rel, size);
    }

    private async Task AddFolderMessagesAsync(string folderPath)
    {
        var folderName = Path.GetFileName(folderPath.TrimEnd('\\', '/'));
        var files = Directory.EnumerateFiles(folderPath, "*", SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var file in files)
        {
            var relative = folderName + "/" + Path.GetRelativePath(folderPath, file).Replace('\\', '/');
            if (_chat.FileMessageExists(_projectId, relative)) continue;
            var info = new FileInfo(file);
            await AddFileMessageAsync(info.Name, relative, info.Length);
        }
    }

    private async Task AddFileMessageAsync(string displayName, string relativePath, long size)
    {
        var msg = await _chat.AddFileMessageAsync(_projectId, displayName, relativePath, size);
        Append(msg);
        await _chat.NotifyNewMessageAsync(_projectId, msg.MessageId);
    }

    private async void DownloadBtn_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not ChatMessageVm vm) return;
        var dlg = new SaveFileDialog { FileName = vm.FileName };
        if (dlg.ShowDialog() != true) return;
        try
        {
            await _file.DownloadAsync(_projectId, vm.FileRelativePath, dlg.FileName);
            MessageBox.Show("下载完成", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("下载失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ShowStatus(string text)
    {
        StatusText.Text = text;
        StatusBar.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SetInputEnabled(bool enabled)
    {
        UploadFileBtn.IsEnabled = enabled;
        UploadFolderBtn.IsEnabled = enabled;
        SendBtn.IsEnabled = enabled;
        MsgInput.IsEnabled = enabled;
    }
}
```

> 注意：`OpenFolderDialog` 需 .NET 8+（net9.0-windows 满足）。`MessageBox` 使用 `System.Windows`（已 using）。

- [ ] **Step 4: 构建验证**

Run:
```bash
cd "C:/Work/Project/QQCPA"
dotnet build QQCPA/QQCPA.csproj -c Debug
```
Expected: Build succeeded, 0 errors。

- [ ] **Step 5: Commit**

```bash
cd "C:/Work/Project/QQCPA"
git add QQCPA/Controls/ChatMessageVm.cs QQCPA/Controls/ProjectChatPanel.xaml QQCPA/Controls/ProjectChatPanel.xaml.cs
git commit -m "feat(chat): ProjectChatPanel 微信风格群聊面板（气泡/上传/拖拽/分页/实时）"
```

---

## Task 10: ProjectListPage 集成（右侧面板 + 选中事件）

**Files:**
- Modify: `QQCPA/Views/ProjectManagement/ProjectListPage.xaml`
- Modify: `QQCPA/Views/ProjectManagement/ProjectListPage.xaml.cs`

**Interfaces:**
- Consumes: Task 9 `ProjectChatPanel.OpenProjectAsync(int projectId, string projectName)`。
- Produces: 选中项目行 → 右侧显示群聊面板。

- [ ] **Step 1: XAML 加命名空间 + 右侧列 + GridSplitter + 面板**

`ProjectListPage.xaml` 顶部根 UserControl 标签加命名空间：

```xml
xmlns:controls="clr-namespace:QQCPA.Controls"
```

根 `<Grid>` 的 `<Grid.ColumnDefinitions>`（现有 3 列 Auto/Auto/*）末尾追加两列：

```xml
<ColumnDefinition Width="4"/>          <!-- GridSplitter -->
<ColumnDefinition Width="380" MinWidth="300" MaxWidth="700"/>
```

在根 Grid 内、busy indicator（`Grid.ColumnSpan="3"` 的 StackPanel）之前追加：

```xml
<!-- 右侧项目群聊面板 -->
<GridSplitter Grid.Column="3" Width="4" VerticalAlignment="Stretch" Background="#FFD0D0D0"/>
<controls:ProjectChatPanel x:Name="ChatPanel" Grid.Column="4" Visibility="Collapsed"/>
```

> 现有内容（SearchPanel 列0、SearchSplitter 列1、数据面板列2）与 busy indicator（列 0-2 跨 3 列）均不受影响。

- [ ] **Step 2: 代码隐藏接选中事件**

`ProjectListPage.xaml.cs` 构造器 `InitializeComponent();` 之后加：

```csharp
ProjectGridView.CurrentItemChanged += ProjectGridView_CurrentItemChanged;
```

类内新增事件处理器（放在 `ProjectGrid_MouseDoubleClick` 附近）：

```csharp
private async void ProjectGridView_CurrentItemChanged(object sender,
    DevExpress.Xpf.Grid.CurrentItemChangedEventArgs e)
{
    var row = e.NewItem as ProjectListRow;
    if (row == null)
    {
        ChatPanel.Visibility = Visibility.Collapsed;
        return;
    }
    ChatPanel.Visibility = Visibility.Visible;
    try
    {
        await ChatPanel.OpenProjectAsync(row.ProjectId, row.Name);
    }
    catch (Exception ex)
    {
        MessageBox.Show("打开群聊失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
```

> `DevExpress.Xpf.Grid` 已由现有 using 覆盖（`dxg:` 前缀对应命名空间）；如无则加 `using DevExpress.Xpf.Grid;`。

- [ ] **Step 3: 构建验证**

Run:
```bash
cd "C:/Work/Project/QQCPA"
dotnet build QQCPA/QQCPA.csproj -c Debug
```
Expected: Build succeeded, 0 errors。

- [ ] **Step 4: Commit**

```bash
cd "C:/Work/Project/QQCPA"
git add QQCPA/Views/ProjectManagement/ProjectListPage.xaml QQCPA/Views/ProjectManagement/ProjectListPage.xaml.cs
git commit -m "feat(chat): ProjectListPage 选中项目行右侧展示群聊面板"
```

---

## Task 11: 端到端验证

**Files:**
- 无代码变更（验证）。

**Interfaces:**
- Consumes: 全部先前任务。

- [ ] **Step 1: 整体构建**

Run:
```bash
cd "C:/Work/Project/QQCPA"
dotnet build QQCPA.FileServer/QQCPA.FileServer.csproj -c Debug
dotnet build QQCPA/QQCPA.csproj -c Debug
```
Expected: 两个项目均 0 errors。

- [ ] **Step 2: 确认 FileServer 在线（HTTP + FTP）**

```bash
curl -s http://localhost:5000/healthz
netstat -ano | findstr ":5000 " | head -3
netstat -ano | findstr ":21 " | head -3
```
Expected: `{"status":"ok"}`；5000 与 21 端口均有监听。

- [ ] **Step 3: 手动 UI 验证清单（admin/Eqqcpa165 登录）**

启动客户端：
```bash
cd "C:/Work/Project/QQCPA"
dotnet run --project QQCPA/QQCPA.csproj --no-build
```
用 `admin/Eqqcpa165` 登录，进入 项目管理 → 项目信息（模块 003→003002），逐项核对：

1. 点击列表任一行项目 → 右侧出现群聊面板，标题为项目名、显示成员数。
2. 输入文字 → 发送 → 消息以右绿泡显示；同一项目另开一个客户端账号（项目关联人）可见实时消息。
3. 点"上传文件"传一个 >8MB 文件 → 出现文件卡片（名/大小/下载），文件可下载且字节一致。
4. 点"上传文件夹"选含子目录的文件夹 → 每个文件一条消息，`relativePath` 含目录层级。
5. 把文件/文件夹拖入面板 → 同 3/4 效果。
6. 滚动消息到顶部 → 加载更早消息（分页）。
7. 断点续传：上传大文件到约 50% 时关掉客户端，重启后重传同一文件 → 观察 `C:\QQCPA_ChatFiles\_temp\*.part` 在重启前大小非 0、续传后完成，最终文件 SHA256 与本地一致。
8. 用仅模块 003 权限、但不属于该项目成员的账号登录 → 打开群聊显示"您没有该项目的群聊权限"。
9. 数据库核对：`SELECT COUNT(*) FROM Proj_GroupMembers; SELECT COUNT(*) FROM Proj_ChatMessage; SELECT COUNT(*) FROM Proj_MessageReadStatus;` 数据存在。

- [ ] **Step 4: 既有功能回归（FlaUI 冒烟）**

按记忆 [[qqcpa-ui-verification]] 用 UI 自动化确认 ProjectListPage 原有操作（新增/修改/搜索/双击打开编辑）不回归。至少确认页面能加载、工具栏按钮可用。

- [ ] **Step 5: 最终提交（如验证中发现修正则单独 commit）**

如有验证修正，按 Task 归属分别提交；无则无操作。最后 `git status` 应干净。

---

## Self-Review 记录

- **Spec 覆盖**：§3 数据库（Task 1+2）✓；§4 FileServer（Task 3/4/5）✓；§5 客户端上传（Task 8）✓；§6 成员/权限（Task 7 `CanAccessProjectChat`+`EnsureMembersAsync`）✓；§7 UI（Task 9/10）✓；§9 实时（Task 5+7 `MessageReceived`）✓；§10 错误处理（各任务 try/catch + 状态横幅）✓；§12 测试（Task 11）✓；§14 文件清单全命中。
- **占位符**：无 TBD/TODO；所有代码完整给出。
- **类型一致性**：`ChatUploadService` 返回 tuple 与端点使用一致；`ChatService`/`ChatFileService` 方法签名在 Task 7/8/9/10 间一致；`OpenProjectAsync(int, string)` 在 Task 9 定义、Task 10 调用。
