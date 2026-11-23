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

    /// <summary>经知识库上传端点造一个真实文件（COS 迁移后 exists 读 COS，直接写本地盘已不够）。</summary>
    private static async Task UploadViaEndpointAsync(string relativePath, byte[] content)
    {
        using (var initResp = await Http.PostAsJsonAsync("/api/knowledge/upload/init",
            new { relativePath, totalSize = content.Length }))
        {
            initResp.EnsureSuccessStatusCode();
            using var initDoc = JsonDocument.Parse(await initResp.Content.ReadAsStringAsync());
            var uploadId = initDoc.RootElement.GetProperty("uploadId").GetString();
            using var chunkResp = await Http.PostAsync(
                $"/api/knowledge/upload/chunk?uploadId={uploadId}&offset=0", new ByteArrayContent(content));
            chunkResp.EnsureSuccessStatusCode();
            using var doneResp = await Http.PostAsJsonAsync("/api/knowledge/upload/complete",
                new { uploadId, relativePath, totalSize = content.Length });
            doneResp.EnsureSuccessStatusCode();
        }
    }

    /// <summary>清理本测试类在 COS 上留下的探测对象（直删存储层）。</summary>
    private static void CleanupCosPrefix(string prefix)
    {
        var cos = CosTestConfig.CreateStorage();
        if (cos is null) return;
        try { cos.DeletePrefixAsync(prefix).GetAwaiter().GetResult(); } catch { /* 尽力而为 */ }
    }

    [Fact(DisplayName = "TC-KAPI-01 init/chunk/complete 上传往返，文件落到知识库根下")]
    public async Task UploadRoundtrip_WritesFileUnderKnowledgeRoot()
    {
        RequireServer();
        try
        {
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
        finally
        {
            try { Directory.Delete(ProbeDir, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-KAPI-02 exists 批量判存，坏路径进 invalid；folder 清单含递归文件")]
    public async Task ExistsAndFolder_SeparateInvalid_ListRecursive()
    {
        RequireServer();
        await UploadViaEndpointAsync("Knowledge/_endpointtest/sub/c.txt", "ccc"u8.ToArray());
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
            CleanupCosPrefix("QQCPA/Knowledge/_endpointtest/");
        }
    }

    [Fact(DisplayName = "TC-KAPI-03 下载支持 Range；目录穿越与空路径被拒")]
    public async Task Download_RangeSupported_TraversalRejected()
    {
        RequireServer();
        // 下载读 COS：经上传端点造数据
        await UploadViaEndpointAsync("Knowledge/_endpointtest/range.txt", "0123456789"u8.ToArray());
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

            // 注：%2F 型穿越被 Kestrel/路由层在 handler 之前折叠为点段归一化，返回 404（chat 组同行为）；
            // %5C（反斜杠）型才到达 handler 并被 SanitizeRelativePath 拒绝为 400。
            // 与 TC-CHATAPI-04 惯例一致：断言 4xx 而非精确状态码（穿越被拒即可）。
            using (var resp = await Http.GetAsync("/api/knowledge/files/..%2Fweb.config"))
            {
                Assert.True((int)resp.StatusCode is >= 400 and < 500,
                    $"穿越路径应返回 4xx，实际 {(int)resp.StatusCode}");
            }

            using (var resp = await Http.GetAsync("/api/knowledge/files/..%5Cweb.config"))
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
            CleanupCosPrefix("QQCPA/Knowledge/_endpointtest/");
        }
    }

    [Fact(DisplayName = "TC-KAPI-04 知识库通道拒绝跨域首段（download/exists/folder/init → 400）（审查 I1）")]
    public async Task CrossDomainPaths_Rejected()
    {
        RequireServer();

        using (var resp = await Http.GetAsync("/api/knowledge/files/Chat/_test/knowledge6-cross/x.txt"))
        {
            _out.WriteLine($"download Chat/... -> {(int)resp.StatusCode}");
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        }

        using (var resp = await Http.PostAsJsonAsync("/api/knowledge/upload/exists",
            new { paths = new[] { "ProjectFiles/_test/knowledge6-cross/x.txt" } }))
        {
            _out.WriteLine($"exists ProjectFiles/... -> {(int)resp.StatusCode}");
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        }

        using (var resp = await Http.GetAsync("/api/knowledge/upload/folder?prefix=ProjectFiles"))
        {
            _out.WriteLine($"folder ProjectFiles -> {(int)resp.StatusCode}");
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        }

        using (var resp = await Http.PostAsJsonAsync("/api/knowledge/upload/init",
            new { relativePath = "Chat/_test/knowledge6-cross/x.txt", totalSize = 1L }))
        {
            _out.WriteLine($"init Chat/... -> {(int)resp.StatusCode}");
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        }
    }

    [Theory(DisplayName = "TC-KAPI-05 各合法业务根（Knowledge/MyFiles/Customer/Finance/Personnel）上传/判存/下载/删除均可用")]
    [InlineData("Knowledge")]
    [InlineData("MyFiles")]
    [InlineData("Customer")]
    [InlineData("Finance")]
    [InlineData("Personnel")]
    public async Task AllowedChannelRoots_WorkEndToEnd(string domain)
    {
        RequireServer();
        var guid = Guid.NewGuid().ToString("N");
        var rel = $"{domain}/_test/knowledge6-allowed/{guid}/probe.txt";
        var localPath = Path.Combine(ServerKnowledgeRoot, rel.Replace('/', '\\'));
        var content = Encoding.UTF8.GetBytes("allowed-domain-body");
        try
        {
            // init → chunk → complete（上传）
            await UploadViaEndpointAsync(rel, content);

            // exists
            using (var resp = await Http.PostAsJsonAsync("/api/knowledge/upload/exists",
                new { paths = new[] { rel } }))
            {
                Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                var existing = doc.RootElement.GetProperty("existing").EnumerateArray()
                    .Select(e => e.GetString()).ToList();
                Assert.Contains(rel, existing);
            }

            // download（全量，逐字节）
            var escaped = string.Join("/", rel.Split('/').Select(Uri.EscapeDataString));
            using (var resp = await Http.GetAsync($"/api/knowledge/files/{escaped}"))
            {
                Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
                Assert.Equal(content, await resp.Content.ReadAsByteArrayAsync());
            }

            // delete
            using (var resp = await Http.PostAsJsonAsync("/api/knowledge/delete",
                new { relativePath = rel }))
            {
                Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                Assert.Equal("file", doc.RootElement.GetProperty("kind").GetString());
                Assert.Equal(1, doc.RootElement.GetProperty("deletedFiles").GetInt32());
            }

            var cos = CosTestConfig.CreateStorage();
            if (cos is not null)
                Assert.Null(await cos.HeadObjectAsync($"QQCPA/{rel}"));
        }
        finally
        {
            CleanupCosPrefix($"QQCPA/{domain}/_test/knowledge6-allowed/{guid}/");
            try { Directory.Delete(Path.GetDirectoryName(localPath)!, true); } catch { }
        }
    }

    [Theory(DisplayName = "TC-KAPI-06 禁止首段（Chat/ProjectFiles/Legacy/_test）的 download/exists/init/delete 一律 400")]
    [InlineData("Chat/_test/knowledge6-cross/x.txt")]
    [InlineData("ProjectFiles/_test/knowledge6-cross/x.txt")]
    [InlineData("Legacy/_test/knowledge6-cross/x.txt")]
    [InlineData("_test/knowledge6-cross/x.txt")]
    public async Task DisallowedChannelRoots_Rejected(string rel)
    {
        RequireServer();

        var escaped = string.Join("/", rel.Split('/').Select(Uri.EscapeDataString));
        using (var resp = await Http.GetAsync($"/api/knowledge/files/{escaped}"))
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);

        using (var resp = await Http.PostAsJsonAsync("/api/knowledge/upload/exists",
            new { paths = new[] { rel } }))
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);

        using (var resp = await Http.PostAsJsonAsync("/api/knowledge/upload/init",
            new { relativePath = rel, totalSize = 1L }))
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);

        using (var resp = await Http.PostAsJsonAsync("/api/knowledge/delete",
            new { relativePath = rel }))
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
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
