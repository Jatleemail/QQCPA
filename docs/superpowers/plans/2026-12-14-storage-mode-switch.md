# 文件存储开关（Cos / Local）实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 用 FileServer 目录下的 `storage.json` 一个开关，让整个系统在腾讯云 COS 与部署服务器本地盘之间切换文件存储；老服务器 `Upload`（约 1.2TB）按开关迁移到所选后端。

**Architecture:** FileServer 是唯一存储决策点：`Storage:Mode=Cos` 保持现有 COS 双写，`Local` 走已有的本地分支并补本地下载/Range；客户端与 QQCPA.Server 零改动。迁移工具复用 `KeyMapper` 生成同一套逻辑键（`QQCPA/...`），由 `IBlobSink` 的实现写到 COS 或本地根；`sync` 子命令负责以后在两种形态之间整体搬迁。

**Tech Stack:** .NET 9（FileServer/CosMigrator `net9.0`，UITests `net9.0-windows`）、ASP.NET Core Minimal API、xUnit 2.9.3、Tencent.QCloud.Cos.Sdk 5.4.51、PowerShell 5.1。

**Spec:** `docs/superpowers/specs/2026-12-14-storage-mode-switch-design.md`

## Global Constraints

- 不修改 WPF 客户端与 QQCPA.Server 的任何代码；开关只作用于 FileServer 与迁移工具。
- COS 密钥只出现在 `QQCPA.FileServer/appsettings.local.json`；日志、报告、提交内容不回显密钥。
- `storage.json` 用 UTF-8 **无 BOM**；仓库里的 PowerShell 脚本用 UTF-8 **带 BOM**（中文注释，见 `database/migration/full/tools/Set-Utf8Bom.ps1`）。
- FileServer 运行时会锁住自身 exe：构建/发布前先停 `QQCPA.FileServer` 进程与服务。
- 跑聊天后端测试前不能有 `QQCPA.exe` 在跑。
- COS 相关测试使用 `QQCPA/_test/` 专用前缀并在 finally 清理；无凭据时跳过（沿用 `CosTestConfig.CreateStorage()` 的约定）。
- 本地文件测试一律使用 `Path.GetTempPath()` 下的临时根，不碰 `C:/QQCPA_*` 生产目录。
- `QQCPA.UITests` 未开启 ImplicitUsings：新测试文件按现有风格显式写 `using System; using System.IO; using System.Linq; using System.Threading; using System.Threading.Tasks;` 等。
- 每个任务结束提交一次；提交信息末尾加 `Co-Authored-By: Claude Code <noreply@anthropic.com>`。

## Review Focus

按“最可能咬到使用者”的顺序：

1. **Local 模式无 COS 密钥必须能启动**：`storage.json` 写成 `Local` 但 `appsettings.local.json` 没有 `Cos:SecretId/SecretKey` 时，FileServer 不能像现在这样启动即抛异常。测试归属：Task 1/2。
2. **Local 上传落盘失败不能返回成功**：`CompleteCore` 的本地 `File.Move` 是主写入，失败必须让 `/complete` 报错；不能沿用 COS 灾备副本“记日志后成功”的语义。测试归属：Task 3。
3. **Local 的 Range 必须只返回请求的字节**：返回一个定位到 `first` 的完整 `FileStream` 时，端点若直接 `CopyToAsync` 会多写，客户端断点续传会写坏文件。测试归属：Task 2。
4. **迁移不能静默丢文件**：根下散置文件、未知分支、`_temp`、`..`/盘符、Windows 长路径/大小写冲突都要有明确状态（copied/skipped/failed/report-only），不能既不报错也不落盘。测试归属：Task 4/5/8。
5. **重发布后开关和根不能被冲掉**：`storage.json` 不进 publish 输出；FileServer 与迁移工具读同一份文件；否则生产根会退回 `C:/QQCPA_*` 或迁移写错目录。测试归属：Task 1/9/10。

---

## Phase 1：FileServer 双后端

### Task 1: `storage.json` 开关与根解析

**Files:**
- Create: `QQCPA.FileServer/StorageSettings.cs`
- Modify: `QQCPA.FileServer/Program.cs`（顶部配置与 `/healthz`；本任务仍保留 COS 必选，Task 2 再放开）
- Create: `QQCPA.UITests/StorageSettingsTests.cs`
- Modify: `QQCPA.UITests/QQCPA.UITests.csproj`（加 `<FrameworkReference Include="Microsoft.AspNetCore.App" />`）

**Interfaces:**
- Produces:
  - `public enum StorageMode { Cos, Local }`
  - `public sealed record StorageSettings(StorageMode Mode, string ChatRoot, string ProjectFilesRoot, string KnowledgeRoot, string LegacyRoot)`
  - `public static StorageSettings Load(IConfiguration configuration)`

- [ ] **Step 1: Write the failing tests**

先在 `QQCPA.UITests/QQCPA.UITests.csproj` 的 `<ItemGroup>` 里加 `<FrameworkReference Include="Microsoft.AspNetCore.App" />`（`IConfiguration` 与 Task 2 的 `HttpContext` 测试都需要）。然后创建 `QQCPA.UITests/StorageSettingsTests.cs`：

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Configuration;
using QQCPA.FileServer;
using Xunit;

public class StorageSettingsTests
{
    private static StorageSettings Load(params (string Key, string Value)[] values)
    {
        var dict = values.ToDictionary(v => v.Key, v => (string?)v.Value, StringComparer.OrdinalIgnoreCase);
        var config = new ConfigurationBuilder().AddInMemoryCollection(dict).Build();
        return StorageSettings.Load(config);
    }

    [Fact] public void MissingMode_DefaultsToCos() => Assert.Equal(StorageMode.Cos, Load().Mode);
    [Fact] public void Local_IsCaseInsensitive() => Assert.Equal(StorageMode.Local, Load(("Storage:Mode", "local")).Mode);
    [Fact] public void InvalidMode_Throws()
        => Assert.Throws<InvalidOperationException>(() => Load(("Storage:Mode", "S3")));

    [Fact]
    public void Roots_DefaultToCurrentPaths()
    {
        var s = Load();
        Assert.Equal(@"C:\QQCPA_ChatFiles", s.ChatRoot);
        Assert.Equal(@"C:\QQCPA_ProjectFiles", s.ProjectFilesRoot);
        Assert.Equal(@"C:\QQCPA_Files", s.KnowledgeRoot);
        Assert.Equal(@"C:\QQCPA_LegacyFiles", s.LegacyRoot);
    }

    [Fact]
    public void KnowledgeRoot_DefaultsToFtpRoot()
        => Assert.Equal(@"D:\Files", Load(("FtpServer:RootPath", @"D:\Files")).KnowledgeRoot);

