# 项目文件管理面板 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把 ProjectWindow 两个 tab 里的文件列表合并为 DXTabControl 右侧的独立「文件管理」面板：Explorer 式文件夹下钻、拖拽/按钮上传（文件夹+单文件、断点续传）、下载断点续传、历史文件来源标注。

**Architecture:** 复用群聊文件基建（`ChatUploadService`/`ChatFileService`/`ChatUploadManager`/`ChatFolderDownloader`），FileServer 挂第二组同实现路由 `/api/projectfiles/*` 指向新根 `C:\QQCPA_ProjectFiles\{projectId}\`；任务表 `Proj_UploadTask` 加 `TaskType` 列区分聊天域与文件管理域（域 1 完成时不写聊天消息）。面板为独立 UserControl `ProjectFilePanel`，窗口注入权限回调。

**Tech Stack:** .NET 9 WPF + DevExpress 26.1（GridControl/TableView）、ASP.NET Core Minimal API（FileServer）、EF Core 9（DB-first，`SageLightDbContext`）、xUnit（后端直测 + STA 渲染直测）。

**Spec:** `docs/superpowers/specs/2026-09-16-project-file-manage-design.md`（本计划从 spec 出发，执行者需同时读 spec）

## Global Constraints

- 每个任务只构建相关项目，**不要构建整个解决方案**：客户端 `dotnet build QQCPA/QQCPA.csproj`；FileServer `dotnet build QQCPA.FileServer/QQCPA.FileServer.csproj`（**构建前必须先停 FileServer**，运行中的 exe 锁自身文件：`taskkill //IM QQCPA.FileServer.exe //F`）。
- 跑任何涉及 `Proj_UploadTask`/Manager/面板渲染的测试前，**不能有 QQCPA.exe 在跑**（应用进程与测试进程会抢同一条任务）。
- 传输类测试前**手动启动 FileServer**（应用不会自动拉起）：`QQCPA.FileServer/bin/Debug/net9.0/QQCPA.FileServer.exe`（后台运行），探活 `curl -s http://localhost:5000/healthz`。
- `database/*.sql` **必须带 UTF-8 BOM**（否则 sqlcmd 按 GBK 解码，中文注释行会静默吞掉下一行）。写完必须 `xxd database/<file>.sql | head -1` 验证前三个字节是 `efbb bf`。
- 测试库：SQL Server `localhost/sagelightdb`；测试用户 liujw/961217（`BackendSession.LoginAsTestUser()`）；探针项目 `ProjectId = 52987`。
- 新上传文件**不写** `File_Management`（spec §5.3：清单由服务端派生，该表只承载历史数据）。
- **聊天域行为零改动**：`TaskType` 默认 0；`Enqueue`/`GetTasksFor` 新参数全部带默认值，现有调用方（ProjectChatPanel、既有测试）不改一行也要通过既有测试。
- 所有新测试类挂 `[Collection("QQCPA Backend")]`（Task 4 纯函数测试除外），沿用 `TC-PF*` 编号。
- 提交信息中文、格式对齐近史（`feat(...)`/`test(...)`/`refactor(...)`），结尾带 `Co-Authored-By: Claude Code <noreply@anthropic.com>`。
- 本机 RDP 会话无法注入合成输入，且折叠容器在 UIA 树是空壳：**上传/拖拽/原生对话框/双击等交互不做 FlaUI 自动化**，一律走后端直测 + STA 渲染直测，需要交互的写 Skip 用例并注明原因。

## 文件结构总览

| 文件 | 动作 | 职责 |
|---|---|---|
| `QQCPA.FileServer/ChatUploadService.cs` | 改 | `ListFiles` 返回 mtime；新增 `Delete`（单文件/递归文件夹） |
| `QQCPA.FileServer/Program.cs` | 改 | 路由体提取共享映射；第二实例 + `/api/projectfiles/*` |
| `QQCPA.FileServer/appsettings.json` | 改 | 加 `ProjectFiles:RootPath` |
| `QQCPA/Services/ChatFileService.cs` | 改 | 路由前缀参数化；`DeleteAsync`；`Mtime` 解析 |
| `QQCPA/Models/ProjUploadTask.cs` | 改 | 加 `TaskType` 属性 |
| `QQCPA/Data/SageLightDbContext.cs` | 改 | `TaskType` 列注释 |
| `QQCPA/Services/UploadTaskSnapshot.cs` | 改 | `UploadTaskDomain` 枚举；快照加 `Domain` |
| `QQCPA/Services/ChatUploadManager.cs` | 改 | `Enqueue` 域+targetPrefix；`GetTasksFor` 域过滤；`FinishAsync` 域分支 |
| `database/project-file-manage.sql` | 新 | `Proj_UploadTask` 加 `TaskType`（BOM） |
| `QQCPA/Services/FolderLevelBuilder.cs` | 新 | 递归清单折叠成当前层（纯函数） |
| `QQCPA/Services/ProjectHistoricalFiles.cs` | 新 | 历史文件来源标注映射 |
| `QQCPA/Controls/ProjectFilePanel.xaml(.cs)` | 新 | 文件管理面板（视图 + 发起） |
| `QQCPA/Views/ProjectManagement/ProjectWindow.xaml(.cs)` | 改 | 两列布局挂面板；移除双 Tab 旧文件区与处理器 |
| `QQCPA.UITests/ProjectFilesEndpointTests.cs` | 新 | Task 1 测试 |
| `QQCPA.UITests/ChatFileServiceRouteTests.cs` | 新 | Task 2 测试 |
| `QQCPA.UITests/ChatUploadTaskTypeTests.cs` | 新 | Task 3 测试 |
| `QQCPA.UITests/FolderLevelBuilderTests.cs` | 新 | Task 4 测试 |
| `QQCPA.UITests/ProjectHistoricalFilesTests.cs` | 新 | Task 5 测试 |
| `QQCPA.UITests/ProjectFilePanelRenderTests.cs` | 新 | Task 6 测试 |
| `QQCPA.UITests/ProjectWindowFilePanelTests.cs` | 新 | Task 7 测试 |
| `QQCPA.UITests/ProjectFileManageE2ETests.cs` | 新 | Task 8 测试 |

---

### Task 1: FileServer — /api/projectfiles/* 路由组 + 删除端点 + mtime

**Files:**
- Modify: `QQCPA.FileServer/ChatUploadService.cs`
- Modify: `QQCPA.FileServer/Program.cs`
- Modify: `QQCPA.FileServer/appsettings.json`
- Test: `QQCPA.UITests/ProjectFilesEndpointTests.cs`（新）

**Interfaces:**
- Consumes: 既有 `ChatUploadService`（按根路径参数化）、`SanitizeRelativePath`、`ResolveWithinProject`。
- Produces（后续任务依赖）:
  - `GET/POST /api/projectfiles/*` 全套端点（与聊天同构、指向新根）
  - `POST /api/projectfiles/delete`，请求体 `{ projectId, relativePath }`，响应 `{ kind, deletedFiles }`
  - folder 清单响应每项含 `mtime`（ISO-8601 UTC）

- [ ] **Step 1: 写失败测试**

新建 `QQCPA.UITests/ProjectFilesEndpointTests.cs`：

```csharp
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>项目文件管理路由组直测（真 HTTP，非 mock）。前置：FileServer 在线（新代码）。
/// spec 2026-09-16 §6：与聊天同实现、指向新根 C:\QQCPA_ProjectFiles；delete 为本域独有端点。</summary>
[Collection("QQCPA Backend")]
public class ProjectFilesEndpointTests
{
    private const int ProjectId = 52987;
    private const string ServerFilesRoot = @"C:\QQCPA_ProjectFiles";
    private static readonly HttpClient Http = new() { BaseAddress = new Uri("http://localhost:5000") };

    private readonly ITestOutputHelper _out;
    public ProjectFilesEndpointTests(ITestOutputHelper output) => _out = output;

    private static void RequireServer()
    {
        var resp = Http.GetAsync("/healthz").GetAwaiter().GetResult();
        Assert.True(resp.IsSuccessStatusCode, "FileServer 未在线：先启动 QQCPA.FileServer（http://localhost:5000/healthz）");
    }

    [Fact(DisplayName = "TC-PFAPI-01 projectfiles 分片上传完整落盘到新根，folder 清单含 mtime")]
    public async Task UploadRoundTrips_ToProjectFilesRoot()
    {
        RequireServer();
        var prefix = $"PfApi-{Guid.NewGuid():N}";
        var dir = Path.Combine(ServerFilesRoot, ProjectId.ToString(), prefix, "sub");
        try
        {
            using var initResp = await Http.PostAsJsonAsync("/api/projectfiles/upload/init",
                new { projectId = ProjectId, relativePath = $"{prefix}/sub/a.txt", fileName = "a.txt", totalSize = 3L });
            initResp.EnsureSuccessStatusCode();
            using var init = JsonDocument.Parse(await initResp.Content.ReadAsStringAsync());
            var uploadId = init.RootElement.GetProperty("uploadId").GetString();

            using var chunk = new ByteArrayContent(new byte[] { 1, 2, 3 });
            using var chunkResp = await Http.PostAsync($"/api/projectfiles/upload/chunk?uploadId={uploadId}&offset=0", chunk);
            chunkResp.EnsureSuccessStatusCode();

            using var done = await Http.PostAsJsonAsync("/api/projectfiles/upload/complete",
                new { uploadId, projectId = ProjectId, relativePath = $"{prefix}/sub/a.txt", totalSize = 3L });
            done.EnsureSuccessStatusCode();
            Assert.True(File.Exists(Path.Combine(dir, "a.txt")), "新根未落盘");

            // exists：断点续传真相源
            using var ex = await Http.PostAsJsonAsync("/api/projectfiles/upload/exists",
                new { projectId = ProjectId, paths = new[] { $"{prefix}/sub/a.txt", $"{prefix}/nothere.txt" } });
            ex.EnsureSuccessStatusCode();
            using var exDoc = JsonDocument.Parse(await ex.Content.ReadAsStringAsync());
            Assert.Contains($"{prefix}/sub/a.txt",
                exDoc.RootElement.GetProperty("existing").EnumerateArray().Select(e => e.GetString()));

            // folder 清单：path/size/mtime
            using var list = await Http.GetAsync($"/api/projectfiles/upload/folder?projectId={ProjectId}&prefix={prefix}");
            list.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
            var file = doc.RootElement.GetProperty("files").EnumerateArray().Single();
            Assert.Equal($"{prefix}/sub/a.txt", file.GetProperty("path").GetString());
            Assert.Equal(3L, file.GetProperty("size").GetInt64());
            Assert.True(DateTime.TryParse(file.GetProperty("mtime").GetString(), out _), "mtime 缺失或不可解析");

            // 下载：Range 开关就位（HEAD/GET 200）
            using var dl = await Http.GetAsync($"/api/projectfiles/files/{ProjectId}/{prefix}/sub/a.txt");
            Assert.True(dl.IsSuccessStatusCode, "新根下载端点不可用");
        }
        finally
        {
            try { Directory.Delete(Path.Combine(ServerFilesRoot, ProjectId.ToString(), prefix), true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-PFAPI-02 delete 删单文件与递归文件夹，越界/空路径拒绝")]
    public async Task Delete_RemovesFileOrFolder_RejectsTraversal()
    {
        RequireServer();
        var prefix = $"PfDel-{Guid.NewGuid():N}";
        var root = Path.Combine(ServerFilesRoot, ProjectId.ToString(), prefix);
        Directory.CreateDirectory(Path.Combine(root, "sub"));
        File.WriteAllText(Path.Combine(root, "a.txt"), "a");
        File.WriteAllText(Path.Combine(root, "sub", "b.txt"), "b");
        try
        {
            using (var r = await Http.PostAsJsonAsync("/api/projectfiles/delete",
                new { projectId = ProjectId, relativePath = $"{prefix}/a.txt" }))
            {
                r.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
                Assert.Equal("file", doc.RootElement.GetProperty("kind").GetString());
            }
            Assert.False(File.Exists(Path.Combine(root, "a.txt")));

            using (var r = await Http.PostAsJsonAsync("/api/projectfiles/delete",
                new { projectId = ProjectId, relativePath = prefix }))
            {
                r.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
                Assert.Equal("folder", doc.RootElement.GetProperty("kind").GetString());
                Assert.Equal(1, doc.RootElement.GetProperty("deletedFiles").GetInt32());
            }
            Assert.False(Directory.Exists(root), "文件夹未递归删除");

            using var bad = await Http.PostAsJsonAsync("/api/projectfiles/delete",
                new { projectId = ProjectId, relativePath = "../escape" });
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }
}
```

- [ ] **Step 2: 构建测试项目并确认失败**

Run: `dotnet build QQCPA.UITests/QQCPA.UITests.csproj`
Expected: 构建成功（测试类只依赖 HttpClient）。
Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build --filter "FullyQualifiedName~ProjectFilesEndpointTests"`
Expected: **FAIL**（若 FileServer 未运行 → RequireServer 断言失败；若运行的是旧代码 → 404 / mtime 缺失断言失败）。记录失败输出。

- [ ] **Step 3: 实现 ChatUploadService 改动**

`QQCPA.FileServer/ChatUploadService.cs`：

3a. `ChatFolderFile` record 加 mtime（替换原 record 定义）：

```csharp
/// <summary>文件夹清单一行（camelCase：path/size/mtime）。mtime 为 2026-09-16 文件管理面板新增；
/// 聊天端点同步返回但聊天 UI 不消费——加字段向后兼容，避免两份清单代码分叉。</summary>
public record ChatFolderFile(string Path, long Size, DateTime? Mtime = null);
```

3b. `ListFiles` 的 Select 填 mtime（把原来的 `.Select(f => new ChatFolderFile(prefixPart + ..., TryGetFileLength(f)))` 换成）：

```csharp
            .Select(f => new ChatFolderFile(prefixPart + Path.GetRelativePath(root, f).Replace('\\', '/'),
                TryGetFileLength(f), File.GetLastWriteTimeUtc(f)))
```

3c. 类内新增 `Delete` 方法（放在 `ListFiles` 之后）：

```csharp
    /// <summary>删除单文件或递归删除文件夹（项目文件管理域专用；聊天域刻意不做删除）。
    /// 路径合法性由 SanitizeRelativePath + ResolveWithinProject 把关，与上传/下载同标准。
    /// 返回 kind：file/folder/missing（missing 幂等，不抛 404——删除已不存在的路径视为成功）。</summary>
    public ProjectFilesDeleteResult Delete(int projectId, string relativePath)
    {
        var rel = SanitizeRelativePath(relativePath);
        if (rel.Length == 0) throw new ArgumentException("相对路径不能为空", nameof(relativePath));
        var full = ResolveWithinProject(projectId, rel);
        if (File.Exists(full))
        {
            File.Delete(full);
            return new ProjectFilesDeleteResult("file", 1);
        }
        if (Directory.Exists(full))
        {
            var count = Directory.EnumerateFiles(full, "*",
                new EnumerationOptions { RecurseSubdirectories = true }).Count();
            Directory.Delete(full, true);
            return new ProjectFilesDeleteResult("folder", count);
        }
        return new ProjectFilesDeleteResult("missing", 0);
    }
```

3d. 文件末尾 record 区新增：

```csharp
/// <summary>delete 请求体（camelCase：projectId/relativePath）。</summary>
public record ProjectFilesDeleteRequest(int ProjectId, string RelativePath);

