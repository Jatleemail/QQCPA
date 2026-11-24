# COS 存储迁移 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** QQCPA 的文件读写从 FileServer 本地磁盘/FTP 迁到腾讯云 COS（桶 `qqcpa-1253429497`，根前缀 `QQCPA/`），新上传双写 COS+本地，并把老系统 COS 文件迁到 `QQCPA/`。

**Architecture:** 客户端协议不变；FileServer 新增 `CosStorageService` 封装 COS SDK，`ChatUploadService` 的 `Complete` 改双写、读路径（下载/exists/列举/删除/mkdir）切 COS；客户端知识库 FTP 通道（`FileService.cs`）改走已有 `/api/knowledge/*` HTTP 端点；新控制台项目 `QQCPA.CosMigrator` 做老文件服务端拷贝。

**Tech Stack:** .NET 9、Tencent.QCloud.Cos.Sdk 5.4.51、Microsoft.Data.SqlClient、xUnit（QQCPA.UITests）。

**Spec:** `docs/superpowers/specs/2026-11-22-cos-storage-design.md`

## Global Constraints

- COS：桶 `qqcpa-1253429497`、Region `ap-beijing`、根前缀 `QQCPA/`；测试专用前缀 `QQCPA/_test/`（测完清理）。
- SecretId/SecretKey 只进 `QQCPA.FileServer/appsettings.local.json`（不入 git）；配置节名 `Cos:Bucket` / `Cos:Region` / `Cos:SecretId` / `Cos:SecretKey`。
- 全解决方案构建前必须停掉运行中的 FileServer（锁自身 exe）；跑聊天后端测试前不能有 QQCPA.exe 在跑。
- 保留 FTP 服务器与本地三根目录（灾备副本落点），不删任何 FTP 代码路径。
- 服务端代码与注释使用中文（对齐现有代码风格）。
- COS 单对象 >5 GB：`PutObjectAsync` 抛 `InvalidOperationException`，不做分片上传。
- COS 键为「全键」语义（含 `QQCPA/` 前缀），`CosStorageService` 不做前缀拼接；前缀由调用方（`ChatUploadService` 的 cosBaseKey / CosMigrator）决定。
- L1 测试用例清单（验收标准）以 `docs/superpowers/specs/2026-11-24-cos-test-automation-design.md` §测试域 1 的 L1 表为准；Task 1~8 的 TDD 测试须覆盖表中对应行。

## Review Focus

1. **COS Put 失败后客户端重试整档重传仍可成功**（.part 未被消费）→ Task 2 测试：注入一次 COS 失败再成功。
2. **中文/特殊字符文件名**全链路（上传、键、URL 下载）→ Task 2/5 测试用中文文件名。
3. **mkdir 标记对象（键以 `/` 结尾的 0 字节对象）不得出现在下载/exists/列举的文件清单里** → Task 4 测试。
4. **Range 语义**：200 全量 / 206 续传 / 416 超出 → Task 5 测试。
5. **exists 批量 20000 条含坏路径**：秒级返回、坏路径进 invalid 不 500 → Task 3 测试。

---

### Task 1: CosStorageService（FileServer 侧 COS 封装）

**Files:**
- Modify: `QQCPA.FileServer/QQCPA.FileServer.csproj`（加 `<PackageReference Include="Tencent.QCloud.Cos.Sdk" Version="5.4.51" />`）
- Create: `QQCPA.FileServer/CosStorage.cs`
- Test: `QQCPA.UITests/CosStorageIntegrationTests.cs`

**Interfaces:**
- Produces（后续所有任务依赖，全键语义）:

```csharp
public interface ICosStorage
{
    Task PutObjectAsync(string key, Stream content);            // >5GB 抛 InvalidOperationException；幂等覆盖
    Task<Stream?> GetObjectAsync(string key);                   // 不存在返回 null
    Task<Stream?> GetObjectRangeAsync(string key, long first, long last); // last 按对象长度截断；不存在 null
    Task<CosObjectHead?> HeadObjectAsync(string key);           // 不存在 null
    Task<CosListResult> ListAsync(string prefix, string? delimiter, int maxKeys); // 内部分页聚合到 maxKeys
    Task DeleteObjectAsync(string key);                          // 不存在不抛
    Task<int> DeletePrefixAsync(string prefix);                  // 返回删除对象数
    Task CopyObjectAsync(string sourceKey, string destKey);      // 服务端拷贝
}
public sealed record CosObjectHead(long Size, DateTime LastModified);
public sealed record CosListItem(string Key, long Size, DateTime LastModified);
public sealed record CosListResult(IReadOnlyList<CosListItem> Items, IReadOnlyList<string> CommonPrefixes, bool Truncated);
public sealed class CosStorageService(string bucket, string region, string secretId, string secretKey) : ICosStorage;
```

