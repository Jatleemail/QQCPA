using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// WPF 客户端钉钉代理服务（IDingTalkClient）直测：假 HttpMessageHandler，全程不触网。
/// 覆盖 Task 2 的两个端点：GET /api/dingtalk/contacts 与 POST /api/dingtalk/robot/send。
/// </summary>
[Collection("QQCPA Backend")]
public class DingTalkClientServiceTests
{
    private const string TestBase = "http://localhost:1";

    private sealed record RecordedRequest(HttpMethod Method, Uri Uri, string? Body);

    /// <summary>队列式假 handler：按预设顺序返回响应，并记录收到的请求（含请求体）。</summary>
    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _responses = new();
        public List<RecordedRequest> Requests { get; } = new();

        public void Enqueue(HttpResponseMessage response) => _responses.Enqueue(_ => response);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new RecordedRequest(request.Method, request.RequestUri!, body));
            if (_responses.Count == 0)
                throw new InvalidOperationException(
                    $"FakeHandler 无预设响应：{request.Method} {request.RequestUri}");
            return _responses.Dequeue()(request);
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK)
        => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static DingTalkClientService Create(FakeHandler handler) => new(TestBase, handler);

    private static HttpClient HttpOf(DingTalkClientService svc)
        => (HttpClient)typeof(DingTalkClientService)
            .GetField("_http", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(svc)!;

    // ---------------- 通讯录 ----------------

    [Fact(DisplayName = "TC-DTC-01 通讯录 camelCase JSON 解析为 List<DingTalkContact>")]
    public async Task GetContactsAsync_ParsesCamelCaseJson()
    {
        var handler = new FakeHandler();
        handler.Enqueue(Json(
            "{\"users\":[" +
            "{\"userId\":\"u1\",\"name\":\"张三\",\"deptNames\":\"研发部,前端组\"}," +
            "{\"userId\":\"u2\",\"name\":\"李四\",\"deptNames\":\"市场部\"}]}"));

        var contacts = await Create(handler).GetContactsAsync();

        Assert.Equal(2, contacts.Count);
        Assert.Equal(new DingTalkContact("u1", "张三", "研发部,前端组"), contacts[0]);
        Assert.Equal(new DingTalkContact("u2", "李四", "市场部"), contacts[1]);

        var req = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, req.Method);
        Assert.Equal(new Uri(TestBase + "/api/dingtalk/contacts"), req.Uri);
    }

    [Fact(DisplayName = "TC-DTC-02 通讯录非 200（502）抛异常且带服务端 error 文本")]
    public async Task GetContactsAsync_Non200_ThrowsWithServerErrorText()
    {
        var handler = new FakeHandler();
        handler.Enqueue(Json(
            "{\"error\":\"钉钉 gettoken HTTP 500: server down\"}", HttpStatusCode.BadGateway));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Create(handler).GetContactsAsync());

        Assert.Contains("钉钉 gettoken HTTP 500: server down", ex.Message);
    }

    [Fact(DisplayName = "TC-DTC-03 通讯录响应缺 users 数组时抛可读异常")]
    public async Task GetContactsAsync_MissingUsersArray_ThrowsReadableError()
    {
        var handler = new FakeHandler();
        handler.Enqueue(Json("{\"unexpected\":true}"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Create(handler).GetContactsAsync());

        Assert.Contains("users", ex.Message);
    }

    // ---------------- 机器人 ----------------

    [Fact(DisplayName = "TC-DTC-04 robot/send 请求体按 camelCase 序列化 userIds + content + title")]
    public async Task SendRobotMessageAsync_SerializesCamelCaseBody()
    {
        var handler = new FakeHandler();
        handler.Enqueue(Json("{\"ok\":true,\"error\":null}"));

        var result = await Create(handler).SendRobotMessageAsync(
            new[] { "u1", "u2" }, "请处理合同 A-001", "QQCPA·某项目");

        Assert.True(result.Ok);
        Assert.Null(result.Error);

        var req = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.Equal(new Uri(TestBase + "/api/dingtalk/robot/send"), req.Uri);
        Assert.NotNull(req.Body);

        using var doc = JsonDocument.Parse(req.Body!);
        Assert.Equal("请处理合同 A-001", doc.RootElement.GetProperty("content").GetString());
        Assert.Equal("QQCPA·某项目", doc.RootElement.GetProperty("title").GetString());
        Assert.Equal(new[] { "u1", "u2" },
            doc.RootElement.GetProperty("userIds").EnumerateArray()
                .Select(e => e.GetString()).ToArray());
        // 线上契约是 camelCase，不得序列化成 UserIds / Content
        Assert.False(doc.RootElement.TryGetProperty("UserIds", out _));
        Assert.False(doc.RootElement.TryGetProperty("Content", out _));
    }

    [Fact(DisplayName = "TC-DTC-05 robot/send 回 ok:false 时返回 (false, error)，不抛异常")]
    public async Task SendRobotMessageAsync_OkFalse_ReturnsFalseWithError()
    {
        var handler = new FakeHandler();
        handler.Enqueue(Json(
            "{\"ok\":false,\"error\":\"部分失败: invalidStaffIdList=[u9]\"}"));

        var result = await Create(handler).SendRobotMessageAsync(new[] { "u1" }, "提醒", null);

        Assert.False(result.Ok);
        Assert.Contains("invalidStaffIdList=[u9]", result.Error);
    }

    [Fact(DisplayName = "TC-DTC-06 robot/send 非 200 时返回 (false, 文本)，不抛异常")]
    public async Task SendRobotMessageAsync_Non200_ReturnsFalseWithoutThrowing()
    {
        var handler = new FakeHandler();
        handler.Enqueue(Json("{\"error\":\"proxy exploded\"}", HttpStatusCode.BadGateway));

        var result = await Create(handler).SendRobotMessageAsync(new[] { "u1" }, "提醒", null);

        Assert.False(result.Ok);
        Assert.Contains("HTTP 502", result.Error);
        Assert.Contains("proxy exploded", result.Error);
    }

    // ---------------- 构造 ----------------

    [Fact(DisplayName = "TC-DTC-07 BaseAddress 取 ChatServerUrl appSetting，Timeout 15 秒")]
    public void Constructor_ReadsChatServerUrlFromAppSettings_Timeout15s()
    {
        // testhost 不会加载测试程序集的 App.config（见 TestConfigBootstrap.cs），
        // 这里直接改进程内 AppSettings 再还原；本类位于禁止并行的 "QQCPA Backend" 集合。
        const string configuredUrl = "http://127.0.0.1:5099";
        var settings = ConfigurationManager.AppSettings;
        var original = settings["ChatServerUrl"];
        try
        {
            settings["ChatServerUrl"] = configuredUrl;

            var http = HttpOf(new DingTalkClientService());

            Assert.Equal(new Uri(configuredUrl), http.BaseAddress);
            Assert.Equal(TimeSpan.FromSeconds(15), http.Timeout);
        }
        finally
        {
            // 只读配置集合不支持 Remove；恢复为 null 等价于键缺失。
            settings["ChatServerUrl"] = original;
        }

        Assert.Equal(original, ConfigurationManager.AppSettings["ChatServerUrl"]);
    }

    [Fact(DisplayName = "TC-DTC-08 显式 serverUrl 优先于 appSetting")]
    public void Constructor_ExplicitServerUrlWins()
    {
        var http = HttpOf(new DingTalkClientService("http://127.0.0.1:5999"));

        Assert.Equal(new Uri("http://127.0.0.1:5999"), http.BaseAddress);
    }
}
