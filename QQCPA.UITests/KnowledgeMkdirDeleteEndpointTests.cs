using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using QQCPA.FileServer;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 知识库 mkdir/delete 端点直测（spec 2026-11-23 Task 6）。
/// mkdir 在 COS 上以 0 字节标记对象 {rel}/ 表示空目录；delete 以 COS 为准，
/// 文件/文件夹/不存在三态分别返回 file/folder/missing。
/// 前置：新版 FileServer 在线（http://localhost:5000）。
/// </summary>
[Collection("QQCPA Backend")]
public class KnowledgeMkdirDeleteEndpointTests : IDisposable
{
    // 通道只接受 Knowledge/MyFiles/Customer/Finance/Personnel 首段（审查 I1），故探测前缀落在
    // Knowledge/_test/knowledge6（COS 键 QQCPA/Knowledge/_test/…），测完由 Dispose 清理。
    private const string Root = "Knowledge/_test/knowledge6";
    private static readonly HttpClient Http = new() { BaseAddress = new Uri("http://localhost:5000") };

    private readonly ITestOutputHelper _out;
    private readonly ICosStorage? _cos;
    private readonly string _prefix = $"{Root}/{Guid.NewGuid():N}";

    public KnowledgeMkdirDeleteEndpointTests(ITestOutputHelper output)
    {
        _out = output;
        _cos = CosTestConfig.CreateStorage(_out);
    }

    public void Dispose()
    {
        if (_cos is not null)
        {
            try { _cos.DeletePrefixAsync($"QQCPA/{_prefix}/").GetAwaiter().GetResult(); }
            catch (Exception ex) { _out.WriteLine($"清理 COS 失败(忽略): {ex.Message}"); }
        }
        try { Directory.Delete(Path.Combine(@"C:\QQCPA_Files", _prefix.Replace('/', '\\')), true); }
        catch { /* 尽力而为 */ }
    }

    private static void RequireServer()
    {
        var resp = Http.GetAsync("/healthz").GetAwaiter().GetResult();
        Assert.True(resp.IsSuccessStatusCode, "FileServer 未在线：先启动 QQCPA.FileServer");
    }

    private static MemoryStream Bytes(string text) => new(Encoding.UTF8.GetBytes(text));

    [Fact(DisplayName = "TC-KMD-01 mkdir 在 COS 写 0 字节标记对象，返回规范化 path")]
    public async Task Mkdir_CreatesZeroByteMarker()
    {
        RequireServer();
        Assert.NotNull(_cos);
        var rel = $"{_prefix}/新建文件夹/子目录";

        using var resp = await Http.PostAsJsonAsync("/api/knowledge/mkdir", new { relativePath = rel });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        Assert.Equal(rel, doc.RootElement.GetProperty("path").GetString());

        var marker = await _cos!.HeadObjectAsync($"QQCPA/{rel}/");
        Assert.NotNull(marker);
        Assert.Equal(0, marker!.Size);
    }

    [Fact(DisplayName = "TC-KMD-02 delete 文件：kind=file、deletedFiles=1，COS 对象消失")]
    public async Task Delete_File()
    {
        RequireServer();
        Assert.NotNull(_cos);
        var rel = $"{_prefix}/file.txt";
        await _cos!.PutObjectAsync($"QQCPA/{rel}", Bytes("abc"));

        using var resp = await Http.PostAsJsonAsync("/api/knowledge/delete", new { relativePath = rel });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        _out.WriteLine(doc.RootElement.GetRawText());
        Assert.Equal("file", doc.RootElement.GetProperty("kind").GetString());
        Assert.Equal(1, doc.RootElement.GetProperty("deletedFiles").GetInt32());
        Assert.Null(await _cos.HeadObjectAsync($"QQCPA/{rel}"));
    }