/// <summary>delete 响应（camelCase：kind/deletedFiles）。kind：file/folder/missing。</summary>
public record ProjectFilesDeleteResult(string Kind, int DeletedFiles);
```

- [ ] **Step 4: 实现 Program.cs 路由组**

`QQCPA.FileServer/Program.cs`：

4a. 把 `var chatRoot = ...` 到 `builder.Services.AddSingleton(new ChatUploadService(chatRoot));`（第 32–34 行附近）替换为：

```csharp
var chatRoot = builder.Configuration.GetValue<string>("Chat:RootPath") ?? "C:\\QQCPA_ChatFiles";
Directory.CreateDirectory(chatRoot);
var chatSvc = new ChatUploadService(chatRoot);
builder.Services.AddSingleton(chatSvc);

// 项目文件管理：与聊天同机制、不同物理根（spec 2026-09-16 §5.1/§6）
var projectFilesRoot = builder.Configuration.GetValue<string>("ProjectFiles:RootPath") ?? "C:\\QQCPA_ProjectFiles";
Directory.CreateDirectory(projectFilesRoot);
var projectSvc = new ChatUploadService(projectFilesRoot);
```

4b. 把 `var app = builder.Build();` 之后的「健康检查」与「分块上传/下载端点」两大段（原 39–158 行）替换为：

```csharp
var app = builder.Build();
app.UseCors();

// 健康检查（探活）
app.MapGet("/healthz", () => Results.Ok(new { status = "ok" }));

// ---- 分块上传/下载端点：聊天与项目文件两组同实现、各自根（spec §6） ----
MapFileTransferEndpoints(app, "api/chat", chatSvc);
MapFileTransferEndpoints(app, "api/projectfiles", projectSvc);

// 项目文件管理独有：删除（聊天域不做删除）
app.MapPost("/api/projectfiles/delete", (ProjectFilesDeleteRequest req) =>
{
    try { return Results.Ok(projectSvc.Delete(req.ProjectId, req.RelativePath)); }
    catch (ArgumentException) { return Results.BadRequest("非法相对路径"); }
});

// ---- 项目群聊实时推送 Hub ----
app.MapHub<ProjectChatHub>("/chatHub");
```

4c. 文件末尾（`await app.RunAsync();` 之后）追加共享映射本地函数（路由体从原内联 lambda 原样搬入，仅参数化前缀与 svc；聊天行为零改动）：

```csharp
/// <summary>聊天与项目文件两组端点的共享映射（同一实现、不同根与路由前缀）。</summary>
static void MapFileTransferEndpoints(IEndpointRouteBuilder endpoints, string apiPrefix, ChatUploadService svc)
{
    endpoints.MapPost($"/{apiPrefix}/upload/init", (ChatUploadInitRequest req) =>
    {
        try { return Results.Ok(svc.Init(req.ProjectId, req.RelativePath, req.TotalSize)); }
        catch (ArgumentException) { return Results.BadRequest("非法相对路径"); }
    });

    endpoints.MapGet($"/{apiPrefix}/upload/status", (string uploadId) =>
    {
        try { return Results.Ok(new { uploadId, tempSize = svc.GetTempSize(uploadId) }); }
        catch (ArgumentException) { return Results.BadRequest("非法 uploadId"); }
    });

    endpoints.MapPost($"/{apiPrefix}/upload/chunk", async (HttpRequest request) =>
    {
        var uploadId = request.Query["uploadId"].ToString();
        if (!long.TryParse(request.Query["offset"], out var offset) || string.IsNullOrEmpty(uploadId))
            return Results.BadRequest("uploadId 与 offset 必填");
        try
        {
            var received = await svc.AppendChunkAsync(uploadId, offset, request.Body);
            return Results.Ok(new { received });
        }
        catch (FileNotFoundException) { return Results.NotFound("分片不存在，请先 init"); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { current = long.Parse(ex.Message) }); }
        catch (ArgumentException) { return Results.BadRequest("非法 uploadId"); }
    });

    endpoints.MapPost($"/{apiPrefix}/upload/complete", (ChatUploadCompleteRequest req) =>
    {
        try { return Results.Ok(svc.Complete(req.UploadId, req.ProjectId, req.RelativePath, req.TotalSize)); }
        catch (FileNotFoundException) { return Results.NotFound("未找到分片文件"); }
        catch (InvalidDataException ex) { return Results.BadRequest(ex.Message); }
        catch (ArgumentException) { return Results.BadRequest("非法 uploadId 或相对路径"); }
    });

    endpoints.MapGet($"/{apiPrefix}/files/{{projectId}}/{{**path}}", (int projectId, string path) =>
    {
        try
        {
            var rel = ChatUploadService.SanitizeRelativePath(path);
            var fullPath = svc.GetFileFullPath(projectId, rel);
            if (!File.Exists(fullPath)) return Results.NotFound();
            // enableRangeProcessing：断点续传的前提（chat spec §14.7），两组端点同样开启
            return Results.File(fullPath, "application/octet-stream", Path.GetFileName(rel),
                enableRangeProcessing: true);
        }
        catch (ArgumentException) { return Results.BadRequest("非法相对路径"); }
    });

    endpoints.MapPost($"/{apiPrefix}/upload/exists", (ChatUploadExistsRequest req) =>
    {
        if (req.Paths is null || req.Paths.Count == 0)
            return Results.Ok(new ChatExistsResult(Array.Empty<string>(), Array.Empty<string>()));
        if (req.Paths.Count > 20000) return Results.BadRequest("paths 超过 20000 条");
        try { return Results.Ok(svc.GetExisting(req.ProjectId, req.Paths)); }
        catch (ArgumentException) { return Results.BadRequest("非法路径"); }
    });

    endpoints.MapGet($"/{apiPrefix}/upload/folder", (int projectId, string? prefix) =>
    {
        try { return Results.Ok(svc.ListFiles(projectId, prefix ?? "", 50000)); }
        catch (ArgumentException) { return Results.BadRequest("非法相对路径"); }
    });
}
```

4d. `appsettings.json` 整体替换为：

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
  },
  "ProjectFiles": {
    "RootPath": "C:\\QQCPA_ProjectFiles"
  }
}
```

- [ ] **Step 5: 重启 FileServer（新代码）并跑测试**

Run（FileServer 若在跑先停）: `taskkill //IM QQCPA.FileServer.exe //F 2>/dev/null; dotnet build QQCPA.FileServer/QQCPA.FileServer.csproj`
Expected: 构建成功。
Run: 后台启动 `QQCPA.FileServer/bin/Debug/net9.0/QQCPA.FileServer.exe`，等 `curl -s http://localhost:5000/healthz` 返回 ok。
Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectFilesEndpointTests"`
Expected: **PASS**（2 个用例）。

- [ ] **Step 6: 聊天路由回归（Program.cs 重构不伤旧路径）**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ChatUploadEndpointTests|FullyQualifiedName~ChatFileServiceTests"`
Expected: **PASS**（既有用例全部通过）。

- [ ] **Step 7: Commit**

