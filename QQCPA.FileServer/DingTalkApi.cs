using System.Net.Http;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace QQCPA.FileServer;

/// <summary>通讯录联系人（DeptNames 为用户所属部门名逗号分隔，仅展示用）。</summary>
public record DingTalkContactUser(string UserId, string Name, string DeptNames);

/// <summary>机器人发送结果；Error 原样透出钉钉的 errmsg / 失败列表 / processQueryKey。</summary>
public record DingTalkSendResult(bool Ok, string? Error);

/// <summary>POST /api/dingtalk/robot/send 的请求体。Title 可空（客户端未传时服务端回退）。</summary>
public record DingTalkRobotSendRequest(IReadOnlyList<string>? UserIds, string? Content, string? Title);

/// <summary>
/// 钉钉开放接口代理：access_token 缓存、通讯录拉取（部门递归 + 用户分页）、机器人批量发送。
/// 与 HTTP 层解耦，可注入 HttpMessageHandler 直测（不触网）。
/// 配置键：DingTalk:ClientId / DingTalk:ClientSecret / DingTalk:RobotCode。
/// </summary>
public class DingTalkApi
{
    private const string OapiBase = "https://oapi.dingtalk.com";
    private const string NewApiBase = "https://api.dingtalk.com";
    private const int DefaultTokenExpiresInSeconds = 7200;
    /// <summary>token 提前 300 秒视为过期，避免边界时刻已失效。</summary>
    private const int TokenExpireMarginSeconds = 300;
    /// <summary>格式异常时带出的响应原文长度上限，避免把整页通讯录塞进异常。</summary>
    private const int BodySnippetMaxLength = 500;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        // 中文明文直出（引号与反斜杠仍按 JSON 规则转义），msgParam 更易读
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly IConfiguration _cfg;
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private string? _token;
    private DateTimeOffset _tokenExpiresAt = DateTimeOffset.MinValue;

    public DingTalkApi(IConfiguration cfg, HttpMessageHandler? handler = null)
    {
        _cfg = cfg ?? throw new ArgumentNullException(nameof(cfg));
        _http = handler is null
            ? new HttpClient()
            : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = TimeSpan.FromSeconds(30);
    }

    // ---------------- token ----------------