    [Fact]
    public void StorageJson_OverridesRoots()
    {
        var s = Load(
            ("Storage:Mode", "Local"),
            ("Storage:LegacyRoot", @"D:\Legacy"),
            ("FtpServer:RootPath", @"D:\Files"),
            ("Knowledge:RootPath", @"D:\Knowledge"),
            ("ProjectFiles:RootPath", @"D:\Projects"),
            ("Chat:RootPath", @"D:\Chat"));
        Assert.Equal(StorageMode.Local, s.Mode);
        Assert.Equal(@"D:\Chat", s.ChatRoot);
        Assert.Equal(@"D:\Projects", s.ProjectFilesRoot);
        Assert.Equal(@"D:\Knowledge", s.KnowledgeRoot);
        Assert.Equal(@"D:\Legacy", s.LegacyRoot);
    }
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~StorageSettingsTests`
Expected: FAIL（`StorageSettings` 不存在）。

- [ ] **Step 3: Implement `StorageSettings`**

`QQCPA.FileServer/StorageSettings.cs`：`Load` 读 `Storage:Mode`（默认 `Cos`，`Enum.TryParse` 忽略大小写），非法值抛 `InvalidOperationException`，消息含允许值 `Cos`/`Local`；根按以下键读取并给默认值：`Chat:RootPath`、`ProjectFiles:RootPath`、`Knowledge:RootPath`（回退 `FtpServer:RootPath`）、`Storage:LegacyRoot`。

- [ ] **Step 4: Wire Program.cs**

在 `builder.Configuration.AddJsonFile("appsettings.local.json", ...)` 之后加：

```csharp
builder.Configuration.AddJsonFile("storage.json", optional: true, reloadOnChange: false);
var storage = StorageSettings.Load(builder.Configuration);
```

把 `chatRoot`、`projectFilesRoot`、`knowledgeRoot` 的读取改为 `storage.ChatRoot` 等；`/healthz` 改为：

```csharp
app.MapGet("/healthz", () => Results.Ok(new { status = "ok", storage = storage.Mode.ToString() }));
```

启动日志打印 `存储模式={storage.Mode}`。

- [ ] **Step 5: Run tests to verify they pass**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~StorageSettingsTests`
Expected: PASS（6 个用例）。

- [ ] **Step 6: Commit**

```bash
git add QQCPA.FileServer/StorageSettings.cs QQCPA.FileServer/Program.cs QQCPA.UITests/StorageSettingsTests.cs QQCPA.UITests/QQCPA.UITests.csproj
git commit -m "feat(fileserver): 读取 storage.json 存储开关与根覆盖" -m "Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 2: Local 模式启动、本地读取与 Range 下载

**Files:**
- Modify: `QQCPA.FileServer/Program.cs`（COS 改为条件构造；用 `FileDownloadResponder`）
- Modify: `QQCPA.FileServer/ChatUploadService.cs`（本地 size/open）
- Create: `QQCPA.FileServer/FileDownloadResponder.cs`
- Create: `QQCPA.UITests/LocalFileReadTests.cs`

**Interfaces:**
- Consumes: `StorageSettings`（Task 1）、`CosOpenReadResult`（现有）
- Produces:
  - `public static class FileDownloadResponder`
  - `public static Task<IResult> SendAsync(HttpContext ctx, string rel, Func<Task<long?>> getSize, Func<Task<CosOpenReadResult?>> openFull, Func<long, long, Task<CosOpenReadResult?>> openRange)`
  - `public static bool TryParseSingleRange(string? header, out long from, out long? to)`
  - `ChatUploadService` 的现有 `GetFileSizeAsync`/`OpenReadAsync` 重载在 `_cos == null` 时走本地分支（签名不变）。

- [ ] **Step 1: Write the failing tests**

`QQCPA.UITests/LocalFileReadTests.cs` 至少包含：

```csharp
[Fact] public void LocalService_GetFileSize_ReturnsLength()
[Fact] public void LocalService_OpenRead_Full_ReturnsAllBytes()
[Fact] public void LocalService_OpenRead_Range_StartsAtFirst()   // 只读 end-first+1 字节，断言内容
[Fact] public async Task Responder_Full_Returns200AndAllBytes()
[Fact] public async Task Responder_Range_Returns206AndExactBytes() // Content-Range: bytes 2-4/6
[Fact] public async Task Responder_RangeStartBeyondLength_Returns416()
[Fact] public async Task Responder_Missing_Returns404()
```

服务测试用单参 `new ChatUploadService(tempRoot)`；响应测试用 `DefaultHttpContext` + `Response.Body = new MemoryStream()`，`openFull` 返回 `new CosOpenReadResult(new MemoryStream(bytes), bytes.Length)`，调用 `SendAsync` 后断言状态码/头/字节。

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~LocalFileReadTests`
Expected: FAIL（`FileDownloadResponder` 不存在；本地分支返回 null）。

- [ ] **Step 3: Implement `FileDownloadResponder`**

把 `Program.cs` 的 `SendCosFileAsync` + `TryParseSingleRange` 原样搬到新文件，改名 `SendAsync`；去掉重复的 `if (opened is null) return Results.NotFound();`；流拷贝改为“精确长度”：

```csharp
var copyBytes = hasRange ? end - start + 1 : length;
await CopyExactlyAsync(opened.Stream, ctx.Response.Body, copyBytes);
```

`CopyExactlyAsync` 循环读最多 `count` 字节；`opened.Stream` 不足 `count` 时按实际写入（COS 端不会发生；本地端由服务保证长度）。

- [ ] **Step 4: Implement local reads in `ChatUploadService`**

在 6 个公开重载（项目域/知识库域的 `GetFileSizeAsync`、`OpenReadAsync` 全量/带 Range）里先判 `_cos is null`：

- `GetFileSizeAsync`：`File.Exists(full)` → `new FileInfo(full).Length`，否则 `null`。
- `OpenReadAsync`：文件不存在 → `null`；`length`；`first >= length` → `null`；`end = last < 0 || last >= length ? length - 1 : last`；`new FileStream(full, Open, Read, Read, 81920, useAsync: true)` 并 `Seek(first, Begin)`；返回 `new CosOpenReadResult(fs, length)`。
- 私有助手：`private static CosOpenReadResult? OpenReadLocal(string fullPath, long first, long last)`。

- [ ] **Step 5: Make Program.cs select the backend**

```csharp
ICosStorage? cosStorage = null;
if (storage.Mode == StorageMode.Cos)
{
    // 现有 bucket/region/secret 读取与校验保持不变
    cosStorage = new CosStorageService(cosBucket, cosRegion, cosSecretId, cosSecretKey);
}

ChatUploadService Make(string root, string baseKey) => cosStorage is null
    ? new ChatUploadService(root)
    : new ChatUploadService(root, cosStorage, baseKey);

var chatSvc = Make(storage.ChatRoot, "QQCPA/Chat");
var projectSvc = Make(storage.ProjectFilesRoot, "QQCPA/ProjectFiles");
var knowledgeSvc = Make(storage.KnowledgeRoot, "QQCPA");
```

把 `MapFileTransferEndpoints`/`MapKnowledgeEndpoints` 的下载调用从 `SendCosFileAsync` 改为 `FileDownloadResponder.SendAsync`。

- [ ] **Step 6: Run tests to verify they pass**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~LocalFileReadTests`
Expected: PASS。

- [ ] **Step 7: Build the FileServer**

先停本地 `QQCPA.FileServer` 进程，再运行：`dotnet build QQCPA.FileServer/QQCPA.FileServer.csproj`
Expected: Build succeeded。

- [ ] **Step 8: Commit**

```bash
git add QQCPA.FileServer/Program.cs QQCPA.FileServer/ChatUploadService.cs QQCPA.FileServer/FileDownloadResponder.cs QQCPA.UITests/LocalFileReadTests.cs
git commit -m "feat(fileserver): Local 模式启动与本地 Range 下载" -m "Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 3: Local 上传落盘失败必须报错

**Files:**
- Modify: `QQCPA.FileServer/ChatUploadService.cs`（`CompleteCore` 的 catch）
- Create: `QQCPA.UITests/LocalFileCompleteTests.cs`

**Interfaces:**
- Consumes: `ChatUploadService` 单参构造（Task 2）
- Produces: `CompleteCore` 在 `_cos == null` 时把 `IOException`/`UnauthorizedAccessException` 原样抛出；COS 模式仍只记日志。

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void LocalComplete_MovesTempToFinal()          // Init→AppendChunk→Complete，断言目标文件存在且内容一致
[Fact] public void LocalComplete_MoveFailure_Throws()        // 在 {root}/{projectId} 先建一个同名文件，使 Directory.CreateDirectory 失败
[Fact] public void LocalKnowledgeComplete_Moves()            // 知识库重载，Knowledge/File/ServiceSystem/1/a.txt
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~LocalFileCompleteTests`
Expected: `LocalComplete_MoveFailure_Throws` FAIL（当前吞掉异常并返回成功）。

- [ ] **Step 3: Implement the rethrow**

在 `CompleteCore` 的 `catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)` 第一行加：

```csharp
if (_cos is null || _cosBaseKey is null) throw; // Local：主写入失败，必须让 /complete 报错
```

其余 COS 分支保持现状（记日志、尽力清理 .part）。

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~LocalFileCompleteTests`
Expected: PASS。