- [ ] **Step 1: 写失败的集成测试**（真实桶，前缀 `QQCPA/_test/`；凭据从 `QQCPA.FileServer/appsettings.local.json` 读取——测试里用 `Path.Combine(AppContext.BaseDirectory, "../../../../../QQCPA.FileServer/appsettings.local.json")` 定位，缺失则 `Skip`）：`PutGetRoundtrip`（put 字节流→GetObjectAsync 读回比对→HeadObjectAsync 校验 Size→Delete→再 Head 为 null）、`ListDelimiter`（put `a/1.txt`、`a/2.txt`、`b/3.txt`→ListAsync("前缀", "/", 100) 断言 CommonPrefixes 含 `a/`、`b/`，Items 含 `b/3.txt`）、`RangeRead`（put 10 字节→GetObjectRangeAsync(key,3,5) 读回 3 字节）、`CopyObject`（copy 后 dest 可 Get）、`PutOver5GbRejected`（用长度 5GB+1 的假 Stream 或 mock `ICosStorage` 实现测长度检查逻辑——长度检查放 PutObjectAsync 入口，`content.CanSeek` 时先查 `content.Length`）。
- [ ] **Step 2: 跑测试确认失败**：`dotnet test QQCPA.UITests --filter CosStorage`，预期编译失败（类型不存在）。
- [ ] **Step 3: 实现 `CosStorage.cs`**：COS SDK 的 `COSClient`（`CosXmlConfig` region + `QCloudCredentialProvider` 固定密钥）；Put 用 `PutObjectRequest`、Get/Range 用 `GetObjectRequest`（Range 头 `bytes=first-last`）、Head 用 `HeadObjectRequest`、List 用 `GetBucketRequest`（prefix/delimiter/MaxKeys 循环翻页 `NextMarker`）、Delete/DeleteMultiObject、Copy 用 `CopyObjectRequest`。SDK 的异常（`CosClientException`/`CosServerException`）404 时 Get/Head 返回 null，其余向上抛。
- [ ] **Step 4: 跑测试确认通过**（含 `QQCPA/_test/` 前缀清理：测试类 Dispose 里 `DeletePrefixAsync("QQCPA/_test/")`）。
- [ ] **Step 5: Commit**：`feat(fileserver): add COS storage wrapper`。

### Task 2: ChatUploadService.Complete 双写 + 接线

**Files:**
- Modify: `QQCPA.FileServer/ChatUploadService.cs`（构造器 + 两个 `Complete` 重载）
- Modify: `QQCPA.FileServer/Program.cs:36-48`（三个 svc 的构造改为传 `cosStorage` + cosBaseKey）
- Test: `QQCPA.UITests/ChatUploadCompleteCosTests.cs`

**Interfaces:**
- Consumes: Task 1 的 `ICosStorage`。
- Produces: `ChatUploadService` 新构造器 `ChatUploadService(string localRoot, ICosStorage cos, string cosBaseKey)`；私有 `string CosKey(string rel) => $"{_cosBaseKey}/{rel}"`。Program.cs 三实例的 cosBaseKey：chat=`"QQCPA/Chat"`、project=`"QQCPA/ProjectFiles"`、knowledge=`"QQCPA"`（knowledge 的 rel 本身以 `Knowledge/...` 开头）。`CosStorageService` 在 Program.cs 顶部构造（单例），配置取 `Cos:*`，缺 SecretId 时抛启动异常。

