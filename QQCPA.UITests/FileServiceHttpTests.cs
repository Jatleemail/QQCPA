using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// Task 7：客户端 FileService 弃 FTP、改走知识库 HTTP 通道（/api/knowledge/*）。
///
/// 用假 HttpMessageHandler 断言路由（无网络无 FileServer），DB 用真实 sagelightdb 的
/// File_Management 表——随机 GUID 目录隔离，用例结束按 (Path, Name) 删记录，不残留。
/// </summary>
public class FileServiceHttpTests
{
    /// <summary>知识库 HTTP 假服务端：
    /// - upload/status|init|chunk|complete 走断点续传契约；
    /// - upload/exists 依据「已 complete 的文件集合」回答（重名检测靠它）；
    /// - files/{**path} 返回预置字节；
    /// - mkdir/delete 记录调用并维护对象集合。</summary>
    private sealed class FakeKnowledgeServer : HttpMessageHandler
    {
        public sealed record Call(string Method, string PathAndQuery, string? Body);

        public List<Call> Requests { get; } = new();
        public List<string> ExistsQueries { get; } = new();
        public List<string> Deleted { get; } = new();
        public Dictionary<string, byte[]> Downloads { get; } = new(StringComparer.OrdinalIgnoreCase);

        private readonly HashSet<string> _objects = new(StringComparer.OrdinalIgnoreCase);