- [ ] **Step 5: Commit**

```bash
git add QQCPA.FileServer/ChatUploadService.cs QQCPA.UITests/LocalFileCompleteTests.cs
git commit -m "fix(fileserver): Local 模式上传落盘失败不再静默成功" -m "Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Phase 2：老文件迁移工具

### Task 4: 逻辑键 ↔ 本地路径映射 + 本地 Blob Sink

**Files:**
- Create: `QQCPA.FileServer/StoragePaths.cs`
- Create: `QQCPA.CosMigrator/IBlobSink.cs`
- Create: `QQCPA.CosMigrator/LocalBlobSink.cs`
- Create: `QQCPA.UITests/StoragePathsTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record StorageRoots(string ChatRoot, string ProjectFilesRoot, string KnowledgeRoot, string LegacyRoot)`
  - `public static class StoragePaths { public const string Prefix = "QQCPA"; public static bool TryToLocalPath(string logicalKey, StorageRoots roots, out string path); public static string ToLocalPath(string logicalKey, StorageRoots roots); }`
  - `public interface IBlobSink { Task<bool> ExistsEqualAsync(string key, long size, CancellationToken ct); Task PutFileAsync(string key, string sourcePath, CancellationToken ct); Task PutStreamAsync(string key, Stream content, CancellationToken ct); Task CreateDirectoryAsync(string key, CancellationToken ct); bool SupportsMove { get; } Task MoveFileAsync(string key, string sourcePath, CancellationToken ct); }`
  - `public sealed class LocalBlobSink : IBlobSink { public LocalBlobSink(StorageRoots roots); }`

- [ ] **Step 1: Write the failing tests**

`QQCPA.UITests/StoragePathsTests.cs`：

```csharp
private static readonly StorageRoots Roots = new(
    Path.Combine(Path.GetTempPath(), "r-chat"),
    Path.Combine(Path.GetTempPath(), "r-proj"),
    Path.Combine(Path.GetTempPath(), "r-know"),
    Path.Combine(Path.GetTempPath(), "r-legacy"));

[Theory]
[InlineData("QQCPA/ProjectFiles/1/历史文件/基本信息/a.txt", "r-proj")]
[InlineData("QQCPA/Chat/1/a.txt", "r-chat")]
[InlineData("QQCPA/Legacy/BBS/1/a.jpg", "r-legacy")]
[InlineData("QQCPA/Knowledge/File/ServiceSystem/1/a.doc", "r-know")]
[InlineData("QQCPA/MyFiles/7/a.txt", "r-know")]
[InlineData("QQCPA/Customer/Cust1/a.pdf", "r-know")]
public void MapsKnownPrefixes(string key, string rootName)
{
    Assert.True(StoragePaths.TryToLocalPath(key, Roots, out var path));
    Assert.StartsWith(Path.Combine(Path.GetTempPath(), rootName), path, StringComparison.OrdinalIgnoreCase);
}

[Fact] public void UnknownPrefix_ReturnsFalse()
[Fact] public void ParentTraversal_ReturnsFalse()          // QQCPA/ProjectFiles/../evil
[Fact] public void LocalBlobSink_PutExistsMove_Works()     // PutFile → ExistsEqual → MoveFile（同卷，源消失）
[Fact] public void LocalBlobSink_CreateDirectory_Works()
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~StoragePathsTests`
Expected: FAIL（类型不存在）。

- [ ] **Step 3: Implement `StoragePaths`**

`QQCPA.FileServer/StoragePaths.cs`：把逻辑键按 `/` 分段，拒绝空键、`..`、`.`、含 `\0`、首段盘符、绝对路径；按第 2 节的前缀映射到根；用 `Path.GetFullPath` 做包含性校验（结果必须等于根或以 `根 + 分隔符` 开头）。`ToLocalPath` 在 `TryToLocalPath` 返回 false 时抛 `ArgumentException`。

- [ ] **Step 4: Implement `IBlobSink` + `LocalBlobSink`**

`LocalBlobSink`：
- `ExistsEqualAsync`：目标存在且长度相等。
- `PutFileAsync`：`Directory.CreateDirectory(父目录)`，`File.Copy(sourcePath, dest, overwrite: true)`。
- `PutStreamAsync`：创建父目录，写文件。
- `CreateDirectoryAsync`：`Directory.CreateDirectory`。
- `SupportsMove = true`。
- `MoveFileAsync`：同卷 `File.Move(src, dest, true)`；跨卷（`Path.GetPathRoot` 不同）改为 `File.Copy` → 校验长度 → `File.Delete(src)`；校验失败抛 `IOException` 且不删源。

- [ ] **Step 5: Run tests to verify they pass**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~StoragePathsTests`
Expected: PASS。