- [ ] **Step 1: 写失败的测试**（沿用 `ChatUploadEndpointTests.cs` 的服务器启动模式，构造 `ChatUploadService(root, cos, "QQCPA/_test/Chat")`）：`Complete_WritesCosAndLocal`（init/chunk/complete 走两个 Complete 重载各一次→`ICosStorage.HeadObjectAsync` 命中 + 本地文件存在）、`Complete_CosFailureKeepsTempFile`（假 ICosStorage Put 抛异常→complete 端点返回 5xx、.part 仍在→换真 storage 重发 complete 成功）、`LocalCopyFailure_StillSucceeds`（本地目标目录改为只读或注入失败场景不可行时：把本地根指向一个非法路径并断言 complete 仍 200、COS 有对象）。
- [ ] **Step 2: 跑测试确认失败**。
- [ ] **Step 3: 实现**：两个 `Complete` 在长度校验后：`File.OpenRead(tempPath)` → `await _cos.PutObjectAsync(CosKey(rel), fs)` → `try { Directory.CreateDirectory(dir); File.Move(tempPath, destPath, overwrite: true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Console.Error.WriteLine($"本地副本失败(尽力而为): {ex.Message}"); }`。COS 抛异常则整个 Complete 失败、.part 未动。
- [ ] **Step 4: 跑测试确认通过**；再跑既有聊天/知识库端点测试确认无回归：`dotnet test QQCPA.UITests --filter "FullyQualifiedName~Upload|FullyQualifiedName~Chat"`.
- [ ] **Step 5: Commit**：`feat(fileserver): dual-write uploads to COS and local disk`。

### Task 3: exists/FileExists 切 COS

**Files:**
- Modify: `QQCPA.FileServer/ChatUploadService.cs`（`FileExists` 两重载、`GetExisting` 两重载）
- Test: `QQCPA.UITests/CosExistsTests.cs`

**Interfaces:**
- Consumes: `ICosStorage.HeadObjectAsync` / `ListAsync`。
- Produces: `FileExists(int projectId, string rel)` / `FileExists(string rel)` 语义不变（bool），实现改为 HeadObject；键以 `/` 结尾的 mkdir 标记对象不算存在。

- [ ] **Step 1: 写失败测试**：`Exists_HitsCosNotDisk`（只往 COS put 对象（不落本地）→exists 端点返回 existing 含该路径；本地磁盘无此文件）、`Exists_BatchMixedInvalid`（100 条正常路径 + 若干 `../x`、盘符路径→正常命中、坏路径进 invalid、不 500）、`Exists_MarkerObjectNotVisible`（put 键 `.../dir/`（0 字节标记）→exists 对 `dir` 判 false）。
- [ ] **Step 2: 确认失败**。
- [ ] **Step 3: 实现**：`FileExists` = `HeadObjectAsync(CosKey(rel))` 非空且键不以 `/` 结尾。`GetExisting`：按 rel 的父目录（最后一个 `/` 前）分组去重；若不同父目录数 ≤200，逐父目录 `ListAsync(parentPrefix, null, 50000)` 建键集合判定；否则一次性 `ListAsync(_cosBaseKey + "/", null, 50000)` 全量。单条坏路径 catch 降级 invalid 逻辑保留。
- [ ] **Step 4: 跑测试通过 + 既有 ChatUploadManagerTests/端点测试无回归**。
- [ ] **Step 5: Commit**：`feat(fileserver): serve exists from COS`。

### Task 4: ListFiles / CreateDirectory / Delete 切 COS

**Files:**
- Modify: `QQCPA.FileServer/ChatUploadService.cs`
- Test: `QQCPA.UITests/CosListMkdirDeleteTests.cs`

**Interfaces:**
- Consumes: `ICosStorage.ListAsync` / `PutObjectAsync` / `DeleteObjectAsync` / `DeletePrefixAsync`。
- Produces: 公有方法签名全部不变（`ListFiles`、`CreateDirectory`、`Delete`、返回 record 不变）；`ChatFolderDir.Mtime` 恒为 null（COS 无目录 mtime）。

