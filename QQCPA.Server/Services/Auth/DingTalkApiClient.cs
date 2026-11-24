using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace QQCPA.Server.Services.Auth;

/// <summary>钉钉开放接口返回错误码时抛出；Message 带钉钉 errmsg，便于页面直接展示。</summary>
public sealed class DingTalkApiException : Exception
{
    public DingTalkApiException(int errcode, string? errmsg)
        : base($"钉钉接口错误 {errcode}: {errmsg}")
    {
        Errcode = errcode;
        Errmsg = errmsg;
    }

    public int Errcode { get; }

    public string? Errmsg { get; }
}

/// <summary>
/// 钉钉 H5 免登所需的最小 API 客户端：应用 access_token（带缓存）+ 授权码换通讯录 userid。
/// 两端点都属于 oapi.dingtalk.com；与 FileServer 的通讯录/机器人集成互不影响。
/// </summary>
public sealed class DingTalkApiClient
{
    private const string OapiBase = "https://oapi.dingtalk.com";
    private const int DefaultTokenExpiresInSeconds = 7200;
    private const int TokenExpireMarginSeconds = 300;

    private readonly IConfiguration _configuration;
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private string? _token;
    private DateTimeOffset _tokenExpiresAt = DateTimeOffset.MinValue;

    public DingTalkApiClient(IConfiguration configuration, HttpMessageHandler? handler = null)
    {
        _configuration = configuration;
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = TimeSpan.FromSeconds(30);
    }

    public async Task<string> GetAccessTokenAsync()
    {
        await _tokenLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_token is not null && DateTimeOffset.UtcNow < _tokenExpiresAt)
                return _token;

            var clientId = RequireSetting("ClientId");
            var secret = RequireSetting("ClientSecret");
            var url = $"{OapiBase}/gettoken?appkey={Uri.EscapeDataString(clientId)}"
                    + $"&appsecret={Uri.EscapeDataString(secret)}";

            using var response = await _http.GetAsync(url).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var doc = JsonDocument.Parse(body);
            EnsureSuccess(doc.RootElement);

            var token = doc.RootElement.TryGetProperty("access_token", out var t) ? t.GetString() : null;
            if (string.IsNullOrEmpty(token))
                throw new DingTalkApiException(-1, "gettoken 响应缺少 access_token");

            var expiresIn = doc.RootElement.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var secs)
                ? secs
                : DefaultTokenExpiresInSeconds;

            _token = token;
            _tokenExpiresAt = DateTimeOffset.UtcNow
                .AddSeconds(Math.Max(expiresIn - TokenExpireMarginSeconds, 30));
            return token;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    public async Task<string> GetUseridByCodeAsync(string authCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authCode);

        var token = await GetAccessTokenAsync().ConfigureAwait(false);
        var url = $"{OapiBase}/topapi/v2/user/getuserinfo?access_token={Uri.EscapeDataString(token)}";

        using var response = await _http.PostAsync(
                url,
                new FormUrlEncodedContent(new Dictionary<string, string> { ["code"] = authCode }))
            .ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        using var doc = JsonDocument.Parse(body);
        EnsureSuccess(doc.RootElement);

        var userid = doc.RootElement.TryGetProperty("result", out var result)
                     && result.TryGetProperty("userid", out var id)
            ? id.GetString()
            : null;

        if (string.IsNullOrEmpty(userid))
            throw new DingTalkApiException(-1, "getuserinfo 响应缺少 result.userid");

        return userid;
    }

    private static void EnsureSuccess(JsonElement root)
    {
        var errcode = root.TryGetProperty("errcode", out var code) && code.TryGetInt32(out var value)
            ? value
            : 0;
        if (errcode == 0) return;

        var errmsg = root.TryGetProperty("errmsg", out var message) ? message.GetString() : null;
        throw new DingTalkApiException(errcode, errmsg);
    }

    private string RequireSetting(string name)
    {
        var value = _configuration[$"DingTalk:{name}"];
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"缺少配置 DingTalk:{name}");
        return value;
    }
}