- [ ] **Step 6: Commit**

```bash
git add QQCPA.FileServer/StoragePaths.cs QQCPA.CosMigrator/IBlobSink.cs QQCPA.CosMigrator/LocalBlobSink.cs QQCPA.UITests/StoragePathsTests.cs
git commit -m "feat(migrator): 逻辑键到本地根的映射与本地 sink" -m "Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 5: 老 Upload → 本地导入器

**Files:**
- Create: `QQCPA.CosMigrator/SafeFileWalker.cs`
- Create: `QQCPA.CosMigrator/LegacyImporter.cs`
- Create: `QQCPA.UITests/LegacyImporterTests.cs`

**Interfaces:**
- Consumes: `IBlobSink`（Task 4）、`KeyMapper.Map`（现有）
- Produces:
  - `public static class SafeFileWalker { public static IEnumerable<(string FullPath, string RelativePath)> Enumerate(string root, Action<string, Exception>? onError = null); }`
  - `public sealed record LegacyImportRequest(string SourceRoot, bool IncludeRoot, bool DryRun, bool Move, int Concurrency)`
  - `public sealed record LegacyImportSummary(int Total, int Copied, int Skipped, int Failed, int ReportOnly, long TotalBytes)`
  - `public sealed class LegacyImporter { public LegacyImporter(IBlobSink sink, Func<int,bool> projectExists, Func<int,int?> reportToProject, Func<int,int?> signReportToReport, TextWriter report, Func<string,string>? describeDbRef = null); public Task<LegacyImportSummary> RunAsync(LegacyImportRequest request, CancellationToken ct); }`

- [ ] **Step 1: Write the failing tests**

`QQCPA.UITests/LegacyImporterTests.cs` 用一个临时 `sourceRoot` 和 `LocalBlobSink`，构造假委托：`id == 1` 的项目存在，报告 10→项目 1，签署 20→报告 10。

```csharp
[Fact] public async Task ProjectBranch_MapsToHistoryFolder()   // Project/Project/Base/1/a.txt → ProjectFiles/1/历史文件/基本信息/a.txt
[Fact] public async Task Knowledge_MapsToKnowledgeRoot()       // Knowledge/File/ServiceSystem/1/b.doc
[Fact] public async Task OtherBranches_GoToLegacy()            // Customer/Cust1/c.pdf → Legacy/Customer/Cust1/c.pdf
[Fact] public async Task RootFile_GoesToLegacyRoot()           // loose.txt → Legacy/_root/loose.txt（IncludeRoot=true）
[Fact] public async Task Orphan_GoesToOrphanFolder()           // Project/Project/Base/999/x → ProjectFiles/_orphan/Base/999/x
[Fact] public async Task SameSizeTarget_IsSkipped()
[Fact] public async Task Move_RemovesSource()
[Fact] public async Task DryRun_WritesNothing_AndReportsTargetStatus()
[Fact] public async Task Report_HasExpectedStatuses()          // CSV 含 copied/skipped/legacy-target/orphan-target/report-only
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~LegacyImporterTests`
Expected: FAIL（`LegacyImporter` 不存在）。

- [ ] **Step 3: Implement `LegacyImporter`**

- 枚举：用 `SafeFileWalker.Enumerate(sourceRoot, onError)` 逐目录递归；每个目录的 `EnumerateFiles`/`EnumerateDirectories` 单独 `try/catch`，不可访问的目录通过 `onError` 写成 `failed` 行并继续，不能用一次性 `RecurseSubdirectories`（一个不可访问目录会中断整批）。相对路径转 `/`。
- 映射：`KeyMapper.Map("Upload", "QQCPA", "Upload/" + rel, projectExists, reportToProject, signReportToReport, request.IncludeRoot)`。
- `target is null` → `report-only`；`DryRun` → 不调用 sink，只按 `target.Status` 计数并写报告。
- 存在且等长 → `skipped`；否则 `request.Move && sink.SupportsMove ? MoveFileAsync : PutFileAsync`。
- 每个文件独立 `try/catch`，失败记 `failed` 并继续；`TotalBytes` 累加文件长度。
- CSV 表头 `SourcePath,DestKey,Size,Status,DbRef,Error`；`DbRef` 传 `describeDbRef?.Invoke("Upload/" + rel) ?? "none"`（本任务默认 none；Task 9 接入真实索引）。`Status`：dry-run 写 `target.Status`（`copied-target`/`orphan-target`/`legacy-target`/`report-only`），执行模式写 `copied`/`skipped`/`failed`/`report-only`。
- 并发：`Parallel.ForEachAsync`，`MaxDegreeOfParallelism = request.Concurrency`；报告写入加锁。

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~LegacyImporterTests`
Expected: PASS。

- [ ] **Step 5: Commit**

```bash
git add QQCPA.CosMigrator/SafeFileWalker.cs QQCPA.CosMigrator/LegacyImporter.cs QQCPA.UITests/LegacyImporterTests.cs
git commit -m "feat(migrator): 老 Upload 到本地根的幂等导入" -m "Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 6: 老 Upload → COS 导入

**Files:**
- Create: `QQCPA.CosMigrator/CosBlobSink.cs`
- Create: `QQCPA.UITests/FakeCosStorage.cs`
- Create: `QQCPA.UITests/CosBlobSinkTests.cs`

**Interfaces:**
- Consumes: `IBlobSink`（Task 4）、`ICosStorage`（现有）、`LegacyImporter`（Task 5）
- Produces:
  - `public sealed class CosBlobSink : IBlobSink { public CosBlobSink(ICosStorage cos, string destPrefix = "QQCPA", long maxObjectBytes = 5L * 1024 * 1024 * 1024); }`

- [ ] **Step 1: Write the failing tests**

`FakeCosStorage` 用 `Dictionary<string, byte[]>` 实现 `ICosStorage`（Put/Get/Head/List/Delete/Copy 的最小语义），`HeadObjectAsync` 返回 `new CosObjectHead(bytes.Length, DateTime.UtcNow)`，`ListAsync` 支持前缀过滤。

```csharp
[Fact] public async Task PutFile_StoresUnderPrefixedKey()      // key = QQCPA/ProjectFiles/1/...
[Fact] public async Task ExistsEqual_UsesHeadSize()
[Fact] public async Task CreateDirectory_WritesTrailingSlashMarker()
[Fact] public async Task Oversize_Throws()                     // maxObjectBytes=3，4 字节文件
[Fact] public async Task Move_IsNotSupported()
[Fact] public async Task Importer_WithCosSink_WritesExpectedKeys()
[Fact] public async Task RealCos_PutExistsDelete_RoundTrip()   // 用 CosTestConfig.CreateStorage()；无凭据时跳过
```

`RealCos_PutExistsDelete_RoundTrip` 用 `destPrefix = "QQCPA/_test/legacy"`，写一个临时文件、`ExistsEqualAsync` 为 true、最后 `DeletePrefixAsync` 清理，验证真实 `CosStorageService` 路径。

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~CosBlobSinkTests`
Expected: FAIL（`CosBlobSink` 不存在）。

