using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 续传所需的两个只读端点直测（真 HTTP，非 mock）。
/// 前置：FileServer 在线（http://localhost:5000/healthz 返回 ok）。
/// </summary>
[Collection("QQCPA Backend")]
public class ChatUploadEndpointTests
{
    private const int ProjectId = 52987;
    private const string ServerChatRoot = @"C:\QQCPA_ChatFiles";
    private static readonly HttpClient Http = new() { BaseAddress = new Uri("http://localhost:5000") };

    private readonly ITestOutputHelper _out;

    public ChatUploadEndpointTests(ITestOutputHelper output) => _out = output;

    private static void RequireServer()
    {
        var resp = Http.GetAsync("/healthz").GetAwaiter().GetResult();
        Assert.True(resp.IsSuccessStatusCode, "FileServer 未在线：先启动 QQCPA.FileServer（http://localhost:5000/healthz）");
    }

    [Fact(DisplayName = "TC-CHATAPI-01 exists 端点只回已存在路径，坏路径进 invalid 且不拖垮整批")]
    public async Task ExistsEndpoint_ReturnsOnlyExisting_SeparatesInvalid()
    {
        RequireServer();

        // 造两个真实文件 + 一个不存在的路径 + 一个非法路径
        var dir = Path.Combine(ServerChatRoot, ProjectId.ToString(), "ExistsProbe");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "a.txt"), "a");
        File.WriteAllText(Path.Combine(dir, "b.txt"), "bb");

        try
        {
            var payload = new
            {
                projectId = ProjectId,
                paths = new[] { "ExistsProbe/a.txt", "ExistsProbe/b.txt", "ExistsProbe/missing.txt", "ExistsProbe/../escape.txt" }
            };
            using var resp = await Http.PostAsJsonAsync("/api/chat/upload/exists", payload);
            resp.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());

            var existing = doc.RootElement.GetProperty("existing").EnumerateArray().Select(e => e.GetString()!).ToList();
            var invalid = doc.RootElement.GetProperty("invalid").EnumerateArray().Select(e => e.GetString()!).ToList();
            _out.WriteLine($"existing={string.Join(",", existing)} invalid={string.Join(",", invalid)}");

            Assert.Equal(new[] { "ExistsProbe/a.txt", "ExistsProbe/b.txt" }, existing.OrderBy(x => x).ToArray());
            Assert.Contains("ExistsProbe/../escape.txt", invalid);
            Assert.DoesNotContain("ExistsProbe/missing.txt", existing);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATAPI-02 folder 端点列举文件与大小，前缀不存在返回空清单而非 404")]
    public async Task FolderEndpoint_ListsFiles_EmptyWhenPrefixMissing()
    {
        RequireServer();

        var dir = Path.Combine(ServerChatRoot, ProjectId.ToString(), "FolderProbe", "sub");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "c.txt"), "ccc");

        try
        {
            using (var resp = await Http.GetAsync($"/api/chat/upload/folder?projectId={ProjectId}&prefix=FolderProbe"))
            {
                resp.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                var files = doc.RootElement.GetProperty("files").EnumerateArray().ToList();
                _out.WriteLine($"files={string.Join(",", files.Select(f => f.GetProperty("path").GetString()))}");
                Assert.Single(files);
                Assert.Equal("FolderProbe/sub/c.txt", files[0].GetProperty("path").GetString());
                Assert.Equal(3, files[0].GetProperty("size").GetInt64());
                Assert.False(doc.RootElement.GetProperty("truncated").GetBoolean());
            }

            using (var resp = await Http.GetAsync($"/api/chat/upload/folder?projectId={ProjectId}&prefix=NoSuchPrefix"))
            {
                Assert.Equal(System.Net.HttpStatusCode.OK, resp.StatusCode);
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                Assert.Empty(doc.RootElement.GetProperty("files").EnumerateArray().ToList());
            }
        }
        finally
        {
            try { Directory.Delete(Path.Combine(ServerChatRoot, ProjectId.ToString(), "FolderProbe"), true); } catch { }
        }
    }
}
