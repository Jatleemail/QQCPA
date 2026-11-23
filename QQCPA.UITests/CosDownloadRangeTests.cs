using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 文件下载端点从 COS 流式返回，并保留 HTTP Range 语义
/// （客户端文件夹下载的 .part 断点续传依赖它）。
/// </summary>
[Collection("QQCPA Backend")]
public class CosDownloadRangeTests
{
    private const int ProjectId = 52987;
    private static readonly HttpClient Http = new() { BaseAddress = new Uri("http://localhost:5000") };
    private readonly ITestOutputHelper _out;
    private readonly string _prefix = $"CosDl-{Guid.NewGuid():N}";

    public CosDownloadRangeTests(ITestOutputHelper output) => _out = output;

    private static void RequireServer()
    {
        var resp = Http.GetAsync("/healthz").GetAwaiter().GetResult();
        Assert.True(resp.IsSuccessStatusCode, "FileServer 未在线");
    }

    /// <summary>只往 COS 放对象（不落本地）——下载源必须是 COS，本地副本不参与读路径。</summary>
    private async Task<string> PrepareFileAsync(string name, byte[] content)
    {
        var rel = $"{_prefix}/{name}";
        var cos = CosTestConfig.CreateStorage(_out);
        Assert.NotNull(cos);
        await cos!.PutObjectAsync($"QQCPA/ProjectFiles/{ProjectId}/{rel}", new System.IO.MemoryStream(content));
        // 确认本地不存在，排除本地盘兜底
        var local = System.IO.Path.Combine(@"C:\QQCPA_ProjectFiles", ProjectId.ToString(), rel);
        Assert.False(System.IO.File.Exists(local), "测试前提：本地不应有该文件");
        return rel;
    }

    private static string UrlOf(string rel) =>
        $"/api/projectfiles/files/{ProjectId}/{string.Join("/", rel.Split('/').Select(Uri.EscapeDataString))}";

    [Fact(DisplayName = "COS-DL-01 全量下载 200，字节一致")]
    public async Task Download_Full200()
    {
        RequireServer();
        try
        {
            var content = Enumerable.Range(0, 10).Select(i => (byte)i).ToArray();
            var rel = await PrepareFileAsync("full.bin", content);

            using var resp = await Http.GetAsync(UrlOf(rel));

            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            Assert.Equal(content, await resp.Content.ReadAsByteArrayAsync());
        }
        finally { ServerProbeFiles.CleanupCos("projectfiles", ProjectId, _prefix); }
    }

    [Fact(DisplayName = "COS-DL-02 Range 3-5 → 206，Content-Range 正确")]
    public async Task Download_Range206()
    {
        RequireServer();
        try
        {
            var content = Enumerable.Range(0, 10).Select(i => (byte)i).ToArray();
            var rel = await PrepareFileAsync("range.bin", content);

            using var req = new HttpRequestMessage(HttpMethod.Get, UrlOf(rel));
            req.Headers.Range = new RangeHeaderValue(3, 5);
            using var resp = await Http.SendAsync(req);

            Assert.Equal(HttpStatusCode.PartialContent, resp.StatusCode);
            Assert.Equal(new byte[] { 3, 4, 5 }, await resp.Content.ReadAsByteArrayAsync());
            Assert.Equal("bytes 3-5/10", resp.Content.Headers.ContentRange!.ToString());
        }
        finally { ServerProbeFiles.CleanupCos("projectfiles", ProjectId, _prefix); }
    }

    [Fact(DisplayName = "COS-DL-03 Range 起点越过末尾 → 416")]
    public async Task Download_RangeBeyond416()
    {
        RequireServer();
        try
        {
            var rel = await PrepareFileAsync("beyond.bin", new byte[10]);

            using var req = new HttpRequestMessage(HttpMethod.Get, UrlOf(rel));
            req.Headers.Range = new RangeHeaderValue(20, null);
            using var resp = await Http.SendAsync(req);

            Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, resp.StatusCode);
        }
        finally { ServerProbeFiles.CleanupCos("projectfiles", ProjectId, _prefix); }
    }

    [Fact(DisplayName = "COS-DL-04 不存在 → 404")]
    public async Task Download_Missing404()
    {
        RequireServer();
        using var resp = await Http.GetAsync(UrlOf($"{_prefix}/nope.bin"));
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }

    [Fact(DisplayName = "COS-DL-05 中文文件名可下载")]
    public async Task Download_ChineseFileName()
    {
        RequireServer();
        try
        {
            var content = "中文内容"u8.ToArray();
            var rel = await PrepareFileAsync("测试 文件（1）.txt", content);

            using var resp = await Http.GetAsync(UrlOf(rel));

            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            Assert.Equal(content, await resp.Content.ReadAsByteArrayAsync());
            _out.WriteLine($"Content-Disposition={resp.Content.Headers.ContentDisposition}");
        }
        finally { ServerProbeFiles.CleanupCos("projectfiles", ProjectId, _prefix); }
    }

    [Fact(DisplayName = "COS-DL-06 知识库下载同样走 COS 且支持 Range")]
    public async Task Download_KnowledgeRange()
    {
        RequireServer();
        var rel = $"Knowledge/_cosdl/{Guid.NewGuid():N}/k.bin";
        try
        {
            var content = Enumerable.Range(0, 10).Select(i => (byte)(i * 2)).ToArray();
            // 只放 COS，不落本地：下载必须从 COS 取
            var cos = CosTestConfig.CreateStorage(_out);
            Assert.NotNull(cos);
            await cos!.PutObjectAsync($"QQCPA/{rel}", new System.IO.MemoryStream(content));
            Assert.False(System.IO.File.Exists(System.IO.Path.Combine(@"C:\QQCPA_Files", rel)), "测试前提：本地不应有该文件");

            using var req = new HttpRequestMessage(HttpMethod.Get,
                "/api/knowledge/files/" + string.Join("/", rel.Split('/').Select(Uri.EscapeDataString)));
            req.Headers.Range = new RangeHeaderValue(2, 4);
            using var resp = await Http.SendAsync(req);

            Assert.Equal(HttpStatusCode.PartialContent, resp.StatusCode);
            Assert.Equal(content[2..5], await resp.Content.ReadAsByteArrayAsync());
        }
        finally { ServerProbeFiles.CleanupCos("knowledge", ProjectId, "Knowledge/_cosdl"); }
    }
}