- [ ] **Step 3: Implement `CosBlobSink`**

- 键：`$"{destPrefix.TrimEnd('/')}/{key}"`。
- `ExistsEqualAsync`：`HeadObjectAsync` 非空且 `Size == size`。
- `PutFileAsync`：长度 > `maxObjectBytes` 抛 `InvalidOperationException`（消息含文件名与上限）；`File.OpenRead` → `PutObjectAsync`。
- `PutStreamAsync` → `PutObjectAsync`。
- `CreateDirectoryAsync` → `PutObjectAsync(key + "/", new MemoryStream())`。
- `SupportsMove = false`；`MoveFileAsync` 抛 `NotSupportedException`。

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~CosBlobSinkTests`
Expected: PASS（无 COS 凭据时 `RealCos_PutExistsDelete_RoundTrip` 跳过）。

- [ ] **Step 5: Commit**

```bash
git add QQCPA.CosMigrator/CosBlobSink.cs QQCPA.UITests/FakeCosStorage.cs QQCPA.UITests/CosBlobSinkTests.cs
git commit -m "feat(migrator): 老 Upload 到 COS 的 sink 与超限保护" -m "Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 7: 双候选键对账 + 已知缺口

**Files:**
- Modify: `QQCPA.CosMigrator/DbReferences.cs`（加 `RuntimeLogicalKey`）
- Create: `QQCPA.CosMigrator/Reconciler.cs`
- Create: `QQCPA.UITests/ReconcilerTests.cs`

**Interfaces:**
- Produces:
  - `public static class DbPathRules { public static string? RuntimeLogicalKey(string relativePath); }`（加在现有 `DbPathRules` 上）
  - `public sealed record DbRecordRef(string RecordType, string SourceKey, string ImportDestKey, string? RuntimeKey, string DisplayId)`
  - `public sealed record ReconcileSummary(int Checked, int Verified, int KnownGap, int Missing, int Unmappable)`
  - `public sealed class Reconciler { public Reconciler(Func<string, Task<bool>> exists); public Task<ReconcileSummary> RunAsync(IReadOnlyList<DbRecordRef> records, IReadOnlySet<string> knownGaps, TextWriter report, CancellationToken ct); }`

- [ ] **Step 1: Write the failing tests**

```csharp
[Theory]
[InlineData("Knowledge/File/ServiceSystem/1/a.doc", "Knowledge/File/ServiceSystem/1/a.doc")]
[InlineData("MyFiles/7/a.txt", "MyFiles/7/a.txt")]
[InlineData("Customer/Cust1/a.pdf", "Customer/Cust1/a.pdf")]
[InlineData("BBS/14339/a.jpg", "Legacy/BBS/14339/a.jpg")]
[InlineData("System/x/a.txt", "Legacy/System/x/a.txt")]
public void RuntimeKey_MapsKnownPrefixes(string rel, string expected)
    => Assert.Equal(expected, DbPathRules.RuntimeLogicalKey(rel));

[Fact] public async Task ImportKeyMissing_RuntimeKeyPresent_IsVerified()
[Fact] public async Task BothKeysMissing_IsMissing()
[Fact] public async Task KnownGap_IsNotCountedAsMissing()
[Fact] public async Task NoRuntimeKey_ChecksImportKeyOnly()
[Fact] public async Task Report_ContainsVerifyMissAndKnownGapRows()
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~ReconcilerTests`
Expected: FAIL（`RuntimeLogicalKey` / `Reconciler` 不存在）。

- [ ] **Step 3: Implement `RuntimeLogicalKey`**

放在 `DbPathRules`：
- `Knowledge/`、`MyFiles/`、`Customer/`、`Finance/`、`Personnel/` → 原样。
- `BBS/`、`Personal/`、`PersonalManagement/`、`System/`、`ImportExcel/` → `Legacy/` + 原样。
- 其余 → `null`（调用方只查导入键）。

- [ ] **Step 4: Implement `Reconciler`**

对每条记录：`knownGaps.Contains(SourceKey)` → `known-gap`（不查 exists）；否则先查 `ImportDestKey`（已是 `QQCPA/...` 全键），再查 `RuntimeKey`（相对键，查询前补 `QQCPA/` 前缀），任一 true → `verified`；都 false → `missing`（写 `verify-miss` 行）。`DisplayId` 写入报告第一列。`Checked` 不含已知缺口；`Unmappable` 由调用方单独传入（本类不处理）。

- [ ] **Step 5: Run tests to verify they pass**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~ReconcilerTests`
Expected: PASS。

- [ ] **Step 6: Commit**

```bash
git add QQCPA.CosMigrator/DbReferences.cs QQCPA.CosMigrator/Reconciler.cs QQCPA.UITests/ReconcilerTests.cs
git commit -m "feat(migrator): 双候选键对账与 known-gaps" -m "Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 8: `sync`：Local ↔ COS 整体搬迁

**Files:**
- Create: `QQCPA.CosMigrator/SyncRunner.cs`
- Create: `QQCPA.UITests/SyncRunnerTests.cs`

**Interfaces:**
- Consumes: `StorageRoots`、`IBlobSink`、`ICosStorage`、`FakeCosStorage`、`SafeFileWalker`（Task 5）
- Produces:
  - `public enum SyncDirection { LocalToCos, CosToLocal }`
  - `public sealed record SyncSummary(int Total, int Copied, int Skipped, int Failed)`
  - `public sealed class SyncRunner { public SyncRunner(StorageRoots roots, IBlobSink localSink, IBlobSink cosSink, ICosStorage cos); public Task<SyncSummary> RunLocalToCosAsync(bool includeEmptyDirs, TextWriter report, CancellationToken ct); public Task<SyncSummary> RunCosToLocalAsync(TextWriter report, CancellationToken ct); }`

- [ ] **Step 1: Write the failing tests**

用临时根 + `FakeCosStorage`：

