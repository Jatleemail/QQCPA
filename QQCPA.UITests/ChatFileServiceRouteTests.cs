using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>ChatFileService 路由前缀 / delete / mtime 客户端行为直测（假 HttpMessageHandler，无服务端依赖）。</summary>
[Collection("QQCPA Backend")]
public class ChatFileServiceRouteTests
{
    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = new();

        public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } =
            _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                // exists/folder 两个 JSON 端点的超集响应，默认对全部端点够用
                Content = new StringContent("{\"existing\":[],\"invalid\":[],\"files\":[],\"truncated\":false}",
                    Encoding.UTF8, "application/json")
            };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(Respond(request));
        }
    }

    [Fact(DisplayName = "TC-PFSVC-01 默认前缀走 /api/chat，projectfiles 前缀走 /api/projectfiles")]
    public async Task RoutePrefix_SelectsApiGroup()
    {
        var chatHandler = new RecordingHandler();
        var chat = new ChatFileService("http://test", chatHandler);
        await chat.GetExistingAsync(1, new[] { "a.txt" });
        Assert.Equal("/api/chat/upload/exists", chatHandler.Requests[0].RequestUri!.AbsolutePath);

        var pfHandler = new RecordingHandler();
        var pf = new ChatFileService("http://test", pfHandler, "projectfiles");
        await pf.GetExistingAsync(1, new[] { "a.txt" });
        Assert.Equal("/api/projectfiles/upload/exists", pfHandler.Requests[0].RequestUri!.AbsolutePath);

        await pf.ListFolderFilesAsync(1, "x");
        Assert.Equal("/api/projectfiles/upload/folder",
            pfHandler.Requests[1].RequestUri!.AbsolutePath.Split('?')[0]);

        await pf.DownloadAsync(1, "a b/c.txt", PathOf("t.dat"));
        Assert.Equal("/api/projectfiles/files/1/a%20b/c.txt", pfHandler.Requests[2].RequestUri!.AbsolutePath);
    }

    private static string PathOf(string name) => System.IO.Path.Combine(System.IO.Path.GetTempPath(), name);

    [Fact(DisplayName = "TC-PFSVC-02 DeleteAsync POST 到 {前缀}/delete，body 含 projectId 与 relativePath")]
    public async Task DeleteAsync_PostsToDeleteEndpoint()
    {
        var h = new RecordingHandler();
        var svc = new ChatFileService("http://test", h, "projectfiles");
        await svc.DeleteAsync(52987, "Folder/x.txt");

        var req = h.Requests.Single();
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.Equal("/api/projectfiles/delete", req.RequestUri!.AbsolutePath);
        var body = await req.Content!.ReadAsStringAsync();
        Assert.Contains("\"projectId\":52987", body);
        Assert.Contains("\"relativePath\":\"Folder/x.txt\"", body);
    }

    [Fact(DisplayName = "TC-PFSVC-03 ListFolderFilesAsync 解析 mtime 字段，缺失时为 null")]
    public async Task ListFolderFilesAsync_ParsesMtime()
    {
        var h = new RecordingHandler
        {
            Respond = _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"files\":[{\"path\":\"a.txt\",\"size\":3,\"mtime\":\"2026-09-16T08:30:00Z\"}," +
                    "{\"path\":\"b.txt\",\"size\":4}],\"truncated\":false}",
                    Encoding.UTF8, "application/json")
            }
        };
        var svc = new ChatFileService("http://test", h);
        var res = await svc.ListFolderFilesAsync(1, "");
        Assert.Equal(2, res.Files.Count);
        Assert.Equal(new DateTime(2026, 9, 16, 8, 30, 0, DateTimeKind.Utc), res.Files[0].Mtime);
        Assert.Null(res.Files[1].Mtime);
    }
}