- [ ] **Step 1: 写失败测试**：`List_FromCos`（COS put `p/a.txt`、`p/sub/b.txt`、标记 `p/newdir/`→ListFiles 返回 files=[a.txt, sub/b.txt]、directories 含 `newdir`）、`Mkdir_CreatesMarkerAndLocalDir`（CreateDirectory→COS 上键 `…/rel/` 存在且 0 字节、本地目录也存在）、`Delete_FileAndFolder`（file：COS+本地都没了，kind=file；folder：前缀下 2 个对象→kind=folder、deletedFiles=2、COS 前缀清空；missing 幂等）、`List_MarkerFiltered`（标记对象绝不进 files）。
- [ ] **Step 2: 确认失败**。
- [ ] **Step 3: 实现**：`CreateDirectory`：`PutObjectAsync(CosKey(rel) + "/", new MemoryStream())` + 本地 `Directory.CreateDirectory`（catch 忽略）。`ListFiles`：`ListAsync(prefix: $"{_cosBaseKey}/{pid或''}/{rel}/"`（rel 空则少一层斜杠），delimiter="/"，分页到 max；files=Items 过滤 `Key.EndsWith("/")`，path 取相对段；dirs=CommonPrefixes 去尾斜杠。`Delete`：先 `HeadObjectAsync(CosKey(rel))`（非 `/` 结尾）→file；否则 `ListAsync(CosKey(rel)+"/", null, 50000)` 计数→`DeletePrefixAsync`；两分支本地删除尽力而为；都无→missing。注意 Delete 的 kind 计数须含标记对象删除（folder 分支 DeletePrefix 天然含）。
- [ ] **Step 4: 跑测试通过 + 既有 ProjectFilePanelRenderTests 等无回归**。
- [ ] **Step 5: Commit**：`feat(fileserver): list/mkdir/delete via COS`。

### Task 5: 下载端点切 COS（含 Range）

**Files:**
- Modify: `QQCPA.FileServer/ChatUploadService.cs`（新增 `OpenReadAsync`）
- Modify: `QQCPA.FileServer/Program.cs:160-172,228-239`（两处文件下载端点）
- Test: `QQCPA.UITests/CosDownloadRangeTests.cs`

**Interfaces:**
- Produces: `ChatUploadService` 新增 `Task<CosOpenReadResult?> OpenReadAsync(string scopeRelativePath)`（scope 为项目/知识库两种，由现有 GetFileFullPath 的两类调用方决定；返回 null=不存在）：

```csharp
public sealed record CosOpenReadResult(Stream Stream, long Length);
```

- [ ] **Step 1: 写失败测试**（COS put 一个 10 字节对象后走 HTTP 下载端点）：`Download_Full200`、`Download_Range206`（`Range: bytes=3-5`→3 字节、Content-Range 正确）、`Download_RangeBeyond416`（`bytes=20-`→416）、`Download_Missing404`、`Download_ChineseFileName`（中文键 URL 路径转义后可下载）。
- [ ] **Step 2: 确认失败**。
- [ ] **Step 3: 实现**：`OpenReadAsync` = `HeadObjectAsync` 取 Length → `GetObjectAsync` 返回流。端点：解析 `Range` 头（仅支持 `bytes=a-b`/`bytes=a-` 单区间，格式非法则忽略按 200；`a >= Length` → 416；`a<=b` 截 `b=min(b, Length-1)` → `GetObjectRangeAsync` 返回 206 + `Content-Range: bytes a-b/Length`）。用 `Results.Stream(stream, "application/octet-stream", fileDownloadName)` 配手动 StatusCode/头（`Results.StatusCode(206)` + 手写响应或 `Response.StartAsync` 按现有最小改动实现）。
- [ ] **Step 4: 跑测试通过 + `ChatFolderDownloadTests`/`ChatFileServiceRouteTests` 无回归**。
- [ ] **Step 5: Commit**：`feat(fileserver): stream downloads from COS with range support`。

### Task 6: knowledge 域 mkdir/delete 端点 + 客户端方法

**Files:**
- Modify: `QQCPA.FileServer/Program.cs`（`MapKnowledgeEndpoints` 内加两个端点）
- Modify: `QQCPA/Services/KnowledgeFileService.cs`（加两个公有方法）
- Test: `QQCPA.UITests/KnowledgeMkdirDeleteEndpointTests.cs`

**Interfaces:**
- Produces: 服务端 `POST /api/knowledge/mkdir`（body `{relativePath}`→`{path}`）、`POST /api/knowledge/delete`（body `{relativePath}`→`{kind, deletedFiles}`，复用 `ProjectFilesMkdirRequest`/`ProjectFilesDeleteRequest`/`ProjectFilesDeleteResult` record）。客户端：

```csharp
public Task<string> MkdirAsync(string relativePath, CancellationToken ct = default);        // 返回规范化 path
public Task<ProjectFilesDeleteResult> DeleteAsync(string relativePath, CancellationToken ct = default);
```

（客户端侧 `ProjectFilesDeleteResult` 若不存在，在 `KnowledgeFileService.cs` 同文件补同名 record。）