    private string RequireSetting(string name)
    {
        var value = _cfg[$"DingTalk:{name}"];
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"缺少配置 DingTalk:{name}");
        return value;
    }

    private async Task<string> GetTokenAsync()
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
            var response = await SendAsync(new HttpRequestMessage(HttpMethod.Get, url)).ConfigureAwait(false);
            if (!response.IsSuccess)
                throw new InvalidOperationException($"钉钉 gettoken HTTP {response.Status}: {response.Body}");

            using var doc = JsonDocument.Parse(response.Body);
            var root = doc.RootElement;
            var errcode = ReadErrcode(root);
            if (errcode is not null and not 0)
            {
                var errmsg = root.TryGetProperty("errmsg", out var m) ? m.GetString() : null;
                throw new InvalidOperationException(
                    $"钉钉 gettoken 失败: errcode={errcode}, errmsg={errmsg}");
            }

            var token = root.TryGetProperty("access_token", out var t) ? t.GetString() : null;
            if (string.IsNullOrEmpty(token))
                throw new InvalidOperationException("钉钉 gettoken 响应缺少 access_token");
            var expiresIn = root.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var secs)
                ? secs
                : DefaultTokenExpiresInSeconds;
            // 缓存到 expires_in − 300s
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

    private async Task InvalidateTokenAsync()
    {
        await _tokenLock.WaitAsync().ConfigureAwait(false);
        try
        {
            _token = null;
            _tokenExpiresAt = DateTimeOffset.MinValue;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    // ---------------- HTTP 基础 ----------------

    private sealed record HttpResult(int Status, string Body, int? Errcode, bool IsSuccess);

    private async Task<HttpResult> SendAsync(HttpRequestMessage request)
    {
        // 注意：不 Dispose request——测试要在发送后检查请求体与头
        using var response = await _http.SendAsync(request).ConfigureAwait(false);
        var status = (int)response.StatusCode;
        var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        int? errcode = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            errcode = ReadErrcode(doc.RootElement);
        }
        catch (JsonException)
        {
            // 非 JSON 响应：仅由 HTTP 状态判定成败
        }
        return new HttpResult(status, body, errcode, status is >= 200 and < 300);
    }

    private static int? ReadErrcode(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("errcode", out var e))
            return null;
        if (e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out var n)) return n;
        if (e.ValueKind == JsonValueKind.String && int.TryParse(e.GetString(), out var s)) return s;
        return null;
    }

    /// <summary>钉钉 token 失效的典型表现：HTTP 401 或 errcode 40001/40014/42001（过期/无效）。</summary>
    private static bool IsTokenInvalid(HttpResult result)
        => result.Status == 401 || result.Errcode is 40001 or 40014 or 42001;

    /// <summary>带 token 调用；若 token 失效则作废缓存、重新取 token 并只重试一次。</summary>
    private async Task<HttpResult> CallWithTokenRetryAsync(Func<string, HttpRequestMessage> buildRequest)
    {
        var token = await GetTokenAsync().ConfigureAwait(false);
        var result = await SendAsync(buildRequest(token)).ConfigureAwait(false);
        if (!IsTokenInvalid(result)) return result;

        await InvalidateTokenAsync().ConfigureAwait(false);
        token = await GetTokenAsync().ConfigureAwait(false);
        return await SendAsync(buildRequest(token)).ConfigureAwait(false);
    }

    private static void ThrowIfFailed(HttpResult result, string path)
    {
        if (!result.IsSuccess)
            throw new InvalidOperationException($"钉钉 {path} HTTP {result.Status}: {result.Body}");
        if (result.Errcode is not null and not 0)
            throw new InvalidOperationException(
                $"钉钉 {path} 失败: errcode={result.Errcode}, body={result.Body}");
    }

    /// <summary>成功响应必须带 result 数组；缺失/类型不符时带上原文片段抛错（不静默继续）。</summary>
    private static JsonElement RequireResultArray(JsonDocument doc, string path)
    {
        if (!doc.RootElement.TryGetProperty("result", out var result)
            || result.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException(
                $"钉钉 {path} 响应格式异常（缺少 result 数组）：" +
                BodySnippet(doc.RootElement.GetRawText()));
        return result;
    }

    /// <summary>成功响应必须带 result 对象；缺失/类型不符时带上原文片段抛错（不静默 break）。</summary>
    private static JsonElement RequireResultObject(JsonDocument doc, string path)
    {
        if (!doc.RootElement.TryGetProperty("result", out var result)
            || result.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException(
                $"钉钉 {path} 响应格式异常（缺少 result 对象）：" +
                BodySnippet(doc.RootElement.GetRawText()));
        return result;
    }

    /// <summary>next_cursor 兼容数字与数字字符串；缺省返回 null（合法：已是最后一页）。</summary>
    private static long? ReadNextCursor(JsonElement result)
    {
        if (!result.TryGetProperty("next_cursor", out var cursor)) return null;
        if (cursor.ValueKind == JsonValueKind.Number && cursor.TryGetInt64(out var number))
            return number;
        if (cursor.ValueKind == JsonValueKind.String
            && long.TryParse(cursor.GetString(), out var parsed))
            return parsed;
        return null;
    }

    private static string BodySnippet(string body)
        => body.Length <= BodySnippetMaxLength
            ? body
            : body.Substring(0, BodySnippetMaxLength) + "…";

    /// <summary>POST 到 oapi 的 topapi（token 走 query）。返回的 JsonDocument 由调用方 using 释放。</summary>
    private async Task<JsonDocument> PostTopApiAsync(string path, object payload)
    {
        var json = JsonSerializer.Serialize(payload, JsonOpts);
        var result = await CallWithTokenRetryAsync(token =>
        {
            var req = new HttpRequestMessage(
                HttpMethod.Post, $"{OapiBase}/{path}?access_token={Uri.EscapeDataString(token)}");
            req.Content = new StringContent(json, Encoding.UTF8, "application/json");
            return req;
        }).ConfigureAwait(false);
        ThrowIfFailed(result, path);
        return JsonDocument.Parse(result.Body);
    }

    // ---------------- 通讯录 ----------------

    /// <summary>
    /// 从根部门 1 递归（BFS）全部子部门，再逐部门分页拉取用户；用户多部门时 DeptNames 汇总去重。
    /// 根部门名不在 listsub 响应中，其直接成员 DeptNames 可能为空（仅展示用）。
    /// </summary>
    public async Task<List<DingTalkContactUser>> GetContactsAsync()
    {
        var deptNames = new Dictionary<long, string> { [1] = "" };
        var deptOrder = new List<long> { 1 };
        var visited = new HashSet<long> { 1 };
        var queue = new Queue<long>();
        queue.Enqueue(1);

        while (queue.Count > 0)
        {
            var deptId = queue.Dequeue();
            using var doc = await PostTopApiAsync(
                "topapi/v2/department/listsub", new { dept_id = deptId }).ConfigureAwait(false);
            // 成功响应必须自带 result 数组；缺失/类型不符说明响应体异常，
            // 静默 continue 会把「拉取失败」伪装成「没有子部门」，最终可能漏同步。
            var result = RequireResultArray(doc, "topapi/v2/department/listsub");
            foreach (var dept in result.EnumerateArray())
            {
                var childId = dept.GetProperty("dept_id").GetInt64();
                var name = dept.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                if (!deptNames.ContainsKey(childId))
                {
                    deptNames[childId] = name;
                    deptOrder.Add(childId);
                }
                if (visited.Add(childId))
                    queue.Enqueue(childId);
            }
        }

        var userIds = new Dictionary<string, int>(StringComparer.Ordinal);
        var users = new List<(string UserId, string Name, List<string> DeptNames)>();

        foreach (var deptId in deptOrder)
        {
            var deptName = deptNames[deptId];
            long cursor = 0;
            while (true)
            {
                using var doc = await PostTopApiAsync(
                    "topapi/v2/user/list",
                    new { dept_id = deptId, cursor, size = 100 }).ConfigureAwait(false);
                // 成功响应必须是 result 对象；缺 result 直接抛错，绝不 break 成「该部门没用户」。
                var result = RequireResultObject(doc, "topapi/v2/user/list");
                if (!result.TryGetProperty("list", out var list)
                    || list.ValueKind != JsonValueKind.Array)
                    throw new InvalidOperationException(
                        $"钉钉 topapi/v2/user/list 响应格式异常（缺少 result.list 数组）：" +
                        BodySnippet(doc.RootElement.GetRawText()));

                foreach (var user in list.EnumerateArray())
                {
                    var userId = user.TryGetProperty("userid", out var idEl)
                        ? idEl.GetString()
                        : user.TryGetProperty("userId", out var idEl2) ? idEl2.GetString() : null;
                    if (string.IsNullOrEmpty(userId)) continue;
                    var name = user.TryGetProperty("name", out var nameEl)
                        ? nameEl.GetString() ?? ""
                        : "";

                    int index;
                    if (!userIds.TryGetValue(userId, out index))
                    {
                        index = users.Count;
                        userIds[userId] = index;
                        users.Add((userId, name, new List<string>()));
                    }
                    var deptNamesOfUser = users[index].DeptNames;
                    if (!string.IsNullOrEmpty(deptName) && !deptNamesOfUser.Contains(deptName))
                        deptNamesOfUser.Add(deptName);
                }

                // next_cursor 缺省 = 最后一页；数值/数字字符串都接受；防御同值循环。
                var nextCursor = ReadNextCursor(result);
                if (nextCursor is null || nextCursor <= 0 || nextCursor == cursor) break;
                cursor = nextCursor.Value;
            }
        }

        return users
            .Select(u => new DingTalkContactUser(u.UserId, u.Name, string.Join(",", u.DeptNames)))
            .ToList();
    }

    // ---------------- 机器人 ----------------

    /// <summary>
    /// 机器人批量单聊发送（sampleMarkdown：text 为 markdown 文案，title 为通知栏/卡片标题）。
    /// 失败（HTTP 非 2xx / errcode!=0 / 部分失败）一律 Ok=false，
    /// Error 里原样带出钉钉的 errmsg 与 processQueryKey、invalidStaffIdList、flowControlledStaffIdList。
    /// title 为空时回退为 content 前 30 字；两者都空时用「QQCPA 提醒」。
    /// </summary>
    public async Task<DingTalkSendResult> SendRobotAsync(
        IReadOnlyList<string> userIds, string content, string? title = null)
    {
        if (userIds is null || userIds.Count == 0)
            return new DingTalkSendResult(false, "userIds 为空");

        var effectiveTitle = EffectiveRobotTitle(title, content);

        var robotCode = RequireSetting("RobotCode");
        // msgParam 是字符串化的 JSON：{"title":"...","text":"..."}
        var msgParam = JsonSerializer.Serialize(
            new { title = effectiveTitle, text = content ?? "" }, JsonOpts);
        var body = JsonSerializer.Serialize(
            new { robotCode, userIds, msgKey = "sampleMarkdown", msgParam }, JsonOpts);

        var result = await CallWithTokenRetryAsync(token =>
        {
            var req = new HttpRequestMessage(
                HttpMethod.Post, $"{NewApiBase}/v1.0/robot/oToMessages/batchSend");
            req.Headers.TryAddWithoutValidation("x-acs-dingtalk-access-token", token);
            req.Content = new StringContent(body, Encoding.UTF8, "application/json");
            return req;
        }).ConfigureAwait(false);

        if (!result.IsSuccess)
            return new DingTalkSendResult(false, $"HTTP {result.Status}: {result.Body}");
        if (result.Errcode is not null and not 0)
            return new DingTalkSendResult(false, $"errcode={result.Errcode}: {result.Body}");
        if (string.IsNullOrWhiteSpace(result.Body))
            return new DingTalkSendResult(true, null);

        try
        {
            using var doc = JsonDocument.Parse(result.Body);
            var partialFailure = BuildPartialFailure(doc.RootElement);
            return new DingTalkSendResult(partialFailure is null, partialFailure);
        }
        catch (JsonException)
        {
            // 2xx 但非 JSON：按成功处理（不做重试风暴）
            return new DingTalkSendResult(true, null);
        }
    }

    /// <summary>机器人消息标题回退：title 空白 → content 前 30 字 → 兜底「QQCPA 提醒」。</summary>
    private static string EffectiveRobotTitle(string? title, string? content)
    {
        if (!string.IsNullOrWhiteSpace(title)) return title!;
        var text = (content ?? string.Empty).Trim();
        if (text.Length == 0) return "QQCPA 提醒";
        return text.Length > 30 ? text[..30] : text;
    }

    /// <summary>2xx 响应里的部分失败信息（无效/被流控 userid）原样透出；全成功返回 null。</summary>
    private static string? BuildPartialFailure(JsonElement root)
    {
        var invalid = RawNonEmptyArray(root, "invalidStaffIdList");
        var flowControlled = RawNonEmptyArray(root, "flowControlledStaffIdList");
        if (invalid is null && flowControlled is null) return null;

        var processQueryKey = root.TryGetProperty("processQueryKey", out var p) ? p.GetString() : null;
        return $"部分失败: processQueryKey={processQueryKey}, "
             + $"invalidStaffIdList={invalid ?? "[]"}, "
             + $"flowControlledStaffIdList={flowControlled ?? "[]"}";
    }

    private static string? RawNonEmptyArray(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var el)
            || el.ValueKind != JsonValueKind.Array
            || el.GetArrayLength() == 0)
            return null;
        return el.GetRawText();
    }
}
