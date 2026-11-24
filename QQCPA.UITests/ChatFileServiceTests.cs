using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading;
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
        // COS 迁移后 exists 读 COS：经上传端点造数据（双写 COS+本地），直接写本地盘已不够
        var dir = Path.Combine(ServerChatRoot, ProjectId.ToString(), "FsProbe");
        await UploadViaEndpointAsync("FsProbe/x.txt", "x"u8.ToArray());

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
            CosTestConfig.CreateStorage()?.DeletePrefixAsync($"QQCPA/Chat/{ProjectId}/FsProbe/")
                .GetAwaiter().GetResult();
        }
    }

    /// <summary>经聊天上传端点造一个真实文件（init/chunk/complete）。</summary>
    private static async Task UploadViaEndpointAsync(string relativePath, byte[] content)
    {
        using var http = new HttpClient { BaseAddress = new Uri("http://localhost:5000") };
        var fileName = relativePath.Split('/').Last();
        using var initResp = await http.PostAsJsonAsync("/api/chat/upload/init",
            new { projectId = ProjectId, relativePath, fileName, totalSize = content.Length });
        initResp.EnsureSuccessStatusCode();
        using var initDoc = System.Text.Json.JsonDocument.Parse(await initResp.Content.ReadAsStringAsync());
        var uploadId = initDoc.RootElement.GetProperty("uploadId").GetString();
        using var chunkResp = await http.PostAsync(
            $"/api/chat/upload/chunk?uploadId={uploadId}&offset=0", new ByteArrayContent(content));
        chunkResp.EnsureSuccessStatusCode();
        using var doneResp = await http.PostAsJsonAsync("/api/chat/upload/complete",
            new { uploadId, projectId = ProjectId, relativePath, totalSize = content.Length });
        doneResp.EnsureSuccessStatusCode();
    }

    [Fact(DisplayName = "TC-CHATFS-02 ListFolderFilesAsync 返回相对路径与大小，缺失前缀返回空")]
    public async Task ListFolderFilesAsync_ReturnsFiles_EmptyWhenMissing()
    {
        // COS 迁移后 folder 清单读 COS：经上传端点造数据（双写 COS+本地）
        await UploadViaEndpointAsync("FsProbe2/deep/y.txt", "yy"u8.ToArray());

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
            CosTestConfig.CreateStorage()?.DeletePrefixAsync($"QQCPA/Chat/{ProjectId}/FsProbe2/")
                .GetAwaiter().GetResult();
        }
    }

    [Fact(DisplayName = "TC-CHATFS-04 DownloadToFileAsync 目标不存在时全量落盘，内容逐字节相等")]
    public async Task DownloadToFileAsync_WritesWholeFile_WhenTargetMissing()
    {
        var dir = Path.Combine(ServerChatRoot, ProjectId.ToString(), "FsProbe3");
        var payload = new byte[100_000];
        new Random(7).NextBytes(payload);
        // 下载读 COS：经上传端点造数据（双写 COS+本地）
        await UploadViaEndpointAsync("FsProbe3/a.bin", payload);

        var targetDir = Path.Combine(Path.GetTempPath(), "qqcpa_dl_" + Guid.NewGuid().ToString("N"));
        var target = Path.Combine(targetDir, "a.bin");
        try
        {
            var svc = new ChatFileService();
            var n = await svc.DownloadToFileAsync(ProjectId, "FsProbe3/a.bin", target);

            Assert.Equal(payload.Length, n);
            Assert.Equal(payload, File.ReadAllBytes(target));
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
            try
            {
                CosTestConfig.CreateStorage()?.DeletePrefixAsync($"QQCPA/Chat/{ProjectId}/FsProbe3/")
                    .GetAwaiter().GetResult();
            }
            catch { /* 尽力而为 */ }
            try { Directory.Delete(targetDir, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATFS-06 项目文件域清单解析 directories，空目录可见")]
    public async Task ListFolderFilesAsync_ParsesDirectories()
    {
        var prefix = $"FsDirs-{Guid.NewGuid():N}";
        // COS 迁移后清单读 COS：空目录经 mkdir 端点造标记对象
        await ServerProbeFiles.MkdirAsync("projectfiles", ProjectId, $"{prefix}/空目录");
        try
        {
            var svc = new ChatFileService(null, "projectfiles");
            var res = await svc.ListFolderFilesAsync(ProjectId, prefix);

            Assert.NotNull(res.Directories);
            Assert.Contains($"{prefix}/空目录", res.Directories!.Select(d => d.Path));
        }
        finally
        {
            try { Directory.Delete(Path.Combine(@"C:\QQCPA_ProjectFiles", ProjectId.ToString(), prefix), true); } catch { }
            ServerProbeFiles.CleanupCos("projectfiles", ProjectId, prefix);
        }
    }

    [Fact(DisplayName = "TC-CHATFS-07 CreateProjectDirectoryAsync 调用 projectfiles/mkdir 并落盘")]
    public async Task CreateProjectDirectoryAsync_CreatesFolder()
    {
        var prefix = $"FsMk-{Guid.NewGuid():N}";
        var relativePath = $"{prefix}/报告信息 # 1";
        var root = Path.Combine(@"C:\QQCPA_ProjectFiles", ProjectId.ToString(), prefix);
        try
        {
            var svc = new ChatFileService(null, "projectfiles");
            await svc.CreateProjectDirectoryAsync(ProjectId, relativePath);

            Assert.True(Directory.Exists(Path.Combine(root, "报告信息 # 1")), "mkdir 未落盘");
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }

    /// <summary>按请求返回预设响应的假 handler，并记下最后一个请求以便断言请求头。</summary>
    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;
        public HttpRequestMessage? LastRequest { get; private set; }

        public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            LastRequest = request;
            return Task.FromResult(_respond(request));
        }
    }

    [Fact(DisplayName = "TC-CHATFS-05 服务端忽略 Range 回 200 时截断重写，不得与旧字节交错")]
    public async Task DownloadToFileAsync_TruncatesAndRewrites_WhenServerIgnoresRange()
    {
        var payload = new byte[1000];
        new Random(11).NextBytes(payload);
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(payload)
        });
        var svc = new ChatFileService("http://localhost:1/", handler);

        var targetDir = Path.Combine(Path.GetTempPath(), "qqcpa_dl_" + Guid.NewGuid().ToString("N"));
        var target = Path.Combine(targetDir, "a.bin");
        // 预置 400 字节旧内容，模拟上次中断留下的半截文件
        Directory.CreateDirectory(targetDir);
        File.WriteAllBytes(target, Enumerable.Repeat((byte)0xEE, 400).ToArray());

        try
        {
            var n = await svc.DownloadToFileAsync(ProjectId, "FsProbe3/a.bin", target);

            // 若 200 分支错用了追加写法，这里会得到 400+1000=1400 字节且前 400 个是 0xEE
            Assert.Equal(payload.Length, File.ReadAllBytes(target).Length);
            Assert.Equal(payload, File.ReadAllBytes(target));
            Assert.Equal(payload.Length, n);
        }
        finally
        {
            try { Directory.Delete(targetDir, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATFS-06 已有半截文件时带 Range 从断点续写，只拉剩余字节")]
    public async Task DownloadToFileAsync_ResumesFromPartial_WithRangeHeader()
    {
        var payload = new byte[1000];
        new Random(11).NextBytes(payload);
        const int have = 400;
        var tail = payload.Skip(have).ToArray();

        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.PartialContent)
        {
            Content = new ByteArrayContent(tail)
        });
        var svc = new ChatFileService("http://localhost:1/", handler);

        var targetDir = Path.Combine(Path.GetTempPath(), "qqcpa_dl_" + Guid.NewGuid().ToString("N"));
        var target = Path.Combine(targetDir, "a.bin");
        Directory.CreateDirectory(targetDir);
        File.WriteAllBytes(target, payload.Take(have).ToArray()); // 前半截已是正确内容

        try
        {
            var n = await svc.DownloadToFileAsync(ProjectId, "FsProbe3/a.bin", target);

            Assert.NotNull(handler.LastRequest);
            Assert.Equal($"bytes={have}-", handler.LastRequest!.Headers.Range?.ToString());
            // 返回最终文件长度，而非本次追加的字节数——调用方要拿它和清单大小比对
            Assert.Equal(payload.Length, n);
            Assert.Equal(payload, File.ReadAllBytes(target));
        }
        finally
        {
            try { Directory.Delete(targetDir, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATFS-07 服务端回 416 时视为已完成，本地文件原样保留")]
    public async Task DownloadToFileAsync_Treats416AsComplete()
    {
        var payload = new byte[1000];
        new Random(11).NextBytes(payload);
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable));
        var svc = new ChatFileService("http://localhost:1/", handler);

        var targetDir = Path.Combine(Path.GetTempPath(), "qqcpa_dl_" + Guid.NewGuid().ToString("N"));
        var target = Path.Combine(targetDir, "a.bin");
        Directory.CreateDirectory(targetDir);
        File.WriteAllBytes(target, payload); // 本地已完整

        try
        {
            var n = await svc.DownloadToFileAsync(ProjectId, "FsProbe3/a.bin", target);

            Assert.Equal(payload.Length, n);
            Assert.Equal(payload, File.ReadAllBytes(target));
        }
        finally
        {
            try { Directory.Delete(targetDir, true); } catch { }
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