    [Fact(DisplayName = "TC-KMD-03 delete 文件夹：递归删 COS 前缀，kind=folder 且计数一致")]
    public async Task Delete_Folder()
    {
        RequireServer();
        Assert.NotNull(_cos);
        var dir = $"{_prefix}/folder";
        await _cos!.PutObjectAsync($"QQCPA/{dir}/a.txt", Bytes("a"));
        await _cos.PutObjectAsync($"QQCPA/{dir}/sub/b.txt", Bytes("bb"));

        using var resp = await Http.PostAsJsonAsync("/api/knowledge/delete", new { relativePath = dir });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        Assert.Equal("folder", doc.RootElement.GetProperty("kind").GetString());
        Assert.Equal(2, doc.RootElement.GetProperty("deletedFiles").GetInt32());
        var left = await _cos.ListAsync($"QQCPA/{dir}/", null, 100);
        Assert.Empty(left.Items);
    }

    [Fact(DisplayName = "TC-KMD-04 delete 不存在的路径：kind=missing 幂等")]
    public async Task Delete_Missing()
    {
        RequireServer();
        var rel = $"{_prefix}/no/such/path";

        using var resp = await Http.PostAsJsonAsync("/api/knowledge/delete", new { relativePath = rel });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        Assert.Equal("missing", doc.RootElement.GetProperty("kind").GetString());
        Assert.Equal(0, doc.RootElement.GetProperty("deletedFiles").GetInt32());
    }

    [Fact(DisplayName = "TC-KMD-05 mkdir/delete 拒绝目录穿越路径（400）")]
    public async Task Traversal_Rejected()
    {
        RequireServer();
        foreach (var url in new[] { "/api/knowledge/mkdir", "/api/knowledge/delete" })
        {
            using var resp = await Http.PostAsJsonAsync(url, new { relativePath = "../escape" });
            _out.WriteLine($"{url} -> {(int)resp.StatusCode}");
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        }
    }

    [Fact(DisplayName = "TC-KMD-10 mkdir 拒绝 _temp 首段，且不留下 COS 标记")]
    public async Task Mkdir_RejectsSharedTempWithoutMarker()
    {
        RequireServer();
        Assert.NotNull(_cos);
        using var resp = await Http.PostAsJsonAsync("/api/knowledge/mkdir", new { relativePath = "_temp/x" });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Null(await _cos!.HeadObjectAsync("QQCPA/_temp/x/"));
    }

    [Fact(DisplayName = "TC-KMD-11 跨域 delete 拒绝 400，目标域 COS 对象完好（审查 I1）")]
    public async Task CrossDomain_Delete_Rejected_TargetIntact()
    {
        RequireServer();
        Assert.NotNull(_cos);
        // 模拟审查给出的攻击路径：knowledge 通道 rel 指向 ProjectFiles 域。
        // 对象放在 ProjectFiles/_test/ 子前缀下，测完立即删除，避免污染业务数据。
        var crossRel = $"ProjectFiles/_test/knowledge6-cross/{Guid.NewGuid():N}/victim.txt";
        var key = $"QQCPA/{crossRel}";
        await _cos!.PutObjectAsync(key, Bytes("must-survive"));
        try
        {
            using var resp = await Http.PostAsJsonAsync("/api/knowledge/delete",
                new { relativePath = crossRel });
            _out.WriteLine($"delete -> {(int)resp.StatusCode}");
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);

            var head = await _cos.HeadObjectAsync(key);
            Assert.NotNull(head);
            Assert.Equal(Encoding.UTF8.GetByteCount("must-survive"), head!.Size);
        }
        finally
        {
            try { await _cos.DeleteObjectAsync(key); } catch { /* 尽力而为 */ }
        }
    }

    [Fact(DisplayName = "TC-KMD-12 跨域 mkdir 拒绝 400，不写任何跨域标记对象（审查 I1）")]
    public async Task CrossDomain_Mkdir_Rejected_NoMarker()
    {
        RequireServer();
        Assert.NotNull(_cos);
        var crossRel = $"Chat/_test/knowledge6-cross/{Guid.NewGuid():N}/evil";
        var markerKey = $"QQCPA/{crossRel}/";

        using var resp = await Http.PostAsJsonAsync("/api/knowledge/mkdir",
            new { relativePath = crossRel });
        _out.WriteLine($"mkdir -> {(int)resp.StatusCode}");
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Null(await _cos!.HeadObjectAsync(markerKey));
    }
}