```csharp
[Fact] public async Task LocalToCos_MapsAllFourRoots()          // ProjectFiles/Chat/Knowledge/Legacy
[Fact] public async Task LocalToCos_ExcludesTemp()
[Fact] public async Task LocalToCos_EmptyDir_WritesMarker()
[Fact] public async Task LocalToCos_SameSize_Skips()
[Fact] public async Task CosToLocal_WritesFilesAndMarkers()
[Fact] public async Task CosToLocal_ExcludesTemp()
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~SyncRunnerTests`
Expected: FAIL（`SyncRunner` 不存在）。

- [ ] **Step 3: Implement `SyncRunner`**

`local → cos`：
- 用 `SafeFileWalker.Enumerate` 分别枚举 `ProjectFilesRoot`（键 `QQCPA/ProjectFiles/...`）、`ChatRoot`（`QQCPA/Chat/...`）、`KnowledgeRoot`（`QQCPA/...`）、`LegacyRoot`（`QQCPA/Legacy/...`）；枚举错误写 `failed` 行并继续。
- 跳过任意首段为 `_temp` 的路径。
- 文件：`cosSink.ExistsEqualAsync` → skip，否则 `PutFileAsync`。
- `includeEmptyDirs`：枚举目录，若目录下无文件则 `cosSink.CreateDirectoryAsync(key)`（COS 写 `key + "/"` 标记）。

`cos → local`：
- `cos.ListAsync("QQCPA/", null, int.MaxValue)`；跳过 `_temp`。
- 键以 `/` 结尾 → `localSink.CreateDirectoryAsync(key.TrimEnd('/'))`。
- 否则 `cos.GetObjectAsync(key)` → `localSink.PutStreamAsync(key, stream)`；`await using` 释放。

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~SyncRunnerTests`
Expected: PASS。

- [ ] **Step 5: Commit**

```bash
git add QQCPA.CosMigrator/SyncRunner.cs QQCPA.UITests/SyncRunnerTests.cs
git commit -m "feat(migrator): Local/COS 整体同步" -m "Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 9: CLI 子命令、配置同源与兼容旧调用

**Files:**
- Create: `QQCPA.CosMigrator/MigratorOptions.cs`
- Create: `QQCPA.CosMigrator/StorageConfig.cs`
- Modify: `QQCPA.CosMigrator/Program.cs`（分派到 Import/Sync/旧 COS→COS）
- Modify: `QQCPA.CosMigrator/QQCPA.CosMigrator.csproj`（加 `Microsoft.Extensions.Configuration.Json` 9.0.*）
- Create: `QQCPA.UITests/MigratorOptionsTests.cs`

**Interfaces:**
- Produces:
  - `public abstract record MigratorCommand;`
  - `public sealed record ImportCommand(string FileServerDir, string SourceRoot, string Dest, string Source, bool IncludeRoot, bool DryRun, bool Move, string Verify, string KnownGaps, string Report, int Concurrency, string Conn) : MigratorCommand;`
  - `public sealed record SyncCommand(string FileServerDir, string From, string To, string Report) : MigratorCommand;`
  - `public sealed record LegacyCosCopyCommand(string Conn, string SourcePrefix, string DestPrefix, string Report, bool DryRun, bool IncludeRoot, int Concurrency) : MigratorCommand;`
  - `public static class MigratorOptions { public static MigratorCommand Parse(string[] args); }`
  - `public sealed record StorageConfig(StorageSettings Settings, string CosBucket, string CosRegion, string? CosSecretId, string? CosSecretKey) { public static StorageConfig Load(string fileServerDir); public StorageRoots ToRoots(); }`

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void ParsesImportCommand_WithDefaults()          // --source local, --dest auto, --include-root true, --verify length
[Fact] public void ParsesSyncCommand()
[Fact] public void ParsesLegacyNoSubcommand_ForBackwardCompatibility()
[Fact] public void InvalidMode_Throws()
[Fact] public void MissingRequiredValue_Throws()
[Fact] public void StorageConfig_ReadsStorageJsonAndCos()      // 临时目录写 appsettings.json + storage.json
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~MigratorOptionsTests`
Expected: FAIL（类型不存在）。

- [ ] **Step 3: Implement `MigratorOptions`**

- `args[0]` 为 `import`/`sync` 时按子命令解析；否则按旧 COS→COS 选项解析。
- `import` 必填 `--source-root`；`--fileserver-dir` 默认当前目录；`--dest` 默认 `auto`；`--source` 默认 `local`；`--include-root` 默认 true（`--no-include-root` 关闭）；`--verify` 默认 `length`；`--concurrency` 1..64，默认 8；`--report` 默认 `file-migration-report.csv`；`--conn` 必填。
- `sync` 必填 `--from local|cos`、`--to local|cos`；两者相同抛错。

- [ ] **Step 4: Implement `StorageConfig`**

先在 `QQCPA.CosMigrator.csproj` 加 `<PackageReference Include="Microsoft.Extensions.Configuration.Json" Version="9.0.*" />`。用 `ConfigurationBuilder().SetBasePath(fileServerDir).AddJsonFile("appsettings.json").AddJsonFile("appsettings.local.json", optional: true).AddJsonFile("storage.json", optional: true).Build()`；`StorageSettings.Load`；读 `Cos:Bucket/Region/SecretId/SecretKey`。`ToRoots()` 返回 `new StorageRoots(Settings.ChatRoot, Settings.ProjectFilesRoot, Settings.KnowledgeRoot, Settings.LegacyRoot)`。

- [ ] **Step 5: Wire `Program.Main`**

- `ImportCommand`：`--dest auto` 时取 `config.Settings.Mode`；构造 `LocalBlobSink` 或 `CosBlobSink`；用 `ProjectLookup(conn)` 包成 `CachedLookup`；构造 `LegacyImporter`（`describeDbRef` 传 `DbReferenceIndex.Describe`）；跑完后用 `load DB refs → Reconciler`（Task 7）对账；DB 索引的源前缀统一用 `"Upload"`（与 `KeyMapper` 的合成前缀一致，不再用旧 COS 前缀）；`--known-gaps` 读 CSV 的 `SourceKey` 列（无表头时按第一列）成 `HashSet<string>`。
- `SyncCommand`：`--from`/`--to` 涉及 COS 时若 `Cos:SecretId/SecretKey` 缺失，写清错误后退出（不打印密钥）；构造两个 sink 和 `SyncRunner`，运行。
- `LegacyCosCopyCommand`：走现有 COS→COS 逻辑（保留原报告/退出码）。
- `--dest cos` / `--from cos` / `--to cos` 同样在构造 `CosStorageService` 前校验密钥，缺失即退出。
- 帮助文本写清三组命令；退出码：复制失败 >0，未列入 known-gaps 的缺失 >0。

- [ ] **Step 6: Run tests to verify they pass**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter FullyQualifiedName~MigratorOptionsTests`
Expected: PASS。