        private static HttpResponseMessage Json(string json) =>
            new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken ct)
        {
            var pathAndQuery = request.RequestUri!.PathAndQuery;
            var body = request.Content == null ? null : await request.Content.ReadAsStringAsync(ct);
            Requests.Add(new Call(request.Method.Method, pathAndQuery, body));

            if (pathAndQuery.StartsWith("/api/knowledge/upload/status"))
                return Json("""{"uploadId":"u","tempSize":0}""");

            if (pathAndQuery.StartsWith("/api/knowledge/upload/init"))
                return Json("""{"uploadId":"u","tempSize":0,"totalSize":0,"complete":false}""");

            if (pathAndQuery.StartsWith("/api/knowledge/upload/chunk"))
                return Json("""{"received":1}""");

            if (pathAndQuery.StartsWith("/api/knowledge/upload/complete"))
            {
                var rel = JsonDocument.Parse(body!).RootElement.GetProperty("relativePath").GetString()!;
                _objects.Add(rel);
                return Json(JsonSerializer.Serialize(new { path = rel, size = 0 }));
            }

            if (pathAndQuery.StartsWith("/api/knowledge/upload/exists"))
            {
                var requested = JsonDocument.Parse(body!).RootElement.GetProperty("paths")
                    .EnumerateArray().Select(e => e.GetString()!).ToList();
                ExistsQueries.AddRange(requested);
                var existing = requested.Where(_objects.Contains).ToList();
                return Json(JsonSerializer.Serialize(new
                {
                    existing,
                    invalid = Array.Empty<string>()
                }));
            }

            if (pathAndQuery.StartsWith("/api/knowledge/mkdir"))
            {
                var rel = JsonDocument.Parse(body!).RootElement.GetProperty("relativePath").GetString()!;
                return Json(JsonSerializer.Serialize(new { path = rel }));
            }

            if (pathAndQuery.StartsWith("/api/knowledge/delete"))
            {
                var rel = JsonDocument.Parse(body!).RootElement.GetProperty("relativePath").GetString()!;
                Deleted.Add(rel);
                var matched = _objects.Where(o => o == rel || o.StartsWith(rel + "/", StringComparison.Ordinal)).ToList();
                foreach (var o in matched) _objects.Remove(o);
                var kind = matched.Count == 0 ? "missing"
                    : matched.Count == 1 && matched[0] == rel ? "file" : "folder";
                return Json(JsonSerializer.Serialize(new { kind, deletedFiles = matched.Count }));
            }

            if (request.Method == HttpMethod.Get && pathAndQuery.StartsWith("/api/knowledge/files/"))
            {
                var rel = Uri.UnescapeDataString(pathAndQuery["/api/knowledge/files/".Length..]);
                if (!Downloads.TryGetValue(rel, out var bytes))
                    return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("nf") };

                // 与真实 KnowledgeFileService 契约一致：支持 Range + 416，才能测出
                // “续传写进用户已有文件” 的回归。
                if (request.Headers.Range?.Ranges.FirstOrDefault()?.From is long from)
                {
                    if (from >= bytes.Length)
                    {
                        var unsatisfiable = new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable)
                        {
                            Content = new StringContent("")
                        };
                        unsatisfiable.Content.Headers.ContentRange =
                            new System.Net.Http.Headers.ContentRangeHeaderValue(bytes.Length);
                        return unsatisfiable;
                    }
                    var tail = bytes[(int)from..];
                    var partial = new HttpResponseMessage(HttpStatusCode.PartialContent)
                    {
                        Content = new ByteArrayContent(tail)
                    };
                    partial.Content.Headers.ContentRange =
                        new System.Net.Http.Headers.ContentRangeHeaderValue(from, bytes.Length - 1, bytes.Length);
                    return partial;
                }

                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };
        }
    }

    private static string NewDir() => $"/Knowledge/_test/http7/{Guid.NewGuid():N}";

    private static FileService NewFileService(FakeKnowledgeServer handler, SageLightDbContext db,
        Action<string>? startProcess = null) =>
        new(new KnowledgeFileService("http://fake", handler), db, startProcess);

    [Fact(DisplayName = "TC-FSHTTP-01 上传落临时文件并走 init/chunk/complete；记录 Name/Path/Keyword/FullPath 正确")]
    public async Task Upload_UsesChunkedHttp()
    {
        TestConfigBootstrap.Ensure();
        var handler = new FakeKnowledgeServer();
        using var db = new SageLightDbContext();
        var fs = NewFileService(handler, db);
        var dir = NewDir();
        var content = Encoding.UTF8.GetBytes("hello http");
        FileManagement? record = null;

        try
        {
            using var stream = new MemoryStream(content);
            record = await fs.UploadToFolderAsync(stream, dir, "a.txt", 42);

            Assert.Equal("a.txt", record.Name);
            Assert.Equal(dir, record.Path);
            Assert.Equal("folderId=42", record.Keyword);
            Assert.Equal($"{dir}/a.txt", record.FullPath);
            Assert.Equal(content.Length, record.FileSize);
            Assert.Equal("txt", record.FileType);
            Assert.True(record.FileId > 0, "记录未入库");

            var rel = dir.TrimStart('/') + "/a.txt";
            var init = handler.Requests.Single(r =>
                r.Method == "POST" && r.PathAndQuery.StartsWith("/api/knowledge/upload/init"));
            Assert.Contains(rel, init.Body);
            var chunk = handler.Requests.Single(r =>
                r.Method == "POST" && r.PathAndQuery.StartsWith("/api/knowledge/upload/chunk?uploadId="));
            Assert.Equal("hello http", chunk.Body);
            Assert.Contains(handler.Requests, r =>
                r.Method == "POST" && r.PathAndQuery.StartsWith("/api/knowledge/upload/complete"));
            Assert.Contains(handler.Requests, r =>
                r.Method == "GET" && r.PathAndQuery.StartsWith("/api/knowledge/upload/status"));

            // 经另一 DbContext 读回，确认是真实落库而不是成员值
            using var verify = new SageLightDbContext();
            var row = verify.FileManagements.AsNoTracking().FirstOrDefault(f => f.FileId == record.FileId);
            Assert.NotNull(row);
            Assert.Equal(dir, row!.Path);
            Assert.Equal("a.txt", row.Name);
        }
        finally
        {
            KnowledgeFileRecords.DeleteFileRecord(db, dir, record?.Name ?? "a.txt");
        }
    }

    [Fact(DisplayName = "TC-FSHTTP-02 重名上传：exists 命中后第二次改名 x(1).ext，不覆盖已有对象")]
    public async Task Upload_RenameOnDuplicate()
    {
        TestConfigBootstrap.Ensure();
        var handler = new FakeKnowledgeServer();
        using var db = new SageLightDbContext();
        var fs = NewFileService(handler, db);
        var dir = NewDir();
        FileManagement? first = null, second = null;

        try
        {
            using (var s1 = new MemoryStream(Encoding.UTF8.GetBytes("one")))
                first = await fs.UploadToFolderAsync(s1, dir, "x.txt", 0);
            using (var s2 = new MemoryStream(Encoding.UTF8.GetBytes("two")))
                second = await fs.UploadToFolderAsync(s2, dir, "x.txt", 0);

            Assert.Equal("x.txt", first.Name);
            Assert.Equal("x(1).txt", second.Name);

            var relDir = dir.TrimStart('/');
            // 第一次判存基名（false）；第二次先判基名（true）再判 (1)（false）
            Assert.Contains(relDir + "/x.txt", handler.ExistsQueries);
            Assert.Contains(relDir + "/x(1).txt", handler.ExistsQueries);

            // 两次 complete 的路径不同，原对象不被覆盖
            var completed = handler.Requests
                .Where(r => r.PathAndQuery.StartsWith("/api/knowledge/upload/complete"))
                .Select(r => JsonDocument.Parse(r.Body!).RootElement.GetProperty("relativePath").GetString())
                .ToList();
            Assert.Equal(new[] { relDir + "/x.txt", relDir + "/x(1).txt" }, completed);
        }
        finally
        {
            if (first != null) KnowledgeFileRecords.DeleteFileRecord(db, dir, first.Name);
            if (second != null) KnowledgeFileRecords.DeleteFileRecord(db, dir, second.Name);
        }
    }

    [Fact(DisplayName = "TC-FSHTTP-03 下载（流/按 ID）、打开、删除全部走 /api/knowledge HTTP 路由")]
    public async Task Download_Open_Delete_RouteThroughHttp()
    {
        TestConfigBootstrap.Ensure();
        var handler = new FakeKnowledgeServer();
        using var db = new SageLightDbContext();
        var opened = new List<string>();
        var fs = NewFileService(handler, db, opened.Add);

        var dir = NewDir();
        var relDir = dir.TrimStart('/');
        var directRel = relDir + "/direct.txt";
        handler.Downloads[directRel] = Encoding.UTF8.GetBytes("direct-body");

        // 1) 按远程路径下载成流
        using (var stream = await fs.DownloadFileAsync($"{dir}/direct.txt"))
        using (var reader = new StreamReader(stream))
            Assert.Equal("direct-body", await reader.ReadToEndAsync());
        Assert.Contains(handler.Requests, r =>
            r.Method == "GET" && r.PathAndQuery == "/api/knowledge/files/" + directRel);

        // 2) 按 FileId 下载到本地文件
        var name = $"dl-{Guid.NewGuid():N}.txt";
        var record = new FileManagement
        {
            Name = name,
            Path = dir,
            FullPath = $"{dir}/{name}",
            FileSize = 8,
            FileType = "txt",
            Keyword = "",
            CreateTime = DateTime.Now,
            CreateUserId = 0
        };
        db.FileManagements.Add(record);
        await db.SaveChangesAsync();
        var fileRel = relDir + "/" + name;
        handler.Downloads[fileRel] = Encoding.UTF8.GetBytes("by-id-body");

        var savePath = Path.Combine(Path.GetTempPath(), "fshttp-" + Guid.NewGuid().ToString("N") + ".txt");
        string? openedPath = null;
        var recordDeleted = false;
        try
        {
            await fs.DownloadFileAsync(record.FileId, savePath);
            Assert.Equal("by-id-body", await File.ReadAllTextAsync(savePath));
            Assert.Contains(handler.Requests, r =>
                r.Method == "GET" && r.PathAndQuery == "/api/knowledge/files/" + fileRel);

            // 3) 打开：先 HTTP 下载到临时目录，再交给启动器（测试注入，避免真弹应用）
            await fs.OpenFileAsync(record.FileId);
            openedPath = Assert.Single(opened);
            Assert.Equal(name, Path.GetFileName(openedPath));
            Assert.Equal("by-id-body", await File.ReadAllTextAsync(openedPath));
            Assert.Equal(2, handler.Requests.Count(r =>
                r.Method == "GET" && r.PathAndQuery == "/api/knowledge/files/" + fileRel));

            // 4) 按 FileId 删除：DB 记录先删，再尽力删远程（顺序与 FTP 时代一致）
            await fs.DeleteFileAsync(record.FileId);
            recordDeleted = true;
            Assert.Null(await db.FileManagements.FindAsync(record.FileId));
            Assert.Contains(fileRel, handler.Deleted);

            // 5) 按远程路径删除（共享 Tab 的调用形态，带前导 /）
            var another = relDir + "/another.txt";
            await fs.DeleteFileAsync("/" + another);
            Assert.Contains(another, handler.Deleted);
        }
        finally
        {
            try { if (File.Exists(savePath)) File.Delete(savePath); } catch { }
            try { if (openedPath != null && File.Exists(openedPath)) File.Delete(openedPath); } catch { }
            // 断言失败时兜底清记录；正常路径已按 FileId 删过，这里不再动
            try
            {
                if (!recordDeleted && db.FileManagements.Any(f => f.FileId == record.FileId))
                    KnowledgeFileRecords.DeleteFileRecord(db, dir, record.Name);
            }
            catch { }
        }
    }

    [Fact(DisplayName = "TC-FSHTTP-04 建目录/删目录走 /api/knowledge/mkdir 与 /delete，路径去前导斜杠")]
    public async Task MkdirAndDeleteDirectory_RouteThroughHttp()
    {
        TestConfigBootstrap.Ensure();
        var handler = new FakeKnowledgeServer();
        using var db = new SageLightDbContext();
        var fs = NewFileService(handler, db);
        var dir = NewDir();
        var relDir = dir.TrimStart('/');

        await fs.CreateDirectoryAsync(dir);
        var mkdir = handler.Requests.Single(r => r.PathAndQuery.StartsWith("/api/knowledge/mkdir"));
        Assert.Contains(relDir, mkdir.Body);

        await fs.DeleteDirectoryAsync(dir);
        var delete = handler.Requests.Single(r => r.PathAndQuery.StartsWith("/api/knowledge/delete"));
        Assert.Contains(relDir, delete.Body);
        Assert.Contains(relDir, handler.Deleted);
    }

    [Fact(DisplayName = "TC-FSHTTP-06 服务器 404：下载给出「文件已不存在」明确提示，不落地任何文件")]
    public async Task Download_MissingOnServer_ThrowsClearFileNotFound()
    {
        TestConfigBootstrap.Ensure();
        var handler = new FakeKnowledgeServer();
        using var db = new SageLightDbContext();
        var fs = NewFileService(handler, db);
        var dir = NewDir();
        var name = $"2018上海-网络借贷信息中介平台合规整改及备案指引逐项解读（1-32全）.docx";
        var record = new FileManagement
        {
            Name = name,
            Path = dir,
            FullPath = $"{dir}/{name}",
            FileSize = 3045285,
            FileType = "docx",
            Keyword = "",
            CreateTime = DateTime.Now,
            CreateUserId = 0
        };
        db.FileManagements.Add(record);
        await db.SaveChangesAsync();

        var saveDir = Path.Combine(Path.GetTempPath(), "fshttp-missing-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(saveDir);
        var savePath = Path.Combine(saveDir, name);
        try
        {
            // FakeKnowledgeServer 未预置该对象 → GET /api/knowledge/files/... 返回 404。
            // 用户看到的必须是「文件在服务器上已不存在」，而不是原始 HttpRequestException。
            var ex = await Assert.ThrowsAsync<FileNotFoundException>(
                () => fs.DownloadFileAsync(record.FileId, savePath));

            Assert.Contains("文件在服务器上已不存在", ex.Message);
            Assert.Contains(name, ex.Message);

            // 失败时不得在目标目录留下半成品或覆盖用户原文件
            Assert.False(File.Exists(savePath));
            Assert.Empty(Directory.GetFiles(saveDir, "*.part", SearchOption.AllDirectories));
        }
        finally
        {
            KnowledgeFileRecords.DeleteFileRecord(db, dir, name);
            try { Directory.Delete(saveDir, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-FSHTTP-05 下载到已存在文件必须整体覆盖（不被 Range 续传旧文件短路/污染）")]
    public async Task Download_ToExistingPath_Overwrites()
    {
        TestConfigBootstrap.Ensure();
        var handler = new FakeKnowledgeServer();
        using var db = new SageLightDbContext();
        var fs = NewFileService(handler, db);
        var dir = NewDir();
        var name = $"existing-{Guid.NewGuid():N}.txt";
        var remote = Encoding.UTF8.GetBytes("remote-fresh");   // 12 字节
        handler.Downloads[dir.TrimStart('/') + "/" + name] = remote;

        var record = new FileManagement
        {
            Name = name,
            Path = dir,
            FullPath = $"{dir}/{name}",
            FileSize = remote.Length,
            FileType = "txt",
            Keyword = "",
            CreateTime = DateTime.Now,
            CreateUserId = 0
        };
        db.FileManagements.Add(record);
        await db.SaveChangesAsync();

        var saveDir = Path.Combine(Path.GetTempPath(), "fshttp-existing-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(saveDir);
        try
        {
            // 三种旧文件：更长（旧实现 416 直接成功 → 旧字节全留）、同长（416 → 旧字节）、
            // 更短（旧实现 206 append → 旧字节 + 远程尾巴，内容损坏）。都必须覆盖成远程内容。
            var cases = new (string Tag, byte[] Old)[]
            {
                ("longer", Encoding.UTF8.GetBytes("old-content-that-is-much-longer-than-remote")),
                ("same-length", Encoding.UTF8.GetBytes("123456789012")),
                ("shorter", Encoding.UTF8.GetBytes("old"))
            };

            foreach (var (tag, old) in cases)
            {
                var savePath = Path.Combine(saveDir, tag + ".txt");
                await File.WriteAllBytesAsync(savePath, old);

                await fs.DownloadFileAsync(record.FileId, savePath);

                Assert.Equal(remote, await File.ReadAllBytesAsync(savePath));
            }
            Assert.Empty(Directory.GetFiles(saveDir, "*.part"));   // 临时文件已清理
        }
        finally
        {
            KnowledgeFileRecords.DeleteFileRecord(db, dir, name);
            try { Directory.Delete(saveDir, true); } catch { }
        }
    }
}