- [ ] **Step 1: 写失败测试**（服务端：mkdir 后 COS 出现标记对象；delete file/folder/missing 三态。客户端：mock HttpMessageHandler 断言路由与 JSON 反序列化）。
- [ ] **Step 2: 确认失败**。
- [ ] **Step 3: 实现**（服务端直接委托 knowledge 实例的 `CreateDirectory(rel)`/`Delete(rel)`；客户端沿用该类现有 Post+EnsureSuccess+Parse 模式）。
- [ ] **Step 4: 跑测试通过**。
- [ ] **Step 5: Commit**：`feat: knowledge mkdir/delete endpoints and client methods`。

### Task 7: 客户端 FileService 弃 FTP、走 HTTP

**Files:**
- Modify: `QQCPA/Services/FileService.cs`（删 FluentFTP 路径）
- Modify: `QQCPA/QQCPA.csproj`（移除 FluentFTP 包引用，若仅此文件使用——先 grep 确认）
- Test: `QQCPA.UITests/FileServiceHttpTests.cs`

**Interfaces:**
- Consumes: Task 6 的 `KnowledgeFileService.MkdirAsync/DeleteAsync`；已有 `UploadFileAsync`/`DownloadToFileAsync`/`GetExistingAsync`。新增私有辅助 `KnowledgeFileService.ExistsAsync(string rel)`（批量 1 条复用 GetExistingAsync）。
- Produces: `FileService` 公有面不变（`BuildFolderPath`、`UploadToFolderAsync`、`UploadFileAsync`、`DownloadFileAsync` 两个重载、`OpenFileAsync`、`DeleteFileAsync` 两个重载、`CreateDirectoryAsync`、`DeleteDirectoryAsync`、`GetMyFiles`）。`FullPath` 落库格式改为相对形式 `$"{Path}/{Name}"`（`BuildRemotePath` 优先用 Path+Name，兼容）。

- [ ] **Step 1: 写失败测试**（`KnowledgeFileService` 注入 mock handler；沿用 `KnowledgeFileServiceTests.cs` 的 mock 模式）：`Upload_UsesChunkedHttp`（流→临时文件→init/chunk/complete 路由被调用、File_Management 记录 Name/Path/Keyword 正确——DB 部分沿用现有测试的 fake/事务模式，见 `KnowledgeFileServiceTests` 与 `KnowledgeEndpointTests` 的做法）、`Upload_RenameOnDuplicate`（两次上传同名→第二次 Name 为 `x(1).ext`：mock exists 第一次 false 第二次 true）、`Download_Open_Delete_RouteThroughHttp`。
- [ ] **Step 2: 确认失败**。
- [ ] **Step 3: 实现**：上传：先落临时文件（`Path.GetTempPath()/QQCPA`）→用 `KnowledgeFileService.UploadFileAsync($"{dir}/{finalName}", tempPath)`（重名检测循环 `ExistsAsync`）；下载/删除/建目录/删目录逐方法替换。构造器删 Ftp* 字段，持有一个 `KnowledgeFileService` 实例。删除 DB 记录与远程删除顺序保持现状。
- [ ] **Step 4: 跑测试通过 + 依赖 FileService 的既有测试（KnowledgeUploadTabUiTests、FileMgmtFtpTests 等）修正/通过**。
- [ ] **Step 5: Commit**：`refactor(client): FileService switches from FTP to knowledge HTTP channel`。

### Task 8: QQCPA.CosMigrator（老文件迁移工具）

**Files:**
- Create: `QQCPA.CosMigrator/QQCPA.CosMigrator.csproj`（net9.0 Exe；PackageReference COS SDK + `Microsoft.Data.SqlClient`；ProjectReference `QQCPA.FileServer`（复用 `CosStorageService`）与 `QQCPA.MigrationTool`（复用 `ProjectPathResolver`/`ProjectLookup`））
- Create: `QQCPA.CosMigrator/Program.cs`、`QQCPA.CosMigrator/KeyMapper.cs`
- Modify: `QQCPA.sln`（add 项目）
- Test: `QQCPA.UITests/CosMigratorKeyMapperTests.cs`（纯函数直测；不对真实桶跑迁移）

**Interfaces:**
- Consumes: `ICosStorage.CopyObjectAsync`/`ListAsync`/`HeadObjectAsync`；`ProjectPathResolver.Resolve(category, id, projectExists, reportToProject, signReportToReport)`；`ProjectLookup(connString)`。
- Produces: `KeyMapper`（纯静态）：

