# 文件上传完善 + 老系统 Upload 迁移 — 实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** FileSearchPage 升级为知识库三 Tab 统一入口（搜索+上传+共享，HTTP 分块传输），新增 QQCPA.MigrationTool 一次性迁移老系统 Upload 目录（Project→项目管理域、Knowledge→知识库根、其余→Legacy 暂存），并退役 ProjectFilePanel 的历史域。

**Architecture:** FileServer 增加 `/api/knowledge/*` 路由组（物理根复用 FTP 根 `C:\QQCPA_Files`，无 projectId 维度）；客户端新增 `KnowledgeFileService`（分块上传/Range 下载）与 `KnowledgeFileRecords`（File_Management 记录 upsert/删除）；迁移工具为独立控制台项目，纯文件搬运 + 只读 DB 解析、零 DB 写入；项目老文件按 `历史文件\{中文分类}` 落入 `C:\QQCPA_ProjectFiles\{项目ID}\`，成为管理域一等公民。

**Tech Stack:** .NET 9 (WPF + DevExpress 26.1.4 / ASP.NET Core / 控制台)、xunit（QQCPA.UITests，真库真服务直测）、Microsoft.Data.SqlClient。

**Spec:** `docs/superpowers/specs/2026-10-04-file-upload-legacy-migration-design.md`

## Global Constraints

- DevExpress 包**必须钉 26.1.4**，不得浮动（浮动会漂到未注册的 26.1.5 → 试用弹窗卡死登录）。
- **FileServer 运行时全解决方案构建必失败**（锁自身 exe）——构建前先停 FileServer；端点测试需要 FileServer 在线，先构建再启动。
- 跑后端测试前不能有 `QQCPA.exe` 在跑。
- 测试全部放 `QQCPA.UITests`（xunit，`[Collection("QQCPA Backend")]`），真库 sagelightdb、探针数据自建自清。
- 数据库连接串：`Server=localhost;Database=sagelightdb;User Id=sa;Password=1qaz!QAZ;TrustServerCertificate=True`（与 QQCPA/App.config 一致）。
- 新 File_Management 记录的 `Path` **原样存 `FileService.BuildFolderPath` 产出的目录串**（如 `/Knowledge/File/ServiceSystem/2/68`，不强制小写——上传 Tab 按 `Path == dir` 等值匹配列文件；老 389 条记录的检索/下载走 `Path + "/" + Name` 回退，两种格式均兼容）。`FullPath` 留 NULL（与老记录一致）。
- 本计划不改动工作区已有的未提交文件（`SelectionWindow.xaml.cs`、`ProjectWindow.xaml.cs`、`ContractSelectTests.cs` 是另一项工作的遗留，提交时只 add 本计划涉及的文件）。
- 每个任务结束跑该任务的测试并提交一次。

---

### Task 1: FileServer 知识库路由组（服务端）

**Files:**
- Modify: `QQCPA.FileServer/ChatUploadService.cs`
- Modify: `QQCPA.FileServer/Program.cs`
- Test: `QQCPA.UITests/KnowledgeEndpointTests.cs`（新建）

**Interfaces:**
- Produces（后续任务依赖）:
  - `ChatUploadService.Init(string relativePath, long totalSize)` / `Complete(string uploadId, string relativePath, long totalSize)` / `GetFileFullPath(string)` / `FileExists(string)` / `GetExisting(IEnumerable<string>)` / `ListFiles(string prefix, int max)`（无 projectId 重载）
  - `ChatUploadService.ComputeUploadId(string scope, string relativePath, long totalSize)`（int 版改为委托调用，输出格式不变）
  - HTTP 端点：`POST /api/knowledge/upload/init`、`GET /api/knowledge/upload/status`、`POST /api/knowledge/upload/chunk`、`POST /api/knowledge/upload/complete`、`GET /api/knowledge/files/{**path}`、`POST /api/knowledge/upload/exists`、`GET /api/knowledge/upload/folder`（请求/响应与 chat 组同构，只是无 projectId）

- [ ] **Step 0: 记录测试基线**

Run: `dotnet test QQCPA.UITests --nologo -v q 2>&1 | tail -5`（FileServer 已停、QQCPA.exe 未运行时）
记录当前通过/失败数（后续任务只允许新增失败归零）。

- [ ] **Step 1: ChatUploadService 增加无项目域方法**

在 `ChatUploadService.cs` 中：

(a) 把现有 `ComputeUploadId(int projectId, ...)` 改为委托 + 新增 scope 版（格式不变）：

```csharp
/// <summary>确定性 uploadId：同 scope+相对路径+大小 → 同 uploadId（断点续传依赖）。</summary>
public static string ComputeUploadId(string scope, string relativePath, long totalSize)
{
    var input = $"{scope}|{relativePath}|{totalSize}";
    var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
    return Convert.ToHexString(bytes)[..32].ToLowerInvariant();
}

public static string ComputeUploadId(int projectId, string relativePath, long totalSize)
    => ComputeUploadId(projectId.ToString(), relativePath, totalSize);
```

(b) 在 `ResolveWithinProject` 之后新增根内解析与无项目域公开方法：

```csharp
/// <summary>无项目域（知识库）路径解析：相对路径直接相对存储根，包含性校验同 ResolveWithinProject。
/// rel 为空时返回根本身（folder 端点列全树用）。所有拼接磁盘路径的入口统一走这里。</summary>
private string ResolveWithinRoot(string rel)
{
    var root = Path.GetFullPath(_chatRoot);
    var full = rel.Length == 0 ? root : Path.GetFullPath(Path.Combine(root, rel));
    if (!full.Equals(root, StringComparison.OrdinalIgnoreCase) &&
        !full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        throw new ArgumentException("解析后的路径超出存储根", nameof(rel));
    return full;
}

/// <summary>知识库初始化上传（spec 2026-10-04 §5）：scope 固定 "knowledge"，相对路径不能为空。</summary>
public ChatUploadInitResult Init(string relativePath, long totalSize)
{
    var rel = SanitizeRelativePath(relativePath);
    if (rel.Length == 0) throw new ArgumentException("相对路径不能为空", nameof(relativePath));
    var uploadId = ComputeUploadId("knowledge", rel, totalSize);
    var tempPath = GetTempPath(uploadId);
    var tempSize = File.Exists(tempPath) ? new FileInfo(tempPath).Length : 0;
    if (tempSize > totalSize)
    {
        File.Delete(tempPath);
        tempSize = 0;
    }
    if (!File.Exists(tempPath))
        File.Create(tempPath).Dispose();
    return new ChatUploadInitResult(uploadId, tempSize, totalSize, tempSize == totalSize);
}

/// <summary>知识库完成上传：校验长度后原子落盘（与项目版同语义）。</summary>
public ChatUploadCompleteResult Complete(string uploadId, string relativePath, long totalSize)
{
    var rel = SanitizeRelativePath(relativePath);
    if (rel.Length == 0) throw new ArgumentException("相对路径不能为空", nameof(relativePath));
    var tempPath = GetTempPath(uploadId);
    if (!File.Exists(tempPath))
        throw new FileNotFoundException();
    var info = new FileInfo(tempPath);
    if (info.Length != totalSize)
        throw new InvalidDataException($"expected={totalSize}, actual={info.Length}");
    var destPath = ResolveWithinRoot(rel);
    Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
    File.Move(tempPath, destPath, overwrite: true);
    return new ChatUploadCompleteResult(rel, info.Length);
}

public string GetFileFullPath(string relativePath)
{
    var rel = SanitizeRelativePath(relativePath);
    if (rel.Length == 0) throw new ArgumentException("相对路径不能为空", nameof(relativePath));
    return ResolveWithinRoot(rel);
}

public bool FileExists(string relativePath) => File.Exists(GetFileFullPath(relativePath));

/// <summary>知识库批量存在性：单条坏路径降级 invalid，不拖垮整批（与项目版同取舍）。</summary>
public ChatExistsResult GetExisting(IEnumerable<string> relativePaths)
{
    var existing = new List<string>();
    var invalid = new List<string>();
    foreach (var raw in relativePaths)
    {
        try
        {
            var rel = SanitizeRelativePath(raw);
            if (rel.Length == 0) { invalid.Add(raw); continue; }
            if (FileExists(rel)) existing.Add(rel);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            invalid.Add(raw);
        }
    }
    return new ChatExistsResult(existing, invalid);
}

/// <summary>知识库物理目录清单（共享 Tab 浏览用）：语义与项目版 ListFiles 一致。</summary>
public ChatFolderListResult ListFiles(string prefix, int max)
{
    var rel = SanitizeRelativePath(prefix);
    var root = ResolveWithinRoot(rel);
    if (!Directory.Exists(root))
        return new ChatFolderListResult(Array.Empty<ChatFolderFile>(), false);

    var options = new EnumerationOptions
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.None,
        MatchType = MatchType.Simple
    };
    var probe = max < int.MaxValue ? max + 1 : max;
    var page = Directory.EnumerateFiles(root, "*", options).Take(probe).ToList();
    var truncated = page.Count > max;

    var prefixPart = rel.Length == 0 ? "" : rel + "/";
    var files = page.Take(max)
        .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
        .Select(f => new ChatFolderFile(prefixPart + Path.GetRelativePath(root, f).Replace('\\', '/'),
            TryGetFileLength(f), File.GetLastWriteTimeUtc(f)))
        .ToList();
    return new ChatFolderListResult(files, truncated);
}
```

(c) 文件末尾 records 区新增：

```csharp
/// <summary>知识库 init 请求体（无 projectId，camelCase：relativePath/totalSize）</summary>
public record KnowledgeUploadInitRequest(string RelativePath, long TotalSize);

/// <summary>知识库 complete 请求体（camelCase：uploadId/relativePath/totalSize）</summary>
public record KnowledgeUploadCompleteRequest(string UploadId, string RelativePath, long TotalSize);

