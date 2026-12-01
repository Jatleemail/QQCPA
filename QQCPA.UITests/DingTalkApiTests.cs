using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using QQCPA.FileServer;
using Xunit;

namespace QQCPA.UITests;

/// <summary>FileServer DingTalkApi 直测：队列式假 HttpMessageHandler，内存配置，全程不触网。</summary>
public class DingTalkApiTests
{
    private sealed record RecordedRequest(
        HttpMethod Method, Uri Uri, string? Body, string? AccessTokenHeader);

    /// <summary>队列式假 handler：按预设顺序返回响应，并记录收到的请求（含请求体与 token 头）。</summary>
    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _responses = new();
        public List<RecordedRequest> Requests { get; } = new();

        public void Enqueue(HttpResponseMessage response) => _responses.Enqueue(_ => response);

        public void Enqueue(Func<HttpRequestMessage, HttpResponseMessage> responder)
            => _responses.Enqueue(responder);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            var tokenHeader = request.Headers.TryGetValues("x-acs-dingtalk-access-token", out var values)
                ? values.FirstOrDefault()
                : null;
            Requests.Add(new RecordedRequest(request.Method, request.RequestUri!, body, tokenHeader));
            if (_responses.Count == 0)
                throw new InvalidOperationException(
                    $"FakeHandler 无预设响应：{request.Method} {request.RequestUri}");
            return _responses.Dequeue()(request);
        }
    }

    // ---- 假配置：绝不使用真实凭证 ----

    private static IConfiguration Config() => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["DingTalk:ClientId"] = "test-appkey",
            ["DingTalk:ClientSecret"] = "test-secret",
            ["DingTalk:RobotCode"] = "robot-code-1",
        })
        .Build();

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK)
        => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static void EnqueueToken(FakeHandler h, string token, int expiresIn = 7200)
        => h.Enqueue(Json(
            $"{{\"errcode\":0,\"access_token\":\"{token}\",\"expires_in\":{expiresIn}}}"));

    /// <summary>部门树：1 下挂 2(研发部)、3(市场部)；2 下挂 4(前端组)。BFS 顺序 1,2,3,4。</summary>
    private static void EnqueueDeptTree(FakeHandler h)
    {
        h.Enqueue(Json("{\"errcode\":0,\"result\":[{\"dept_id\":2,\"name\":\"研发部\"},{\"dept_id\":3,\"name\":\"市场部\"}]}"));
        h.Enqueue(Json("{\"errcode\":0,\"result\":[{\"dept_id\":4,\"name\":\"前端组\"}]}"));
        h.Enqueue(Json("{\"errcode\":0,\"result\":[]}"));
        h.Enqueue(Json("{\"errcode\":0,\"result\":[]}"));
    }

    /// <summary>与 EnqueueDeptTree 对应的 5 次 user/list 响应：dept1 空；dept2 两页；dept3 重复 u1；dept4 u3。
    /// dept2 第一页刻意用数字字符串 next_cursor，覆盖"数字/数字字符串都接受"。</summary>
    private static void EnqueueUsersOfTree(FakeHandler h)
    {
        h.Enqueue(Json("{\"errcode\":0,\"result\":{\"next_cursor\":0,\"list\":[]}}"));
        h.Enqueue(Json("{\"errcode\":0,\"result\":{\"next_cursor\":\"100\",\"list\":[{\"userid\":\"u1\",\"name\":\"张三\"}]}}"));
        h.Enqueue(Json("{\"errcode\":0,\"result\":{\"next_cursor\":0,\"list\":[{\"userid\":\"u2\",\"name\":\"李四\"}]}}"));
        h.Enqueue(Json("{\"errcode\":0,\"result\":{\"next_cursor\":0,\"list\":[{\"userid\":\"u1\",\"name\":\"张三\"}]}}"));
        h.Enqueue(Json("{\"errcode\":0,\"result\":{\"next_cursor\":0,\"list\":[{\"userid\":\"u3\",\"name\":\"王五\"}]}}"));
    }

    private static string? QueryValue(Uri uri, string key)
    {
        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=', 2);
            if (kv.Length == 2 && kv[0] == key) return Uri.UnescapeDataString(kv[1]);
        }
        return null;
    }

    [Fact(DisplayName = "TC-DTAPI-01 GetContactsAsync 部门递归/用户分页/多部门 DeptNames 去重")]
    public async Task GetContactsAsync_RecursesDepartments_PagesUsers_DeduplicatesDeptNames()
    {
        var h = new FakeHandler();
        EnqueueToken(h, "tok-1");
        EnqueueDeptTree(h);
        EnqueueUsersOfTree(h);
        var api = new DingTalkApi(Config(), h);

        var users = await api.GetContactsAsync();

        Assert.Equal(3, users.Count);
        Assert.Equal("u1", users[0].UserId);
        Assert.Equal("张三", users[0].Name);
        Assert.Equal("研发部,市场部", users[0].DeptNames);
        Assert.Equal("u2", users[1].UserId);
        Assert.Equal("研发部", users[1].DeptNames);
        Assert.Equal("u3", users[2].UserId);
        Assert.Equal("前端组", users[2].DeptNames);

        // 部门递归按 BFS：listsub 依次 1,2,3,4
        var deptReqs = h.Requests.Where(r => r.Uri.AbsolutePath == "/topapi/v2/department/listsub").ToList();
        Assert.Equal(4, deptReqs.Count);
        Assert.Equal(new[] { 1L, 2L, 3L, 4L },
            deptReqs.Select(r => JsonDocument.Parse(r.Body!).RootElement.GetProperty("dept_id").GetInt64()).ToArray());

        // 用户分页：dept 2 先 cursor=0 再 cursor=100
        var userReqs = h.Requests.Where(r => r.Uri.AbsolutePath == "/topapi/v2/user/list").ToList();
        var dept2Cursors = userReqs
            .Select(r => JsonDocument.Parse(r.Body!).RootElement)
            .Where(e => e.GetProperty("dept_id").GetInt64() == 2)
            .Select(e => e.GetProperty("cursor").GetInt64())
            .ToArray();
        Assert.Equal(new[] { 0L, 100L }, dept2Cursors);
    }

    [Fact(DisplayName = "TC-DTAPI-02 token 缓存：连调两次 GetContactsAsync 只请求 1 次 gettoken")]
    public async Task GetContactsAsync_TokenFetchedOnce_CachedAcrossCalls()
    {
        var h = new FakeHandler();
        EnqueueToken(h, "tok-1");
        EnqueueDeptTree(h);
        EnqueueUsersOfTree(h);
        EnqueueDeptTree(h);
        EnqueueUsersOfTree(h);
        var api = new DingTalkApi(Config(), h);

        var first = await api.GetContactsAsync();
        var second = await api.GetContactsAsync();

        Assert.Equal(3, first.Count);
        Assert.Equal(3, second.Count);
        Assert.Equal(1, h.Requests.Count(r => r.Uri.AbsolutePath == "/gettoken"));
        Assert.All(
            h.Requests.Where(r => r.Uri.AbsolutePath.StartsWith("/topapi", StringComparison.Ordinal)),
            r => Assert.Equal("tok-1", QueryValue(r.Uri, "access_token")));
        // gettoken 使用配置里的 appkey
        Assert.Equal("test-appkey", QueryValue(h.Requests[0].Uri, "appkey"));
    }

    [Fact(DisplayName = "TC-DTAPI-03 SendRobotAsync 请求路径/robotCode/msgKey=sampleMarkdown/msgParam（text 内双引号转义，title 回退 content）")]
    public async Task SendRobotAsync_PostsExpectedRequest()
    {
        const string content = "请于 14:00 到 \"A\" 会议室开会";
        var h = new FakeHandler();
        EnqueueToken(h, "tok-1");
        h.Enqueue(Json("{\"processQueryKey\":\"pqk-1\"}"));
        var api = new DingTalkApi(Config(), h);

        var result = await api.SendRobotAsync(new[] { "u1", "u2" }, content);

        Assert.True(result.Ok);
        Assert.Null(result.Error);
        var send = h.Requests[1];
        Assert.Equal(HttpMethod.Post, send.Method);
        Assert.Equal("api.dingtalk.com", send.Uri.Host);
        Assert.Equal("/v1.0/robot/oToMessages/batchSend", send.Uri.AbsolutePath);
        Assert.Equal("tok-1", send.AccessTokenHeader);

        using var doc = JsonDocument.Parse(send.Body!);
        var root = doc.RootElement;
        Assert.Equal("robot-code-1", root.GetProperty("robotCode").GetString());
        Assert.Equal("sampleMarkdown", root.GetProperty("msgKey").GetString());
        Assert.Equal(new[] { "u1", "u2" },
            root.GetProperty("userIds").EnumerateArray().Select(e => e.GetString()).ToArray());

        // msgParam 必须是「字符串化的 JSON」，且内部 text 的双引号被转义
        var msgParam = root.GetProperty("msgParam").GetString()!;
        Assert.Contains("\\\"A\\\"", msgParam);
        using var msgDoc = JsonDocument.Parse(msgParam);
        Assert.Equal(content, msgDoc.RootElement.GetProperty("text").GetString());
        // 未传 title：回退为 content（不足 30 字取全文）
        Assert.Equal(content, msgDoc.RootElement.GetProperty("title").GetString());
    }

    [Fact(DisplayName = "TC-DTAPI-10 SendRobotAsync 显式 title 透传")]
    public async Task SendRobotAsync_ExplicitTitle_PassedThrough()
    {
        var h = new FakeHandler();
        EnqueueToken(h, "tok-1");
        h.Enqueue(Json("{\"processQueryKey\":\"pqk-2\"}"));
        var api = new DingTalkApi(Config(), h);

        await api.SendRobotAsync(new[] { "u1" }, "正文", "QQCPA·某项目");

        var msgParam = ParseMsgParam(h);
        Assert.Equal("QQCPA·某项目", msgParam.GetProperty("title").GetString());
        Assert.Equal("正文", msgParam.GetProperty("text").GetString());
    }

    [Fact(DisplayName = "TC-DTAPI-11 SendRobotAsync 无 title 且 content 超 30 字 → title 取前 30 字")]
    public async Task SendRobotAsync_NoTitleLongContent_TitleTruncatedTo30()
    {
        const string content = "一二三四五六七八九十一二三四五六七八九十一二三四五六七八九十一二三四五";
        Assert.True(content.Length > 30);
        var h = new FakeHandler();
        EnqueueToken(h, "tok-1");
        h.Enqueue(Json("{\"processQueryKey\":\"pqk-3\"}"));
        var api = new DingTalkApi(Config(), h);

        await api.SendRobotAsync(new[] { "u1" }, content);

        var msgParam = ParseMsgParam(h);
        Assert.Equal(content[..30], msgParam.GetProperty("title").GetString());
        Assert.Equal(content, msgParam.GetProperty("text").GetString());
    }

    private static JsonElement ParseMsgParam(FakeHandler h)
    {
        var send = h.Requests.Single(r => r.Uri.AbsolutePath == "/v1.0/robot/oToMessages/batchSend");
        using var doc = JsonDocument.Parse(send.Body!);
        return JsonDocument.Parse(doc.RootElement.GetProperty("msgParam").GetString()!).RootElement;
    }

    [Fact(DisplayName = "TC-DTAPI-04 SendRobotAsync errcode!=0 → Ok=false 且带 errmsg")]
    public async Task SendRobotAsync_ErrcodeNonZero_ReturnsNotOk()
    {
        var h = new FakeHandler();
        EnqueueToken(h, "tok-1");
        h.Enqueue(Json("{\"errcode\":400354,\"errmsg\":\"无效的userId\"}"));
        var api = new DingTalkApi(Config(), h);

        var result = await api.SendRobotAsync(new[] { "u9" }, "提醒内容");

        Assert.False(result.Ok);
        Assert.NotNull(result.Error);
        Assert.Contains("400354", result.Error);
        Assert.Contains("无效的userId", result.Error);
    }

    [Fact(DisplayName = "TC-DTAPI-05 SendRobotAsync 部分失败：透出 processQueryKey 与失败列表")]
    public async Task SendRobotAsync_PartialFailure_SurfacesRawLists()
    {
        var h = new FakeHandler();
        EnqueueToken(h, "tok-1");
        h.Enqueue(Json("{\"processQueryKey\":\"pqk-9\",\"invalidStaffIdList\":[\"u9\"],\"flowControlledStaffIdList\":[]}"));
        var api = new DingTalkApi(Config(), h);

        var result = await api.SendRobotAsync(new[] { "u1", "u9" }, "提醒内容");

        Assert.False(result.Ok);
        Assert.Contains("pqk-9", result.Error);
        Assert.Contains("invalidStaffIdList", result.Error);
        Assert.Contains("u9", result.Error);
    }

    [Fact(DisplayName = "TC-DTAPI-06 token 失效（errcode 40001）→ 刷新 token 重试一次成功")]
    public async Task GetContactsAsync_TokenErrcode40001_RefreshesTokenAndRetriesOnce()
    {
        var h = new FakeHandler();
        EnqueueToken(h, "tok-1");
        h.Enqueue(Json("{\"errcode\":40001,\"errmsg\":\"invalid credential\"}")); // listsub 1 首次失败
        EnqueueToken(h, "tok-2");
        h.Enqueue(Json("{\"errcode\":0,\"result\":[]}")); // listsub 1 重试成功
        h.Enqueue(Json("{\"errcode\":0,\"result\":{\"next_cursor\":0,\"list\":[]}}")); // user/list dept1
        var api = new DingTalkApi(Config(), h);

        var users = await api.GetContactsAsync();

        Assert.Empty(users);
        Assert.Equal(2, h.Requests.Count(r => r.Uri.AbsolutePath == "/gettoken"));
        var topApiReqs = h.Requests
            .Where(r => r.Uri.AbsolutePath.StartsWith("/topapi", StringComparison.Ordinal)).ToList();
        // listsub(失败) + listsub(重试) + user/list
        Assert.Equal(3, topApiReqs.Count);
        Assert.Equal("tok-1", QueryValue(topApiReqs[0].Uri, "access_token"));
        Assert.Equal("tok-2", QueryValue(topApiReqs[1].Uri, "access_token"));
        Assert.Equal("tok-2", QueryValue(topApiReqs[2].Uri, "access_token"));
    }

    [Fact(DisplayName = "TC-DTAPI-07 token 失效（HTTP 401）→ 刷新 token 重试一次成功")]
    public async Task SendRobotAsync_Http401_RefreshesTokenAndRetriesOnce()
    {
        var h = new FakeHandler();
        EnqueueToken(h, "tok-1");
        h.Enqueue(Json("{\"code\":\"InvalidAuthentication\",\"message\":\"token expired\"}",
            HttpStatusCode.Unauthorized));
        EnqueueToken(h, "tok-2");
        h.Enqueue(Json("{\"processQueryKey\":\"pqk-2\"}"));
        var api = new DingTalkApi(Config(), h);

        var result = await api.SendRobotAsync(new[] { "u1" }, "提醒内容");

        Assert.True(result.Ok);
        Assert.Equal(4, h.Requests.Count);
        Assert.Equal(2, h.Requests.Count(r => r.Uri.AbsolutePath == "/gettoken"));
        Assert.Equal("tok-2", h.Requests[3].AccessTokenHeader);
    }

    [Fact(DisplayName = "TC-DTAPI-08 user/list 成功但缺 result 对象 → 抛错且异常带 result")]
    public async Task GetContactsAsync_UserListSuccessWithoutResult_Throws()
    {
        var h = new FakeHandler();
        EnqueueToken(h, "tok-1");
        h.Enqueue(Json("{\"errcode\":0,\"result\":[]}")); // listsub dept1 正常
        h.Enqueue(Json("{\"errcode\":0}"));               // user/list dept1 缺 result
        var api = new DingTalkApi(Config(), h);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => api.GetContactsAsync());

        Assert.Contains("result", ex.Message);
        // 异常要带响应原文片段，便于定位钉钉侧异常返回
        Assert.Contains("errcode", ex.Message);
    }

    [Fact(DisplayName = "TC-DTAPI-09 listsub 成功但 result 不是数组 → 抛错")]
    public async Task GetContactsAsync_ListSubSuccessWithoutResultArray_Throws()
    {
        var h = new FakeHandler();
        EnqueueToken(h, "tok-1");
        h.Enqueue(Json("{\"errcode\":0,\"result\":{\"dept_id\":2}}")); // result 是对象而非数组
        var api = new DingTalkApi(Config(), h);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => api.GetContactsAsync());

        Assert.Contains("result", ex.Message);
    }
}