```csharp
public sealed record MigrationTarget(string DestKey, string Status); // Status: copied-target / orphan-target / legacy-target / report-only
public static MigrationTarget? Map(string sourcePrefix, string destPrefix, string sourceKey,
    Func<int, bool> projectExists, Func<int, int?> reportToProject, Func<int, int?> signReportToReport);
// 源键去掉 sourcePrefix 后的相对路径 rel：
// rel 无 '/'（散置根对象）→ Status=report-only, DestKey=null
// rel 以 "Project/Project/{category}/{id}/..." 开头（id 非数字 → orphan）→ resolver 命中 → destPrefix/ProjectFiles/{target.RelativePath}/尾部；null → destPrefix/ProjectFiles/_orphan/{category}/{id}/...
// rel 以 "Knowledge/" 开头 → destPrefix/{rel}
// 其余 → destPrefix/Legacy/{rel}
```

CLI：`QQCPA.CosMigrator --conn "Server=...;Database=oldsagelightdb;..." [--source-prefix "Oldsagelight/全企新系统/Upload"] [--dest-prefix "QQCPA"] [--report report.csv] [--dry-run] [--include-root]`。凭据复用 FileServer 的 `Cos:*` 配置（从 `QQCPA.FileServer/appsettings.json`+`appsettings.local.json` 加载）。

- [ ] **Step 1: 写失败的 KeyMapper 单测**：六大分支各一条（Base 命中、Report 命中带 `报告信息 # {rid}`、Report 解析失败落 _orphan、Knowledge 原样、其他分支落 Legacy、根对象 report-only）+ id 非数字落 _orphan。
- [ ] **Step 2: 确认失败**。
- [ ] **Step 3: 实现 KeyMapper**（解析规则如上，`--include-root` 时根对象改判 Legacy/_root）。
- [ ] **Step 4: KeyMapper 测试通过**。
- [ ] **Step 5: 实现 Program.cs**：构造 `CosStorageService` → `ListAsync(sourcePrefix + "/", null, int.MaxValue)` 全量列举 → 逐键 `Map` → report-only 只写报告；目标 `HeadObjectAsync` 存在且 Size 与源一致 → skip，否则 `CopyObjectAsync`；dry-run 只产报告。之后 DB 核对：查 `File_Management(Path+Name)`、`Sys_MessageBoard(FilePath)`、`Proj_ModifyReportLog(DocPath)` 全表，对每条记录按同规则推期望目标键，`HeadObjectAsync` 未命中写 `verify-miss` 报告行；`Path`/`FullPath` 均为 NULL 的两行写 `unmappable` 行。CSV 列：`SourceKey,DestKey,Size,Status(copied/skipped/report-only/verify-miss/unmappable)`。输出汇总到 stdout。
- [ ] **Step 6: 构建 + 对真实桶跑 `--dry-run`，人工查看报告行数分布合理（散置根对象 ~388 条 report-only 等）**。
- [ ] **Step 7: Commit**：`feat: QQCPA.CosMigrator for legacy COS migration`。

### Task 9: 收尾与全量验证

**Files:**
- Modify: `QQCPA.FileServer/appsettings.json`（加 `Cos` 节样例：Bucket/Region，SecretId/SecretKey 留空注释指向 local）
- Create/Modify: `QQCPA.FileServer/appsettings.local.json`（真实 SecretId/SecretKey，确认在 .gitignore 或未跟踪状态）

- [ ] **Step 1: 停 FileServer → `dotnet build QQCPA.sln` 全绿**。
- [ ] **Step 2: 跑全量测试套件（确认无 QQCPA.exe 在跑）**：`dotnet test QQCPA.UITests`，与切换前基线对比失败数。
- [ ] **Step 3: 手工验收清单**（启动 FileServer + 客户端）：上传→COS 控制台 `QQCPA/` 下可见 + 本地副本可见；下载打开正常；大文件断点续传（中断重传）；重名自动 `(1)`；新建空文件夹在面板可见；删除后 COS 与本地都消失；知识库上传/下载/删除全链路。
- [ ] **Step 4: 真实迁移执行**（用户在场）：先 dry-run 报告确认 → 去掉 `--dry-run` 执行 → 抽查 verify-miss 行。
- [ ] **Step 5: Commit**：`chore: COS config and migration wiring`。