/// <summary>知识库 exists 请求体（camelCase：paths）</summary>
public record KnowledgeUploadExistsRequest(List<string> Paths);
```

注意：`Init(string, long)` 与 `Init(int, string, long)` 重载共存不冲突（参数个数不同）；`GetTempSize`/`AppendChunkAsync` 两组域共用（uploadId 已含 scope 区分）。

- [ ] **Step 2: Program.cs 注册 knowledge 服务与端点**

(a) `projectFilesRoot` 块之后加：

```csharp
// 知识库 HTTP 通道（spec 2026-10-04 §5）：物理根与 FTP 同树，默认即 FTP 根
var knowledgeRoot = builder.Configuration.GetValue<string>("Knowledge:RootPath") ?? ftpRoot;
var knowledgeSvc = new ChatUploadService(knowledgeRoot);
```

(b) `MapFileTransferEndpoints(app, "api/projectfiles", projectSvc);` 之后加：

```csharp
MapKnowledgeEndpoints(app, knowledgeSvc);
```

(c) 文件末尾（`MapFileTransferEndpoints` 之后）新增静态方法：

```csharp
/// <summary>知识库端点（spec 2026-10-04 §5）：无 projectId 维度，相对路径直接相对知识库根。</summary>
static void MapKnowledgeEndpoints(IEndpointRouteBuilder endpoints, ChatUploadService svc)
{
    endpoints.MapPost("/api/knowledge/upload/init", (KnowledgeUploadInitRequest req) =>
    {
        try { return Results.Ok(svc.Init(req.RelativePath, req.TotalSize)); }
        catch (ArgumentException) { return Results.BadRequest("非法相对路径"); }
    });

    endpoints.MapGet("/api/knowledge/upload/status", (string uploadId) =>
    {
        try { return Results.Ok(new { uploadId, tempSize = svc.GetTempSize(uploadId) }); }
        catch (ArgumentException) { return Results.BadRequest("非法 uploadId"); }
    });

    endpoints.MapPost("/api/knowledge/upload/chunk", async (HttpRequest request) =>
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

    endpoints.MapPost("/api/knowledge/upload/complete", (KnowledgeUploadCompleteRequest req) =>
    {
        try { return Results.Ok(svc.Complete(req.UploadId, req.RelativePath, req.TotalSize)); }
        catch (FileNotFoundException) { return Results.NotFound("未找到分片文件"); }
        catch (InvalidDataException ex) { return Results.BadRequest(ex.Message); }
        catch (ArgumentException) { return Results.BadRequest("非法 uploadId 或相对路径"); }
    });

    endpoints.MapGet("/api/knowledge/files/{**path}", (string path) =>
    {
        try
        {
            var rel = ChatUploadService.SanitizeRelativePath(path);
            var fullPath = svc.GetFileFullPath(rel);
            if (!File.Exists(fullPath)) return Results.NotFound();
            return Results.File(fullPath, "application/octet-stream", Path.GetFileName(rel),
                enableRangeProcessing: true);
        }
        catch (ArgumentException) { return Results.BadRequest("非法相对路径"); }
    });

    endpoints.MapPost("/api/knowledge/upload/exists", (KnowledgeUploadExistsRequest req) =>
    {
        if (req.Paths is null || req.Paths.Count == 0)
            return Results.Ok(new ChatExistsResult(Array.Empty<string>(), Array.Empty<string>()));
        if (req.Paths.Count > 20000) return Results.BadRequest("paths 超过 20000 条");
        try { return Results.Ok(svc.GetExisting(req.Paths)); }
        catch (ArgumentException) { return Results.BadRequest("非法路径"); }
    });

    endpoints.MapGet("/api/knowledge/upload/folder", (string? prefix) =>
    {
        try { return Results.Ok(svc.ListFiles(prefix ?? "", 50000)); }
        catch (ArgumentException) { return Results.BadRequest("非法相对路径"); }
    });
}
```

(d) 启动日志行改为三行输出（在 `Console.WriteLine($"Chat HTTP server...")` 后加）：

```csharp
Console.WriteLine($"Knowledge HTTP endpoints at /api/knowledge/* (root: {knowledgeRoot})");
```

- [ ] **Step 3: 写端点测试**

新建 `QQCPA.UITests/KnowledgeEndpointTests.cs`（真 HTTP 直测，前置 FileServer 在线；探针目录 `C:\QQCPA_Files\Knowledge\_endpointtest`，自建自清）：

```csharp
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>知识库端点直测（spec 2026-10-04 §9）。前置：新版 FileServer 在线。</summary>
[Collection("QQCPA Backend")]
public class KnowledgeEndpointTests
{
    private const string ServerKnowledgeRoot = @"C:\QQCPA_Files";
    private static readonly HttpClient Http = new() { BaseAddress = new Uri("http://localhost:5000") };

    private readonly ITestOutputHelper _out;
    public KnowledgeEndpointTests(ITestOutputHelper output) => _out = output;

    private static void RequireServer()
    {
        try
        {
            var resp = Http.GetAsync("/healthz").GetAwaiter().GetResult();
            Assert.True(resp.IsSuccessStatusCode, "FileServer 未在线：先启动 QQCPA.FileServer");
        }
        catch (Exception ex)
        {
            throw new Exception("FileServer 未在线：先启动 QQCPA.FileServer（" + ex.Message + "）");
        }
    }

    private static string ProbeDir => Path.Combine(ServerKnowledgeRoot, "Knowledge", "_endpointtest");

    [Fact(DisplayName = "TC-KAPI-01 init/chunk/complete 上传往返，文件落到知识库根下")]
    public async Task UploadRoundtrip_WritesFileUnderKnowledgeRoot()
    {
        RequireServer();
        var rel = "Knowledge/_endpointtest/hello.txt";
        var payload = new { relativePath = rel, totalSize = 5L };
        using (var resp = await Http.PostAsJsonAsync("/api/knowledge/upload/init", payload))
        {
            resp.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            Assert.Equal(0, doc.RootElement.GetProperty("tempSize").GetInt64());
        }
        using (var resp = await Http.PostAsync("/api/knowledge/upload/chunk?uploadId=" +
            await UploadIdOf(rel, 5) + "&offset=0",
            new StringContent("hello", Encoding.UTF8)))
        {
            resp.EnsureSuccessStatusCode();
        }
        using (var resp = await Http.PostAsJsonAsync("/api/knowledge/upload/complete",
            new { uploadId = await UploadIdOf(rel, 5), relativePath = rel, totalSize = 5L }))
        {
            resp.EnsureSuccessStatusCode();
        }
        Assert.Equal("hello", await File.ReadAllTextAsync(Path.Combine(ProbeDir, "hello.txt")));
    }

    [Fact(DisplayName = "TC-KAPI-02 exists 批量判存，坏路径进 invalid；folder 清单含递归文件")]
    public async Task ExistsAndFolder_SeparateInvalid_ListRecursive()
    {
        RequireServer();
        Directory.CreateDirectory(Path.Combine(ProbeDir, "sub"));
        await File.WriteAllTextAsync(Path.Combine(ProbeDir, "sub", "c.txt"), "ccc");
        try
        {
            var payload = new
            {
                paths = new[] { "Knowledge/_endpointtest/sub/c.txt", "Knowledge/_endpointtest/missing.txt", "../escape.txt" }
            };
            using (var resp = await Http.PostAsJsonAsync("/api/knowledge/upload/exists", payload))
            {
                resp.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                var existing = doc.RootElement.GetProperty("existing").EnumerateArray().Select(e => e.GetString()).ToList();
                var invalid = doc.RootElement.GetProperty("invalid").EnumerateArray().Select(e => e.GetString()).ToList();
                _out.WriteLine($"existing={string.Join(",", existing)} invalid={string.Join(",", invalid)}");
                Assert.Equal(new[] { "Knowledge/_endpointtest/sub/c.txt" }, existing);
                Assert.Contains("../escape.txt", invalid);
            }

            using (var resp = await Http.GetAsync("/api/knowledge/upload/folder?prefix=Knowledge/_endpointtest"))
            {
                resp.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                var paths = doc.RootElement.GetProperty("files").EnumerateArray()
                    .Select(f => f.GetProperty("path").GetString()).ToList();
                Assert.Contains("Knowledge/_endpointtest/sub/c.txt", paths);
            }
        }
        finally
        {
            try { Directory.Delete(ProbeDir, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-KAPI-03 下载支持 Range；目录穿越与空路径被拒")]
    public async Task Download_RangeSupported_TraversalRejected()
    {
        RequireServer();
        Directory.CreateDirectory(ProbeDir);
        await File.WriteAllTextAsync(Path.Combine(ProbeDir, "range.txt"), "0123456789");
        try
        {
            using (var req = new HttpRequestMessage(HttpMethod.Get,
                "/api/knowledge/files/Knowledge/_endpointtest/range.txt"))
            {
                req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(5, null);
                using var resp = await Http.SendAsync(req);
                Assert.Equal(HttpStatusCode.PartialContent, resp.StatusCode);
                Assert.Equal("56789", await resp.Content.ReadAsStringAsync());
            }

            using (var resp = await Http.GetAsync("/api/knowledge/files/..%2Fweb.config"))
            {
                Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
            }

            using (var resp = await Http.PostAsJsonAsync("/api/knowledge/upload/init",
                new { relativePath = "", totalSize = 1L }))
            {
                Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
            }
        }
        finally
        {
            try { Directory.Delete(ProbeDir, true); } catch { }
        }
    }

    /// <summary>镜像客户端 ComputeUploadId：SHA256("knowledge|rel|size") 前 32 位小写。</summary>
    private static async Task<string> UploadIdOf(string rel, long size)
    {
        var input = $"knowledge|{rel}|{size}";
        var bytes = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(input));
        var id = Convert.ToHexString(bytes)[..32].ToLowerInvariant();
        await Task.CompletedTask;
        return id;
    }
}
```

- [ ] **Step 4: 构建 + 起服务 + 跑测试**

```bash
# FileServer 必须先停（构建锁）
dotnet build QQCPA.sln --nologo -v q
dotnet run --project QQCPA.FileServer --no-build   # 后台起，等 /healthz ok
dotnet test QQCPA.UITests --no-build --filter "FullyQualifiedName~KnowledgeEndpointTests" --nologo -v q
```
Expected: 3 PASS。注意 TC-KAPI-01 与 TC-KAPI-02/03 探针同目录但独立自清，xunit 同 Collection 串行执行不冲突。

- [ ] **Step 5: Commit**

```bash
git add QQCPA.FileServer/ChatUploadService.cs QQCPA.FileServer/Program.cs QQCPA.UITests/KnowledgeEndpointTests.cs
git commit -m "feat(fileserver): /api/knowledge/* 路由组——无 projectId 的分块上传/下载/清单端点（根复用 FTP 树）"
```

---

### Task 2: 客户端 KnowledgeFileService

**Files:**
- Create: `QQCPA/Services/KnowledgeFileService.cs`
- Test: `QQCPA.UITests/KnowledgeFileServiceTests.cs`（新建）

**Interfaces:**
- Produces:
  - `KnowledgeFileService(string? serverUrl = null, HttpMessageHandler? handler = null)`（handler 注入可直测）
  - `Task<(string Rel, long Size)> UploadFileAsync(string relativePath, string localPath, IProgress<double>? progress = null, CancellationToken ct = default)`
  - `Task<ChatUploadExistsResult> GetExistingAsync(IReadOnlyList<string> relPaths, CancellationToken ct = default)`（复用 `ChatUploadExistsResult`）
  - `Task<ChatFolderFilesResult> ListFolderFilesAsync(string prefix, CancellationToken ct = default)`（复用 `ChatFolderFilesResult`/`ChatFolderFileItem`）
  - `Task<long> DownloadToFileAsync(string relativePath, string savePath, IProgress<long>? progress = null, CancellationToken ct = default)`

- [ ] **Step 1: 写失败测试**

新建 `QQCPA.UITests/KnowledgeFileServiceTests.cs`：

```csharp
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace QQCPA.UITests;

/// <summary>KnowledgeFileService 单测（假 handler，无网络无服务端）。spec 2026-10-04 §6。</summary>
public class KnowledgeFileServiceTests
{
    private sealed class FakeHandler : HttpMessageHandler
    {
        public List<(string Method, string Url, string? Body)> Requests { get; } = new();
        public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } =
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, System.Threading.CancellationToken ct)
        {
            var body = request.Content == null ? null
                : request.Content.ReadAsStringAsync(ct).GetAwaiter().GetResult();
            Requests.Add((request.Method.Method, request.RequestUri!.PathAndQuery, body));
            return Task.FromResult(Respond(request));
        }
    }

    private static string TempFile(string content)
    {
        var p = Path.Combine(Path.GetTempPath(), "kfs-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(p, content);
        return p;
    }

    [Fact(DisplayName = "TC-KFS-01 uploadId 格式 = SHA256(\"knowledge|rel|size\") 前 32 位小写")]
    public void ComputeUploadId_MatchesServerFormat()
    {
        var input = "knowledge|Knowledge/Share/a.txt|10";
        var expect = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            Encoding.UTF8.GetBytes(input)))[..32].ToLowerInvariant();
        var svc = new KnowledgeFileService("http://x", new FakeHandler());
        // 通过反射调私有不便，直接断言公共计算路径：上传时 init 返回体由 FakeHandler 决定，
        // uploadId 在 init 请求体里不可见 → 这里验证构造与上传链路即可，格式断言改用公开静态方法。
        // KnowledgeFileService 暴露公共静态 ComputeUploadId：
        Assert.Equal(expect, KnowledgeFileService.ComputeUploadId("Knowledge/Share/a.txt", 10));
    }

    [Fact(DisplayName = "TC-KFS-02 上传命中 init→chunk→complete 三端点且 URL 均在 /api/knowledge 下")]
    public async Task UploadFileAsync_HitsInitChunkComplete()
    {
        var handler = new FakeHandler();
        handler.Respond = req =>
        {
            var json = req.RequestUri!.PathAndQuery switch
            {
                var u when u.Contains("/upload/init") => """{"uploadId":"x","tempSize":0,"totalSize":5,"complete":false}""",
                var u when u.Contains("/upload/chunk") => """{"received":5}""",
                var u when u.Contains("/upload/complete") => """{"path":"Knowledge/Share/a.txt","size":5}""",
                _ => "{}"
            };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) };
        };
        var svc = new KnowledgeFileService("http://x", handler);
        var local = TempFile("hello");
        try
        {
            var (rel, size) = await svc.UploadFileAsync("Knowledge/Share/a.txt", local);
            Assert.Equal("Knowledge/Share/a.txt", rel);
            Assert.Equal(5, size);
            Assert.Contains(handler.Requests, r => r.Method == "POST" && r.Url.StartsWith("/api/knowledge/upload/init"));
            Assert.Contains(handler.Requests, r => r.Method == "POST" && r.Url.StartsWith("/api/knowledge/upload/chunk?uploadId="));
            Assert.Contains(handler.Requests, r => r.Method == "POST" && r.Url.StartsWith("/api/knowledge/upload/complete"));
        }
        finally { File.Delete(local); }
    }

    [Fact(DisplayName = "TC-KFS-03 分片 409 → IOException（与 ChatFileService 同语义）")]
    public async Task UploadFileAsync_ConflictThrows()
    {
        var handler = new FakeHandler();
        handler.Respond = req => req.RequestUri!.PathAndQuery.Contains("/upload/chunk")
            ? new HttpResponseMessage(HttpStatusCode.Conflict)
            : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"uploadId":"x","tempSize":0,"totalSize":5,"complete":false}""")
            };
        var svc = new KnowledgeFileService("http://x", handler);
        var local = TempFile("hello");
        try
        {
            await Assert.ThrowsAsync<IOException>(() => svc.UploadFileAsync("Knowledge/Share/a.txt", local));
        }
        finally { File.Delete(local); }
    }

    [Fact(DisplayName = "TC-KFS-04 下载 URL 形如 /api/knowledge/files/{escaped}，206 追加、200 截断")]
    public async Task DownloadToFileAsync_BuildsUrl_Handles206()
    {
        var handler = new FakeHandler();
        handler.Respond = req => new HttpResponseMessage(HttpStatusCode.PartialContent)
        {
            Content = new StringContent("56789")
        };
        var svc = new KnowledgeFileService("http://x", handler);
        var save = Path.Combine(Path.GetTempPath(), "kfs-dl-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            var n = await svc.DownloadToFileAsync("Knowledge/Share/文件夹/a b.txt", save);
            Assert.Equal(5, n);
            Assert.Equal("56789", File.ReadAllText(save));
            var url = handler.Requests.Single().Url;
            Assert.StartsWith("/api/knowledge/files/", url);
            Assert.Contains("%E6%96%87%E4%BB%B6%E5%A4%B9/", url);   // 中文段已 URL 编码
        }
        finally { File.Delete(save); }
    }
}
```

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~KnowledgeFileServiceTests" --nologo -v q`
Expected: 编译失败（KnowledgeFileService 不存在）。

- [ ] **Step 3: 实现 KnowledgeFileService**

新建 `QQCPA/Services/KnowledgeFileService.cs`（分块循环从 ChatFileService 镜像，路径无 projectId；刻意不复用 ChatFileService 类——其 URL 形状全部带 projectId，泛化会动到已验证的聊天/项目链路）：

```csharp
using System;
using System.Collections.Generic;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace QQCPA.Services;

/// <summary>知识库文件 HTTP 客户端（/api/knowledge/*，spec 2026-10-04 §5）：
/// 相对路径相对知识库根（如 "Knowledge/Share/xx.doc"），无 projectId 维度。
/// 只负责字节传输；File_Management 记录由 KnowledgeFileRecords / 页面负责。</summary>
public class KnowledgeFileService
{
    public const int ChunkSize = 4194304; // 4MB，对齐 File_ChunkSize
    private const int MaxRelativePathLength = 32767;
    private const string Api = "/api/knowledge";

    private readonly HttpClient _http;

    public KnowledgeFileService(string? serverUrl = null, HttpMessageHandler? handler = null)
    {
        var url = serverUrl ?? ConfigurationManager.AppSettings["ChatServerUrl"] ?? "http://localhost:5000";
        _http = handler is null
            ? new HttpClient { BaseAddress = new Uri(url), Timeout = TimeSpan.FromMinutes(30) }
            : new HttpClient(handler) { BaseAddress = new Uri(url), Timeout = TimeSpan.FromMinutes(30) };
    }

    public static string ComputeUploadId(string relativePath, long totalSize)
    {
        var input = $"knowledge|{relativePath}|{totalSize}";
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes)[..32].ToLowerInvariant();
    }

    /// <summary>规范化相对路径（镜像服务端 SanitizeRelativePath：拒 ..、盘符、NUL、超长）。</summary>
    private static string SanitizeRelativePath(string relativePath)
    {
        var raw = relativePath ?? "";
        if (raw.Contains('\0'))
            throw new ArgumentException("相对路径不能包含 NUL", nameof(relativePath));
        var parts = raw.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(p => p == ".."))
            throw new ArgumentException("相对路径不能包含 ..", nameof(relativePath));
        var clean = parts.Where(p => p != ".").ToArray();
        if (clean.Length > 0 && clean[0].Length >= 2 && char.IsAsciiLetter(clean[0][0]) && clean[0][1] == ':')
            throw new ArgumentException("相对路径不能以盘符开头", nameof(relativePath));
        var joined = string.Join('/', clean);
        if (joined.Length > MaxRelativePathLength)
            throw new ArgumentException("相对路径过长", nameof(relativePath));
        return joined;
    }

    /// <summary>上传单个文件（断点续传）。返回 (规范化相对路径, 字节数)。</summary>
    public async Task<(string Rel, long Size)> UploadFileAsync(string relativePath, string localPath,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        relativePath = SanitizeRelativePath(relativePath);
        if (relativePath.Length == 0) throw new ArgumentException("相对路径不能为空", nameof(relativePath));
        var totalSize = new FileInfo(localPath).Length;
        var uploadId = ComputeUploadId(relativePath, totalSize);

        var tempSize = await GetStatusAsync(uploadId, ct);
        if (tempSize > totalSize || tempSize == 0)
        {
            await InitAsync(relativePath, totalSize, ct);
            tempSize = 0;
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

        var rel = await CompleteAsync(uploadId, relativePath, totalSize, ct);
        return (rel, totalSize);
    }

    public async Task<ChatUploadExistsResult> GetExistingAsync(IReadOnlyList<string> relPaths,
        CancellationToken ct = default)
    {
        if (relPaths.Count == 0)
            return new ChatUploadExistsResult(new HashSet<string>(StringComparer.OrdinalIgnoreCase), Array.Empty<string>());
        var payload = JsonSerializer.Serialize(new { paths = relPaths });
        using var resp = await _http.PostAsync($"{Api}/upload/exists",
            new StringContent(payload, System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in doc.RootElement.GetProperty("existing").EnumerateArray())
            existing.Add(e.GetString()!);
        var invalid = doc.RootElement.GetProperty("invalid").EnumerateArray().Select(e => e.GetString()!).ToList();
        return new ChatUploadExistsResult(existing, invalid);
    }

    public async Task<ChatFolderFilesResult> ListFolderFilesAsync(string prefix, CancellationToken ct = default)
    {
        var escaped = string.Join("/", (prefix ?? "").Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.EscapeDataString));
        using var resp = await _http.GetAsync($"{Api}/upload/folder?prefix={escaped}", ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var list = new List<ChatFolderFileItem>();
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
        return new ChatFolderFilesResult(list, doc.RootElement.GetProperty("truncated").GetBoolean());
    }

    /// <summary>下载到 savePath，Range 续传（206 追加 / 200 截断 / 416 视作完成，语义同 ChatFileService）。</summary>
    public async Task<long> DownloadToFileAsync(string relativePath, string savePath,
        IProgress<long>? progress = null, CancellationToken ct = default)
    {
        var escaped = string.Join("/", (relativePath ?? "").Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.EscapeDataString));
        var url = $"{Api}/files/{escaped}";
        var dir = Path.GetDirectoryName(savePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var existing = File.Exists(savePath) ? new FileInfo(savePath).Length : 0;

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (existing > 0) req.Headers.Range = new RangeHeaderValue(existing, null);
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);

        if (resp.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
            return existing;
        resp.EnsureSuccessStatusCode();
        var append = existing > 0 && resp.StatusCode == HttpStatusCode.PartialContent;
        var written = append ? existing : 0;

        await using var src = await resp.Content.ReadAsStreamAsync(ct);
        await using var dst = new FileStream(savePath, append ? FileMode.Append : FileMode.Create, FileAccess.Write);
        var buffer = new byte[81920];
        int n;
        while ((n = await src.ReadAsync(buffer, ct)) > 0)
        {
            await dst.WriteAsync(buffer.AsMemory(0, n), ct);
            written += n;
            progress?.Report(written);
        }
        return written;
    }

    private async Task<long> GetStatusAsync(string uploadId, CancellationToken ct)
    {
        using var resp = await _http.GetAsync($"{Api}/upload/status?uploadId={uploadId}", ct);
        if (resp.StatusCode == HttpStatusCode.NotFound) return 0;   // 尚未 init
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("tempSize").GetInt64();
    }

    private async Task InitAsync(string relativePath, long totalSize, CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(new { relativePath, totalSize });
        using var resp = await _http.PostAsync($"{Api}/upload/init",
            new StringContent(payload, System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
    }

    private async Task PostChunkAsync(string uploadId, long offset, byte[] buffer, int count, CancellationToken ct)
    {
        var content = new ByteArrayContent(buffer, 0, count);
        using var resp = await _http.PostAsync($"{Api}/upload/chunk?uploadId={uploadId}&offset={offset}", content, ct);
        if (resp.StatusCode == HttpStatusCode.Conflict)
            throw new IOException("分片偏移冲突，请重试（自动续传）");
        resp.EnsureSuccessStatusCode();
    }

    private async Task<string> CompleteAsync(string uploadId, string relativePath, long totalSize, CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(new { uploadId, relativePath, totalSize });
        using var resp = await _http.PostAsync($"{Api}/upload/complete",
            new StringContent(payload, System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("path").GetString()!;
    }
}
```

注意：`GetStatusAsync` 对 404 返回 0（假 handler 场景 status 端点可能直接回 `{}`——上面 TC-KFS-02 的 Respond 对 status URL 回 `{}` 会炸 `GetProperty("tempSize")`；实现里 status 不带在 TC-KFS-02 的 happy path 中：`UploadFileAsync` 先调 status！假 handler 默认 Respond 回 `{}`，`tempSize` 解析会抛 KeyNotFoundException。**修正 TC-KFS-02 的 Respond**，加一条：

```csharp
var u when u.Contains("/upload/status") => """{"uploadId":"x","tempSize":0}""",
```

（放在 init 分支之前。）

- [ ] **Step 4: 跑测试确认通过**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~KnowledgeFileServiceTests" --nologo -v q`
Expected: 4 PASS。

- [ ] **Step 5: Commit**

```bash
git add QQCPA/Services/KnowledgeFileService.cs QQCPA.UITests/KnowledgeFileServiceTests.cs
git commit -m "feat(knowledge): KnowledgeFileService 客户端——/api/knowledge 分块上传/续传下载"
```

---

### Task 3: MigrationTool 骨架 + 项目路径解析规则

**Files:**
- Create: `QQCPA.MigrationTool/QQCPA.MigrationTool.csproj`
- Create: `QQCPA.MigrationTool/ProjectPathResolver.cs`
- Create: `QQCPA.MigrationTool/ProjectLookup.cs`
- Create: `QQCPA.MigrationTool/Program.cs`（本任务先放占位 Main，Task 5 补全命令）
- Modify: `QQCPA.sln`（`dotnet sln add`）
- Modify: `QQCPA.UITests/QQCPA.UITests.csproj`（加 ProjectReference）
- Test: `QQCPA.UITests/MigrationProjectPathResolverTests.cs`（新建）

**Interfaces:**
- Produces:
  - `record ProjectTarget(int ProjectId, string CategoryFolder)`，`string RelativePath => $"{ProjectId}/历史文件/{CategoryFolder}"`
  - `static ProjectTarget? ProjectPathResolver.Resolve(string category, int id, Func<int,bool> projectExists, Func<int,int?> reportToProject, Func<int,int?> signReportToReport)`
  - `ProjectLookup(string connString)`：`bool ProjectExists(int)`、`int? ReportToProject(int)`、`int? SignReportToReport(int)`

- [ ] **Step 1: 建项目并挂进解决方案**

`QQCPA.MigrationTool/QQCPA.MigrationTool.csproj`：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net9.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.Data.SqlClient" Version="5.2.*" />
  </ItemGroup>
</Project>
```

```bash
dotnet sln QQCPA.sln add QQCPA.MigrationTool/QQCPA.MigrationTool.csproj
```

`QQCPA.UITests/QQCPA.UITests.csproj` 的 ItemGroup 里加：

```xml
<ProjectReference Include="..\QQCPA.MigrationTool\QQCPA.MigrationTool.csproj" />
```

`QQCPA.MigrationTool/Program.cs`（占位，Task 5 重写）：

```csharp
using QQCPA.MigrationTool;

Console.WriteLine("QQCPA.MigrationTool——命令实现见 Task 5。");
return 0;
```

- [ ] **Step 2: 写失败测试**

新建 `QQCPA.UITests/MigrationProjectPathResolverTests.cs`：

```csharp
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.MigrationTool;
using Xunit;

namespace QQCPA.UITests;

/// <summary>项目文件迁移路径解析规则（spec 2026-10-04 §3 映射表）。
/// 纯规则用注入委托直测；两跳 SQL 用真库实证样例 ID（2026-10-04 库中验证过）。 </summary>
[Collection("QQCPA Backend")]
public class MigrationProjectPathResolverTests
{
    private static readonly Func<int, bool> Exists = _ => true;
    private static readonly Func<int, int?> NotFound = _ => null;

    [Fact(DisplayName = "TC-MPR-01 Base/Communication/Summary：id 即项目ID，分类映射中文目录名")]
    public void DirectCategories_MapToChineseFolder()
    {
        Assert.Equal(new ProjectTarget(47834, "基本信息"),
            ProjectPathResolver.Resolve("Base", 47834, Exists, NotFound, NotFound));
        Assert.Equal(new ProjectTarget(5, "沟通记录"),
            ProjectPathResolver.Resolve("Communication", 5, Exists, NotFound, NotFound));
        Assert.Equal(new ProjectTarget(6, "总结"),
            ProjectPathResolver.Resolve("Summary", 6, Exists, NotFound, NotFound));
    }

    [Fact(DisplayName = "TC-MPR-02 Base 分类带 # 编号：报告/报告修改")]
    public void ReportCategories_AppendId()
    {
        var report = ProjectPathResolver.Resolve("Report", 53696,
            Exists, _ => 48954, NotFound);
        Assert.NotNull(report);
        Assert.Equal(48954, report!.ProjectId);
        Assert.Equal("报告信息 # 53696", report.CategoryFolder);
        Assert.Equal("48954/历史文件/报告信息 # 53696", report.RelativePath);

        var mod = ProjectPathResolver.Resolve("ReportModification", 2333,
            Exists, rid => rid == 14406 ? 48954 : null, sid => sid == 2333 ? 14406 : null);
        Assert.NotNull(mod);
        Assert.Equal(48954, mod!.ProjectId);
        Assert.Equal("报告修改 # 2333", mod.CategoryFolder);
    }

    [Fact(DisplayName = "TC-MPR-03 解析失败 → null（孤儿）")]
    public void Unresolvable_ReturnsNull()
    {
        Assert.Null(ProjectPathResolver.Resolve("Base", 1, _ => false, NotFound, NotFound));
        Assert.Null(ProjectPathResolver.Resolve("Report", 2, Exists, NotFound, NotFound));
        Assert.Null(ProjectPathResolver.Resolve("ReportModification", 3, Exists, NotFound, NotFound));
        Assert.Null(ProjectPathResolver.Resolve("ReportModification", 4, Exists, _ => 100, _ => null));   // 第一跳断
        Assert.Null(ProjectPathResolver.Resolve("Unknown", 5, Exists, NotFound, NotFound));               // 未知分类
    }

    [Fact(DisplayName = "TC-MPR-04 真库两跳：报告 53696→项目 48954、签发报告 2333→报告 14406")]
    public void RealDb_TwoHopLookups()
    {
        var conn = new SageLightDbContext().Database.GetConnectionString();
        var lookup = new ProjectLookup(conn);
        Assert.True(lookup.ProjectExists(47834));
        Assert.Equal(48954, lookup.ReportToProject(53696));
        Assert.Equal(14406, lookup.SignReportToReport(2333));

        var mod = ProjectPathResolver.Resolve("ReportModification", 2333,
            lookup.ProjectExists, lookup.ReportToProject, lookup.SignReportToReport);
        Assert.NotNull(mod);
        Assert.Equal(lookup.ReportToProject(14406)!.Value, mod!.ProjectId);
    }
}
```

- [ ] **Step 3: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~MigrationProjectPathResolverTests" --nologo -v q`
Expected: 编译失败（ProjectPathResolver/ProjectLookup 不存在）。

- [ ] **Step 4: 实现**

`QQCPA.MigrationTool/ProjectPathResolver.cs`：

```csharp
namespace QQCPA.MigrationTool;

/// <summary>迁移落点：项目 ID + 历史文件分类目录（spec 2026-10-04 §3）。</summary>
public sealed record ProjectTarget(int ProjectId, string CategoryFolder)
{
    /// <summary>目标相对路径（相对 ProjectFiles 根）。</summary>
    public string RelativePath => $"{ProjectId}/历史文件/{CategoryFolder}";
}

/// <summary>Upload\Project\Project\{分类}\{id} → ProjectTarget 的解析规则（纯函数，委托注入 DB 查询）。
/// 解析失败返回 null → 调用方落 _orphan。</summary>
public static class ProjectPathResolver
{
    public const string BaseCategory = "基本信息";
    public const string ReportCategoryPrefix = "报告信息 # ";
    public const string ReportModCategoryPrefix = "报告修改 # ";
    public const string CommunicationCategory = "沟通记录";
    public const string SummaryCategory = "总结";
    public const string HistoryRootName = "历史文件";

    public static ProjectTarget? Resolve(string category, int id,
        Func<int, bool> projectExists,
        Func<int, int?> reportToProject,
        Func<int, int?> signReportToReport)
    {
        switch (category)
        {
            case "Base":
                return projectExists(id) ? new ProjectTarget(id, BaseCategory) : null;
            case "Communication":
                return projectExists(id) ? new ProjectTarget(id, CommunicationCategory) : null;
            case "Summary":
                return projectExists(id) ? new ProjectTarget(id, SummaryCategory) : null;
            case "Report":
                var pid = reportToProject(id);
                return pid is > 0 ? new ProjectTarget(pid.Value, ReportCategoryPrefix + id) : null;
            case "ReportModification":
                var rid = signReportToReport(id);
                if (rid is not > 0) return null;
                var pid2 = reportToProject(rid.Value);
                return pid2 is > 0 ? new ProjectTarget(pid2.Value, ReportModCategoryPrefix + id) : null;
            default:
                return null;
        }
    }
}
```

`QQCPA.MigrationTool/ProjectLookup.cs`：

```csharp
using Microsoft.Data.SqlClient;

namespace QQCPA.MigrationTool;

/// <summary>只读业务 ID 解析（迁移零 DB 写入，spec 2026-10-04 §3）。</summary>
public sealed class ProjectLookup
{
    private readonly string _conn;

    public ProjectLookup(string connString) => _conn = connString;

    public bool ProjectExists(int projectId) =>
        ScalarLong("SELECT COUNT(1) FROM Proj_BaseInfo WHERE ProjectID = @id", projectId) > 0;

    public int? ReportToProject(int reportId) =>
        ScalarInt("SELECT ProjectID FROM Proj_ReportInfo WHERE ReportID = @id", reportId);

    public int? SignReportToReport(int signReportId) =>
        ScalarInt("SELECT ReportID FROM Proj_SignReport WHERE SignReportID = @id", signReportId);

    private long ScalarLong(string sql, int id)
    {
        using var conn = new SqlConnection(_conn);
        conn.Open();
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@id", id);
        return (long)cmd.ExecuteScalar()!;
    }

    private int? ScalarInt(string sql, int id)
    {
        using var conn = new SqlConnection(_conn);
        conn.Open();
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@id", id);
        return cmd.ExecuteScalar() as int?;
    }
}
```

- [ ] **Step 5: 跑测试确认通过**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~MigrationProjectPathResolverTests" --nologo -v q`
Expected: 4 PASS（TC-MPR-04 依赖真库样例数据 47834/53696/2333 存在——本机 sagelightdb 已实证）。

- [ ] **Step 6: Commit**

```bash
git add QQCPA.MigrationTool/ QQCPA.sln QQCPA.UITests/QQCPA.UITests.csproj QQCPA.UITests/MigrationProjectPathResolverTests.cs
git commit -m "feat(migration): MigrationTool 骨架 + 项目文件路径解析规则（Base 直查/报告一跳/签发两跳/孤儿 null）"
```

---

### Task 4: 幂等拷贝引擎 IdempotentCopier

**Files:**
- Create: `QQCPA.MigrationTool/Copier.cs`
- Test: `QQCPA.UITests/MigrationCopierTests.cs`（新建）

**Interfaces:**
- Produces:
  - `sealed class CopyOutcome { int Copied; int Skipped; int Failed; List<string> Failures; bool Ok => Failed == 0; }`
  - `static CopyOutcome IdempotentCopier.CopyTree(string sourceDir, string targetDir, TextWriter? log = null)`（log 每行 `COPY\t源\t目标` / `SKIP\t目标` / `FAIL\t源\t异常消息`）

- [ ] **Step 1: 写失败测试**

新建 `QQCPA.UITests/MigrationCopierTests.cs`（临时目录，不碰真实根）：

```csharp
using QQCPA.MigrationTool;
using System;
using System.IO;
using System.Linq;
using Xunit;

namespace QQCPA.UITests;

/// <summary>幂等拷贝引擎（spec 2026-10-04 §4：robocopy 语义——存在且等长跳过，单文件失败不中断）。</summary>
public class MigrationCopierTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "migtest-" + Guid.NewGuid().ToString("N"));

    private string Src => Path.Combine(_root, "src");
    private string Dst => Path.Combine(_root, "dst");

    public MigrationCopierTests()
    {
        Directory.CreateDirectory(Path.Combine(Src, "sub"));
        File.WriteAllText(Path.Combine(Src, "a.txt"), "aaa");
        File.WriteAllText(Path.Combine(Src, "sub", "b.txt"), "bbbb");
    }

    [Fact(DisplayName = "TC-MC-01 首跑全拷贝（含子目录），重跑全跳过")]
    public void FirstRunCopies_SecondRunSkips()
    {
        var r1 = IdempotentCopier.CopyTree(Src, Dst);
        Assert.Equal(2, r1.Copied);
        Assert.Equal(0, r1.Skipped);
        Assert.True(r1.Ok);
        Assert.Equal("bbbb", File.ReadAllText(Path.Combine(Dst, "sub", "b.txt")));

        var r2 = IdempotentCopier.CopyTree(Src, Dst);
        Assert.Equal(0, r2.Copied);
        Assert.Equal(2, r2.Skipped);
        Assert.True(r2.Ok);
    }

    [Fact(DisplayName = "TC-MC-02 目标存在但长度不符 → 重拷（覆盖）")]
    public void SizeMismatch_Recopies()
    {
        Directory.CreateDirectory(Dst);
        File.WriteAllText(Path.Combine(Dst, "a.txt"), "short");   // 与源长度不同
        var r = IdempotentCopier.CopyTree(Src, Dst);
        Assert.Equal(1, r.Copied);   // a.txt 重拷，b.txt 新拷 → 但 b 也是新拷！
        Assert.Equal(2, r.Copied);   // 修正断言：a.txt 长度不符重拷 + b.txt 新拷 = 2
        Assert.Equal("aaa", File.ReadAllText(Path.Combine(Dst, "a.txt")));
    }

    [Fact(DisplayName = "TC-MC-03 源目录不存在 → 失败计数、不抛")]
    public void MissingSource_FailsGracefully()
    {
        var r = IdempotentCopier.CopyTree(Path.Combine(_root, "nope"), Dst);
        Assert.Equal(1, r.Failed);
        Assert.False(r.Ok);
        Assert.Contains(r.Failures, f => f.Contains("nope"));
    }

    [Fact(DisplayName = "TC-MC-04 单文件失败不中断：目标位置被同名文件占住时后续文件继续")]
    public void PerFileFailure_Continues()
    {
        // 预置 dst/sub 为一个【文件】，使 dst/sub/b.txt 的目录创建失败
        Directory.CreateDirectory(Dst);
        File.WriteAllText(Path.Combine(Dst, "sub"), "occupied");
        var r = IdempotentCopier.CopyTree(Src, Dst);
        Assert.Equal(1, r.Failed);
        Assert.Equal(1, r.Copied);   // a.txt 仍成功
        Assert.False(r.Ok);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }
}
```

（TC-MC-02 里写了两个 `Assert.Equal(2, r.Copied)` 的过渡注释——**实现时只保留最终断言 `Assert.Equal(2, r.Copied)`**，删掉 `Assert.Equal(1, r.Copied)` 行。）

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~MigrationCopierTests" --nologo -v q`
Expected: 编译失败。

- [ ] **Step 3: 实现 Copier.cs**

```csharp
namespace QQCPA.MigrationTool;

/// <summary>拷贝汇总。</summary>
public sealed class CopyOutcome
{
    public int Copied { get; set; }
    public int Skipped { get; set; }
    public int Failed { get; set; }
    public List<string> Failures { get; } = new();
    public bool Ok => Failed == 0;

    public void Merge(CopyOutcome other)
    {
        Copied += other.Copied;
        Skipped += other.Skipped;
        Failed += other.Failed;
        Failures.AddRange(other.Failures);
    }
}

/// <summary>幂等递归拷贝（robocopy 语义）：目标已存在且等长跳过；单文件失败记录后继续。
/// spec 2026-10-04 §4——默认拷贝不删源，重跑只补缺。</summary>
public static class IdempotentCopier
{
    public static CopyOutcome CopyTree(string sourceDir, string targetDir, TextWriter? log = null)
    {
        var outcome = new CopyOutcome();
        if (!Directory.Exists(sourceDir))
        {
            outcome.Failed++;
            outcome.Failures.Add($"源目录不存在: {sourceDir}");
            log?.WriteLine($"FAIL\t{sourceDir}\t源目录不存在");
            return outcome;
        }

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = false,
            AttributesToSkip = FileAttributes.None,   // 隐藏/系统文件也迁（与 FileServer 清单口径一致）
            MatchType = MatchType.Simple
        };
        foreach (var src in Directory.EnumerateFiles(sourceDir, "*", options))
        {
            var rel = Path.GetRelativePath(sourceDir, src);
            var dst = Path.Combine(targetDir, rel);
            try
            {
                if (File.Exists(dst) && new FileInfo(dst).Length == new FileInfo(src).Length)
                {
                    outcome.Skipped++;
                    log?.WriteLine($"SKIP\t{dst}");
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Copy(src, dst, overwrite: true);
                outcome.Copied++;
                log?.WriteLine($"COPY\t{src}\t{dst}");
            }
            catch (Exception ex)
            {
                outcome.Failed++;
                outcome.Failures.Add($"{src}: {ex.Message}");
                log?.WriteLine($"FAIL\t{src}\t{ex.Message}");
            }
        }
        return outcome;
    }
}
```

- [ ] **Step 4: 跑测试确认通过**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~MigrationCopierTests" --nologo -v q`
Expected: 4 PASS。

- [ ] **Step 5: Commit**

```bash
git add QQCPA.MigrationTool/Copier.cs QQCPA.UITests/MigrationCopierTests.cs
git commit -m "feat(migration): 幂等拷贝引擎——等长跳过/单文件容错/CSV 日志行"
```

---

### Task 5: CLI 四命令 + 知识库一致性报告 + verify

**Files:**
- Create: `QQCPA.MigrationTool/Migrations/ProjectMigrator.cs`
- Create: `QQCPA.MigrationTool/Migrations/KnowledgeMigrator.cs`
- Create: `QQCPA.MigrationTool/Migrations/KnowledgeConsistency.cs`
- Create: `QQCPA.MigrationTool/Migrations/LegacyMigrator.cs`
- Create: `QQCPA.MigrationTool/Migrations/Verifier.cs`
- Modify: `QQCPA.MigrationTool/Program.cs`（重写为完整 CLI）
- Test: `QQCPA.UITests/KnowledgeConsistencyTests.cs`（新建）

**Interfaces:**
- Consumes: Task 3 的 `ProjectPathResolver`/`ProjectLookup`，Task 4 的 `IdempotentCopier`/`CopyOutcome`
- Produces:
  - `static CopyOutcome ProjectMigrator.Run(string uploadRoot, string projectRoot, ProjectLookup lookup, TextWriter log)`
  - `static CopyOutcome KnowledgeMigrator.Run(string uploadRoot, string knowledgeRoot, TextWriter log)`
  - `static CopyOutcome LegacyMigrator.Run(string uploadRoot, string legacyRoot, TextWriter log)`
  - `record KnowledgeConsistencyReport(int RecordsMissingFile, int FilesMissingRecord, IReadOnlyList<string> MissingFiles, IReadOnlyList<string> UnrecordedFiles)`
  - `static KnowledgeConsistencyReport KnowledgeConsistency.Check(IEnumerable<(string Name, string Path)> records, string knowledgeRoot)`
  - `static List<(string Name, string Path)> KnowledgeConsistency.FetchRecords(string connString)`
  - `static int Verifier.Run(string uploadRoot, string projectRoot, string knowledgeRoot, string legacyRoot, ProjectLookup lookup, TextWriter log)`（不一致返回 1）
  - CLI：`QQCPA.MigrationTool <command> [--source ..] [--conn ..] [--project-root ..] [--knowledge-root ..] [--legacy-root ..] [--report ..]`，command ∈ migrate-project / migrate-knowledge / migrate-legacy / verify

- [ ] **Step 1: 写失败测试（一致性报告，纯函数 + 临时目录）**

新建 `QQCPA.UITests/KnowledgeConsistencyTests.cs`：

```csharp
using QQCPA.MigrationTool;
using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace QQCPA.UITests;

/// <summary>知识库记录↔文件一致性（spec 2026-10-04 §4：双向报告，不自动补）。</summary>
public class KnowledgeConsistencyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kcons-" + Guid.NewGuid().ToString("N"));

    public KnowledgeConsistencyTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Knowledge", "File", "ServiceSystem", "2", "68"));
        Directory.CreateDirectory(Path.Combine(_root, "Knowledge", "Share", "内部文件"));
        File.WriteAllText(Path.Combine(_root, "Knowledge", "File", "ServiceSystem", "2", "68", "a.doc"), "a");
        File.WriteAllText(Path.Combine(_root, "Knowledge", "Share", "内部文件", "证照.jpg"), "x");
    }

    [Fact(DisplayName = "TC-KC-01 记录缺文件与文件缺记录双向各报各的")]
    public void Check_ReportsBothDirections()
    {
        var records = new List<(string Name, string Path)>
        {
            ("a.doc", "/Knowledge/File/ServiceSystem/2/68"),                 // 文件在 → OK
            ("missing.txt", "/Knowledge/File/ServiceSystem/2/68"),           // 记录有文件缺
            ("证照.jpg", "/Knowledge/Share/内部文件"),                        // 文件在 → OK（大小写不敏感）
        };
        var r = KnowledgeConsistency.Check(records, _root);
        Assert.Equal(1, r.RecordsMissingFile);
        Assert.Contains("missing.txt", r.MissingFiles);
        // 两个物理文件都有记录 → 无「文件缺记录」？证照.jpg 有记录 → FilesMissingRecord == 0
        Assert.Equal(0, r.FilesMissingRecord);
    }

    [Fact(DisplayName = "TC-KC-02 物理文件无记录 → FilesMissingReported")]
    public void Check_ReportsUnrecordedFiles()
    {
        var records = new List<(string Name, string Path)>();   // 零记录
        var r = KnowledgeConsistency.Check(records, _root);
        Assert.Equal(0, r.RecordsMissingFile);
        Assert.Equal(2, r.FilesMissingRecord);
        Assert.Contains(r.UnrecordedFiles, u => u.EndsWith("a.doc"));
    }

    [Fact(DisplayName = "TC-KC-03 路径归一化：反斜杠/大小写记录也能匹配")]
    public void Check_NormalizesSeparatorsAndCase()
    {
        var records = new List<(string Name, string Path)>
        {
            ("A.DOC", "\\knowledge\\file\\servicesystem\\2\\68"),   // 大小写 + 反斜杠
        };
        var r = KnowledgeConsistency.Check(records, _root);
        Assert.Equal(0, r.RecordsMissingFile);
        Assert.Equal(1, r.FilesMissingRecord);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }
}
```

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~KnowledgeConsistencyTests" --nologo -v q`
Expected: 编译失败。

- [ ] **Step 3: 实现 Migrations**

`QQCPA.MigrationTool/Migrations/KnowledgeConsistency.cs`：

```csharp
using Microsoft.Data.SqlClient;

namespace QQCPA.MigrationTool;

public sealed record KnowledgeConsistencyReport(
    int RecordsMissingFile, int FilesMissingRecord,
    IReadOnlyList<string> MissingFiles, IReadOnlyList<string> UnrecordedFiles);

/// <summary>知识库 File_Management 记录 ↔ 物理文件 的双向一致性（spec 2026-10-04 §4）。
/// 归一化：分隔符统一 /、目录与文件名忽略大小写；目录尾 / 去除。</summary>
public static class KnowledgeConsistency
{
    public static List<(string Name, string Path)> FetchRecords(string connString)
    {
        var result = new List<(string, string)>();
        using var conn = new SqlConnection(connString);
        conn.Open();
        using var cmd = new SqlCommand(
            "SELECT Name, Path FROM File_Management WHERE Path IS NOT NULL AND Path <> ''", conn);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var path = (reader.GetString(1) ?? "");
            if (!path.StartsWith("/Knowledge", StringComparison.OrdinalIgnoreCase) &&
                !path.StartsWith("\\Knowledge", StringComparison.OrdinalIgnoreCase))
                continue;
            result.Add((reader.GetString(0) ?? "", path));
        }
        return result;
    }

    public static KnowledgeConsistencyReport Check(IEnumerable<(string Name, string Path)> records, string knowledgeRoot)
    {
        var recorded = new HashSet<(string Dir, string Name)>();
        foreach (var (name, path) in records)
        {
            var dir = path.Replace('\\', '/').TrimEnd('/').TrimStart('/').ToLowerInvariant();
            recorded.Add((dir, (name ?? "").ToLowerInvariant()));
        }

        var missingFiles = new List<string>();
        foreach (var (name, path) in records)
        {
            var dir = path.Replace('\\', '/').TrimEnd('/').TrimStart('/');
            var full = Path.Combine(knowledgeRoot, dir.Replace('/', Path.DirectorySeparatorChar), name);
            if (!File.Exists(full))
                missingFiles.Add($"{path}/{name}");
        }

        var unrecorded = new List<string>();
        var knowledgeDir = Path.Combine(knowledgeRoot, "Knowledge");
        if (Directory.Exists(knowledgeDir))
        {
            foreach (var f in Directory.EnumerateFiles(knowledgeDir, "*", new EnumerationOptions
            {
                RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.None
            }))
            {
                var rel = Path.GetRelativePath(knowledgeRoot, f).Replace('\\', '/').TrimStart('/');
                var lastSlash = rel.LastIndexOf('/');
                var dir = lastSlash < 0 ? "" : rel[..lastSlash];
                var name = lastSlash < 0 ? rel : rel[(lastSlash + 1)..];
                if (!recorded.Contains((dir.ToLowerInvariant(), name.ToLowerInvariant())))
                    unrecorded.Add(rel);
            }
        }

        return new KnowledgeConsistencyReport(missingFiles.Count, unrecorded.Count, missingFiles, unrecorded);
    }
}
```

`QQCPA.MigrationTool/Migrations/ProjectMigrator.cs`：

```csharp
namespace QQCPA.MigrationTool;

/// <summary>Upload\Project\Project\{分类}\{id}\ → ProjectFiles\{项目ID}\历史文件\{中文分类}\
/// （解析失败 → ProjectFiles\_orphan\{分类}\{id}\，spec 2026-10-04 §3）。</summary>
public static class ProjectMigrator
{
    public static CopyOutcome Run(string uploadRoot, string projectRoot, ProjectLookup lookup, TextWriter log)
    {
        var outcome = new CopyOutcome();
        var branch = Path.Combine(uploadRoot, "Project", "Project");
        if (!Directory.Exists(branch))
        {
            outcome.Failed++;
            outcome.Failures.Add($"项目分支不存在: {branch}");
            return outcome;
        }

        foreach (var categoryDir in Directory.GetDirectories(branch))
        {
            var category = Path.GetFileName(categoryDir);
            foreach (var idDir in Directory.GetDirectories(categoryDir))
            {
                var dirName = Path.GetFileName(idDir);
                if (!int.TryParse(dirName, out var id))
                {
                    log?.WriteLine($"ORPHAN\t{idDir}\t目录名非数字");
                    outcome.Merge(IdempotentCopier.CopyTree(idDir,
                        Path.Combine(projectRoot, "_orphan", category, dirName), log));
                    continue;
                }

                var target = ProjectPathResolver.Resolve(category, id,
                    lookup.ProjectExists, lookup.ReportToProject, lookup.SignReportToReport);
                string dest;
                if (target is null)
                {
                    dest = Path.Combine(projectRoot, "_orphan", category, dirName);
                    log?.WriteLine($"ORPHAN\t{idDir}\tID 解析失败");
                }
                else
                {
                    dest = Path.Combine(projectRoot, target.RelativePath);
                    log?.WriteLine($"RESOLVE\t{category}\\{id}\t项目 {target.ProjectId} → {target.RelativePath}");
                }
                outcome.Merge(IdempotentCopier.CopyTree(idDir, dest, log));
            }
        }
        return outcome;
    }
}
```

`QQCPA.MigrationTool/Migrations/KnowledgeMigrator.cs`：

```csharp
namespace QQCPA.MigrationTool;

/// <summary>Upload\Knowledge\ → {知识库根}\Knowledge\ 原样拷贝（记录已在库，零 DB 改动）。</summary>
public static class KnowledgeMigrator
{
    public static CopyOutcome Run(string uploadRoot, string knowledgeRoot, TextWriter log) =>
        IdempotentCopier.CopyTree(
            Path.Combine(uploadRoot, "Knowledge"),
            Path.Combine(knowledgeRoot, "Knowledge"), log);
}
```

`QQCPA.MigrationTool/Migrations/LegacyMigrator.cs`：

```csharp
namespace QQCPA.MigrationTool;

/// <summary>Project/Knowledge 之外的顶层分支 → Legacy 根原样暂存（spec 2026-10-04 §2：功能分步）。</summary>
public static class LegacyMigrator
{
    public static CopyOutcome Run(string uploadRoot, string legacyRoot, TextWriter log)
    {
        var outcome = new CopyOutcome();
        if (!Directory.Exists(uploadRoot))
        {
            outcome.Failed++;
            outcome.Failures.Add($"Upload 根不存在: {uploadRoot}");
            return outcome;
        }
        foreach (var dir in Directory.GetDirectories(uploadRoot))
        {
            var name = Path.GetFileName(dir);
            if (name.Equals("Project", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Knowledge", StringComparison.OrdinalIgnoreCase))
                continue;
            outcome.Merge(IdempotentCopier.CopyTree(dir, Path.Combine(legacyRoot, name), log));
        }
        return outcome;
    }
}
```

`QQCPA.MigrationTool/Migrations/Verifier.cs`：

```csharp
namespace QQCPA.MigrationTool;

/// <summary>迁移后校验：按 migrator 同款映射逐 idDir 比对源/目标（文件数 + 总字节），
/// 目标多出的文件（迁移后用户新上传）不算失败。返回失败分支数。</summary>
public static class Verifier
{
    public static int Run(string uploadRoot, string projectRoot, string knowledgeRoot,
        ProjectLookup lookup, TextWriter log)
    {
        var bad = 0;

        // 项目分支
        var branch = Path.Combine(uploadRoot, "Project", "Project");
        if (Directory.Exists(branch))
        {
            foreach (var idDir in Directory.GetDirectories(
                         Directory.GetDirectories(branch).SelectMany(Directory.GetDirectories)))
            {
                var category = Path.GetFileName(Directory.GetParent(idDir)!.FullName);
                if (!int.TryParse(Path.GetFileName(idDir), out var id)) { bad += Compare(idDir, Path.Combine(projectRoot, "_orphan", category, Path.GetFileName(idDir)), log) ? 0 : 1; continue; }
                var target = ProjectPathResolver.Resolve(category, id,
                    lookup.ProjectExists, lookup.ReportToProject, lookup.SignReportToReport);
                var dest = target is null
                    ? Path.Combine(projectRoot, "_orphan", category, id.ToString())
                    : Path.Combine(projectRoot, target.RelativePath);
                if (!Compare(idDir, dest, log)) bad++;
            }
        }

        // 知识库分支
        var kSrc = Path.Combine(uploadRoot, "Knowledge");
        if (Directory.Exists(kSrc) && !Compare(kSrc, Path.Combine(knowledgeRoot, "Knowledge"), log))
            bad++;

        return bad;
    }

    /// <summary>源每个文件都必须在目标存在且等长；目标允许有源没有的文件。</summary>
    private static bool Compare(string src, string dst, TextWriter log)
    {
        foreach (var f in Directory.EnumerateFiles(src, "*", new EnumerationOptions
        {
            RecurseSubdirectories = true, IgnoreInaccessible = false, AttributesToSkip = FileAttributes.None
        }))
        {
            var target = Path.Combine(dst, Path.GetRelativePath(src, f));
            if (!File.Exists(target) || new FileInfo(target).Length != new FileInfo(f).Length)
            {
                log?.WriteLine($"VERIFY-FAIL\t{f}\t{target}");
                return false;
            }
        }
        return true;
    }
}
```

`QQCPA.MigrationTool/Program.cs`（重写）：

```csharp
using QQCPA.MigrationTool;
using QQCPA.MigrationTool.Migrations;

if (args.Length < 1) { PrintUsage(); return 1; }
var command = args[0].ToLowerInvariant();

string? source = null, conn = null, projectRoot = null, knowledgeRoot = null, legacyRoot = null, report = null;
for (var i = 1; i < args.Length; i++)
{
    var ok = i + 1 < args.Length;
    switch (args[i])
    {
        case "--source": if (!ok) return BadArg("--source"); source = args[++i]; break;
        case "--conn": if (!ok) return BadArg("--conn"); conn = args[++i]; break;
        case "--project-root": if (!ok) return BadArg("--project-root"); projectRoot = args[++i]; break;
        case "--knowledge-root": if (!ok) return BadArg("--knowledge-root"); knowledgeRoot = args[++i]; break;
        case "--legacy-root": if (!ok) return BadArg("--legacy-root"); legacyRoot = args[++i]; break;
        case "--report": if (!ok) return BadArg("--report"); report = args[++i]; break;
        default: Console.Error.WriteLine($"未知参数: {args[i]}"); return 1;
    }
}

source ??= @"C:\Work\Project\QQCPA\OldSageLightApplication\Upload";
conn ??= "Server=localhost;Database=sagelightdb;User Id=sa;Password=1qaz!QAZ;TrustServerCertificate=True";
projectRoot ??= @"C:\QQCPA_ProjectFiles";
knowledgeRoot ??= @"C:\QQCPA_Files";
legacyRoot ??= @"C:\QQCPA_LegacyFiles";
report ??= $"migration-{DateTime.Now:yyyyMMdd-HHmmss}.csv";

var lookup = new ProjectLookup(conn);
using var log = new StreamWriter(report, append: false);

CopyOutcome outcome;
switch (command)
{
    case "migrate-project":
        outcome = ProjectMigrator.Run(source, projectRoot, lookup, log);
        break;
    case "migrate-knowledge":
        outcome = KnowledgeMigrator.Run(source, knowledgeRoot, log);
        var cons = KnowledgeConsistency.Check(KnowledgeConsistency.FetchRecords(conn), knowledgeRoot);
        Console.WriteLine($"知识库一致性：记录缺文件 {cons.RecordsMissingFile} 条，文件缺记录 {cons.FilesMissingRecord} 个（详见控制台与 CSV）");
        foreach (var m in cons.MissingFiles) log.WriteLine($"CONSISTENCY-RECORD-MISSING\t{m}");
        foreach (var u in cons.UnrecordedFiles) log.WriteLine($"CONSISTENCY-FILE-UNRECORDED\t{u}");
        outcome = outcome;   // 一致性只报告不改退出码
        break;
    case "migrate-legacy":
        outcome = LegacyMigrator.Run(source, legacyRoot, log);
        break;
    case "verify":
        var bad = Verifier.Run(source, projectRoot, knowledgeRoot, lookup, log);
        Console.WriteLine(bad == 0 ? "校验通过：源文件全部已就位且等长" : $"校验失败：{bad} 个分支不一致（见 {report}）");
        return bad == 0 ? 0 : 1;
    default:
        PrintUsage();
        return 1;
}

Console.WriteLine($"完成：新拷 {outcome.Copied}，跳过 {outcome.Skipped}，失败 {outcome.Failed}。清单：{Path.GetFullPath(report)}");
foreach (var f in outcome.Failures.Take(20))
    Console.Error.WriteLine("FAIL " + f);
return outcome.Ok ? 0 : 2;

static void PrintUsage() => Console.Error.WriteLine(
    "用法: QQCPA.MigrationTool <migrate-project|migrate-knowledge|migrate-legacy|verify> " +
    "[--source 老Upload根] [--conn 连接串] [--project-root C:\\QQCPA_ProjectFiles] " +
    "[--knowledge-root C:\\QQCPA_Files] [--legacy-root C:\\QQCPA_LegacyFiles] [--report CSV路径]");
static int BadArg(string name) { Console.Error.WriteLine($"{name} 缺少值"); return 1; }
```

（注意 `outcome = outcome;` 是占位写法防止 switch 表达式报未赋值——实际写成：migrate-knowledge 分支里先 `var cons = ...` 报告再 `outcome = KnowledgeMigrator.Run(...)` 的既有返回值即可，即把 `outcome` 赋值挪到 consistency 报告之前。实现时按此整理，勿保留自赋值行。）

- [ ] **Step 4: 跑测试确认通过**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~KnowledgeConsistencyTests" --nologo -v q`
Expected: 3 PASS。另 `dotnet build QQCPA.MigrationTool --nologo -v q` 通过。

- [ ] **Step 5: Commit**

```bash
git add QQCPA.MigrationTool/ QQCPA.UITests/KnowledgeConsistencyTests.cs
git commit -m "feat(migration): CLI 四命令 + 知识库双向一致性报告 + 逐分支 verify"
```

---

### Task 6: KnowledgeFileRecords + 上传 Tab（KnowledgeUploadTab）

**Files:**
- Create: `QQCPA/Services/KnowledgeFileRecords.cs`
- Create: `QQCPA/Views/KnowledgeManagement/KnowledgeUploadTab.xaml` + `.xaml.cs`
- Test: `QQCPA.UITests/KnowledgeFileRecordsTests.cs`（新建）

**Interfaces:**
- Consumes: Task 2 的 `KnowledgeFileService`；既有 `FileService`（下载/删除/建目录 FTP 模式）、`FileDictionaryService`、`FileListRow`
- Produces:
  - `static int KnowledgeFileRecords.UpsertRecord(SageLightDbContext db, string dir, string fileName, long size, int userId)`（(Path,Name) 相同则更新否则插入，返回 FileId；FullPath 留 NULL）
  - `static void KnowledgeFileRecords.DeleteFileRecord(SageLightDbContext db, string dir, string fileName)`
  - `static int KnowledgeFileRecords.DeleteFolderRecords(SageLightDbContext db, string folderDir)`（Path == folderDir 或以其为前缀目录，归一化 `\\`→`/`、忽略大小写）
  - `KnowledgeUploadTab`：UserControl，含字典树 + 文件列表 + 工具栏（上传文件/上传文件夹/下载/删除/新建文件夹/刷新），内部方法 `Task UploadFilesAsync(List<string> files)` / `Task UploadFolderAsync(string folderPath)` 供直测

- [ ] **Step 1: 写失败测试（KnowledgeFileRecords，真库探针自建自清）**

新建 `QQCPA.UITests/KnowledgeFileRecordsTests.cs`：

```csharp
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Linq;
using Xunit;

namespace QQCPA.UITests;

/// <summary>File_Management 记录 upsert/删除（spec 2026-10-04 §6.1/§6.2）。真库探针自建自清。</summary>
[Collection("QQCPA Backend")]
public class KnowledgeFileRecordsTests
{
    private static readonly string ProbeDir = "/Knowledge/File/ServiceSystem/99999999";

    [Fact(DisplayName = "TC-KFR-01 Upsert：插入 → 再 Upsert 更新为单行")]
    public void Upsert_InsertsThenUpdatesSingleRow()
    {
        using var db = new SageLightDbContext();
        Cleanup(db);
        try
        {
            var id1 = KnowledgeFileRecords.UpsertRecord(db, ProbeDir, "探针.docx", 100, 1);
            var id2 = KnowledgeFileRecords.UpsertRecord(db, ProbeDir, "探针.docx", 200, 2);
            var rows = db.FileManagements.Where(f => f.Path == ProbeDir && f.Name == "探针.docx").ToList();
            Assert.Single(rows);
            Assert.Equal(id1, id2);
            Assert.Equal(200, rows[0].FileSize);
            Assert.Equal(2, rows[0].CreateUserId);
            Assert.Null(rows[0].FullPath);
            Assert.Equal("探针", rows[0].Keyword);
            Assert.Equal("docx", rows[0].FileType);
        }
        finally { Cleanup(db); }
    }

    [Fact(DisplayName = "TC-KFR-02 DeleteFileRecord 只删精确匹配行")]
    public void DeleteFileRecord_RemovesOnlyExactMatch()
    {
        using var db = new SageLightDbContext();
        Cleanup(db);
        try
        {
            KnowledgeFileRecords.UpsertRecord(db, ProbeDir, "a.txt", 1, 1);
            KnowledgeFileRecords.UpsertRecord(db, ProbeDir, "b.txt", 1, 1);
            KnowledgeFileRecords.DeleteFileRecord(db, ProbeDir, "a.txt");
            var names = db.FileManagements.Where(f => f.Path == ProbeDir).Select(f => f.Name).ToList();
            Assert.Equal(new[] { "b.txt" }, names);
        }
        finally { Cleanup(db); }
    }

    [Fact(DisplayName = "TC-KFR-03 DeleteFolderRecords 连子目录一起删、不误伤兄弟")]
    public void DeleteFolderRecords_RemovesDirAndChildren()
    {
        using var db = new SageLightDbContext();
        Cleanup(db);
        try
        {
            KnowledgeFileRecords.UpsertRecord(db, ProbeDir, "a.txt", 1, 1);
            KnowledgeFileRecords.UpsertRecord(db, ProbeDir + "/sub", "b.txt", 1, 1);
            KnowledgeFileRecords.UpsertRecord(db, ProbeDir + "其他", "c.txt", 1, 1);   // 前缀陷阱：非子目录
            var n = KnowledgeFileRecords.DeleteFolderRecords(db, ProbeDir);
            Assert.Equal(2, n);
            var rest = db.FileManagements.Where(f => f.Path!.StartsWith(ProbeDir)).Select(f => f.Path).ToList();
            Assert.Equal(new[] { ProbeDir + "其他" }, rest);
        }
        finally { Cleanup(db); }
    }

    private static void Cleanup(SageLightDbContext db)
    {
        db.FileManagements.Where(f => f.Path != null && f.Path.StartsWith(ProbeDir)).ExecuteDelete();
        db.SaveChanges();
    }
}
```

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~KnowledgeFileRecordsTests" --nologo -v q`
Expected: 编译失败。

- [ ] **Step 3: 实现 KnowledgeFileRecords**

`QQCPA/Services/KnowledgeFileRecords.cs`：

```csharp
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.IO;
using System.Linq;

namespace QQCPA.Services;

/// <summary>知识库文件（上传 Tab + 共享 Tab）的 File_Management 记录读写（spec 2026-10-04 §6）。
/// Upsert 语义：HTTP 上传对物理文件是覆盖写，记录跟着 (Path, Name) 精确对齐，不产生重复行。
/// FullPath 留 NULL——与老 389 条一致，下载走 FileService 的 Path+Name 回退。</summary>
public static class KnowledgeFileRecords
{
    public static int UpsertRecord(SageLightDbContext db, string dir, string fileName, long size, int userId)
    {
        var norm = (dir ?? "").Replace('\\', '/');
        var existing = db.FileManagements.FirstOrDefault(f => f.Path == norm && f.Name == fileName);
        FileManagement row;
        if (existing != null)
        {
            existing.FileSize = (int)Math.Min(size, int.MaxValue);
            existing.CreateTime = DateTime.Now;
            existing.CreateUserId = userId;
            row = existing;
        }
        else
        {
            row = new FileManagement
            {
                Name = fileName,
                Path = norm,
                FileSize = (int)Math.Min(size, int.MaxValue),
                FileType = Path.GetExtension(fileName).TrimStart('.'),
                Keyword = Path.GetFileNameWithoutExtension(fileName),
                CreateTime = DateTime.Now,
                CreateUserId = userId
            };
            db.FileManagements.Add(row);
        }
        db.SaveChanges();
        return row.FileId;
    }

    public static void DeleteFileRecord(SageLightDbContext db, string dir, string fileName)
    {
        var norm = (dir ?? "").Replace('\\', '/');
        var rows = db.FileManagements.Where(f => f.Path == norm && f.Name == fileName).ToList();
        db.FileManagements.RemoveRange(rows);
        db.SaveChanges();
    }

    /// <summary>删除目录（含子目录）的全部记录。前缀匹配按「目录段」比较，不吃字符串前缀的暗亏
    /// （/x/a1 不算 /x/a 的子目录）。分隔符/大小写归一化。</summary>
    public static int DeleteFolderRecords(SageLightDbContext db, string folderDir)
    {
        var norm = (folderDir ?? "").Replace('\\', '/').TrimEnd('/').ToLowerInvariant();
        var prefix = norm + "/";
        var rows = db.FileManagements
            .AsEnumerable()
            .Where(f =>
            {
                var p = (f.Path ?? "").Replace('\\', '/').TrimEnd('/').ToLowerInvariant();
                return p == norm || p.StartsWith(prefix, StringComparison.Ordinal);
            })
            .ToList();
        db.FileManagements.RemoveRange(rows);
        db.SaveChanges();
        return rows.Count;
    }
}
```

- [ ] **Step 4: 跑测试确认通过**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~KnowledgeFileRecordsTests" --nologo -v q`
Expected: 3 PASS。

- [ ] **Step 5: 实现 KnowledgeUploadTab**

`QQCPA/Views/KnowledgeManagement/KnowledgeUploadTab.xaml`：

```xml
<UserControl x:Class="QQCPA.Views.KnowledgeManagement.KnowledgeUploadTab"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:dxg="http://schemas.devexpress.com/winfx/2008/xaml/grid"
    xmlns:dxb="http://schemas.devexpress.com/winfx/2008/xaml/bars">
    <Grid>
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
        </Grid.RowDefinitions>
        <Grid.ColumnDefinitions>
            <ColumnDefinition Width="220"/>
            <ColumnDefinition Width="5"/>
            <ColumnDefinition Width="*"/>
        </Grid.ColumnDefinitions>

        <dxb:ToolBarControl Grid.Row="0" Grid.ColumnSpan="3">
            <dxb:BarButtonItem Content="上传文件" ItemClick="BtnUploadFile_ItemClick"/>
            <dxb:BarButtonItem Content="上传文件夹" ItemClick="BtnUploadFolder_ItemClick"/>
            <dxb:BarButtonItem Content="下载" ItemClick="BtnDownload_ItemClick"/>
            <dxb:BarButtonItem Content="删除" ItemClick="BtnDelete_ItemClick"/>
            <dxb:BarButtonItem Content="新建文件夹" ItemClick="BtnNewFolder_ItemClick"/>
            <dxb:BarButtonItem Content="刷新" ItemClick="BtnRefresh_ItemClick"/>
        </dxb:ToolBarControl>

        <TreeView Grid.Row="1" Grid.Column="0" x:Name="treeView"
                  AutomationProperties.AutomationId="KnowledgeUploadTree"
                  SelectedItemChanged="TreeView_SelectedItemChanged" Margin="5"/>
        <GridSplitter Grid.Row="1" Grid.Column="1" Width="5" HorizontalAlignment="Stretch" Background="#CCC"/>

        <Grid Grid.Row="1" Grid.Column="2">
            <Grid.RowDefinitions>
                <RowDefinition Height="*"/>
                <RowDefinition Height="Auto"/>
            </Grid.RowDefinitions>
            <dxg:GridControl Grid.Row="0" x:Name="gridControl" Margin="5"
                             AutomationProperties.AutomationId="KnowledgeUploadGrid">
                <dxg:GridControl.Columns>
                    <dxg:GridColumn FieldName="Name" Header="文件名" Width="250"/>
                    <dxg:GridColumn FieldName="FileType" Header="类型" Width="80"/>
                    <dxg:GridColumn FieldName="FileSizeText" Header="大小" Width="90"/>
                    <dxg:GridColumn FieldName="CreateTime" Header="上传时间" Width="140"/>
                    <dxg:GridColumn FieldName="UploaderName" Header="上传人" Width="100"/>
                </dxg:GridControl.Columns>
                <dxg:GridControl.View>
                    <dxg:TableView x:Name="gridView" MouseDoubleClick="TableView_MouseDoubleClick"/>
                </dxg:GridControl.View>
            </dxg:GridControl>
            <TextBlock Grid.Row="1" x:Name="StatusText" Margin="5,2" Foreground="#666" Text=""/>
        </Grid>
    </Grid>
</UserControl>
```

`QQCPA/Views/KnowledgeManagement/KnowledgeUploadTab.xaml.cs`（树/列表/下载/删除/新建文件夹与 FileManagementPage 同构；上传走 HTTP + Upsert）：

```csharp
using DevExpress.Xpf.Bars;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.KnowledgeManagement;

/// <summary>FileSearchPage「上传」Tab（spec 2026-10-04 §6.1）：字典树 + 文件区。
/// 上传走 /api/knowledge/* 分块通道（大文件续传），下载/删除/新建文件夹沿用 FileManagementPage 的 FTP 模式；
/// 文件夹上传 = 逐级建字典节点（同名复用）+ 文件落节点物理目录。</summary>
public partial class KnowledgeUploadTab : UserControl
{
    private readonly SageLightDbContext _db = new();
    private readonly FileService _fs = new();
    private readonly FileDictionaryService _dict = new();
    private readonly KnowledgeFileService _http = new();
    private int _currentFolderId;

    public KnowledgeUploadTab()
    {
        InitializeComponent();
        LoadTree();
        LoadData();
    }

    // ---------- 树与列表（与 FileManagementPage 同构） ----------

    private void LoadTree()
    {
        treeView.Items.Clear();
        var rootItem = new TreeViewItem { Header = "服务体系", Tag = 0, IsExpanded = true };
        treeView.Items.Add(rootItem);
        var folders = _dict.GetAll();
        foreach (var folder in folders.Where(f => f.ParentId == null || f.ParentId == 0))
            rootItem.Items.Add(CreateTreeItem(folder, folders));
    }

    private TreeViewItem CreateTreeItem(SysFileDictionary folder, List<SysFileDictionary> allFolders)
    {
        var item = new TreeViewItem
        {
            Header = folder.Name,
            Tag = folder.FileDictionaryId,
            IsExpanded = false
        };
        foreach (var child in allFolders.Where(f => f.ParentId == folder.FileDictionaryId))
            item.Items.Add(CreateTreeItem(child, allFolders));
        return item;
    }

    private void LoadData()
    {
        var dir = _fs.BuildFolderPath(_currentFolderId);
        var files = _db.FileManagements
            .Where(f => f.Path == dir)
            .OrderByDescending(f => f.CreateTime)
            .ToList();
        var userIds = files.Select(f => f.CreateUserId).Distinct().ToList();
        var userMap = _db.SysUsers.Where(u => userIds.Contains(u.UserId))
            .ToDictionary(u => u.UserId, u => u.Name);
        gridControl.ItemsSource = files.Select(f => new FileListRow
        {
            FileId = f.FileId,
            Name = f.Name,
            FileType = f.FileType,
            FileSize = f.FileSize,
            FileSizeText = FileListRow.FormatSize(f.FileSize),
            CreateTime = f.CreateTime,
            UploaderName = userMap.TryGetValue(f.CreateUserId, out var n) ? n : f.CreateUserId.ToString(),
            Path = f.Path,
            Keyword = f.Keyword
        }).ToList();
    }

    private void TreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is TreeViewItem item && item.Tag is int folderId)
        {
            _currentFolderId = folderId;
            LoadData();
        }
    }

    // ---------- 上传（spec 2026-10-04 §6.1） ----------

    private async void BtnUploadFile_ItemClick(object sender, ItemClickEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "选择文件上传", Multiselect = true };
        if (dlg.ShowDialog() != true) return;
        await UploadFilesAsync(dlg.FileNames.ToList());
    }

    private async void BtnUploadFolder_ItemClick(object sender, ItemClickEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "选择要上传的文件夹" };
        if (dlg.ShowDialog() != true) return;
        await UploadFolderAsync(dlg.FolderName);
    }

    internal async Task UploadFilesAsync(List<string> files)
    {
        if (files.Count == 0) return;
        try
        {
            var dir = _fs.BuildFolderPath(_currentFolderId);
            var relDir = dir.TrimStart('/');
            var rels = files.Select(f => relDir + "/" + Path.GetFileName(f)).ToList();

            // 判存跳过已传字节；已存在的文件也补记录（治「文件在、记录缺」）
            var existing = await _http.GetExistingAsync(rels);
            var done = 0;
            foreach (var (file, rel) in files.Zip(rels))
            {
                if (!existing.Existing.Contains(rel))
                    await _http.UploadFileAsync(rel, file);
                KnowledgeFileRecords.UpsertRecord(_db, dir, Path.GetFileName(file),
                    new FileInfo(file).Length, Session.CurrentUser?.UserId ?? 0);
                StatusText.Text = $"上传中… {++done}/{files.Count}";
            }
            StatusText.Text = $"上传完成：{files.Count} 个文件";
            LoadTree();
            LoadData();
        }
        catch (Exception ex)
        {
            MessageBox.Show("上传失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    internal async Task UploadFolderAsync(string folderPath)
    {
        var files = Directory.EnumerateFiles(folderPath, "*", SearchOption.AllDirectories).ToList();
        if (files.Count == 0)
        {
            MessageBox.Show("文件夹为空，无可上传文件", "提示", MessageBoxButton.OK);
            return;
        }
        try
        {
            var done = 0;
            foreach (var file in files)
            {
                var relDir = Path.GetRelativePath(folderPath, Path.GetDirectoryName(file)!).Replace('\\', '/');
                var nodeId = relDir == "." ? _currentFolderId : EnsureChildNodes(_currentFolderId, relDir.Split('/'));
                var dir = _fs.BuildFolderPath(nodeId);
                var rel = dir.TrimStart('/') + "/" + Path.GetFileName(file);
                await _http.UploadFileAsync(rel, file);
                KnowledgeFileRecords.UpsertRecord(_db, dir, Path.GetFileName(file),
                    new FileInfo(file).Length, Session.CurrentUser?.UserId ?? 0);
                StatusText.Text = $"上传中… {++done}/{files.Count}";
            }
            StatusText.Text = $"上传完成：{files.Count} 个文件";
            LoadTree();
            LoadData();
        }
        catch (Exception ex)
        {
            MessageBox.Show("上传失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>沿相对段逐级取/建字典节点（同名复用），返回叶节点 ID。
    /// 根查询注意 ParentId 语义：根节点 ParentId 为 null 或 0，两种都要匹配。</summary>
    private int EnsureChildNodes(int rootId, string[] segments)
    {
        var parentId = rootId;
        foreach (var name in segments)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            var existing = _db.SysFileDictionaries.AsNoTracking().FirstOrDefault(f =>
                (f.ParentId == parentId ||
                 (parentId == 0 && (f.ParentId == null || f.ParentId == 0))) &&
                f.Name == name);
            parentId = existing?.FileDictionaryId
                       ?? _dict.CreateFolder(name, parentId == 0 ? (int?)null : parentId);
        }
        return parentId;
    }

    // ---------- 下载/删除/新建文件夹/刷新（FTP 模式，与 FileManagementPage 同构） ----------

    private void BtnDownload_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not FileListRow row) return;
        var dlg = new Microsoft.Win32.SaveFileDialog { FileName = row.Name, Title = "保存文件" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            _fs.DownloadFileAsync(row.FileId, dlg.FileName).GetAwaiter().GetResult();
            MessageBox.Show("下载成功", "提示", MessageBoxButton.OK);
        }
        catch (Exception ex)
        {
            MessageBox.Show("下载失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnDelete_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not FileListRow row) return;
        if (MessageBox.Show($"确认删除文件 {row.Name}?", "确认", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            return;
        try
        {
            _fs.DeleteFileAsync(row.FileId).GetAwaiter().GetResult();
            LoadData();
        }
        catch (Exception ex)
        {
            MessageBox.Show("删除失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnNewFolder_ItemClick(object sender, ItemClickEventArgs e)
    {
        var folderName = Microsoft.VisualBasic.Interaction.InputBox("输入文件夹名称:", "新建文件夹", "新文件夹");
        if (string.IsNullOrWhiteSpace(folderName)) return;
        try
        {
            var parentId = _currentFolderId > 0 ? _currentFolderId : (int?)null;
            var newId = _dict.CreateFolder(folderName, parentId);
            _fs.CreateDirectoryAsync(_fs.BuildFolderPath(newId)).GetAwaiter().GetResult();
            LoadTree();
        }
        catch (Exception ex)
        {
            MessageBox.Show("新建文件夹失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e)
    {
        LoadTree();
        LoadData();
    }

    private void TableView_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not FileListRow row) return;
        var win = new FileInformationWindow(row.FileId);
        win.ShowDialog();
        LoadData();
    }
}
```

注意：`Microsoft.VisualBasic.Interaction.InputBox` 需要 QQCPA 项目引用 `Microsoft.VisualBasic`——FileManagementPage.xaml.cs:192 已在用，说明引用已存在，直接照用。

- [ ] **Step 6: 构建确认（不跑 UI 测试，Tab 还没挂载）**

Run: `dotnet build QQCPA.sln --nologo -v q`（FileServer 停机时）
Expected: 0 errors。`KnowledgeFileRecordsTests` 重跑仍 3 PASS。

- [ ] **Step 7: Commit**

```bash
git add QQCPA/Services/KnowledgeFileRecords.cs QQCPA/Views/KnowledgeManagement/KnowledgeUploadTab.xaml QQCPA/Views/KnowledgeManagement/KnowledgeUploadTab.xaml.cs QQCPA.UITests/KnowledgeFileRecordsTests.cs
git commit -m "feat(knowledge): 上传 Tab——字典树 + HTTP 分块上传/文件夹逐级建节点 + 记录 upsert"
```

---

### Task 7: 共享 Tab（KnowledgeShareTab）

**Files:**
- Create: `QQCPA/Views/KnowledgeManagement/KnowledgeShareTab.xaml` + `.xaml.cs`
- Test: `QQCPA.UITests/KnowledgeShareTabTests.cs`（新建，仅路径映射纯函数）

**Interfaces:**
- Consumes: Task 2 `KnowledgeFileService`、Task 6 `KnowledgeFileRecords`、既有 `FileService`（FTP 删除）、`FolderLevelBuilder`、`SizeText`
- Produces: `KnowledgeShareTab`：UserControl，物理目录浏览器（面包屑 + 下钻 + 上传/下载/删除），根固定 `/Knowledge/Share`；`ShareItemVm`（Name/IsFolder/SizeText/MtimeText/RelPath/FileSize）

- [ ] **Step 1: 写失败测试（路径映射纯函数）**

`KnowledgeShareTab` 内有一个关键纯映射：物理相对路径 → 记录 Path（`/Knowledge/Share/x` → `/Knowledge/Share/x`，即 `"/" + prefix` 去文件名）。把它做成**静态公开方法**便于直测。新建 `QQCPA.UITests/KnowledgeShareTabTests.cs`：

```csharp
using QQCPA.Views.KnowledgeManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>共享 Tab 的路径映射（spec 2026-10-04 §6.2：物理结构原样保留，记录 Path = / + 物理目录）。</summary>
public class KnowledgeShareTabTests
{
    [Fact(DisplayName = "TC-KST-01 根前缀与记录目录映射")]
    public void PrefixAndRecordDir()
    {
        Assert.Equal("Knowledge/Share", KnowledgeShareTab.RootPrefix);
        Assert.Equal("/Knowledge/Share", KnowledgeShareTab.RecordDirFor("Knowledge/Share"));
        Assert.Equal("/Knowledge/Share/内部文件", KnowledgeShareTab.RecordDirFor("Knowledge/Share/内部文件"));
    }
}
```

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~KnowledgeShareTabTests" --nologo -v q`
Expected: 编译失败。

- [ ] **Step 3: 实现 KnowledgeShareTab**

`QQCPA/Views/KnowledgeManagement/KnowledgeShareTab.xaml`：

```xml
<UserControl x:Class="QQCPA.Views.KnowledgeManagement.KnowledgeShareTab"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:dxg="http://schemas.devexpress.com/winfx/2008/xaml/grid"
    xmlns:dxb="http://schemas.devexpress.com/winfx/2008/xaml/bars">
    <Grid>
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
        </Grid.RowDefinitions>

        <dxb:ToolBarControl Grid.Row="0">
            <dxb:BarButtonItem Content="上传文件" ItemClick="BtnUploadFile_ItemClick"/>
            <dxb:BarButtonItem Content="上传文件夹" ItemClick="BtnUploadFolder_ItemClick"/>
            <dxb:BarButtonItem Content="下载" ItemClick="BtnDownload_ItemClick"/>
            <dxb:BarButtonItem Content="删除" ItemClick="BtnDelete_ItemClick"/>
            <dxb:BarButtonItem Content="刷新" ItemClick="BtnRefresh_ItemClick"/>
        </dxb:ToolBarControl>

        <StackPanel Grid.Row="1" Orientation="Horizontal" Margin="5,2">
            <Button x:Name="UpBtn" Content="⬆ 上级" Click="UpBtn_Click" Margin="0,0,5,0"/>
            <StackPanel x:Name="Breadcrumb" Orientation="Horizontal"/>
        </StackPanel>

        <Grid Grid.Row="2">
            <dxg:GridControl x:Name="FileGrid" Margin="5"
                             AutomationProperties.AutomationId="KnowledgeShareGrid"
                             AllowDrop="True" Drop="Panel_Drop" DragOver="Panel_DragOver">
                <dxg:GridControl.Columns>
                    <dxg:GridColumn FieldName="Icon" Header="" Width="36"/>
                    <dxg:GridColumn FieldName="Name" Header="名称" Width="300"/>
                    <dxg:GridColumn FieldName="SizeText" Header="大小" Width="90"/>
                    <dxg:GridColumn FieldName="MtimeText" Header="修改时间" Width="140"/>
                </dxg:GridControl.Columns>
                <dxg:GridControl.View>
                    <dxg:TableView x:Name="FileGridView" RowDoubleClick="FileGridView_RowDoubleClick"/>
                </dxg:GridControl.View>
            </dxg:GridControl>
            <TextBlock x:Name="EmptyHint" Text="暂无文件" Visibility="Collapsed"
                       HorizontalAlignment="Center" VerticalAlignment="Center" Foreground="#999"/>
        </Grid>

        <Border Grid.Row="1" Grid.RowSpan="2" x:Name="StatusPanel" Background="#FFF7E6" Padding="5"
                Visibility="Collapsed" VerticalAlignment="Bottom">
            <TextBlock x:Name="StatusText" Foreground="#8A6D3B"/>
        </Border>
    </Grid>
</UserControl>
```

（StatusPanel 若与 Grid.Row 冲突编译不过，简单改为放在 Grid.Row="2" 内叠加——XAML 细节以编译通过为准，交互不变。）

`QQCPA/Views/KnowledgeManagement/KnowledgeShareTab.xaml.cs`：

```csharp
using DevExpress.Xpf.Grid;
using QQCPA.Data;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.KnowledgeManagement;

public class ShareItemVm
{
    public string Icon { get; set; } = "📄";
    public string Name { get; set; } = "";
    public bool IsFolder { get; set; }
    public string SizeText { get; set; } = "";
    public string MtimeText { get; set; } = "";
    public string RelPath { get; set; } = "";
    public long FileSize { get; set; }
}

/// <summary>FileSearchPage「共享」Tab（spec 2026-10-04 §6.2）：/Knowledge/Share 物理目录浏览器。
/// 物理结构原样保留（不建字典节点）；上传/下载走 /api/knowledge/*；删除物理走 FTP、记录同步删。</summary>
public partial class KnowledgeShareTab : UserControl
{
    public const string RootPrefix = "Knowledge/Share";   // 相对知识库 HTTP 根

    private readonly KnowledgeFileService _http = new();
    private readonly FileService _ftp = new();
    private readonly SageLightDbContext _db = new();
    private readonly ObservableCollection<ShareItemVm> _items = new();
    /// <summary>Share 以下的导航段（不含 RootPrefix）。</summary>
    private readonly List<string> _path = new();

    public static string RecordDirFor(string prefix) => "/" + prefix;

    private string CurrentPrefix =>
        _path.Count == 0 ? RootPrefix : RootPrefix + "/" + string.Join("/", _path);

    public KnowledgeShareTab()
    {
        InitializeComponent();
        FileGrid.ItemsSource = _items;
        RenderBreadcrumb();
        _ = RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        try
        {
            var listing = await _http.ListFolderFilesAsync(CurrentPrefix);
            _items.Clear();
            foreach (var e in FolderLevelBuilder.Build(listing.Files, CurrentPrefix))
                _items.Add(new ShareItemVm
                {
                    Name = e.Name,
                    IsFolder = e.IsFolder,
                    Icon = e.IsFolder ? "📁" : "📄",
                    SizeText = SizeText.Format(e.Size),
                    MtimeText = e.Mtime?.ToLocalTime().ToString("MM-dd HH:mm") ?? "",
                    RelPath = e.RelativePath,
                    FileSize = e.Size
                });
            EmptyHint.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowStatus(listing.Truncated ? "文件超过 5 万个，仅显示前 5 万个" : "");
        }
        catch (Exception ex)
        {
            _items.Clear();
            ShowStatus("文件服务未连接，点击「刷新」重试（" + ex.Message + "）");
        }
    }

    // ---------- 导航 ----------

    private void RenderBreadcrumb()
    {
        Breadcrumb.Children.Clear();
        AddCrumb("共享根", -1);
        for (var i = 0; i < _path.Count; i++)
            AddCrumb(_path[i], i);
        UpBtn.IsEnabled = _path.Count > 0;
    }

    private void AddCrumb(string label, int index)
    {
        if (Breadcrumb.Children.Count > 0)
            Breadcrumb.Children.Add(new TextBlock { Text = " › ", VerticalAlignment = VerticalAlignment.Center });
        var btn = new Button { Content = label, Tag = index, Margin = "0,0,2,0" };
        btn.Click += Crumb_Click;
        Breadcrumb.Children.Add(btn);
    }

    private async void Crumb_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not int index) return;
        if (index < 0) _path.Clear();
        else if (index < _path.Count) _path.RemoveRange(index + 1, _path.Count - index - 1);
        RenderBreadcrumb();
        await RefreshAsync();
    }

    private async void UpBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_path.Count == 0) return;
        _path.RemoveAt(_path.Count - 1);
        RenderBreadcrumb();
        await RefreshAsync();
    }

    private async void FileGridView_RowDoubleClick(object sender, RowDoubleClickEventArgs e)
    {
        if (FileGrid.SelectedItem is not ShareItemVm vm) return;
        if (vm.IsFolder)
        {
            _path.Add(vm.Name);
            RenderBreadcrumb();
            await RefreshAsync();
        }
        else
        {
            await DownloadRowAsync(vm);
        }
    }

    // ---------- 上传 ----------

    private async void BtnUploadFile_ItemClick(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "选择文件上传", Multiselect = true };
        if (dlg.ShowDialog() != true) return;
        await UploadFilesAsync(dlg.FileNames.ToList());
    }

    private async void BtnUploadFolder_ItemClick(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "选择要上传的文件夹" };
        if (dlg.ShowDialog() != true) return;
        var files = Directory.EnumerateFiles(dlg.FolderName, "*", SearchOption.AllDirectories).ToList();
        if (files.Count == 0) return;
        var rootName = Path.GetFileName(dlg.FolderName.TrimEnd('\\', '/'));
        var rels = new List<(string Local, string Rel)>();
        foreach (var f in files)
        {
            var relInside = Path.GetRelativePath(dlg.FolderName, f).Replace('\\', '/');
            rels.Add((f, CurrentPrefix + "/" + rootName + "/" + relInside));
        }
        await UploadRelsAsync(rels);
    }

    private async void Panel_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var items = (string[]?)e.Data.GetData(DataFormats.FileDrop) ?? Array.Empty<string>();
        var rels = new List<(string Local, string Rel)>();
        foreach (var p in items)
        {
            if (File.Exists(p))
                rels.Add((p, FolderLevelBuilder.CombineRelative(CurrentPrefix, Path.GetFileName(p))));
            else if (Directory.Exists(p))
                foreach (var f in Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories))
                    rels.Add((f, CurrentPrefix + "/" + Path.GetFileName(p.TrimEnd('\\', '/')) + "/" +
                        Path.GetRelativePath(p, f).Replace('\\', '/')));
        }
        if (rels.Count > 0) await UploadRelsAsync(rels);
    }

    private void Panel_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    internal async Task UploadFilesAsync(List<string> files) =>
        await UploadRelsAsync(files.Select(f =>
            (f, FolderLevelBuilder.CombineRelative(CurrentPrefix, Path.GetFileName(f)))).ToList());

    /// <summary>逐文件 HTTP 上传 + upsert 记录（记录 Path = "/" + 文件所在物理目录）。</summary>
    private async Task UploadRelsAsync(List<(string Local, string Rel)> rels)
    {
        var done = 0;
        try
        {
            foreach (var (local, rel) in rels)
            {
                await _http.UploadFileAsync(rel, local);
                var lastSlash = rel.LastIndexOf('/');
                var dir = RecordDirFor(rel[..lastSlash]);
                KnowledgeFileRecords.UpsertRecord(_db, dir, Path.GetFileName(rel),
                    new FileInfo(local).Length, Helpers.Session.CurrentUser?.UserId ?? 0);
                ShowStatus($"上传中… {++done}/{rels.Count}");
            }
            ShowStatus($"上传完成：{rels.Count} 个文件");
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show("上传失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ---------- 下载/删除 ----------

    private async void BtnDownload_ItemClick(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        if (FileGrid.SelectedItem is not ShareItemVm vm || vm.IsFolder) return;
        await DownloadRowAsync(vm);
    }

    private async Task DownloadRowAsync(ShareItemVm vm)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { FileName = vm.Name, Title = "保存文件" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            await _http.DownloadToFileAsync(vm.RelPath, dlg.FileName);
            MessageBox.Show("下载完成", "提示", MessageBoxButton.OK);
        }
        catch (Exception ex)
        {
            MessageBox.Show("下载失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void BtnDelete_ItemClick(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        if (FileGrid.SelectedItem is not ShareItemVm vm) return;
        var kind = vm.IsFolder ? "文件夹（含全部子内容）" : "文件";
        if (MessageBox.Show($"确认删除{kind} \"{vm.Name}\"？", "确认删除",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        try
        {
            if (vm.IsFolder)
            {
                _ftp.DeleteDirectoryAsync("/" + vm.RelPath).GetAwaiter().GetResult();
                KnowledgeFileRecords.DeleteFolderRecords(_db, RecordDirFor(vm.RelPath));
            }
            else
            {
                _ftp.DeleteFileAsync("/" + vm.RelPath).GetAwaiter().GetResult();
                var lastSlash = vm.RelPath.LastIndexOf('/');
                KnowledgeFileRecords.DeleteFileRecord(_db, RecordDirFor(vm.RelPath[..lastSlash]), vm.Name);
            }
            ShowStatus($"已删除 {vm.Name}");
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show("删除失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void BtnRefresh_ItemClick(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e) => await RefreshAsync();

    private void ShowStatus(string text)
    {
        StatusText.Text = text;
        StatusPanel.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }
}
```

- [ ] **Step 4: 跑测试确认通过**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~KnowledgeShareTabTests" --nologo -v q`
Expected: 1 PASS（TC-KST-01；控件构造不在无窗口测试中执行）。

- [ ] **Step 5: Commit**

```bash
git add QQCPA/Views/KnowledgeManagement/KnowledgeShareTab.xaml QQCPA/Views/KnowledgeManagement/KnowledgeShareTab.xaml.cs QQCPA.UITests/KnowledgeShareTabTests.cs
git commit -m "feat(knowledge): 共享 Tab——/Knowledge/Share 物理浏览器（下钻/上传/下载/删除）"
```

---

### Task 8: FileSearchPage 三 Tab 重构

**Files:**
- Modify: `QQCPA/Views/KnowledgeManagement/FileSearchPage.xaml`（整文件替换）
- Test: 既有 `QQCPA.UITests/FileSearchTests.cs` 回归（不新建）

**Interfaces:**
- Consumes: Task 6 `KnowledgeUploadTab`、Task 7 `KnowledgeShareTab`
- Produces: FileSearchPage = 三 Tab（搜索/上传/共享），搜索 Tab 的控件名与处理器全部不变

- [ ] **Step 1: 替换 FileSearchPage.xaml**

（DXTabControl 的 xmlns 以 `QQCPA/Views/ProjectManagement/ProjectWindow.xaml` 中 DXTabControl 实际使用的 xmlns 前缀为准——通常是 `http://schemas.devexpress.com/winfx/2008/xaml/core`，抄过来即可。）

```xml
<UserControl x:Class="QQCPA.Views.KnowledgeManagement.FileSearchPage"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:dx="http://schemas.devexpress.com/winfx/2008/xaml/core"
    xmlns:dxg="http://schemas.devexpress.com/winfx/2008/xaml/grid"
    xmlns:dxe="http://schemas.devexpress.com/winfx/2008/xaml/editors"
    xmlns:dxb="http://schemas.devexpress.com/winfx/2008/xaml/bars"
    xmlns:local="clr-namespace:QQCPA.Views.KnowledgeManagement">
    <dx:DXTabControl>
        <dx:DXTabItem Header="搜索">
            <Grid>
                <Grid.RowDefinitions>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="*"/>
                </Grid.RowDefinitions>

                <Border Grid.Row="0" Background="#F5F5F5" Padding="10" BorderBrush="#DDD" BorderThickness="0,0,0,1">
                    <StackPanel Orientation="Horizontal">
                        <TextBlock Text="文件名:" VerticalAlignment="Center" Margin="0,0,5,0"/>
                        <dxe:TextEdit x:Name="TxtFileName" Width="200" Height="28" Margin="0,0,15,0"/>
                        <TextBlock Text="上传人:" VerticalAlignment="Center" Margin="0,0,5,0"/>
                        <dxe:TextEdit x:Name="TxtUploader" Width="120" Height="28" Margin="0,0,15,0"/>
                        <TextBlock Text="文件类型:" VerticalAlignment="Center" Margin="0,0,5,0"/>
                        <dxe:TextEdit x:Name="TxtFileType" Width="120" Height="28" Margin="0,0,15,0"/>
                        <TextBlock Text="起始日期:" VerticalAlignment="Center" Margin="0,0,5,0"/>
                        <dxe:DateEdit x:Name="DtFrom" Width="120" Height="28" Margin="0,0,15,0"/>
                        <TextBlock Text="结束日期:" VerticalAlignment="Center" Margin="0,0,5,0"/>
                        <dxe:DateEdit x:Name="DtTo" Width="120" Height="28" Margin="0,0,15,0"/>
                        <dxb:ToolBarControl>
                            <dxb:BarButtonItem Content="搜索" ItemClick="BtnSearch_ItemClick"/>
                            <dxb:BarButtonItem Content="清除" ItemClick="BtnClear_ItemClick"/>
                        </dxb:ToolBarControl>
                    </StackPanel>
                </Border>

                <dxg:GridControl Grid.Row="1" x:Name="gridControl">
                    <dxg:GridControl.Columns>
                        <dxg:GridColumn FieldName="Name" Header="文件名" Width="250"/>
                        <dxg:GridColumn FieldName="FileType" Header="类型" Width="80"/>
                        <dxg:GridColumn FieldName="FileSizeText" Header="大小" Width="90"/>
                        <dxg:GridColumn FieldName="CreateTime" Header="上传时间" Width="140"/>
                        <dxg:GridColumn FieldName="UploaderName" Header="上传人" Width="100"/>
                    </dxg:GridControl.Columns>
                    <dxg:GridControl.View>
                        <dxg:TableView x:Name="gridView" MouseDoubleClick="TableView_MouseDoubleClick"/>
                    </dxg:GridControl.View>
                </dxg:GridControl>
            </Grid>
        </dx:DXTabItem>
        <dx:DXTabItem Header="上传">
            <local:KnowledgeUploadTab/>
        </dx:DXTabItem>
        <dx:DXTabItem Header="共享">
            <local:KnowledgeShareTab/>
        </dx:DXTabItem>
    </dx:DXTabControl>
</UserControl>
```

`FileSearchPage.xaml.cs` 不需要改动（处理器与控件名未变）。

- [ ] **Step 2: 构建 + 回归既有搜索测试**

Run:
```bash
dotnet build QQCPA.sln --nologo -v q
dotnet test QQCPA.UITests --filter "FullyQualifiedName~FileSearchTests" --nologo -v q
```
Expected: 构建通过，FileSearchTests 与基线一致（搜索 Tab 控件名未变）。

- [ ] **Step 3: Commit**

```bash
git add QQCPA/Views/KnowledgeManagement/FileSearchPage.xaml
git commit -m "feat(knowledge): FileSearchPage 三 Tab 统一入口（搜索+上传+共享，spec 2026-10-04 §2）"
```

---

### Task 9: ProjectFilePanel 历史域退役

**Files:**
- Modify: `QQCPA/Controls/ProjectFilePanel.xaml.cs`
- Delete: `QQCPA/Services/ProjectHistoricalFiles.cs`
- Delete: `QQCPA.UITests/ProjectHistoricalFilesTests.cs`
- Modify: `QQCPA.UITests/ProjectFileDomainTests.cs`（整文件替换）
- Modify: `QQCPA.UITests/ProjectChatFileRowsTests.cs`（只改 TC-PCROWS-03）

**Interfaces:**
- Produces: `FileDomain { Managed, Chat }`（Historical 移除）；`CanDownloadRow(vm)` 变为「选中即可下载」

- [ ] **Step 1: 改 ProjectFileDomainTests（先红）**

整文件替换为（去掉全部 Historical 用例）：

```csharp
using QQCPA.Controls;
using QQCPA.Services;
using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Xunit;

namespace QQCPA.UITests;

/// <summary>行的域决定可做的操作（spec 2026-10-04 §7：历史域退役，收敛为 Managed + Chat）。</summary>
[Collection("QQCPA Backend")]
public class ProjectFileDomainTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(60);

    public ProjectFileDomainTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-PFDOM-01 下载可用性：选中即可下载（历史域已退役）")]
    public void CanDownloadRow_Rule()
    {
        Assert.False(ProjectFilePanel.CanDownloadRow(null));                                   // 未选中
        Assert.True(ProjectFilePanel.CanDownloadRow(Vm(FileDomain.Managed)));
        Assert.True(ProjectFilePanel.CanDownloadRow(Vm(FileDomain.Chat)));
    }

    [Fact(DisplayName = "TC-PFDOM-02 删除可用性：仅管理行 + 有权限（含未选中）")]
    public void CanDeleteRow_Rule()
    {
        Assert.False(ProjectFilePanel.CanDeleteRow(null, true));                               // 未选中
        Assert.True(ProjectFilePanel.CanDeleteRow(Vm(FileDomain.Managed), true));
        Assert.False(ProjectFilePanel.CanDeleteRow(Vm(FileDomain.Managed), false));
        Assert.False(ProjectFilePanel.CanDeleteRow(Vm(FileDomain.Chat), true));                // 聊天行只读
    }

    [Fact(DisplayName = "TC-PFDOM-03 上传门控：聊天域不可上传，即使有权限")]
    public void CanUploadHere_Rule()
    {
        Assert.True(ProjectFilePanel.CanUploadHere(true, FileDomain.Managed));
        Assert.False(ProjectFilePanel.CanUploadHere(false, FileDomain.Managed));
        Assert.False(ProjectFilePanel.CanUploadHere(true, FileDomain.Chat));
    }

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

同时把 `ProjectChatFileRowsTests.cs` 的 TC-PCROWS-03 中历史探针删掉——「histName/histId/插入 FileManagement 探针的 using 块（187-199 行）/finally 里的 histId 清理（226-230 行）」全删，断言区改为：

```csharp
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
                        Status = ((TextBlock)panel.FindName("StatusText")).Text,
                    };
                });

                Assert.True(state.ChatRow, "聊天行来自数据库，不应因文件服务停机而消失");
                Assert.Equal(0, state.ManagedCount);
                Assert.Contains("文件服务未连接", state.Status);
```

（用例 DisplayName 改为 `TC-PCROWS-03 FileServer 停机：管理行清空但聊天行仍在（来自 DB）` 不变。）

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~ProjectFileDomainTests|FullyQualifiedName~ProjectChatFileRowsTests" --nologo -v q`
Expected: 编译失败（`FileDomain.Historical` 不存在——先改测试制造红灯是本任务的意图）。

- [ ] **Step 3: 退役 ProjectFilePanel 历史域**

对 `QQCPA/Controls/ProjectFilePanel.xaml.cs` 做以下精确修改（行号为 2026-10-04 现状，按锚点找）：

1. `:21` 枚举改为 `public enum FileDomain { Managed, Chat }`
2. `:38-39` 删除 `FilePanelItemVm.FullPath` 属性及其注释；`:42` 删除 `IsHistorical` 属性
3. `:62` 删除 `_historical` 字段
4. `:124` 删除 `LoadHistorical();` 调用
5. `:179-194` 删除 `LoadHistorical()` 方法
6. `:235-243` `AddRootLocalRows` 删掉 `foreach (var h in _historical) _items.Add(VmFromHistorical(h));`（保留聊天行循环与根层判断）
7. `:249` 改为 `public static bool CanDownloadRow(FilePanelItemVm? vm) => vm is not null;`
8. `:330-334` `FileGridView_RowDoubleClick` 删除 `else if (vm.Domain == FileDomain.Historical) { OpenHistorical(vm); }` 分支（保留文件夹下钻与下载分支）
9. `:340-353` 删除 `OpenHistorical` 方法
10. `:622` `DownloadBtn_Click` 删除 `if (vm.Domain == FileDomain.Historical) return;` 行
11. `:764-774` 删除 `VmFromHistorical` 方法

删除文件：

```bash
git rm QQCPA/Services/ProjectHistoricalFiles.cs QQCPA.UITests/ProjectHistoricalFilesTests.cs
```

- [ ] **Step 4: 构建并跑面板相关测试**

Run:
```bash
dotnet build QQCPA.sln --nologo -v q
dotnet test QQCPA.UITests --filter "FullyQualifiedName~ProjectFileDomainTests|FullyQualifiedName~ProjectChatFileRowsTests|FullyQualifiedName~ProjectFilePanelRenderTests|FullyQualifiedName~ProjectFileManageE2ETests|FullyQualifiedName~ProjectWindowFilePanelTests" --nologo -v q
```
Expected: 全部 PASS 或与基线一致（若其他面板测试引用了已删成员，按编译错误就地同步更新——它们都在本任务提交里）。

- [ ] **Step 5: Commit**

```bash
git add -A QQCPA/Controls/ProjectFilePanel.xaml.cs QQCPA/Services/ProjectHistoricalFiles.cs QQCPA.UITests/ProjectHistoricalFilesTests.cs QQCPA.UITests/ProjectFileDomainTests.cs QQCPA.UITests/ProjectChatFileRowsTests.cs
git commit -m "refactor(project-file): 历史域退役——迁移后老文件即管理域一等公民（spec 2026-10-04 §7）"
```

---

### Task 10: 样例迁移实跑 + 端到端验证

**Files:** 无代码改动（操作验证任务；发现问题回补到对应任务）

**Interfaces:**
- Consumes: Task 5 CLI、Task 1/2 通道、Task 6/7/8 UI

- [ ] **Step 1: 实跑迁移（本机样例 + 真库）**

```bash
dotnet build QQCPA.sln --nologo -v q       # FileServer 停机状态
dotnet run --project QQCPA.MigrationTool --no-build -- migrate-project --report mr-project.csv
dotnet run --project QQCPA.MigrationTool --no-build -- migrate-knowledge --report mr-knowledge.csv
dotnet run --project QQCPA.MigrationTool --no-build -- migrate-legacy --report mr-legacy.csv
dotnet run --project QQCPA.MigrationTool --no-build -- verify --report mr-verify.csv
echo exit=$?
```

Expected（基于 2026-10-03 样例盘点）：
- migrate-project：新拷 11（Base\47834 → 1；Report\53696 → 7 落 `48954/历史文件/报告信息 # 53696/`；ReportModification\2333 → 3 落其项目 `历史文件/报告修改 # 2333/`），失败 0
- migrate-knowledge：新拷 21；一致性报告打印两个方向的缺失计数（样例与库本就同源，理论均为 0 或个位数——以 CSV 为准人工过目）
- migrate-legacy：新拷 3（Finance 发票）
- verify：`校验通过`，exit=0

- [ ] **Step 2: 抽查落点**

```bash
ls "C:/QQCPA_ProjectFiles/47834/历史文件/基本信息/"
ls "C:/QQCPA_ProjectFiles/48954/历史文件/报告信息 # 53696/"
ls "C:/QQCPA_Files/Knowledge/Share/"
ls "C:/QQCPA_LegacyFiles/Finance/Invoice/75809/"
```
Expected: 分别为 .wdkb 底稿 1 个、审计报告 7 个、中文目录树、数电发票三件套。

- [ ] **Step 3: 端到端（FileServer + 后端测试 + 手工冒烟）**

```bash
# 后台启动 FileServer，等 /healthz
dotnet run --project QQCPA.FileServer --no-build &
curl -s http://localhost:5000/healthz
dotnet test QQCPA.UITests --no-build --nologo -v q 2>&1 | tail -5
```
Expected: 全量套件与 Task 1 记录的基线一致（无新增失败）。

手工冒烟（本机 UIA 无法自动化折叠容器，按记忆里的限制走人工核对）：
1. 启动 QQCPA.exe（测试账号 liujw），知识管理 → 文件搜索：三 Tab 出现；搜索 Tab 查到老记录并双击下载成功（FTP）；共享 Tab 浏览中文目录树、双击下载一个 jpg。
2. 上传 Tab：选一个字典节点上传小文件 → 列表出现、搜索 Tab 能查到；上传一个含子目录的文件夹 → 树上出现对应层级节点。
3. 项目 48954 打开 ProjectWindow → 文件管理面板出现 `历史文件` 文件夹 → 双击下钻 → `报告信息 # 53696` 里 7 个报告可见、可下载。
4. 拖一个文件到共享 Tab → 上传成功、刷新可见、搜索 Tab 可查。

- [ ] **Step 4: 收尾提交（CSV 清单不入库，加 .gitignore 行）**

```bash
grep -q '^mr-.*\.csv' .gitignore || echo 'mr-*.csv' >> .gitignore
git add .gitignore
git commit -m "chore(migration): 忽略迁移清单 CSV"
```

---

## 计划自检记录（writing-plans Self-Review）

1. **Spec 覆盖**：§3 存储布局→Task 3/4/5；§4 迁移工具→Task 3/4/5/10；§5 FileServer→Task 1；§6.1 上传 Tab→Task 6；§6.2 共享 Tab→Task 7；§2 三 Tab→Task 8；§7 历史域退役→Task 9；§8 错误处理→Task 1(409/400)/4(单文件容错)/6(先传文件后落记录)；§9 测试→各任务 Steps + Task 10。无缺口。
2. **占位符**：Task 5 Program.cs 的 `outcome = outcome;` 自赋值已在文中明确要求整理掉；Task 7 XAML 的 StatusPanel 布局冲突给了确定性处理指令；Task 1 测试的假 handler status 分支在 Task 2 Step 3 末尾修正。无 TBD。
3. **类型一致性**：`KnowledgeFileService`（Task 2）被 Task 6/7 以 `UploadFileAsync/GetExistingAsync/ListFolderFilesAsync/DownloadToFileAsync` 消费，签名一致；`KnowledgeFileRecords`（Task 6）三个方法在 Task 7 消费一致；`ProjectPathResolver/ProjectLookup/IdempotentCopier` 在 Task 5 消费一致；`FileDomain` 两值枚举与 Task 9 测试一致。