- [ ] **Step 7: Build the migrator**

Run: `dotnet build QQCPA.CosMigrator/QQCPA.CosMigrator.csproj`
Expected: Build succeeded。

- [ ] **Step 8: Commit**

```bash
git add QQCPA.CosMigrator/MigratorOptions.cs QQCPA.CosMigrator/StorageConfig.cs QQCPA.CosMigrator/Program.cs QQCPA.CosMigrator/QQCPA.CosMigrator.csproj QQCPA.UITests/MigratorOptionsTests.cs
git commit -m "feat(migrator): import/sync 子命令与配置同源" -m "Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Phase 3：部署与验收

### Task 10: 部署脚本、示例配置与运维手册

**Files:**
- Create: `tools/storage.example.json`
- Modify: `tools/deploy-fileserver.ps1`
- Create: `tools/import-legacy-files.ps1`
- Create: `tools/backup-files.ps1`
- Create: `docs/存储模式部署手册.md`

**Interfaces:**
- Consumes: `storage.json` 格式（Task 1）、`QQCPA.CosMigrator import`（Task 9）
- Produces: 运维可执行的开关写入、老文件导入、Local/Cos 两套 runbook。

- [ ] **Step 1: Write the checks**

PowerShell 语法检查：

```powershell
$errors = $null
[System.Management.Automation.Language.Parser]::ParseFile(
  (Resolve-Path 'tools/deploy-fileserver.ps1'), [ref]$null, [ref]$errors) | Out-Null
