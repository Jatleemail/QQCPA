using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Services;

public class DingTalkApiClientTests
{
    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

        public List<string> RequestUris { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUris.Add(request.RequestUri!.ToString());
            return Task.FromResult(_responder(request));
        }
    }

    private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static IConfiguration Config() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DingTalk:ClientId"] = "ding-client",
                ["DingTalk:ClientSecret"] = "ding-secret",
            })
            .Build();

    private static DingTalkApiClient Client(FakeHandler handler) =>
        new(Config(), handler);

    [Fact]
    public async Task Get_access_token_success_returns_token()
    {
        var handler = new FakeHandler(_ => Json(
            """{"errcode":0,"access_token":"token-1","errmsg":"ok","expires_in":7200}"""));

        var token = await Client(handler).GetAccessTokenAsync();

        Assert.Equal("token-1", token);
        Assert.Contains("/gettoken", handler.RequestUris[0]);
        Assert.Contains("appkey=ding-client", handler.RequestUris[0]);
    }

    [Fact]
    public async Task Get_access_token_is_cached()
    {
        var handler = new FakeHandler(_ => Json(
            """{"errcode":0,"access_token":"token-1","errmsg":"ok","expires_in":7200}"""));
        var client = Client(handler);

        await client.GetAccessTokenAsync();
        await client.GetAccessTokenAsync();

        Assert.Single(handler.RequestUris);
    }

    [Fact]
    public async Task Invalid_app_secret_throws_with_errmsg()
    {
        var handler = new FakeHandler(_ => Json(
            """{"errcode":40096,"errmsg":"invalid appkey or appsecret"}"""));

        var exception = await Assert.ThrowsAsync<DingTalkApiException>(
            () => Client(handler).GetAccessTokenAsync());

        Assert.Contains("invalid appkey", exception.Message);
    }

    [Fact]
    public async Task Get_userid_by_code_returns_userid()
    {
        var handler = new FakeHandler(request => request.RequestUri!.AbsolutePath.Contains("/gettoken")
            ? Json("""{"errcode":0,"access_token":"token-1","errmsg":"ok","expires_in":7200}""")
            : Json("""{"errcode":0,"errmsg":"ok","result":{"userid":"u-123","name":"张三"}}"""));

        var userid = await Client(handler).GetUseridByCodeAsync("code-1");

        Assert.Equal("u-123", userid);
        var infoRequest = handler.RequestUris.Last();
        Assert.Contains("/topapi/v2/user/getuserinfo", infoRequest);
        Assert.Contains("access_token=token-1", infoRequest);
    }

    [Fact]
    public async Task Invalid_auth_code_throws()
    {
        var handler = new FakeHandler(request => request.RequestUri!.AbsolutePath.Contains("/gettoken")
            ? Json("""{"errcode":0,"access_token":"token-1","errmsg":"ok","expires_in":7200}""")
            : Json("""{"errcode":40078,"errmsg":"不存在的临时授权码"}"""));

        var exception = await Assert.ThrowsAsync<DingTalkApiException>(
            () => Client(handler).GetUseridByCodeAsync("expired"));

        Assert.Contains("临时授权码", exception.Message);
    }
}
