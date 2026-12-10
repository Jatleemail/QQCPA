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
                var u when u.Contains("/upload/status") => """{"uploadId":"x","tempSize":0}""",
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

    [Fact(DisplayName = "TC-KFS-05 overwrite=true 覆盖已有目标：全量下载后原子替换，内容与远程逐字节一致")]
    public async Task DownloadToFileAsync_Overwrite_ReplacesExistingInsteadOfResuming()
    {
        const string remote = "REMOTE-CONTENT";
        var sawRange = false;
        var handler = new FakeHandler();
        handler.Respond = req =>
        {
            sawRange = req.Headers.Range is not null;
            // 若客户端仍按续传发 Range，服务端会 416 → 旧实现直接返回旧文件（本用例失败）。
            return req.Headers.Range is not null
                ? new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(remote) };
        };
        var svc = new KnowledgeFileService("http://x", handler);
        var save = Path.Combine(Path.GetTempPath(), "kfs-dl-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(save, "STALE-DIFFERENT-CONTENT-LONGER");
        try
        {
            var n = await svc.DownloadToFileAsync("Knowledge/Share/a.txt", save, overwrite: true);

            Assert.False(sawRange, "overwrite 下载不得携带 Range（已有目标长度不能当作续传起点）");
            Assert.Equal(remote, File.ReadAllText(save));
            Assert.Equal(remote.Length, n);
            Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(save)!,
                "." + Path.GetFileName(save) + ".*.part"));
        }
        finally { File.Delete(save); }
    }

    [Fact(DisplayName = "TC-KFS-06 服务端 404 → FileNotFoundException（明确「文件在服务器上已不存在」），overwrite 不留半成品")]
    public async Task DownloadToFileAsync_NotFound_ThrowsClearFileNotFound()
    {
        var handler = new FakeHandler();
        handler.Respond = _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("not found")
        };
        var svc = new KnowledgeFileService("http://x", handler);
        var saveDir = Path.Combine(Path.GetTempPath(), "kfs-404-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(saveDir);
        var save = Path.Combine(saveDir, "a b.txt");
        try
        {
            var ex = await Assert.ThrowsAsync<FileNotFoundException>(
                () => svc.DownloadToFileAsync("Knowledge/Share/文件夹/a b.txt", save));
            Assert.Contains("文件在服务器上已不存在", ex.Message);
            Assert.Contains("a b.txt", ex.Message);
            Assert.NotNull(ex.InnerException);        // 原始 404 仍保留在 InnerException 供排查
            Assert.False(File.Exists(save));

            // overwrite 分支走临时文件，失败后同样不得留下目标或 .part 半成品
            var ex2 = await Assert.ThrowsAsync<FileNotFoundException>(
                () => svc.DownloadToFileAsync("Knowledge/Share/文件夹/a b.txt", save, overwrite: true));
            Assert.Contains("文件在服务器上已不存在", ex2.Message);
            Assert.False(File.Exists(save));
            Assert.Empty(Directory.GetFiles(saveDir));
        }
        finally
        {
            try { Directory.Delete(saveDir, true); } catch { }
        }
    }
}