if ($errors) { $errors; exit 1 }
```

对 `tools/import-legacy-files.ps1`、`tools/backup-files.ps1` 重复一次；`tools/storage.example.json` 用 `Get-Content -Raw | ConvertFrom-Json` 验证。

- [ ] **Step 2: Run checks to verify they fail**

Run: 上述三条 ParseFile + ConvertFrom-Json。
Expected: FAIL（文件不存在）。

- [ ] **Step 3: Create `tools/storage.example.json`**

内容与设计 §1 示例一致（`Mode`、`LegacyRoot`、四个根），注释写在手册里，JSON 本身不带注释。

- [ ] **Step 4: Extend `deploy-fileserver.ps1`**

加参数：

```powershell
[ValidateSet('Cos','Local')] [string]$StorageMode
```

`Send-Directory` 之后，仅当显式传了 `-StorageMode` 时，通过 `Invoke-RemoteCommand` 读出现场 `storage.json`、只改 `Storage.Mode` 再写回（**不能整文件覆盖**，否则会丢掉现场根覆盖）：

```powershell
Invoke-RemoteCommand $session 'WRITE STORAGE MODE' @"
`$path = 'C:\QQCPA\FileServer\storage.json'
`$obj = if (Test-Path `$path) { Get-Content `$path -Raw | ConvertFrom-Json } else { [pscustomobject]@{} }
if (-not `$obj.PSObject.Properties['Storage']) {
    `$obj | Add-Member -NotePropertyName Storage -NotePropertyValue ([pscustomobject]@{})
}
`$obj.Storage | Add-Member -NotePropertyName Mode -NotePropertyValue '$StorageMode' -Force
`$utf8 = New-Object System.Text.UTF8Encoding(`$false)
[IO.File]::WriteAllText(`$path, (`$obj | ConvertTo-Json -Depth 8), `$utf8)
"@
```

未传 `-StorageMode` 时不写文件，保留现场开关。**不要**把 `storage.json` 放进 publish 输出。

- [ ] **Step 5: Create `tools/import-legacy-files.ps1`**

参数：`-SourceRoot`（必填）、`-Conn`（必填）、`-MigratorExe`（默认 `C:\QQCPA\Tools\QQCPA.CosMigrator.exe`）、`-Move`、`-DryRun`、`-IncludeRoot`、`-Report`（默认 `file-migration-report.csv`）、`-FileServerDir`（默认 `C:\QQCPA\FileServer`）。脚本：

1. 读 `$FileServerDir\storage.json` 的 `Storage.Mode`（缺失按 `Cos`），只用于打印。
2. 调用 `& $MigratorExe import --fileserver-dir $FileServerDir --source-root $SourceRoot --dest auto --conn $Conn --report $Report`；按开关追加 `--move` / `--dry-run` / `--include-root`。
3. 原样透传退出码。部署时把 `dotnet publish QQCPA.CosMigrator -c Release -o C:\QQCPA\Tools` 的产物放到服务器（手册里写明）。

- [ ] **Step 6: Create `tools/backup-files.ps1`**

参数：`-Target`（必填，外置盘/NAS 路径）、`-FileServerDir`（默认 `C:\QQCPA\FileServer`）。从 `storage.json` 读四个根，对每个根执行：

```powershell
robocopy $root (Join-Path $Target (Split-Path $root -Leaf)) /E /R:1 /W:1 /NP /LOG+:$log
```

任一根 robocopy 退出码 ≥ 8 时脚本以非 0 退出；手册写明“Local 模式没有异地副本，验收前配置每日备份”。

- [ ] **Step 7: Create `docs/存储模式部署手册.md`**

从设计 §5 抄 Local/Cos 两套步骤，明确：

- 1.2TB 完整副本；默认复制保留暂存（约 2.4TB），同卷 `--move` 只占 1.2TB，回滚源是老服务器原始 `Upload`。
- `storage.json` 不进 publish；根覆盖写在里面。
- `--known-gaps` 的首次生成/签字流程。
- 以后 Local↔Cos 用 `sync`，停服务→同步→改开关→启动。
- 回滚与验收清单。

- [ ] **Step 8: Run checks to verify they pass**

Run: 三条 ParseFile + `ConvertFrom-Json` + `git diff --check`。
Expected: 无输出/退出码 0。

- [ ] **Step 9: Commit**

```bash
git add tools/storage.example.json tools/deploy-fileserver.ps1 tools/import-legacy-files.ps1 tools/backup-files.ps1 docs/存储模式部署手册.md
git commit -m "feat(deploy): 存储开关写入、老文件导入与备份脚本" -m "Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

### Task 11: 端到端验收（140MB 样例 + Local FileServer）

**Files:**
- Create: `docs/superpowers/plans/2026-12-14-storage-mode-switch-acceptance.md`（记录结果）

**Interfaces:**
- Consumes: Task 1-10 的全部产物
- Produces: 一份可复核的验收记录。

- [ ] **Step 1: Stop the local FileServer**

`Get-Process QQCPA.FileServer -ErrorAction SilentlyContinue | Stop-Process -Force`；确认 `http://localhost:5000/healthz` 不可达。

- [ ] **Step 2: Publish and prepare a Local instance**

```powershell
$e2e = Join-Path $env:TEMP 'qqcpa-fs-e2e'
Remove-Item $e2e -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish QQCPA.FileServer -c Release -o $e2e
Remove-Item "$e2e\appsettings.local.json" -Force -ErrorAction SilentlyContinue
$roots = Join-Path $env:TEMP 'qqcpa-local-roots'
New-Item -ItemType Directory -Force $roots | Out-Null
$json = @{
  Storage = @{ Mode = 'Local'; LegacyRoot = "$roots\Legacy" }
  FtpServer = @{ RootPath = "$roots\Files" }
  ProjectFiles = @{ RootPath = "$roots\ProjectFiles" }
  Chat = @{ RootPath = "$roots\Chat" }
} | ConvertTo-Json -Depth 5
[IO.File]::WriteAllText("$e2e\storage.json", $json, (New-Object Text.UTF8Encoding($false)))
# 故意不提供 Cos 密钥，验证 Local 模式不依赖它
```

- [ ] **Step 3: Start and verify health**

```powershell
Start-Process "$e2e\QQCPA.FileServer.exe" -WorkingDirectory $e2e
Start-Sleep 3
(Invoke-RestMethod 'http://localhost:5000/healthz') | ConvertTo-Json -Compress
```

Expected: `{"status":"ok","storage":"Local"}`。

- [ ] **Step 4: Dry-run then import the sample**

连接串从 `QQCPA.Server/appsettings.local.json` 的 `ConnectionStrings:SageLight` 取（只读用途；映射项目/报告 ID）。

```powershell
dotnet run --project QQCPA.CosMigrator -- import `
  --fileserver-dir $e2e --source-root OldSageLightApplication/Upload `
  --dest local --conn "<本机 sagelightdb 连接串>" --dry-run `
  --report "$env:TEMP\file-migration-dry.csv"
# 确认报告无 failed 后执行
dotnet run --project QQCPA.CosMigrator -- import `
  --fileserver-dir $e2e --source-root OldSageLightApplication/Upload `
  --dest local --conn "<本机 sagelightdb 连接串>" `
  --report "$env:TEMP\file-migration.csv"
```

Expected: 退出码 0；报告 `failed` 为 0；`Knowledge/` 与 `Project/Project/` 文件落在 `$roots\Files\Knowledge`、`$roots\ProjectFiles`。

- [ ] **Step 5: Download through the running Local FileServer**

```powershell
$file = Get-ChildItem "$roots\Files\Knowledge" -Recurse -File | Select-Object -First 1
$rel = [IO.Path]::GetRelativePath("$roots\Files", $file.FullName).Replace('\','/')
$urlPath = ($rel.Split('/') | ForEach-Object { [uri]::EscapeDataString($_) }) -join '/'
Invoke-WebRequest "http://localhost:5000/api/knowledge/files/$urlPath" -OutFile "$env:TEMP\dl.bin"
(Get-Item "$env:TEMP\dl.bin").Length -eq $file.Length
```

Expected: `True`。再对项目历史文件重复（`/api/projectfiles/files/{projectId}/{rel}`）。

- [ ] **Step 6: Verify COS regression (if credentials)**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~Cos"`（先停 Local FileServer，按现有测试前置启动 Cos 模式 FileServer）。
Expected: 现有 COS 用例通过；无凭据时记录“跳过”。

- [ ] **Step 7: Clean up and record**

停止进程、删除 `$e2e` 与 `$roots`；把 healthz、报告汇总、下载校验、COS 回归结果写入验收记录文件。

- [ ] **Step 8: Commit**

```bash
git add docs/superpowers/plans/2026-12-14-storage-mode-switch-acceptance.md
git commit -m "test: 记录存储开关端到端验收结果" -m "Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

---

## Self-Review

**Spec coverage**

| 设计章节 | 任务 |
|---|---|
| §1 开关 `storage.json`、根覆盖、`/healthz` | Task 1 |
| §2 逻辑键 ↔ 本地根 | Task 4 |
| §3 FileServer 双后端、Local 读/Range、Complete 失败语义 | Task 2/3 |
| §4.1 `import` 本地/COS、move/verify/known-gaps | Task 5/6/7/9 |
| §4.2 `sync` 双向 | Task 8 |
| §5 部署流程、磁盘、重发布不覆盖 | Task 10 |
| §6 验证与对账双候选键 | Task 7/11 |
| §7 运行期矩阵 | Task 2/3/11 |
| 风险：路径/大小写/长路径 | Task 4/5（逐文件 catch + 报告） |
| 风险：COS >5GB | Task 6（超限抛错） |
| 风险：Local 单副本 | Task 10（`tools/backup-files.ps1` + 手册） |

**Type consistency**

- `StorageSettings`/`StorageMode`/`StorageRoots` 在 Task 1/4/9 使用同一组字段名。
- `IBlobSink` 的 `ExistsEqualAsync/PutFileAsync/PutStreamAsync/CreateDirectoryAsync/MoveFileAsync/SupportsMove` 在 Task 4/5/6/8 一致。
- `SafeFileWalker.Enumerate(string, Action<string,Exception>?)` 在 Task 5/8 一致。
- `LegacyImporter.RunAsync(LegacyImportRequest, CancellationToken)` 与带 `describeDbRef` 的构造函数在 Task 5/9 一致。
- `Reconciler.RunAsync(IReadOnlyList<DbRecordRef>, IReadOnlySet<string>, TextWriter, CancellationToken)` 在 Task 7/9 一致；`RuntimeKey` 为相对键，查询前补 `QQCPA/`。
- `SyncRunner.RunLocalToCosAsync(bool, TextWriter, CancellationToken)` / `RunCosToLocalAsync(TextWriter, CancellationToken)` 在 Task 8/9 一致。

**Review Focus → tests**

1. Local 无密钥启动：Task 1 `MissingMode_DefaultsToCos` / `Local_IsCaseInsensitive`；Task 2 Program 条件构造；Task 11 步骤 2/3 故意不给 Cos 密钥。
2. Local 落盘失败：Task 3 `LocalComplete_MoveFailure_Throws`。
3. Range 精确字节：Task 2 `Responder_Range_Returns206AndExactBytes`、`LocalService_OpenRead_Range_StartsAtFirst`。
4. 迁移不丢文件：Task 4 `ParentTraversal_ReturnsFalse`；Task 5 根文件/未知分支/孤儿/报告状态；Task 8 `_temp` 排除。
5. 重发布不冲掉开关/根：Task 10 的 `storage.json` 不进 publish、脚本只在显式参数时写；Task 1 `StorageJson_OverridesRoots`；Task 9 `StorageConfig_ReadsStorageJsonAndCos`。