```bash
git add QQCPA.FileServer/ChatUploadService.cs QQCPA.FileServer/Program.cs QQCPA.FileServer/appsettings.json QQCPA.UITests/ProjectFilesEndpointTests.cs
git commit -m "feat(fileserver): /api/projectfiles 路由组——同实现双根 + 删除端点 + 清单 mtime

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 2: ChatFileService — 路由前缀参数化 + DeleteAsync + Mtime 解析

**Files:**
- Modify: `QQCPA/Services/ChatFileService.cs`
- Test: `QQCPA.UITests/ChatFileServiceRouteTests.cs`（新）

**Interfaces:**
- Consumes: Task 1 的 `/api/projectfiles/*` 端点形态。
- Produces（后续任务依赖）:
  - `new ChatFileService(string? serverUrl = null, string? routePrefix = null)`（默认 `chat`）
  - `new ChatFileService(string? serverUrl, HttpMessageHandler? handler, string? routePrefix = null)`（可注入 handler 直测）
  - `Task DeleteAsync(int projectId, string relativePath, CancellationToken ct = default)`
  - `ChatFolderFileItem(string Path, long Size, DateTime? Mtime = null)`（record 加尾参）

- [ ] **Step 1: 写失败测试**

新建 `QQCPA.UITests/ChatFileServiceRouteTests.cs`：

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>ChatFileService 路由前缀 / delete / mtime 客户端行为直测（假 HttpMessageHandler，无服务端依赖）。</summary>
[Collection("QQCPA Backend")]
public class ChatFileServiceRouteTests
{
    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = new();

        public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } =
            _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                // exists/folder 两个 JSON 端点的超集响应，默认对全部端点够用
                Content = new StringContent("{\"existing\":[],\"invalid\":[],\"files\":[],\"truncated\":false}",
                    Encoding.UTF8, "application/json")
            };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(Respond(request));
        }
    }

    [Fact(DisplayName = "TC-PFSVC-01 默认前缀走 /api/chat，projectfiles 前缀走 /api/projectfiles")]
    public async Task RoutePrefix_SelectsApiGroup()
    {
        var chatHandler = new RecordingHandler();
        var chat = new ChatFileService("http://test", chatHandler);
        await chat.GetExistingAsync(1, new[] { "a.txt" });
        Assert.Equal("/api/chat/upload/exists", chatHandler.Requests[0].RequestUri!.AbsolutePath);

        var pfHandler = new RecordingHandler();
        var pf = new ChatFileService("http://test", pfHandler, "projectfiles");
        await pf.GetExistingAsync(1, new[] { "a.txt" });
        Assert.Equal("/api/projectfiles/upload/exists", pfHandler.Requests[0].RequestUri!.AbsolutePath);

        await pf.ListFolderFilesAsync(1, "x");
        Assert.Equal("/api/projectfiles/upload/folder",
            pfHandler.Requests[1].RequestUri!.AbsolutePath.Split('?')[0]);

        await pf.DownloadAsync(1, "a b/c.txt", PathOf("t.dat"));
        Assert.Equal("/api/projectfiles/files/1/a%20b/c.txt", pfHandler.Requests[2].RequestUri!.AbsolutePath);
    }

    private static string PathOf(string name) => System.IO.Path.Combine(System.IO.Path.GetTempPath(), name);

    [Fact(DisplayName = "TC-PFSVC-02 DeleteAsync POST 到 {前缀}/delete，body 含 projectId 与 relativePath")]
    public async Task DeleteAsync_PostsToDeleteEndpoint()
    {
        var h = new RecordingHandler();
        var svc = new ChatFileService("http://test", h, "projectfiles");
        await svc.DeleteAsync(52987, "Folder/x.txt");

        var req = h.Requests.Single();
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.Equal("/api/projectfiles/delete", req.RequestUri!.AbsolutePath);
        var body = await req.Content!.ReadAsStringAsync();
        Assert.Contains("\"projectId\":52987", body);
        Assert.Contains("\"relativePath\":\"Folder/x.txt\"", body);
    }

    [Fact(DisplayName = "TC-PFSVC-03 ListFolderFilesAsync 解析 mtime 字段，缺失时为 null")]
    public async Task ListFolderFilesAsync_ParsesMtime()
    {
        var h = new RecordingHandler
        {
            Respond = _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"files\":[{\"path\":\"a.txt\",\"size\":3,\"mtime\":\"2026-09-16T08:30:00Z\"}," +
                    "{\"path\":\"b.txt\",\"size\":4}],\"truncated\":false}",
                    Encoding.UTF8, "application/json")
            }
        };
        var svc = new ChatFileService("http://test", h);
        var res = await svc.ListFolderFilesAsync(1, "");
        Assert.Equal(2, res.Files.Count);
        Assert.Equal(new DateTime(2026, 9, 16, 8, 30, 0, DateTimeKind.Utc), res.Files[0].Mtime);
        Assert.Null(res.Files[1].Mtime);
    }
}
```

- [ ] **Step 2: 构建并确认失败**

Run: `dotnet build QQCPA.UITests/QQCPA.UITests.csproj`
Expected: **编译 FAIL**（`ChatFileService` 无 `routePrefix`/`DeleteAsync`、`ChatFolderFileItem` 无 `Mtime`）。记录报错。

- [ ] **Step 3: 实现 ChatFileService 改动**

`QQCPA/Services/ChatFileService.cs`：

3a. 字段与构造器（替换现有两个构造器与 `_http` 声明）：

```csharp
    private readonly HttpClient _http;
    /// <summary>路由组前缀：聊天 = /api/chat，项目文件管理 = /api/projectfiles（spec 2026-09-16 §6）。</summary>
    private readonly string _api;

    public ChatFileService(string? serverUrl = null, string? routePrefix = null) : this(serverUrl, null, routePrefix) { }

    /// <summary>可注入 HttpMessageHandler 的构造重载：让「服务端回 200 / 206 / 416」等分支可被直测。</summary>
    public ChatFileService(string? serverUrl, HttpMessageHandler? handler, string? routePrefix = null)
    {
        var url = serverUrl ?? ConfigurationManager.AppSettings["ChatServerUrl"] ?? "http://localhost:5000";
        _http = handler is null
            ? new HttpClient { BaseAddress = new Uri(url), Timeout = TimeSpan.FromMinutes(30) }
            : new HttpClient(handler) { BaseAddress = new Uri(url), Timeout = TimeSpan.FromMinutes(30) };
        _api = "/api/" + (string.IsNullOrEmpty(routePrefix) ? "chat" : routePrefix);
    }
```

3b. 全部 URL 模板改为 `_api` 前缀（共 8 处）：`GetExistingAsync` 的 `"/api/chat/upload/exists"` → ` $"{_api}/upload/exists"`；`ListFolderFilesAsync` → `$"{_api}/upload/folder?projectId=..."`；`DownloadAsync` 与 `DownloadToFileAsync` 的 url → `$"{_api}/files/{projectId}/{escaped}"`；`GetStatusAsync` → `$"{_api}/upload/status?uploadId={uploadId}"`；`InitAsync` → `$"{_api}/upload/init"`；`PostChunkAsync` → `$"{_api}/upload/chunk?uploadId={uploadId}&offset={offset}"`；`CompleteAsync` → `$"{_api}/upload/complete"`。

3c. `ListFolderFilesAsync` 的行构造（替换原来的单行 `list.Add(...)`）：

```csharp
        foreach (var f in doc.RootElement.GetProperty("files").EnumerateArray())
        {
            DateTime? mtime = null;
            if (f.TryGetProperty("mtime", out var m) && m.ValueKind == JsonValueKind.String
                && DateTime.TryParse(m.GetString(), System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal,
                    out var dt))
                mtime = dt;
            list.Add(new ChatFolderFileItem(f.GetProperty("path").GetString()!, f.GetProperty("size").GetInt64(), mtime));
        }
```

3d. `DownloadToFileAsync` 之后新增：

```csharp
    /// <summary>删除服务端单文件或文件夹（递归）。404/400 由 EnsureSuccessStatusCode 抛 HttpRequestException。</summary>
    public async Task DeleteAsync(int projectId, string relativePath, CancellationToken ct = default)
    {
        var payload = JsonSerializer.Serialize(new { projectId, relativePath });
        using var resp = await _http.PostAsync($"{_api}/delete",
            new StringContent(payload, System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
    }
```

3e. 文件末尾 record 区：`ChatFolderFileItem` 加尾参：

```csharp
/// <summary>文件夹清单一行。Mtime 为文件管理面板新增（spec §6），聊天用法不消费。</summary>
public sealed record ChatFolderFileItem(string Path, long Size, DateTime? Mtime = null);
```

- [ ] **Step 4: 构建、跑测试**

Run: `dotnet build QQCPA.UITests/QQCPA.UITests.csproj`
Expected: 编译成功（QQCPA 主工程随之构建成功）。
Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build --filter "FullyQualifiedName~ChatFileServiceRouteTests"`
Expected: **PASS**（3 个用例）。

- [ ] **Step 5: Commit**

```bash
git add QQCPA/Services/ChatFileService.cs QQCPA.UITests/ChatFileServiceRouteTests.cs
git commit -m "refactor(chat-svc): ChatFileService 路由前缀参数化 + DeleteAsync + mtime 解析

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 3: Proj_UploadTask.TaskType + ChatUploadManager 域隔离

**Files:**
- Create: `database/project-file-manage.sql`（UTF-8 BOM）
- Modify: `QQCPA/Models/ProjUploadTask.cs`
- Modify: `QQCPA/Data/SageLightDbContext.cs`（约 694 行处，`ProjUploadTask` 映射块）
- Modify: `QQCPA/Services/UploadTaskSnapshot.cs`
- Modify: `QQCPA/Services/ChatUploadManager.cs`
- Test: `QQCPA.UITests/ChatUploadTaskTypeTests.cs`（新）

**Interfaces:**
- Consumes: Task 2 的 `ChatFileService`（死端口构造用于隔离 worker 副作用）。
- Produces（后续任务依赖）:
  - `enum UploadTaskDomain { Chat = 0, ProjectFiles = 1 }`（`QQCPA.Services`）
  - `int Enqueue(int projectId, string sourcePath, UploadTaskDomain domain = UploadTaskDomain.Chat, string? targetPrefix = null)` —— `targetPrefix` 非空时 `FolderName = targetPrefix/文件夹名`（上传到当前浏览目录）
  - `IReadOnlyList<UploadTaskSnapshot> GetTasksFor(int projectId, UploadTaskDomain domain = UploadTaskDomain.Chat)`
  - `UploadTaskSnapshot` 尾部新增 `UploadTaskDomain Domain = UploadTaskDomain.Chat`
  - `ProjUploadTask.TaskType`（int，0=聊天 1=文件管理）

- [ ] **Step 1: 写数据库脚本（带 BOM）**

新建 `database/project-file-manage.sql`，**文件必须以 UTF-8 BOM 开头**（用 Write 工具写入时在内容最前面带上 BOM 字符 `﻿`）：

```
﻿-- 项目文件管理面板（spec 2026-09-16 §5.2）：Proj_UploadTask 加任务域列。
-- 0=聊天文件夹（完成时写 MessageType=2 消息） 1=文件管理文件夹（不写消息）。
-- 幂等：列不存在才添加；存量行经 DEFAULT(0) 归入聊天域，聊天行为不变。

IF COL_LENGTH(N'dbo.Proj_UploadTask', N'TaskType') IS NULL
    ALTER TABLE dbo.Proj_UploadTask ADD TaskType INT NOT NULL
        CONSTRAINT DF_Proj_UploadTask_TaskType DEFAULT(0);
GO
```

Run: `xxd database/project-file-manage.sql | head -1`
Expected: 行首为 `efbb bf`。若是裸 `2d2d`（--），用 `sed -i '1s/^/\xef\xbb\xbf/' database/project-file-manage.sql` 补 BOM 后重新验证。

- [ ] **Step 2: 应用脚本**

Run: `sqlcmd -S localhost -d sagelightdb -i database/project-file-manage.sql`
Run（验证）: `sqlcmd -S localhost -d sagelightdb -Q "SELECT COL_LENGTH('dbo.Proj_UploadTask','TaskType')"`
Expected: 非 NULL。

- [ ] **Step 3: 写失败测试**

新建 `QQCPA.UITests/ChatUploadTaskTypeTests.cs`：

```csharp
using System;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>任务域隔离直测（spec 2026-09-16 §5.2/§7）：TaskType 落库、去重键含域、
/// targetPrefix 拼接、GetTasksFor 按域过滤。前置：无 QQCPA.exe 在跑。</summary>
[Collection("QQCPA Backend")]
public class ChatUploadTaskTypeTests
{
    private const int ProjectId = 52987;
    private const string ProbePrefix = "TaskTypeProbe";

    private readonly ITestOutputHelper _out;
    public ChatUploadTaskTypeTests(ITestOutputHelper output) => _out = output;

    private static void Cleanup()
    {
        using var db = new SageLightDbContext();
        db.ProjUploadTasks.Where(t => t.ProjectId == ProjectId && t.FolderName.StartsWith(ProbePrefix)).ExecuteDelete();
    }

    private static string MakeSource(string name)
    {
        var root = Path.Combine(Path.GetTempPath(), "qqcpa-pftask-src", name);
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "f0.txt"), "hello");
        return root;
    }

    [Fact(DisplayName = "TC-PFTASK-01 Enqueue 写 TaskType 与 targetPrefix 拼接的 FolderName；去重键含域")]
    public void Enqueue_WritesDomain_AndComposedPrefix()
    {
        ChatUploadManagerTests.RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        Cleanup();
        var src = MakeSource(ProbePrefix + "A");
        // 死端口：worker 拿到任务只会网络停靠，不产生任何服务端副作用
        using var manager = new ChatUploadManager(new ChatFileService("http://localhost:9"), null);
        try
        {
            var t1 = manager.Enqueue(ProjectId, src, UploadTaskDomain.ProjectFiles, ProbePrefix + "/sub");
            var t2 = manager.Enqueue(ProjectId, src, UploadTaskDomain.ProjectFiles, ProbePrefix + "/sub");
            Assert.Equal(t1, t2);   // 同键非终态复用，不产生第二条

            using (var db = new SageLightDbContext())
            {
                var row = db.ProjUploadTasks.AsNoTracking().Single(t => t.UploadTaskId == t1);
                Assert.Equal((int)UploadTaskDomain.ProjectFiles, row.TaskType);
                Assert.Equal(ProbePrefix + "/sub/" + ProbePrefix + "A", row.FolderName);
            }

            // 同名源、不同域 → 不误判重（第二条独立任务行）
            var t3 = manager.Enqueue(ProjectId, src);
            Assert.NotEqual(t1, t3);
            using (var db = new SageLightDbContext())
            {
                var row3 = db.ProjUploadTasks.AsNoTracking().Single(t => t.UploadTaskId == t3);
                Assert.Equal((int)UploadTaskDomain.Chat, row3.TaskType);
                Assert.Equal(ProbePrefix + "A", row3.FolderName);   // 聊天域无 targetPrefix
            }

            Assert.Equal(UploadTaskDomain.ProjectFiles, manager.GetSnapshot(t1)!.Domain);
        }
        finally
        {
            Cleanup();
            try { Directory.Delete(Path.GetDirectoryName(src)!, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-PFTASK-02 GetTasksFor 按域过滤，两域互不串")]
    public void GetTasksFor_FiltersByDomain()
    {
        BackendSession.LoginAsTestUser();
        Cleanup();
        var user = Session.CurrentUser!;
        using (var db = new SageLightDbContext())
        {
            db.ProjUploadTasks.Add(new ProjUploadTask
            {
                ProjectId = ProjectId, SenderId = user.UserId, FolderName = ProbePrefix + "Chat",
                SourcePath = @"C:\__missing__", Status = (int)UploadTaskStatus.Paused,
                TaskType = (int)UploadTaskDomain.Chat, CreateTime = DateTime.Now
            });
            db.ProjUploadTasks.Add(new ProjUploadTask
            {
                ProjectId = ProjectId, SenderId = user.UserId, FolderName = ProbePrefix + "PF",
                SourcePath = @"C:\__missing__", Status = (int)UploadTaskStatus.Paused,
                TaskType = (int)UploadTaskDomain.ProjectFiles, CreateTime = DateTime.Now
            });
            db.SaveChanges();
        }
        try
        {
            using var reader = new ChatUploadManager();   // 只读库，不启动 worker
            var chat = reader.GetTasksFor(ProjectId, UploadTaskDomain.Chat);
            var pf = reader.GetTasksFor(ProjectId, UploadTaskDomain.ProjectFiles);
            Assert.Contains(chat, s => s.FolderName == ProbePrefix + "Chat");
            Assert.DoesNotContain(chat, s => s.FolderName == ProbePrefix + "PF");
            Assert.Contains(pf, s => s.FolderName == ProbePrefix + "PF");
            Assert.DoesNotContain(pf, s => s.FolderName == ProbePrefix + "Chat");
        }
        finally { Cleanup(); }
    }

    [Fact(DisplayName = "TC-PFTASK-03 EF 映射往返：TaskType 读写一致")]
    public void TaskType_RoundTrips()
    {
        using var db = new SageLightDbContext();
        var row = new ProjUploadTask
        {
            ProjectId = ProjectId, SenderId = 1, FolderName = ProbePrefix + "Map",
            SourcePath = @"C:\__missing__", Status = (int)UploadTaskStatus.Canceled,
            TaskType = (int)UploadTaskDomain.ProjectFiles, CreateTime = DateTime.Now
        };
        db.ProjUploadTasks.Add(row);
        db.SaveChanges();
        try
        {
            var back = db.ProjUploadTasks.AsNoTracking().Single(t => t.UploadTaskId == row.UploadTaskId);
            Assert.Equal((int)UploadTaskDomain.ProjectFiles, back.TaskType);
        }
        finally { Cleanup(); }
    }
}
```

- [ ] **Step 4: 构建并确认失败**

Run: `dotnet build QQCPA.UITests/QQCPA.UITests.csproj`
Expected: **编译 FAIL**（`UploadTaskDomain`/`TaskType`/`Domain` 未定义）。记录报错。

- [ ] **Step 5: 实现模型与快照**

5a. `QQCPA/Models/ProjUploadTask.cs`：`Status` 属性之后新增：

```csharp
    /// <summary>任务域：0=聊天文件夹（完成时写 MessageType=2 消息）1=文件管理文件夹（不写消息）。
    /// 见 spec 2026-09-16 §5.2。</summary>
    public int TaskType { get; set; }
```

5b. `QQCPA/Data/SageLightDbContext.cs`：`modelBuilder.Entity<ProjUploadTask>` 块内（`entity.Property(e => e.Status).HasComment(...)` 之后）新增：

```csharp
            entity.Property(e => e.TaskType).HasComment("任务域：0=聊天文件夹 1=文件管理文件夹");
```

5c. `QQCPA/Services/UploadTaskSnapshot.cs`：`UploadTaskStatus` 枚举之后新增枚举，record 尾部加参数：

```csharp
/// <summary>任务域：决定完成时是否写聊天消息与面板过滤（spec 2026-09-16 §7）。</summary>
public enum UploadTaskDomain
{
    Chat = 0,
    ProjectFiles = 1
}
```

record 声明改为（最后一个参数新增）：

```csharp
public sealed record UploadTaskSnapshot(
    int TaskId,
    int ProjectId,
    int SenderId,
    string FolderName,
    string SourcePath,
    UploadTaskStatus Status,
    int TotalFiles,
    long TotalBytes,
    int DoneFiles,
    long DoneBytes,
    double Percent,
    string? LastError,
    bool NetworkDown,
    UploadTaskDomain Domain = UploadTaskDomain.Chat)
```

（record 体其余不动。）

- [ ] **Step 6: 实现 ChatUploadManager 域隔离**

`QQCPA/Services/ChatUploadManager.cs`：

6a. `Enqueue` 整体替换为：

```csharp
    /// <summary>把文件夹排进上传队列。去重键 (ProjectID, SenderID, FolderName, TaskType)：已有同键非终态任务则复用。
    /// targetPrefix：文件管理域上传到当前浏览目录时传入（如 "2026底稿"），服务端前缀 = targetPrefix/文件夹名；
    /// 聊天域恒为 null（消息 FilePath = 文件夹名，历史行为不变）。spec 2026-09-16 §4/§7。</summary>
    public int Enqueue(int projectId, string sourcePath,
        UploadTaskDomain domain = UploadTaskDomain.Chat, string? targetPrefix = null)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(ChatUploadManager));
        if (projectId <= 0) throw new ArgumentException("projectId 无效", nameof(projectId));
        var userId = Session.CurrentUser?.UserId ?? throw new InvalidOperationException("未登录");
        var full = Path.GetFullPath(sourcePath).TrimEnd('\\', '/');
        if (!Directory.Exists(full)) throw new DirectoryNotFoundException("文件夹不存在: " + full);
        var folderName = Path.GetFileName(full);
        if (!string.IsNullOrEmpty(targetPrefix))
        {
            folderName = targetPrefix.Replace('\\', '/').Trim('/') + "/" + folderName;
            if (folderName.Length > 200)
                throw new ArgumentException("目标路径过长（FolderName 列上限 200）", nameof(targetPrefix));
        }

        var taskId = WithDb(db =>
        {
            var existing = db.ProjUploadTasks
                .Where(t => t.ProjectId == projectId && t.SenderId == userId && t.FolderName == folderName
                            && t.TaskType == (int)domain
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
                _stopRequested.TryRemove(existing.UploadTaskId, out _);
                return existing.UploadTaskId;
            }

            var t = new ProjUploadTask
            {
                ProjectId = projectId,
                SenderId = userId,
                FolderName = folderName,
                SourcePath = full,
                Status = (int)UploadTaskStatus.Pending,
                TaskType = (int)domain,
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
```

6b. `GetTasksFor` 签名与查询改域过滤：

```csharp
    public IReadOnlyList<UploadTaskSnapshot> GetTasksFor(int projectId, UploadTaskDomain domain = UploadTaskDomain.Chat)
    {
        var userId = Session.CurrentUser?.UserId;
        if (userId is null or <= 0) return Array.Empty<UploadTaskSnapshot>();

        var rows = WithDb(db =>
        {
            return db.ProjUploadTasks.AsNoTracking()
                .Where(t => t.ProjectId == projectId && t.SenderId == userId && t.TaskType == (int)domain)
                .OrderBy(t => t.Status == (int)UploadTaskStatus.Uploading ? 0
                            : t.Status == (int)UploadTaskStatus.Paused || t.Status == (int)UploadTaskStatus.Pending ? 1
                            : 2)
                .ThenBy(t => t.UploadTaskId)
                .ToList();
        });
        return rows.Select(SnapshotOf).ToList();
    }
```

（方法体其余逻辑与注释保留。）

6c. `SnapshotOf` 的 return 改为（尾部多传一个域）：

```csharp
        return new UploadTaskSnapshot(t.UploadTaskId, t.ProjectId, t.SenderId, t.FolderName, t.SourcePath, status,
            t.TotalFiles ?? 0, totalBytes, t.DoneFiles ?? 0, doneBytes, percent, t.LastError,
            _networkDown && status == UploadTaskStatus.Pending, (UploadTaskDomain)t.TaskType);
```

6d. `FinishAsync` 整体替换为（聊天域分支写消息，文件管理域只落完成态）：

```csharp
    /// <summary>全部传完：聊天域写唯一一条 MessageType=2 消息 → 广播；文件管理域不写任何消息（spec §7）。</summary>
    private async Task FinishAsync(ProjUploadTask task, int totalFiles, long totalBytes)
    {
        if ((UploadTaskDomain)task.TaskType == UploadTaskDomain.Chat)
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
        }
        SetFailCount(task.UploadTaskId, 0);
        SetStatus(task.UploadTaskId, UploadTaskStatus.Completed);
    }
```

- [ ] **Step 7: 构建、跑测试**

Run: `dotnet build QQCPA.UITests/QQCPA.UITests.csproj`
Expected: 编译成功。
Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build --filter "FullyQualifiedName~ChatUploadTaskTypeTests"`
Expected: **PASS**（3 个用例；无 QQCPA.exe 在跑）。

- [ ] **Step 8: Commit**

```bash
git add database/project-file-manage.sql QQCPA/Models/ProjUploadTask.cs QQCPA/Data/SageLightDbContext.cs QQCPA/Services/UploadTaskSnapshot.cs QQCPA/Services/ChatUploadManager.cs QQCPA.UITests/ChatUploadTaskTypeTests.cs
git commit -m "feat(upload-task): Proj_UploadTask 加 TaskType 域隔离聊天与文件管理 + targetPrefix 落点

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 4: FolderLevelBuilder — 递归清单折叠成当前层（纯函数）

**Files:**
- Create: `QQCPA/Services/FolderLevelBuilder.cs`
- Test: `QQCPA.UITests/FolderLevelBuilderTests.cs`（新）

**Interfaces:**
- Consumes: `ChatFolderFileItem`（Task 2 加了 `Mtime`）。
- Produces（Task 6 面板依赖）:
  - `record FolderLevelEntry(string Name, bool IsFolder, long Size, int FileCount, DateTime? Mtime, string RelativePath)`
  - `IReadOnlyList<FolderLevelEntry> Build(IReadOnlyList<ChatFolderFileItem> files, string prefix)`
  - `string CombineRelative(string prefix, string name)`（上传落点拼接）

- [ ] **Step 1: 写失败测试**

新建 `QQCPA.UITests/FolderLevelBuilderTests.cs`：

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>清单派生纯函数直测（spec 2026-09-16 §8，无服务端/数据库依赖）。</summary>
public class FolderLevelBuilderTests
{
    private static readonly DateTime T1 = new(2026, 9, 15, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime T2 = new(2026, 9, 16, 9, 0, 0, DateTimeKind.Utc);

    private static ChatFolderFileItem F(string path, long size, DateTime? mtime = null) => new(path, size, mtime);

    [Fact(DisplayName = "TC-PFLVL-01 根层：首段折叠为文件夹（聚合大小/计数/最新 mtime），本层文件平铺，文件夹排前")]
    public void Build_RootLevel_FoldersFirst()
    {
        var files = new List<ChatFolderFileItem>
        {
            F("doc.txt", 10, T1),
            F("Alpha/a.txt", 100, T1),
            F("Alpha/sub/b.txt", 50, T2),
            F("beta/c.txt", 7),
        };
        var level = FolderLevelBuilder.Build(files, "");

        Assert.Equal(3, level.Count);
        Assert.Equal(new[] { "Alpha", "beta", "doc.txt" }, level.Select(e => e.Name).ToArray());
        var alpha = level[0];
        Assert.True(alpha.IsFolder);
        Assert.Equal(150, alpha.Size);
        Assert.Equal(2, alpha.FileCount);
        Assert.Equal(T2, alpha.Mtime);      // 子树最新
        Assert.Equal("Alpha", alpha.RelativePath);
        Assert.False(level[1].IsFolder);
        Assert.Null(level[2].Mtime);
    }

    [Fact(DisplayName = "TC-PFLVL-02 下钻一层：前缀剥掉，剩余首段再折叠")]
    public void Build_NestedLevel()
    {
        var files = new List<ChatFolderFileItem>
        {
            F("Alpha/a.txt", 100, T1),
            F("Alpha/sub/b.txt", 50, T2),
            F("Alpha/sub/deep/c.txt", 20),
            F("Alpha/top.txt", 5, T1),
        };
        var level = FolderLevelBuilder.Build(files, "Alpha");

        Assert.Equal(2, level.Count);
        Assert.Equal(new[] { "sub", "top.txt" }, level.Select(e => e.Name).ToArray());
        var sub = level[0];
        Assert.True(sub.IsFolder);
        Assert.Equal(70, sub.Size);
        Assert.Equal(2, sub.FileCount);
        Assert.Equal("Alpha/sub", sub.RelativePath);
        Assert.Equal(5, level[1].Size);
        Assert.Equal("Alpha/top.txt", level[1].RelativePath);
    }

    [Fact(DisplayName = "TC-PFLVL-03 反斜杠/尾斜杠前缀归一，界外路径剔除")]
    public void Build_PrefixNormalization_AndForeignPathsSkipped()
    {
        var files = new List<ChatFolderFileItem>
        {
            F("Alpha\\a.txt", 1),
            F("Other/x.txt", 2),
        };
        var level = FolderLevelBuilder.Build(files, "alpha/");

        Assert.Single(level);
        Assert.Equal("a.txt", level[0].Name);
    }

    [Fact(DisplayName = "TC-PFLVL-04 CombineRelative：根层裸名、子层拼前缀")]
    public void CombineRelative_Composes()
    {
        Assert.Equal("a.txt", FolderLevelBuilder.CombineRelative("", "a.txt"));
        Assert.Equal("Alpha/sub/a.txt", FolderLevelBuilder.CombineRelative("Alpha/sub", "a.txt"));
    }
}
```

- [ ] **Step 2: 构建并确认失败**

Run: `dotnet build QQCPA.UITests/QQCPA.UITests.csproj`
Expected: **编译 FAIL**（`FolderLevelBuilder` 未定义）。

- [ ] **Step 3: 实现**

新建 `QQCPA/Services/FolderLevelBuilder.cs`：

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

/// <summary>当前层的一个条目：子文件夹（子树聚合）或文件（spec 2026-09-16 §8）。</summary>
public sealed record FolderLevelEntry(
    string Name, bool IsFolder, long Size, int FileCount, DateTime? Mtime, string RelativePath);

/// <summary>把服务端的「递归文件清单」折叠成「当前层」的文件夹 + 文件（资源管理器式下钻的核心）。
/// 空文件夹因此不可见：递归清单不含目录项，与聊天侧同一取舍（spec §12.3）。</summary>
public static class FolderLevelBuilder
{
    public static IReadOnlyList<FolderLevelEntry> Build(IReadOnlyList<ChatFolderFileItem> files, string prefix)
    {
        var pref = (prefix ?? "").Replace('\\', '/').Trim('/');
        var prefixLen = pref.Length == 0 ? 0 : pref.Length + 1;

        var folders = new Dictionary<string, (long Size, int Count, DateTime? Mtime)>(StringComparer.OrdinalIgnoreCase);
        var levelFiles = new List<FolderLevelEntry>();

        foreach (var f in files)
        {
            var p = f.Path.Replace('\\', '/');
            if (pref.Length > 0 && !p.StartsWith(pref + "/", StringComparison.OrdinalIgnoreCase))
                continue;   // 界外路径（服务端已按前缀过滤，防御性再判一次）
            var rest = p.Substring(prefixLen);
            var slash = rest.IndexOf('/');
            if (slash < 0)
            {
                levelFiles.Add(new FolderLevelEntry(rest, false, f.Size, 1, f.Mtime, p));
                continue;
            }
            var seg = rest.Substring(0, slash);
            folders.TryGetValue(seg, out var agg);
            folders[seg] = (agg.Size + f.Size, agg.Count + 1, Max(agg.Mtime, f.Mtime));
        }

        var foldersOut = folders.Select(kv => new FolderLevelEntry(
            kv.Key, true, kv.Value.Size, kv.Value.Count, kv.Value.Mtime,
            pref.Length == 0 ? kv.Key : pref + "/" + kv.Key));

        // 文件夹在前、名称忽略大小写升序（Explorer 默认）
        return foldersOut.Concat(levelFiles)
            .OrderBy(e => e.IsFolder ? 0 : 1)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>上传落点的相对路径拼接：根层 = 文件名；子层 = 前缀/文件名（spec §4 上传落当前目录）。</summary>
    public static string CombineRelative(string prefix, string name) =>
        string.IsNullOrEmpty(prefix) ? name : prefix + "/" + name;

    private static DateTime? Max(DateTime? a, DateTime? b) =>
        a is null ? b : b is null || a >= b ? a : b;
}
```

- [ ] **Step 4: 构建、跑测试**

Run: `dotnet build QQCPA.UITests/QQCPA.UITests.csproj && dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build --filter "FullyQualifiedName~FolderLevelBuilderTests"`
Expected: **PASS**（4 个用例）。

- [ ] **Step 5: Commit**

```bash
git add QQCPA/Services/FolderLevelBuilder.cs QQCPA.UITests/FolderLevelBuilderTests.cs
git commit -m "feat(file-panel): FolderLevelBuilder 递归清单折叠成当前层（下钻核心纯函数）

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 5: ProjectHistoricalFiles — 历史文件来源标注

**Files:**
- Create: `QQCPA/Services/ProjectHistoricalFiles.cs`
- Test: `QQCPA.UITests/ProjectHistoricalFilesTests.cs`（新）

**Interfaces:**
- Consumes: `SageLightDbContext.FileManagements`、`ProjReportInfo`（`ReportId`/`SunReportNumber`）。
- Produces（Task 6 面板依赖）:
  - `record HistoricalFileItem(int FileId, string Name, string SourceLabel, long? FileSize, DateTime CreateTime, string FullPath)`
  - `IReadOnlyList<HistoricalFileItem> Load(SageLightDbContext db, int projectId, IReadOnlyList<ProjReportInfo> reports)`
  - 常量 `BasicSourceLabel = "基本信息"`、`ReportSourceLabel = "报告信息"`

- [ ] **Step 1: 写失败测试**

新建 `QQCPA.UITests/ProjectHistoricalFilesTests.cs`：

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>历史文件来源标注映射直测（真实库，写入探针行并清理）。
/// spec 2026-09-16 §5.3：report 匹配优先于 project 匹配，Contains 模糊规则沿用。</summary>
[Collection("QQCPA Backend")]
public class ProjectHistoricalFilesTests
{
    private const int ProbeProjectId = 876543;
    private const int ProbeReportId = 876544;

    [Fact(DisplayName = "TC-PFHIST-01 report 匹配优先；无关行剔除；报告标注含子编号")]
    public void Load_LabelsAndFilters()
    {
        using var db = new SageLightDbContext();
        var basic = new FileManagement { Name = "pfh-basic.docx",
            FullPath = $@"C:\legacy\{ProbeProjectId}\pfh-basic.docx", CreateTime = new DateTime(2026, 9, 1), CreateUserId = 1 };
        var report = new FileManagement { Name = "pfh-report.pdf",
            FullPath = $@"C:\App\Reports\{ProbeReportId}\pfh-report.pdf", CreateTime = new DateTime(2026, 9, 2), CreateUserId = 1 };
        var other = new FileManagement { Name = "pfh-other.txt",
            FullPath = @"C:\knowledge\service\pfh-other.txt", CreateTime = new DateTime(2026, 9, 3), CreateUserId = 1 };
        db.FileManagements.AddRange(basic, report, other);
        db.SaveChanges();
        try
        {
            var reports = new List<ProjReportInfo>
            {
                new() { ReportId = ProbeReportId, ProjectId = ProbeProjectId, SunReportNumber = "" },
            };
            var list = ProjectHistoricalFiles.Load(db, ProbeProjectId, reports);

            // 只断言本用例的探针行（库里可能有其他真实数据，数字探针 id 不会与之碰撞）
            var ours = list.Where(x => x.Name.StartsWith("pfh-")).ToList();
            Assert.Equal(2, ours.Count);
            Assert.Equal("pfh-report.pdf", ours[0].Name);   // CreateTime 倒序
            Assert.Equal("报告信息·#876544", ours[0].SourceLabel);
            Assert.Equal("pfh-basic.docx", ours[1].Name);
            Assert.Equal("基本信息", ours[1].SourceLabel);
            Assert.DoesNotContain(list, x => x.Name == "pfh-other.txt");
        }
        finally
        {
            db.FileManagements.RemoveRange(basic, report, other);
            db.SaveChanges();
        }
    }

    [Fact(DisplayName = "TC-PFHIST-02 报告有子编号时标注用子编号")]
    public void Load_ReportLabelUsesSubNumber()
    {
        using var db = new SageLightDbContext();
        var row = new FileManagement { Name = "pfh-sub.pdf",
            FullPath = $@"C:\App\Reports\{ProbeReportId}\pfh-sub.pdf", CreateTime = new DateTime(2026, 9, 5), CreateUserId = 1 };
        db.FileManagements.Add(row);
        db.SaveChanges();
        try
        {
            var reports = new List<ProjReportInfo>
            {
                new() { ReportId = ProbeReportId, ProjectId = ProbeProjectId, SunReportNumber = "ZZ-2026-001" },
            };
            var ours = ProjectHistoricalFiles.Load(db, ProbeProjectId, reports)
                .Single(x => x.Name == "pfh-sub.pdf");
            Assert.Equal("报告信息·ZZ-2026-001", ours.SourceLabel);
        }
        finally
        {
            db.FileManagements.Remove(row);
            db.SaveChanges();
        }
    }
}
```

- [ ] **Step 2: 构建并确认失败**

Run: `dotnet build QQCPA.UITests/QQCPA.UITests.csproj`
Expected: **编译 FAIL**（`ProjectHistoricalFiles` 未定义）。

- [ ] **Step 3: 实现**

新建 `QQCPA/Services/ProjectHistoricalFiles.cs`：

```csharp
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

/// <summary>历史文件行（File_Management）+ 来源标注（spec 2026-09-16 §5.3）。</summary>
public sealed record HistoricalFileItem(
    int FileId, string Name, string SourceLabel, long? FileSize, DateTime CreateTime, string FullPath);

/// <summary>项目历史文件加载与来源标注：report 匹配优先于 project 匹配，
/// 沿用现状 FullPath.Contains 模糊规则（spec §12.2 不收紧也不放宽）。
/// File_Management 全表仅数百行，内存过滤即可。</summary>
public static class ProjectHistoricalFiles
{
    public const string BasicSourceLabel = "基本信息";
    public const string ReportSourceLabel = "报告信息";

    public static IReadOnlyList<HistoricalFileItem> Load(SageLightDbContext db, int projectId,
        IReadOnlyList<ProjReportInfo> reports)
    {
        var rows = db.FileManagements.AsNoTracking().Where(f => f.FullPath != null).ToList();
        var result = new List<HistoricalFileItem>();
        foreach (var row in rows)
        {
            var full = row.FullPath!;
            var report = reports.FirstOrDefault(r => full.Contains(r.ReportId.ToString()));
            string label;
            if (report is not null)
                label = string.IsNullOrWhiteSpace(report.SunReportNumber)
                    ? $"{ReportSourceLabel}·#{report.ReportId}"
                    : $"{ReportSourceLabel}·{report.SunReportNumber}";
            else if (full.Contains(projectId.ToString()))
                label = BasicSourceLabel;
            else
                continue;   // 属其他模块的行，不进面板

            result.Add(new HistoricalFileItem(row.FileId, row.Name ?? "", label, row.FileSize, row.CreateTime, full));
        }
        return result.OrderByDescending(x => x.CreateTime).ToList();
    }
}
```

- [ ] **Step 4: 构建、跑测试**

Run: `dotnet build QQCPA.UITests/QQCPA.UITests.csproj && dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build --filter "FullyQualifiedName~ProjectHistoricalFilesTests"`
Expected: **PASS**（2 个用例）。

- [ ] **Step 5: Commit**

```bash
git add QQCPA/Services/ProjectHistoricalFiles.cs QQCPA.UITests/ProjectHistoricalFilesTests.cs
git commit -m "feat(file-panel): ProjectHistoricalFiles 历史文件来源标注（报告优先、沿用 Contains 规则）

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 6: ProjectFilePanel — 完整面板（XAML + code-behind + 渲染直测）

**Files:**
- Create: `QQCPA/Controls/ProjectFilePanel.xaml` 与 `QQCPA/Controls/ProjectFilePanel.xaml.cs`
- Test: `QQCPA.UITests/ProjectFilePanelRenderTests.cs`（新）

**Interfaces:**
- Consumes: Task 2 `ChatFileService(routePrefix: "projectfiles")`/`DeleteAsync`；Task 3 `UploadTaskDomain`/`Enqueue(domain, targetPrefix)`/`GetTasksFor(domain)`/快照 `Domain`；Task 4 `FolderLevelBuilder`；Task 5 `ProjectHistoricalFiles`。
- Produces（Task 7 窗口依赖）:
  - `Task LoadAsync(int projectId)`、`Task RefreshAsync()`、`void RefreshPermissions()`、`void ShowNotSavedHint()`
  - `Func<bool>? CanManageResolver { get; set; }`（宿主注入权限回调）
  - XAML 挂载名 `FilePanel`（Task 7 在窗口里 `x:Name="FilePanel"`）

- [ ] **Step 1: 写失败渲染测试**

新建 `QQCPA.UITests/ProjectFilePanelRenderTests.cs`（STA 渲染直测，模式复刻 `ProjectChatPanelRenderTests`）：

```csharp
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using QQCPA.Controls;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>ProjectFilePanel 渲染直测：STA 线程构造面板走公开真实路径。
/// 前置：FileServer 在线（LoadAsync 拉清单）、无 QQCPA.exe 在跑（面板含 Manager 事件与探针任务行）。</summary>
[Collection("QQCPA Backend")]
public class ProjectFilePanelRenderTests
{
    private const int ProjectId = 52987;
    private const string ProbePrefix = "PanelPfProbe";
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);
    private static readonly string FilesRoot = @"C:\QQCPA_ProjectFiles";

    private readonly ITestOutputHelper _out;
    public ProjectFilePanelRenderTests(ITestOutputHelper output)
    {
        _out = output;
        ChatUploadManagerTests.RequireNoAppProcess();
    }

    private static void RequireServer()
    {
        using var http = new HttpClient { BaseAddress = new Uri("http://localhost:5000") };
        var resp = http.GetAsync("/healthz").GetAwaiter().GetResult();
        Assert.True(resp.IsSuccessStatusCode, "FileServer 未在线：先启动 QQCPA.FileServer");
    }

    // ---- 断言 1：默认态 ----

    [Fact(DisplayName = "TC-PFPANEL-01 默认态：进度区折叠、面包屑=项目根、AllowDrop 已开")]
    public void Default_State()
    {
        var s = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            var panel = new ProjectFilePanel();
            return new DefaultState(
                Vis(panel, "UploadPanel"), Vis(panel, "DownloadPanel"),
                ((ItemsControl)panel.FindName("Breadcrumb")).Items.Count,
                ((Button)panel.FindName("UpBtn")).IsEnabled,
                panel.AllowDrop);
        });
        Assert.Multiple(() =>
        {
            Assert.Equal(Visibility.Collapsed, s.UploadPanel);
            Assert.Equal(Visibility.Collapsed, s.DownloadPanel);
            Assert.Equal(1, s.CrumbCount);      // 只有「项目根」
            Assert.False(s.UpEnabled);          // 根层无上级
            Assert.True(s.AllowDrop);
        });
    }

    // ---- 断言 2：清单渲染（真 HTTP） ----

    [Fact(DisplayName = "TC-PFPANEL-02 LoadAsync 后服务端文件出现在网格（含子文件夹折叠）")]
    public void LoadAsync_ListsServerFiles()
    {
        RequireServer();
        var dir = Path.Combine(FilesRoot, ProjectId.ToString(), ProbePrefix, "sub");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "probe.txt"), "x");
        try
        {
            var s = RunOnSta(async () =>
            {
                TestConfigBootstrap.Ensure();
                var panel = new ProjectFilePanel { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                var items = (System.Collections.ObjectModel.ObservableCollection<FilePanelItemVm>)
                    ((DevExpress.Xpf.Grid.GridControl)panel.FindName("FileGrid")).ItemsSource!;
                var folder = items.FirstOrDefault(x => x.Name == ProbePrefix);
                return new ListingState(folder != null, folder?.IsFolder ?? false,
                    Vis(panel, "UploadPanel"));
            });
            Assert.Multiple(() =>
            {
                Assert.True(s.Found, "根层未出现服务端文件夹");
                Assert.True(s.IsFolder);
                Assert.Equal(Visibility.Collapsed, s.UploadPanel);
            });
        }
        finally
        {
            try { Directory.Delete(Path.Combine(FilesRoot, ProjectId.ToString(), ProbePrefix), true); } catch { }
        }
    }

    private static System.Collections.IEnumerable ToEnumerable(object source) =>
        source as System.Collections.IEnumerable ?? Array.Empty<object>();

    // ---- 断言 3：权限门控（下载/删除与选中行相关，不在此断言初始态） ----

    [Fact(DisplayName = "TC-PFPANEL-03 无权限：上传/删除禁用、刷新可用；ShowNotSavedHint 只读")]
    public void NoPermission_ButtonsDisabled()
    {
        RequireServer();
        var s = RunOnSta(async () =>
        {
            TestConfigBootstrap.Ensure();
            var panel = new ProjectFilePanel { CanManageResolver = () => false };
            await panel.LoadAsync(ProjectId);
            var perm = new PermState(
                En(panel, "UploadFileBtn"), En(panel, "UploadFolderBtn"),
                En(panel, "DeleteBtn"), En(panel, "RefreshBtn"), En(panel, "DownloadBtn"));

            panel.ShowNotSavedHint();
            var hint = (TextBlock)panel.FindName("EmptyHint");
            return new Both(perm, new NotSavedState(
                En(panel, "UploadFileBtn"), En(panel, "DeleteBtn"),
                hint.Visibility, hint.Text));
        });
        Assert.Multiple(() =>
        {
            Assert.False(s.Perm.UploadFile);
            Assert.False(s.Perm.UploadFolder);
            Assert.False(s.Perm.Delete);
            Assert.True(s.Perm.Refresh);
            Assert.False(s.NotSaved.UploadFile);
            Assert.False(s.NotSaved.Delete);
            Assert.Equal(Visibility.Visible, s.NotSaved.HintVis);
            Assert.Contains("保存", s.NotSaved.HintText);
        });
    }

    // ---- 断言 4：任务域过滤（文件管理域任务进进度区，聊天域不进） ----

    [Fact(DisplayName = "TC-PFPANEL-04 文件管理域任务驱动进度区；聊天域任务不进面板")]
    public void DomainFilter_OnlyProjectFilesTasksRender()
    {
        BackendSession.LoginAsTestUser();
        SeedTask((int)UploadTaskDomain.ProjectFiles, UploadTaskStatus.Uploading, ProbePrefix + "PF");
        SeedTask((int)UploadTaskDomain.Chat, UploadTaskStatus.Uploading, ProbePrefix + "Chat");
        try
        {
            var s = RunOnSta(async () =>
            {
                TestConfigBootstrap.Ensure();
                var panel = new ProjectFilePanel { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                return new TaskRenderState(
                    Vis(panel, "UploadPanel"),
                    ((TextBlock)panel.FindName("UploadText")).Text);
            });
            Assert.Multiple(() =>
            {
                Assert.Equal(Visibility.Visible, s.UploadPanel);
                Assert.Contains(ProbePrefix + "PF", s.Text);      // 选中文件管理域任务
                Assert.DoesNotContain(ProbePrefix + "Chat", s.Text);
            });
        }
        finally { CleanupProbe(); }
    }

    // ---- 断言 5：订阅随加载生命周期（聊天面板踩过的坑，同规复核） ----

    [Fact(DisplayName = "TC-PFPANEL-05 订阅随生命周期：Loaded 挂接一次、Unloaded 解绑、重复加载不累积")]
    public void Subscriptions_FollowLoadLifecycle()
    {
        var state = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            int before = SubscriberCount("ProgressChanged");
            int peak = before, afterCtor = -1, afterLoad = -1, afterDoubleLoad = -1, afterUnload = -1;

            for (var i = 0; i < 5; i++)
            {
                var panel = new ProjectFilePanel();
                var ctor = SubscriberCount("ProgressChanged");
                if (i == 0) afterCtor = ctor;
                peak = Math.Max(peak, ctor);

                panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                if (i == 0) afterLoad = SubscriberCount("ProgressChanged");
                peak = Math.Max(peak, SubscriberCount("ProgressChanged"));

                panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));   // 重复 Loaded 幂等
                if (i == 0) afterDoubleLoad = SubscriberCount("ProgressChanged");
                peak = Math.Max(peak, SubscriberCount("ProgressChanged"));

                panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
                if (i == 0) afterUnload = SubscriberCount("ProgressChanged");
            }
            return new SubState(before, afterCtor, afterLoad, afterDoubleLoad, afterUnload, peak,
                SubscriberCount("ProgressChanged"));
        });

        Assert.Multiple(() =>
        {
            Assert.Equal(state.Before, state.AfterCtor);
            Assert.Equal(state.Before + 1, state.AfterLoad);
            Assert.Equal(state.Before + 1, state.AfterDoubleLoad);
            Assert.Equal(state.Before, state.AfterUnload);
            Assert.Equal(state.Before + 1, state.Peak);
            Assert.Equal(state.Before, state.Final);
        });
    }

    // ---- 基础设施 ----

    private sealed record DefaultState(Visibility UploadPanel, Visibility DownloadPanel,
        int CrumbCount, bool UpEnabled, bool AllowDrop);
    private sealed record ListingState(bool Found, bool IsFolder, Visibility UploadPanel);
    private sealed record PermState(bool UploadFile, bool UploadFolder, bool Delete, bool Refresh, bool Download);
    private sealed record NotSavedState(bool UploadFile, bool Delete, Visibility HintVis, string HintText);
    private sealed record Both(PermState Perm, NotSavedState NotSaved);
    private sealed record TaskRenderState(Visibility UploadPanel, string Text);
    private sealed record SubState(int Before, int AfterCtor, int AfterLoad, int AfterDoubleLoad,
        int AfterUnload, int Peak, int Final);

    private static Visibility Vis(ProjectFilePanel panel, string name) =>
        ((FrameworkElement)panel.FindName(name)).Visibility;

    private static bool En(ProjectFilePanel panel, string name) =>
        ((FrameworkElement)panel.FindName(name)).IsEnabled;

    /// <summary>写一条探针任务行（Status 非 0，避免被 Manager 轮询抢走；SourcePath 指向不存在路径）。</summary>
    private static void SeedTask(int taskType, UploadTaskStatus status, string folderName)
    {
        using var db = new SageLightDbContext();
        db.ProjUploadTasks
            .Where(t => t.ProjectId == ProjectId && t.FolderName == folderName)
            .ExecuteDelete();
        db.ProjUploadTasks.Add(new ProjUploadTask
        {
            ProjectId = ProjectId,
            SenderId = Session.CurrentUser!.UserId,
            FolderName = folderName,
            SourcePath = @"C:\__PanelPfProbe_missing__",
            Status = (int)status,
            TaskType = taskType,
            TotalFiles = 10, TotalBytes = 1000, DoneFiles = 3, DoneBytes = 300,
            CreateTime = DateTime.Now, UpdateTime = DateTime.Now
        });
        db.SaveChanges();
    }

    private static void CleanupProbe()
    {
        using var db = new SageLightDbContext();
        db.ProjUploadTasks
            .Where(t => t.ProjectId == ProjectId && t.FolderName.StartsWith(ProbePrefix))
            .ExecuteDelete();
    }

    private static int SubscriberCount(string eventName)
    {
        var field = typeof(ChatUploadManager).GetField(eventName, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"未找到 ChatUploadManager.{eventName} 的私有委托字段");
        var handler = (Delegate?)field.GetValue(ChatUploadManager.Instance);
        return handler?.GetInvocationList().Length ?? 0;
    }

    private T RunOnSta<T>(Func<T> action) => RunOnSta(() => Task.FromResult(action()));

    /// <summary>STA 线程 + DispatcherSynchronizationContext + DispatcherFrame 泵（与聊天面板渲染直测同构）。</summary>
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
                _ = task.ContinueWith(_ => frame.Continue = false,
                    CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                if (!task.IsCompleted)
                    Dispatcher.PushFrame(frame);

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
        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }
}
```

- [ ] **Step 2: 构建并确认失败**

Run: `dotnet build QQCPA.UITests/QQCPA.UITests.csproj`
Expected: **编译 FAIL**（`ProjectFilePanel` 未定义）。

- [ ] **Step 3: 写面板 XAML**

新建 `QQCPA/Controls/ProjectFilePanel.xaml`（SDK 工程自动包含）：

```xml
<UserControl x:Class="QQCPA.Controls.ProjectFilePanel"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:dx="http://schemas.devexpress.com/winfx/2008/xaml/core"
    xmlns:dxg="http://schemas.devexpress.com/winfx/2008/xaml/grid"
    AllowDrop="True"
    DragEnter="Panel_DragEnter" DragOver="Panel_DragOver" Drop="Panel_Drop"
    Loaded="Panel_Loaded" Unloaded="Panel_Unloaded">
    <Grid>
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
        </Grid.RowDefinitions>

        <!-- 标题 + 面包屑导航 -->
        <Border Grid.Row="0" Background="#FFF0F0F0" BorderBrush="#FFD0D0D0"
                BorderThickness="0,0,0,1" Padding="6,4">
            <StackPanel Orientation="Horizontal">
                <Button x:Name="UpBtn" Content="↩ 返回上级" Click="UpBtn_Click" Padding="8,1" FontSize="11"/>
                <ItemsControl x:Name="Breadcrumb" Margin="8,0,0,0" VerticalAlignment="Center">
                    <ItemsControl.ItemsPanel>
                        <ItemsPanelTemplate>
                            <StackPanel Orientation="Horizontal"/>
                        </ItemsPanelTemplate>
                    </ItemsControl.ItemsPanel>
                    <ItemsControl.ItemTemplate>
                        <DataTemplate>
                            <StackPanel Orientation="Horizontal">
                                <TextBlock Text="›" Margin="4,0" Foreground="#999" VerticalAlignment="Center"/>
                                <Button Content="{Binding Label}" Tag="{Binding Index}"
                                        Click="BreadcrumbSegment_Click" FontSize="12" Padding="2,0"
                                        Background="Transparent" BorderThickness="0" Cursor="Hand"/>
                            </StackPanel>
                        </DataTemplate>
                    </ItemsControl.ItemTemplate>
                </ItemsControl>
            </StackPanel>
        </Border>

        <!-- 工具栏（上传/删除由 CanManageResolver 门控，spec §4） -->
        <StackPanel Grid.Row="1" Orientation="Horizontal" Margin="4,3">
            <dx:SimpleButton x:Name="UploadFileBtn" Content="上传文件" Width="64" Height="22" Margin="2,0"
                             Click="UploadFileBtn_Click"/>
            <dx:SimpleButton x:Name="UploadFolderBtn" Content="上传文件夹" Width="74" Height="22" Margin="2,0"
                             Click="UploadFolderBtn_Click"/>
            <dx:SimpleButton x:Name="DownloadBtn" Content="下载" Width="50" Height="22" Margin="2,0"
                             Click="DownloadBtn_Click"/>
            <dx:SimpleButton x:Name="DeleteBtn" Content="删除" Width="50" Height="22" Margin="2,0"
                             Click="DeleteBtn_Click"/>
            <dx:SimpleButton x:Name="RefreshBtn" Content="刷新" Width="50" Height="22" Margin="2,0"
                             Click="RefreshBtn_Click"/>
        </StackPanel>

        <!-- 文件列表 + 空态提示 -->
        <Grid Grid.Row="2" Margin="2,0">
            <dxg:GridControl x:Name="FileGrid" SelectionChanged="FileGrid_SelectionChanged">
                <dxg:GridControl.Columns>
                    <dxg:GridColumn FieldName="Name" Header="名称" Width="*">
                        <dxg:GridColumn.DisplayTemplate>
                            <ControlTemplate>
                                <StackPanel Orientation="Horizontal" VerticalAlignment="Center" Margin="4,0">
                                    <TextBlock Text="{Binding RowData.Row.Icon}" FontSize="13"
                                               Margin="0,0,5,0" VerticalAlignment="Center"/>
                                    <TextBlock Text="{Binding RowData.Row.Name}"
                                               TextTrimming="CharacterEllipsis" VerticalAlignment="Center"/>
                                </StackPanel>
                            </ControlTemplate>
                        </dxg:GridColumn.DisplayTemplate>
                    </dxg:GridColumn>
                    <dxg:GridColumn FieldName="SourceLabel" Header="来源" Width="82"/>
                    <dxg:GridColumn FieldName="SizeText" Header="大小" Width="64"/>
                    <dxg:GridColumn FieldName="MtimeText" Header="时间" Width="76"/>
                </dxg:GridControl.Columns>
                <dxg:GridControl.View>
                    <dxg:TableView x:Name="FileGridView" ShowGroupPanel="False" AllowEditing="False"
                                  NavigationStyle="Row" AllowPerPixelScrolling="True"
                                  RowDoubleClick="FileGridView_RowDoubleClick"/>
                </dxg:GridControl.View>
            </dxg:GridControl>
            <TextBlock x:Name="EmptyHint" Text="暂无文件。拖拽文件/文件夹到此处上传"
                       HorizontalAlignment="Center" VerticalAlignment="Center"
                       Foreground="#AAAAAA" FontSize="12" Visibility="Collapsed" IsHitTestVisible="False"/>
        </Grid>

        <!-- 上传进度区：文件夹任务由 ChatUploadManager 事件驱动；单文件批量内联驱动（spec §4） -->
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

        <!-- 下载进度区：中断后再点一次「下载」选同位置即续传（spec §4） -->
        <Border x:Name="DownloadPanel" Grid.Row="4" Background="#FFEAF7EC" BorderBrush="#FFC4E3C9"
                BorderThickness="0,1,0,1" Padding="8,6" Visibility="Collapsed">
            <StackPanel>
                <TextBlock x:Name="DownloadText" FontSize="12" Foreground="#FF2E6E3E" TextWrapping="Wrap"/>
                <ProgressBar x:Name="DownloadProgress" Height="8" Margin="0,5,0,0" Minimum="0" Maximum="100"/>
                <StackPanel Orientation="Horizontal" Margin="0,6,0,0">
                    <Button x:Name="DownloadCancelBtn" Content="取消" Click="DownloadCancelBtn_Click" Padding="10,1" FontSize="11"/>
                </StackPanel>
            </StackPanel>
        </Border>

        <!-- 状态横幅 -->
        <Border x:Name="StatusBar" Grid.Row="5" Background="#FFFFF3CD" Visibility="Collapsed" Padding="6,3">
            <TextBlock x:Name="StatusText" Foreground="#FF8A6D3B" FontSize="12" TextWrapping="Wrap" MaxHeight="40"/>
        </Border>
    </Grid>
</UserControl>
```

- [ ] **Step 4: 写面板 code-behind**

新建 `QQCPA/Controls/ProjectFilePanel.xaml.cs`：

```csharp
using Microsoft.Win32;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace QQCPA.Controls;

/// <summary>面板行条目（刷新即整表重建，无需 INotifyPropertyChanged）。</summary>
public class FilePanelItemVm
{
    public string Icon { get; set; } = "📄";
    public string Name { get; set; } = "";
    public bool IsFolder { get; set; }
    /// <summary>来源标注：仅历史文件有值（基本信息 / 报告信息·#xx，spec §1）。</summary>
    public string SourceLabel { get; set; } = "";
    public string SizeText { get; set; } = "";
    public string MtimeText { get; set; } = "";
    /// <summary>服务端相对路径（管理文件/文件夹）。</summary>
    public string RelativePath { get; set; } = "";
    /// <summary>历史文件（File_Management）本地路径。</summary>
    public string FullPath { get; set; } = "";
    public bool IsHistorical { get; set; }
    public long FileSize { get; set; }
}

/// <summary>面包屑段（XAML 绑定用，ValueTuple 不能绑定）。</summary>
internal sealed record BreadcrumbSegment(string Label, int Index);

/// <summary>项目文件管理面板（spec 2026-09-16）：双 Tab 文件列表合并 + Explorer 式下钻 + 断点续传。
/// 视图 + 发起：传输编排归 ChatUploadManager / ChatFolderDownloader，面板只画与触发。
/// 订阅 Manager 事件跟随 Loaded/Unloaded 生命周期（先退订再订阅，聊天面板同模式）。</summary>
public partial class ProjectFilePanel : UserControl
{
    private readonly ChatFileService _file = new(null, null, "projectfiles");
    private readonly ChatUploadManager _uploads = ChatUploadManager.Instance;
    private readonly ChatFolderDownloader _downloader;
    private readonly ObservableCollection<FilePanelItemVm> _items = new();
    /// <summary>面包屑段（当前目录相对前缀 = string.Join("/", _path)）。</summary>
    private readonly List<string> _path = new();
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

    public ProjectFilePanel()
    {
        InitializeComponent();
        _downloader = new ChatFolderDownloader(_file);
        FileGrid.ItemsSource = _items;
        RenderBreadcrumb();
    }

    /// <summary>编辑权限判定回调（宿主窗口注入；null 或 false → 只读）。spec §4：
    /// CanEditThisProject 同规则固定 003001 子模块，不要求窗口处于编辑模式。</summary>
    public Func<bool>? CanManageResolver
    {
        get => _canManage;
        set { _canManage = value; ApplyPermission(); }
    }

    private string CurrentPrefix => string.Join("/", _path);
    private bool CanManage => _projectLoaded && _canManage?.Invoke() == true;

    /// <summary>加载项目（窗口打开时调用）。历史文件只在根层出现（spec §4）。</summary>
    public async Task LoadAsync(int projectId)
    {
        _projectId = projectId;
        _projectLoaded = projectId > 0;
        _path.Clear();
        LoadHistorical();
        RenderBreadcrumb();
        await RefreshAsync();
    }

    /// <summary>重拉当前层清单（保留导航位置）。</summary>
    public async Task RefreshAsync()
    {
        if (!_projectLoaded) return;
        ApplyPermission();
        try
        {
            var listing = await _file.ListFolderFilesAsync(_projectId, CurrentPrefix);
            _items.Clear();
            foreach (var e in FolderLevelBuilder.Build(listing.Files, CurrentPrefix))
                _items.Add(VmFromEntry(e));
            if (_path.Count == 0)
                foreach (var h in _historical)
                    _items.Add(VmFromHistorical(h));
            EmptyHint.Text = CanManage ? "暂无文件。拖拽文件/文件夹到此处上传" : "暂无文件";
            EmptyHint.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowStatus(listing.Truncated ? "文件超过 5 万个，仅显示前 5 万个" : "");
        }
        catch (Exception ex)
        {
            _items.Clear();
            EmptyHint.Visibility = Visibility.Visible;
            ShowStatus("文件服务未连接，点击「刷新」重试（" + ChatFileErrorText.ToDisplay(ex) + "）");
        }
    }

    /// <summary>权限变化（流程状态/编辑态切换）时只更新按钮，不重拉清单。</summary>
    public void RefreshPermissions() => ApplyPermission();

    /// <summary>项目尚未保存（新建窗口）：面板只读并提示（spec §4）。</summary>
    public void ShowNotSavedHint()
    {
        _projectLoaded = false;
        _items.Clear();
        EmptyHint.Text = "保存项目后可管理文件";
        EmptyHint.Visibility = Visibility.Visible;
        ApplyPermission();
    }

    private void LoadHistorical()
    {
        _historical.Clear();
        if (_projectId <= 0) return;
        try
        {
            using var db = new SageLightDbContext();
            var reports = db.ProjReportInfos.AsNoTracking()
                .Where(r => r.ProjectId == _projectId).ToList();
            _historical.AddRange(ProjectHistoricalFiles.Load(db, _projectId, reports));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"加载历史文件失败: {ex.Message}");
        }
    }

    // ---------- 权限 ----------

    private void ApplyPermission()
    {
        var can = CanManage;
        UploadFileBtn.IsEnabled = can;
        UploadFolderBtn.IsEnabled = can;
        ApplySelectionPermission();
    }

    /// <summary>下载/删除还取决于选中行：历史条目只读，删除仅管理条目（spec §2）。</summary>
    private void ApplySelectionPermission()
    {
        var vm = FileGrid.GetFocusedRow() as FilePanelItemVm;
        DownloadBtn.IsEnabled = vm is { IsHistorical: false };
        DeleteBtn.IsEnabled = CanManage && vm is { IsHistorical: false };
    }

    // ---------- 导航 ----------

    private void RenderBreadcrumb()
    {
        var segments = new List<BreadcrumbSegment> { new("项目根", -1) };
        for (var i = 0; i < _path.Count; i++)
            segments.Add(new BreadcrumbSegment(_path[i], i));
        Breadcrumb.ItemsSource = segments;
        UpBtn.IsEnabled = _path.Count > 0;
    }

    private void UpBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_path.Count == 0) return;
        _path.RemoveAt(_path.Count - 1);
        RenderBreadcrumb();
        _ = RefreshAsync();
    }

    private void BreadcrumbSegment_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not int index) return;
        if (index < 0) _path.Clear();
        else if (index < _path.Count) _path.RemoveRange(index + 1, _path.Count - index - 1);
        RenderBreadcrumb();
        _ = RefreshAsync();
    }

    private void FileGrid_SelectionChanged(object sender, RoutedEventArgs e) => ApplySelectionPermission();

    private void FileGridView_RowDoubleClick(object sender, DevExpress.Xpf.Grid.RowDoubleClickEventArgs e)
    {
        if (FileGrid.SelectedItem is not FilePanelItemVm vm) return;
        if (vm.IsFolder)
        {
            _path.Add(vm.Name);
            RenderBreadcrumb();
            _ = RefreshAsync();
        }
        else if (vm.IsHistorical)
        {
            OpenHistorical(vm);
        }
        else
        {
            _ = DownloadManagedAsync(vm);
        }
    }

    private void OpenHistorical(FilePanelItemVm vm)
    {
        if (!File.Exists(vm.FullPath))
        {
            MessageBox.Show("历史文件不存在（仅原上传机器可见）：" + vm.FullPath, "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(vm.FullPath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"打开文件失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RefreshBtn_Click(object sender, RoutedEventArgs e) => _ = RefreshAsync();

    // ---------- 拖拽上传（spec §3） ----------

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

    // ---------- 上传 ----------

    private async void UploadFileBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Multiselect = true, Title = "选择要上传的文件" };
        if (dlg.ShowDialog() != true) return;
        await UploadPathsAsync(dlg.FileNames.ToList());
    }

    private async void UploadFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "选择要上传的文件夹" };
        if (dlg.ShowDialog() != true) return;
        await UploadPathsAsync(new List<string> { dlg.FolderName });
    }

    /// <summary>混合路由（spec §4）：目录 → 任务队列（跨重启续传，落点 = 当前浏览目录）；
    /// 文件 → exists 判存后逐个内联传（分块级续传）。</summary>
    private async Task UploadPathsAsync(List<string> paths)
    {
        if (paths.Count == 0) return;
        if (_projectId <= 0 || !_projectLoaded) return;
        if (!CanManage)
        {
            ShowStatus("无编辑权限，不能上传");
            return;
        }
        var files = new List<string>();
        foreach (var p in paths)
        {
            if (Directory.Exists(p))
            {
                try
                {
                    _uploads.Enqueue(_projectId, p, UploadTaskDomain.ProjectFiles,
                        _path.Count == 0 ? null : CurrentPrefix);
                    RenderUploadArea();
                }
                catch (Exception ex)
                {
                    ShowStatus("上传失败: " + ChatFileErrorText.ToDisplay(ex));
                }
            }
            else if (File.Exists(p))
            {
                files.Add(p);
            }
        }
        if (files.Count > 0)
            await UploadFilesInlineAsync(files);
    }

    /// <summary>单文件批量：exists 判存跳过已有 → 逐个传（分块级续传）。不建任务行——
    /// 跨重启自动续传仅文件夹任务有（与聊天侧同一取舍，spec §11）。</summary>
    private async Task UploadFilesInlineAsync(List<string> files)
    {
        var rels = files.Select(f => FolderLevelBuilder.CombineRelative(CurrentPrefix, Path.GetFileName(f))).ToList();

        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            for (var i = 0; i < rels.Count; i += 5000)
            {
                var batch = rels.Skip(i).Take(5000).ToList();
                var part = await _file.GetExistingAsync(_projectId, batch);
                existing.UnionWith(part.Existing);
            }
        }
        catch (Exception ex)
        {
            ShowStatus("上传失败: " + ChatFileErrorText.ToDisplay(ex));
            return;
        }

        var pending = new List<(string Local, string Rel)>();
        for (var i = 0; i < files.Count; i++)
            if (!existing.Contains(rels[i]))
                pending.Add((files[i], rels[i]));
        if (pending.Count == 0)
        {
            ShowStatus($"全部 {files.Count} 个文件已存在，已跳过");
            return;
        }

        _inlineUploadCts = new CancellationTokenSource();
        _inlineUploading = true;
        UploadPanel.Visibility = Visibility.Visible;
        UploadProgress.Value = 0;
        var done = 0;
        try
        {
            foreach (var (local, rel) in pending)
            {
                _inlineUploadCts.Token.ThrowIfCancellationRequested();
                UploadText.Text = $"{Path.GetFileName(rel)} · {done + 1}/{pending.Count}";
                var progress = new Progress<double>(frac => UploadProgress.Value = frac * 100);
                await _file.UploadFileAsync(_projectId, rel, local, progress, _inlineUploadCts.Token);
                done++;
                UploadProgress.Value = 100;
            }
            ShowStatus($"上传完成：{done} 个文件（已存在跳过 {files.Count - done} 个）");
        }
        catch (OperationCanceledException)
        {
            ShowStatus("已取消上传：已传文件保留，重新上传会自动跳过");
        }
        catch (Exception ex)
        {
            ShowStatus("上传失败: " + ChatFileErrorText.ToDisplay(ex));
        }
        finally
        {
            _inlineUploading = false;
            _inlineUploadCts?.Dispose();
            _inlineUploadCts = null;
            UploadPanel.Visibility = Visibility.Collapsed;
            await RefreshAsync();
        }
    }

    // ---------- 上传进度区（文件夹任务：Manager 事件驱动） ----------

    private void Panel_Loaded(object sender, RoutedEventArgs e)
    {
        _uploads.ProgressChanged -= OnUploadEvent;
        _uploads.TaskStateChanged -= OnUploadEvent;
        _uploads.ProgressChanged += OnUploadEvent;
        _uploads.TaskStateChanged += OnUploadEvent;
        RenderUploadArea();   // 重开面板能接上后台任务
    }

    private void Panel_Unloaded(object sender, RoutedEventArgs e)
    {
        _uploads.ProgressChanged -= OnUploadEvent;
        _uploads.TaskStateChanged -= OnUploadEvent;
    }

    private void OnUploadEvent(int taskId)
    {
        var snap = _uploads.GetSnapshot(taskId);
        // 文件管理域的本项目任务完成 → 重拉清单（新文件要出现）
        if (snap is { Domain: UploadTaskDomain.ProjectFiles, ProjectId: _projectId, Status: UploadTaskStatus.Completed })
            QueueRefresh();
        QueueRender();
    }

    /// <summary>事件来自后台线程且每 4MB 一次；合并成一次 BeginInvoke，避免刷爆 UI 线程（聊天面板同模式）。</summary>
    private void QueueRender()
    {
        if (_renderQueued) return;
        _renderQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            _renderQueued = false;
            RenderUploadArea();
        }));
    }

    private void QueueRefresh()
    {
        if (_refreshQueued) return;
        _refreshQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(async () =>
        {
            _refreshQueued = false;
            await RefreshAsync();
        }));
    }

    /// <summary>进度区显示本项目文件管理域第一个需要 UI 的任务（全局串行 ⇒ 最多一个在跑）；
    /// 内联单文件批量上传时显示批量进度。四态判据沿用聊天面板 NeedsUi。</summary>
    private void RenderUploadArea()
    {
        if (_inlineUploading) return;   // 内联批量自己占着进度区

        if (_projectId <= 0 || !_projectLoaded)
        {
            UploadPanel.Visibility = Visibility.Collapsed;
            _activeTaskId = 0;
            return;
        }

        var task = _uploads.GetTasksFor(_projectId, UploadTaskDomain.ProjectFiles).FirstOrDefault(NeedsUi);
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

        UploadPauseBtn.Visibility = task.Status == UploadTaskStatus.Uploading ? Visibility.Visible : Visibility.Collapsed;
        UploadResumeBtn.Visibility = task.Status == UploadTaskStatus.Paused ? Visibility.Visible : Visibility.Collapsed;
        UploadRetryBtn.Visibility = task.Status == UploadTaskStatus.Failed ? Visibility.Visible : Visibility.Collapsed;
        UploadCancelBtn.Visibility = Visibility.Visible;
    }

    private static bool NeedsUi(UploadTaskSnapshot t) =>
        t.Status is UploadTaskStatus.Uploading or UploadTaskStatus.Pending
            or UploadTaskStatus.Paused or UploadTaskStatus.Failed;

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
        if (_inlineUploading)
            _inlineUploadCts?.Cancel();
        else if (_activeTaskId > 0)
            _uploads.Cancel(_activeTaskId);
        RenderUploadArea();
    }

    // ---------- 下载 ----------

    private async void DownloadBtn_Click(object sender, RoutedEventArgs e)
    {
        if (FileGrid.SelectedItem is not FilePanelItemVm vm || vm.IsHistorical) return;
        if (vm.IsFolder) await DownloadFolderAsync(vm);
        else await DownloadManagedAsync(vm);
    }

    /// <summary>单文件：.part + Range 续传，长度与清单校验一致后原子改名就位（spec §4）。</summary>
    private async Task DownloadManagedAsync(FilePanelItemVm vm)
    {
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
            var n = await _file.DownloadToFileAsync(_projectId, vm.RelativePath, part, progress, _downloadCts.Token);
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

    /// <summary>文件夹整包下载：保留相对路径结构、文件级跳过 + 文件内续传（ChatFolderDownloader，spec §4）。</summary>
    private async Task DownloadFolderAsync(FilePanelItemVm vm)
    {
        var dlg = new OpenFolderDialog { Title = "选择保存位置（同名文件存在则跳过并续传）" };
        if (dlg.ShowDialog() != true) return;

        var targetRoot = Path.Combine(dlg.FolderName, vm.Name);
        _downloadCts = new CancellationTokenSource();
        DownloadPanel.Visibility = Visibility.Visible;
        DownloadProgress.Value = 0;
        DownloadText.Text = $"{vm.Name} · 正在读取清单…";
        var progress = new Progress<FolderDownloadProgress>(p =>
        {
            DownloadProgress.Value = p.Percent;
            DownloadText.Text = $"{vm.Name} · {p.DoneFiles}/{p.TotalFiles} 个文件 · " +
                                $"{SizeText.Format(p.DoneBytes)}/{SizeText.Format(p.TotalBytes)} ({p.Percent}%)";
        });

        try
        {
            var res = await _downloader.RunAsync(_projectId, vm.RelativePath, targetRoot, progress, _downloadCts.Token);
            var summary = $"「{vm.Name}」下载完成：新下载 {res.Downloaded} 个，已存在跳过 {res.Skipped} 个";
            if (res.FailedPaths.Count > 0)
                summary += $"，失败 {res.FailedPaths.Count} 个（{string.Join("、", res.FailedPaths.Take(3))}" +
                           (res.FailedPaths.Count > 3 ? " …" : "") + "）";
            MessageBox.Show(summary + $"\n\n保存位置：{targetRoot}", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (OperationCanceledException)
        {
            ShowStatus($"已取消下载「{vm.Name}」：已下载的文件保留，再点「下载」选同一目录即可续传");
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

    private void DownloadCancelBtn_Click(object sender, RoutedEventArgs e)
    {
        _downloadCts?.Cancel();
        DownloadText.Text = "正在取消…";
    }

    // ---------- 删除 ----------

    private async void DeleteBtn_Click(object sender, RoutedEventArgs e)
    {
        if (FileGrid.SelectedItem is not FilePanelItemVm vm) return;
        if (vm.IsHistorical) return;   // 历史条目只读（按钮已禁用，防御）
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

    // ---------- VM 构造与状态条 ----------

    private static FilePanelItemVm VmFromEntry(FolderLevelEntry e) => new()
    {
        Name = e.Name,
        IsFolder = e.IsFolder,
        Icon = e.IsFolder ? "📁" : "📄",
        SizeText = SizeText.Format(e.Size),
        MtimeText = e.Mtime?.ToLocalTime().ToString("MM-dd HH:mm") ?? "",
        RelativePath = e.RelativePath,
        FileSize = e.Size,
    };

    private static FilePanelItemVm VmFromHistorical(HistoricalFileItem h) => new()
    {
        Name = h.Name,
        Icon = "📄",
        SourceLabel = h.SourceLabel,
        SizeText = SizeText.Format(h.FileSize),
        MtimeText = h.CreateTime.ToString("MM-dd"),
        FullPath = h.FullPath,
        IsHistorical = true,
    };

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { }
    }

    private void ShowStatus(string text)
    {
        StatusText.Text = text;
        StatusBar.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }
}
```

- [ ] **Step 5: 构建、跑渲染测试**

前置：FileServer 在线、无 QQCPA.exe。
Run: `dotnet build QQCPA.UITests/QQCPA.UITests.csproj`
Expected: 编译成功。
Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build --filter "FullyQualifiedName~ProjectFilePanelRenderTests"`
Expected: **PASS**（5 个用例）。若 `LoadAsync_ListsServerFiles` 失败，先确认 FileServer 是 Task 1 的新代码（healthz 通 + 探针目录可建）。

- [ ] **Step 6: Commit**

```bash
git add QQCPA/Controls/ProjectFilePanel.xaml QQCPA/Controls/ProjectFilePanel.xaml.cs QQCPA.UITests/ProjectFilePanelRenderTests.cs
git commit -m "feat(file-panel): ProjectFilePanel——双Tab合并文件列表+Explorer下钻+断点续传面板

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 7: ProjectWindow 集成 — 两列布局挂面板，移除双 Tab 旧文件区

**Files:**
- Modify: `QQCPA/Views/ProjectManagement/ProjectWindow.xaml`
- Modify: `QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs`
- Test: `QQCPA.UITests/ProjectWindowFilePanelTests.cs`（新）

**Interfaces:**
- Consumes: Task 6 的 `ProjectFilePanel` 全部公开成员（`CanManageResolver`/`LoadAsync`/`RefreshAsync`/`RefreshPermissions`/`ShowNotSavedHint`）。
- Produces: 窗口 XAML 挂载名 `FilePanel`（`ProjectFilePanel` 实例）。

**注意：**`SaveProject()` 保存成功后窗口即 `Close()`（现状），因此**不存在**「保存后激活面板」路径——新建窗口期间面板一直处于 `ShowNotSavedHint()` 状态；用户从列表页重开窗口才加载。spec §4 的「保存成功后激活」按此现实落地为：不实现保存钩子，新建窗口提示「保存项目后可管理文件」。

- [ ] **Step 1: 写失败测试**

新建 `QQCPA.UITests/ProjectWindowFilePanelTests.cs`：

```csharp
using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using QQCPA.Controls;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>ProjectWindow 集成直测：构造即建树（不触发 Loaded 的 DB 流程），
/// 用 FindName 断言面板挂载与旧控件移除。spec 2026-09-16 §3。</summary>
[Collection("QQCPA Backend")]
public class ProjectWindowFilePanelTests
{
    private const int ProjectId = 52987;
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);

    private readonly ITestOutputHelper _out;
    public ProjectWindowFilePanelTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-PFWIN-01 窗口挂载文件面板；旧双列表与报告文件按钮已移除")]
    public void Window_MountsFilePanel_OldListBoxesGone()
    {
        BackendSession.LoginAsTestUser();
        ProjBaseInfo project;
        using (var db = new SageLightDbContext())
            project = db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == ProjectId);

        var ok = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            // 只构造不 Show：InitializeComponent 已填好 NameScope，FindName 可用且不触发 Loaded 的 DB 加载
            var window = new ProjectWindow(project);
            return new WindowState(
                window.FindName("FilePanel") is ProjectFilePanel,
                window.FindName("FileListBox") is null,
                window.FindName("ReportFileListBox") is null,
                window.FindName("UploadReportFileBtn") is null);
        });

        Assert.Multiple(() =>
        {
            Assert.True(ok.HasPanel, "窗口未挂载 ProjectFilePanel");
            Assert.True(ok.NoFileListBox, "FileListBox 仍存在");
            Assert.True(ok.NoReportFileListBox, "ReportFileListBox 仍存在");
            Assert.True(ok.NoUploadReportBtn, "UploadReportFileBtn 仍存在");
        });
    }

    private sealed record WindowState(bool HasPanel, bool NoFileListBox,
        bool NoReportFileListBox, bool NoUploadReportBtn);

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
        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }
}
```

- [ ] **Step 2: 构建并确认失败**

Run: `dotnet build QQCPA.UITests/QQCPA.UITests.csproj`
Expected: **编译 FAIL**（窗口 XAML 无 `local:ProjectFilePanel`，`FindName("FilePanel") is ProjectFilePanel` 处不会有编译错——此测试编译可通过但断言会失败）。
Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build --filter "FullyQualifiedName~ProjectWindowFilePanelTests"`
Expected: **FAIL**（`HasPanel` 为 false）。

- [ ] **Step 3: 改 ProjectWindow.xaml**

3a. 根元素加命名空间（`xmlns:dxg` 行之后）：

```xml
    xmlns:local="clr-namespace:QQCPA.Controls"
```

3b. 把整个 `<!-- Tab control matching old system tabs -->` 段（从 `<dx:DXTabControl Grid.Row="3" ...>` 到 `</dx:DXTabControl>`）替换为——**外层包两列 Grid，右侧挂面板**：

```xml
        <!-- 主区：左 Tab、右文件管理面板（spec 2026-09-16 §3） -->
        <Grid Grid.Row="3" Margin="5">
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="*"/>
                <ColumnDefinition Width="3"/>
                <ColumnDefinition Width="300" MinWidth="220"/>
            </Grid.ColumnDefinitions>
            <dx:DXTabControl Grid.Column="0" x:Name="ProjectTabControl"
                             SelectionChanged="ProjectTabControl_SelectionChanged">
```

（四个 `<dx:DXTabItem>` 内容原样保留，之后）在 `</dx:DXTabControl>` 后面追加：

```xml
            </dx:DXTabControl>
            <GridSplitter Grid.Column="1" HorizontalAlignment="Stretch" Width="3" VerticalAlignment="Stretch"
                          Background="#FFD0D0D0" ResizeBehavior="PreviousAndNext"/>
            <local:ProjectFilePanel Grid.Column="2" x:Name="FilePanel"/>
        </Grid>
```

3c. **基本信息 tab**：删除外层三列结构。具体：把 `<Grid Margin="5" Background="White">` 下的 `<Grid.ColumnDefinitions>`（`*`/`3`/`260` 三列）、`<GridSplitter Grid.Column="1" .../>` 整个、以及右侧文件区整个 `<Grid Grid.Column="2" Margin="5,0,0,0">...</Grid>`（含 `【基本信息】` 标题与 `FileListBox`）删掉；原 `<Grid Grid.Column="0">`（上下两段表单容器）去掉 `Grid.Column="0"` 属性后成为唯一子元素。结果结构：

```xml
            <dx:DXTabItem Header="基本信息">
                <Grid Margin="5" Background="White">
                    <Grid.RowDefinitions>
                        <RowDefinition Height="Auto"/>
                        <RowDefinition Height="5"/>
                        <RowDefinition Height="*"/>
                    </Grid.RowDefinitions>
                    <!-- 上段表单（原 Grid.Row="0"）/ 下段表单（原 Grid.Row="2"）内容不变 -->
                    ...
                </Grid>
            </dx:DXTabItem>
```

3d. **报告信息 tab**：删除三列中的文件列。把外层 `<Grid.ColumnDefinitions>`（`3*`/`3`/`*`）整个删掉；`ReportGrid` 去掉 `Grid.Column="0"`；删除右侧文件区整个 `<Grid Grid.Row="1" Grid.Column="2" Margin="5,0,0,0">...</Grid>`（含 `【报告信息】` 标题、三个 `SimpleButton`、`ReportFileListBox`）与 `<GridSplitter Grid.Row="1" Grid.Column="1" .../>`；底部编辑表单 `<Border Grid.Row="2" Grid.Column="0" Grid.ColumnSpan="2" ...>` 去掉 `Grid.Column="0" Grid.ColumnSpan="2"`。

- [ ] **Step 4: 改 ProjectWindow.xaml.cs**

4a. `Window_Loaded` 里 `LoadFileList();` 替换为：

```csharp
        MountFilePanel();
```

4b. `CanEditThisProject` 属性之后新增（复用同一套状态锁定逻辑，模块码固定 001）：

```csharp
    /// <summary>文件管理面板权限（spec §4）：与 CanEditThisProject 同规则、固定基本信息子模块；
    /// 面板在 tab 外不随选中页切换，上传是后台传输、不要求编辑模式。</summary>
    private bool CanManageProjectFiles
    {
        get
        {
            if (!Session.IsLoggedIn) return true;
            var moduleCode = Session.CurrentModuleId + "001";
            if (!Session.RolePermissions.ContainsKey(moduleCode)) return false;
            if (_project != null)
            {
                var ps = DataConfigModel.Instance.ProjectStatus;
                var status = _project.Status;
                if (status == ps.GetValueOrDefault("Complete")?.DatabaseValue
                    || status == ps.GetValueOrDefault("Finish")?.DatabaseValue
                    || status == ps.GetValueOrDefault("Abort")?.DatabaseValue)
                    return false;
                var notStartValue = ps.GetValueOrDefault("NotStart")?.DatabaseValue;
                if (notStartValue != null && status != notStartValue.Value && !IsProjectChangeUser)
                    return false;
            }
            return Session.CanModify(moduleCode);
        }
    }

    /// <summary>挂载/刷新文件面板上下文：权限回调 + 项目加载或未保存提示。</summary>
    private void MountFilePanel()
    {
        FilePanel.CanManageResolver = () => CanManageProjectFiles;
        if (!_isNew && _project.ProjectId > 0)
            _ = FilePanel.LoadAsync(_project.ProjectId);
        else
            FilePanel.ShowNotSavedHint();
    }
```

4c. `BtnRefresh_Click` 与 `RefreshProjectFromDb` 里的 `LoadFileList();` 都替换为：

```csharp
            FilePanel.RefreshPermissions();
            _ = FilePanel.RefreshAsync();
```

4d. `SetCurrentUserControl` 里旧报告文件按钮整段（`if (dealUserContainsCurrent || IsProjectChangeUser) { ... } else { ... }`，两分支全是 `UploadReportFileBtn/DownloadReportFileBtn/DeleteReportFileBtn` 赋值）替换为：

```csharp
            // 流程状态影响文件面板权限（spec §4：状态锁定 + 特权用户绕过）
            FilePanel.RefreshPermissions();
```

4e. `SetReportFieldsEnabled` 里删掉三行：

```csharp
        UploadReportFileBtn.IsEnabled = enabled;
        DownloadReportFileBtn.IsEnabled = enabled;
        DeleteReportFileBtn.IsEnabled = enabled;
```

4f. `LoadReports` 里删掉 `// 加载报告文件列表` 与 `LoadReportFileList();` 两行。

4g. 删除 `#region 报告文件管理` 整个区（`LoadReportFileList`、`UploadReportFileBtn_Click`、`DownloadReportFileBtn_Click`、`DeleteReportFileBtn_Click`、`ReportFileListBox_MouseDoubleClick`）。

4h. 删除 `#region 文件列表` 整个区（`LoadFileList`）。

- [ ] **Step 5: 构建、跑测试**

Run: `dotnet build QQCPA.UITests/QQCPA.UITests.csproj`
Expected: 编译成功（窗口与面板 XAML 均有效）。
Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build --filter "FullyQualifiedName~ProjectWindowFilePanelTests|FullyQualifiedName~ProjectManagementNavTests"`
Expected: **PASS**（集成测试 + 项目列表页导航回归）。

- [ ] **Step 6: Commit**

```bash
git add QQCPA/Views/ProjectManagement/ProjectWindow.xaml QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs QQCPA.UITests/ProjectWindowFilePanelTests.cs
git commit -m "feat(project-window): 挂载文件管理面板为右列，移除双 Tab 旧文件区与处理器

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 8: 端到端 + 全量回归 + spec 追记

**Files:**
- Create: `QQCPA.UITests/ProjectFileManageE2ETests.cs`
- Modify: `docs/superpowers/specs/2026-09-16-project-file-manage-design.md`（追记实施期决策）

**Interfaces:**
- Consumes: Task 1–7 全部产物（端到端走真实 FileServer + 真实库）。
- Produces: 无（验收任务）。

- [ ] **Step 1: 写端到端测试**

新建 `QQCPA.UITests/ProjectFileManageE2ETests.cs`：

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>文件管理域端到端（真 FileServer + 真库）。spec 2026-09-16 §10。
/// 前置：FileServer 在线（新代码）、无 QQCPA.exe 在跑。副作用：探针前缀自带清理。</summary>
[Collection("QQCPA Backend")]
public class ProjectFileManageE2ETests
{
    private const int ProjectId = 52987;
    private const string FilesRoot = @"C:\QQCPA_ProjectFiles";
    private const string ChatRoot = @"C:\QQCPA_ChatFiles";
    private static readonly TimeSpan Terminal = TimeSpan.FromMinutes(10);

    private readonly ITestOutputHelper _out;
    public ProjectFileManageE2ETests(ITestOutputHelper output) => _out = output;

    private static void RequireServer()
    {
        using var http = new HttpClient { BaseAddress = new Uri("http://localhost:5000") };
        var resp = http.GetAsync("/healthz").GetAwaiter().GetResult();
        Assert.True(resp.IsSuccessStatusCode, "FileServer 未在线：先启动 QQCPA.FileServer");
    }

    /// <summary>清掉探针前缀在两域的全部痕迹：任务行、聊天消息（防串）、两处服务端落盘、新根临时分片。</summary>
    private static void Reset(string prefix)
    {
        using var db = new SageLightDbContext();
        db.ProjUploadTasks.Where(t => t.ProjectId == ProjectId && t.FolderName.StartsWith(prefix)).ExecuteDelete();
        db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath != null
                                    && m.FilePath.StartsWith(prefix)).ExecuteDelete();
        try { Directory.Delete(Path.Combine(FilesRoot, ProjectId.ToString(), prefix), true); } catch { }
        try { Directory.Delete(Path.Combine(ChatRoot, ProjectId.ToString(), prefix), true); } catch { }
        var tempDir = Path.Combine(FilesRoot, "_temp");
        if (Directory.Exists(tempDir))
            foreach (var p in Directory.EnumerateFiles(tempDir, "*.part"))
                try { File.Delete(p); } catch { }
    }

    [Fact(DisplayName = "TC-PFE2E-01 文件夹上传落新根、零聊天消息、TaskType=1")]
    public async Task T1_FolderUpload_LandsInNewRoot_NoChatMessage()
    {
        ChatUploadManagerTests.RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        RequireServer();
        var (src, name, files, bytes) = ChatUploadManagerTests.MakeSourceFolder("PfE2E", 6, 2048);
        Reset("PfE2E");
        try
        {
            int msgBefore;
            using (var db = new SageLightDbContext())
                msgBefore = db.ProjChatMessages.AsNoTracking().Count(m => m.GroupId == ProjectId);

            using var manager = new ChatUploadManager();
            var taskId = manager.Enqueue(ProjectId, src, UploadTaskDomain.ProjectFiles);
            var done = await ChatUploadManagerTests.WaitTerminalAsync(manager, taskId, Terminal);
            _out.WriteLine($"状态={done.Status} 进度={done.DoneFiles}/{done.TotalFiles}");

            Assert.Equal(UploadTaskStatus.Completed, done.Status);
            Assert.Equal(files, done.TotalFiles);
            Assert.Equal(files, done.DoneFiles);
            using (var db = new SageLightDbContext())
            {
                Assert.Equal(msgBefore, db.ProjChatMessages.AsNoTracking().Count(m => m.GroupId == ProjectId));
                Assert.Equal((int)UploadTaskDomain.ProjectFiles,
                    db.ProjUploadTasks.AsNoTracking().Single(t => t.UploadTaskId == taskId).TaskType);
            }
            var destRoot = Path.Combine(FilesRoot, ProjectId.ToString(), name);
            Assert.True(Directory.Exists(destRoot), $"新根未落盘：{destRoot}");
            var destFiles = Directory.EnumerateFiles(destRoot, "*", SearchOption.AllDirectories).ToList();
            Assert.Equal(files, destFiles.Count);
            Assert.Equal(bytes, destFiles.Sum(f => new FileInfo(f).Length));
        }
        finally
        {
            Reset("PfE2E");
            try { Directory.Delete(src, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-PFE2E-02 上传中暂停→继续→完成；targetPrefix 落子目录")]
    public async Task T2_PauseResume_AndTargetPrefix()
    {
        ChatUploadManagerTests.RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        RequireServer();
        var (src, name, files, _) = ChatUploadManagerTests.MakeSourceFolder("PfE2EPause", 200, 4096);
        Reset("PfE2EPause");
        try
        {
            using var manager = new ChatUploadManager();
            var taskId = 0;
            var paused = false;
            manager.ProgressChanged += id =>
            {
                if (paused || id != taskId) return;
                if (manager.GetSnapshot(taskId) is { Status: UploadTaskStatus.Uploading, DoneFiles: >= 3 })
                {
                    manager.Pause(taskId);
                    paused = true;
                }
            };
            manager.TaskStateChanged += id =>
            {
                if (id != taskId) return;
                if (manager.GetSnapshot(taskId) is { Status: UploadTaskStatus.Paused })
                    manager.Resume(taskId);   // 模拟用户点「继续」
            };
            taskId = manager.Enqueue(ProjectId, src, UploadTaskDomain.ProjectFiles, "PfE2EPause");

            var done = await ChatUploadManagerTests.WaitTerminalAsync(manager, taskId, Terminal);
            Assert.Multiple(() =>
            {
                Assert.True(paused, "未观测到上传中窗口（用例失效，需加大文件数）");
                Assert.Equal(UploadTaskStatus.Completed, done.Status);
                Assert.Equal(files, done.TotalFiles);
            });
            // targetPrefix 生效：落盘在 PfE2EPause/<源文件夹名>/ 下
            var destRoot = Path.Combine(FilesRoot, ProjectId.ToString(), "PfE2EPause", name);
            Assert.True(Directory.Exists(destRoot), "targetPrefix 未生效");
            Assert.Equal(files, Directory.EnumerateFiles(destRoot, "*", SearchOption.AllDirectories).Count());
        }
        finally
        {
            Reset("PfE2EPause");
            try { Directory.Delete(src, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-PFE2E-03 单文件下载：半截 .part Range 续传到完整，内容逐字节一致")]
    public async Task T5_SingleFileDownload_ResumesFromPart()
    {
        ChatUploadManagerTests.RequireNoAppProcess();
        RequireServer();
        var serverPath = Path.Combine(FilesRoot, ProjectId.ToString(), "PfDl", "a.dat");
        Directory.CreateDirectory(Path.GetDirectoryName(serverPath)!);
        var content = new byte[10000];
        new Random(42).NextBytes(content);
        File.WriteAllBytes(serverPath, content);
        var targetDir = Path.Combine(Path.GetTempPath(), "qqcpa-pfdl-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(targetDir);
        try
        {
            var svc = new ChatFileService(null, null, "projectfiles");
            var target = Path.Combine(targetDir, "a.dat");
            var part = target + ChatFolderDownloader.PartSuffix;
            File.WriteAllBytes(part, content.Take(4000).ToArray());   // 模拟上次中断的半截

            var n = await svc.DownloadToFileAsync(ProjectId, "PfDl/a.dat", part, new Progress<long>(_ => { }));

            Assert.Equal(10000, n);   // 4000 起步 + Range 续传 6000
            Assert.True(File.ReadAllBytes(part).SequenceEqual(content));
            File.Move(part, target, true);   // 面板同款：长度校验后改名就位
            Assert.True(File.ReadAllBytes(target).SequenceEqual(content));
        }
        finally
        {
            try { Directory.Delete(targetDir, true); } catch { }
            try { File.Delete(serverPath); } catch { }
            try { Directory.Delete(Path.Combine(FilesRoot, ProjectId.ToString(), "PfDl"), true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-PFE2E-04 文件夹整包下载：文件级跳过 + .part 续传（下载器指向新根）")]
    public async Task T5b_FolderDownload_SkipsCompleteResumesPart()
    {
        RequireServer();
        var prefix = $"PfDlFolder-{Guid.NewGuid():N}";
        var root = Path.Combine(FilesRoot, ProjectId.ToString(), prefix);
        Directory.CreateDirectory(Path.Combine(root, "sub"));
        File.WriteAllBytes(Path.Combine(root, "a.txt"), new byte[100]);
        File.WriteAllBytes(Path.Combine(root, "b.bin"), new byte[5000]);
        File.WriteAllBytes(Path.Combine(root, "sub", "c.txt"), new byte[200]);
        var targetRoot = Path.Combine(Path.GetTempPath(), "qqcpa-pfdlf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(targetRoot);
        File.WriteAllBytes(Path.Combine(targetRoot, "a.txt"), new byte[100]);       // 已完整 → 跳过
        File.WriteAllBytes(Path.Combine(targetRoot, "b.bin.part"), new byte[2000]); // 半截 → 续传
        try
        {
            var svc = new ChatFileService(null, null, "projectfiles");
            var downloader = new ChatFolderDownloader(svc);
            var res = await downloader.RunAsync(ProjectId, prefix, targetRoot);

            Assert.Equal(0, res.FailedPaths.Count);
            Assert.Equal(1, res.Skipped);
            Assert.Equal(2, res.Downloaded);   // b.bin（续传）+ c.txt（全新）
            Assert.True(File.Exists(Path.Combine(targetRoot, "sub", "c.txt")));
            Assert.False(File.Exists(Path.Combine(targetRoot, "b.bin.part")));
        }
        finally
        {
            try { Directory.Delete(targetRoot, true); } catch { }
            try { Directory.Delete(root, true); } catch { }
        }
    }
}
```

- [ ] **Step 2: 跑端到端（前置齐备）**

Run: `dotnet build QQCPA.UITests/QQCPA.UITests.csproj && dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build --filter "FullyQualifiedName~ProjectFileManageE2ETests"`
Expected: **PASS**（4 个用例；无 QQCPA.exe、FileServer 新代码在线）。

- [ ] **Step 3: 全量回归（聊天域零回归 + 本次新增全绿）**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ChatUpload|FullyQualifiedName~ChatFolder|FullyQualifiedName~ChatFileService|FullyQualifiedName~ProjectFile|FullyQualifiedName~FolderLevel|FullyQualifiedName~ProjectHistorical|FullyQualifiedName~ProjectWindow|FullyQualifiedName~ProjectChatPanel"`
Expected: **全部 PASS**。任何失败停下修复后再继续（聊天域失败 = 回归，最高优先级）。

- [ ] **Step 4: spec 追记实施期决策**

在 `docs/superpowers/specs/2026-09-16-project-file-manage-design.md` 末尾追加一节：

```markdown
## 13. 实施期决策追记（2026-09-17）

1. **上传落点 = 当前浏览目录**（spec §4 未明说，按 Explorer 语义落地）：单文件相对路径 =
   `CombineRelative(当前前缀, 文件名)`；文件夹任务的 `targetPrefix` = 面包屑前缀，服务端
   前缀 = `targetPrefix/文件夹名`。根层上传即落项目根。
2. **工具栏新增「下载」按钮**：spec §4 只写了文件双击即下载，文件夹整包下载需要显式入口；
   选中行是文件夹 → 选目录整包下载，是文件 → SaveFileDialog 单文件下载。历史条目无此按钮（双击
   打开本地文件不变）。
3. **保存后激活按现实收窄**：`SaveProject()` 成功后窗口即关闭（既有行为），「保存成功拿到
   ProjectId 后激活」无从发生——新建窗口期间面板停留在 `ShowNotSavedHint()` 提示态，
   从列表页重开窗口才加载。
4. **进度区单文件批量形态**：内联单文件上传占同一上传进度区（`n/N` + 当前文件进度 + 取消），
   与文件夹任务互斥显示；完成后自动重拉清单。
```

- [ ] **Step 5: Commit**

```bash
git add QQCPA.UITests/ProjectFileManageE2ETests.cs docs/superpowers/specs/2026-09-16-project-file-manage-design.md
git commit -m "test(file-panel): 端到端——新根上传/暂停续传/单文件与文件夹下载续传 + spec 追记实施期决策

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## 验收清单（对照 spec）

| spec 条目 | 落点 |
|---|---|
| §1 两列表合并独立面板 | Task 6 + Task 7 |
| §1 历史来源标注 | Task 5（映射）+ Task 6（来源列） |
| §1 文件夹+单文件上传、断点续传 | Task 1/2（传输）+ Task 3（任务域）+ Task 6（发起与进度） |
| §1 拖拽上传 | Task 6（Panel_Drop 混合路由） |
| §1 Explorer 式下钻 | Task 4（派生算法）+ Task 6（双击/面包屑/返回上级） |
| §2 平铺根目录 | Task 6（根层 = 管理树 + 历史并列） |
| §2 权限固定 003001、不要求编辑模式 | Task 7（`CanManageProjectFiles` + 回调注入） |
| §2 新文件可删、历史只读 | Task 1（delete 端点）+ Task 6（`ApplySelectionPermission`） |
| §5 存储/任务表 | Task 1（新根）+ Task 3（TaskType 列 + SQL） |
| §6 端点组与 mtime | Task 1 |
| §7 客户端服务改造 | Task 2 + Task 3 |
| §8 清单派生 | Task 4 |
| §9 错误处理 | Task 6（状态横幅/进度区/续传提示各分支） |
| §10 测试矩阵 T1–T8 | Task 1（T6 删除）、Task 3（T3/T4 域隔离）、Task 4（T7）、Task 5（T8）、Task 8（T1/T2/T5）；T4 聊天回归在 Task 8 Step 3 |
| §10.2 UI 盲区 Skip | Global Constraints 声明 + 渲染直测替代（Task 6） |