/// <summary>
/// KnowledgeFileService.MkdirAsync/DeleteAsync 的客户端行为（假 HttpMessageHandler，无网络无服务端）：
/// 断言路由、请求体与响应 JSON 反序列化。
/// </summary>
public class KnowledgeFileServiceMkdirDeleteRouteTests
{
    private sealed class FakeHandler : HttpMessageHandler
    {
        public List<(string Method, string Url, string? Body)> Requests { get; } = new();
        public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } =
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content?.ReadAsStringAsync(ct).GetAwaiter().GetResult();
            Requests.Add((request.Method.Method, request.RequestUri!.PathAndQuery, body));
            return Task.FromResult(Respond(request));
        }
    }

    [Fact(DisplayName = "TC-KMD-06 MkdirAsync POST /api/knowledge/mkdir 并返回 path")]
    public async Task MkdirAsync_PostsAndReturnsPath()
    {
        var handler = new FakeHandler
        {
            Respond = _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"path":"Knowledge/A/B"}""", Encoding.UTF8, "application/json")
            }
        };
        var svc = new KnowledgeFileService("http://test", handler);

        var path = await svc.MkdirAsync("Knowledge/A/B");

        Assert.Equal("Knowledge/A/B", path);
        var req = handler.Requests.Single();
        Assert.Equal("POST", req.Method);
        Assert.Equal("/api/knowledge/mkdir", req.Url);
        Assert.Contains("\"relativePath\":\"Knowledge/A/B\"", req.Body);
    }

    [Fact(DisplayName = "TC-KMD-07 DeleteAsync POST /api/knowledge/delete 并反序列化 kind/deletedFiles")]
    public async Task DeleteAsync_PostsAndDeserializesFolder()
    {
        var handler = new FakeHandler
        {
            Respond = _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"kind":"folder","deletedFiles":3}""", Encoding.UTF8, "application/json")
            }
        };
        var svc = new KnowledgeFileService("http://test", handler);

        var result = await svc.DeleteAsync("Knowledge/A/B");

        Assert.Equal("folder", result.Kind);
        Assert.Equal(3, result.DeletedFiles);
        var req = handler.Requests.Single();
        Assert.Equal("POST", req.Method);
        Assert.Equal("/api/knowledge/delete", req.Url);
        Assert.Contains("\"relativePath\":\"Knowledge/A/B\"", req.Body);
    }

    [Fact(DisplayName = "TC-KMD-08 DeleteAsync missing 幂等：kind=missing、deletedFiles=0")]
    public async Task DeleteAsync_Missing()
    {
        var handler = new FakeHandler
        {
            Respond = _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"kind":"missing","deletedFiles":0}""", Encoding.UTF8, "application/json")
            }
        };
        var svc = new KnowledgeFileService("http://test", handler);

        var result = await svc.DeleteAsync("Knowledge/none");

        Assert.Equal("missing", result.Kind);
        Assert.Equal(0, result.DeletedFiles);
    }

    [Fact(DisplayName = "TC-KMD-09 非 2xx 响应沿用 EnsureSuccessStatusCode 抛错")]
    public async Task DeleteAsync_NonSuccessThrows()
    {
        var handler = new FakeHandler
        {
            Respond = _ => new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("bad") }
        };
        var svc = new KnowledgeFileService("http://test", handler);

        await Assert.ThrowsAsync<HttpRequestException>(() => svc.DeleteAsync("Knowledge/A"));
    }
}
