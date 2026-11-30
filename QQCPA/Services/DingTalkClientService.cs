using System;
using System.Collections.Generic;
using System.Configuration;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace QQCPA.Services;

/// <summary>
/// WPF 客户端访问 FileServer 钉钉代理端点的入口。通讯录同步按钮用 GetContactsAsync，
/// 机器人提醒（fire-and-forget）用 SendRobotMessageAsync。两个端点见 QQCPA.FileServer/Program.cs。
/// </summary>
public interface IDingTalkClient
{
    /// <summary>拉取全量钉钉通讯录（userId/姓名/部门名）。失败时抛异常，异常文本带服务端 error。</summary>
    Task<List<DingTalkContact>> GetContactsAsync();

    /// <summary>批量机器人单聊提醒（markdown 文案 + title）。任何失败都返回 (false, error)，从不抛异常（调用方不重试）。</summary>
    Task<(bool Ok, string? Error)> SendRobotMessageAsync(
        IReadOnlyList<string> userIds, string content, string? title);
}

/// <summary>通讯录联系人。DeptNames 为逗号分隔的部门名，仅展示用。</summary>
public record DingTalkContact(string DingTalkUserId, string Name, string DeptNames);

/// <summary>
/// 钉钉代理服务的 HTTP 客户端。BaseAddress 取 App.config 的 ChatServerUrl（缺省 http://localhost:5000）。
/// 可注入 HttpMessageHandler 直测（不触网）。Timeout 15 秒：通讯录拉取失败应尽快暴露给同步按钮，
/// 机器人提醒也不该无限挂起（区别于 ChatFileService 的 30 分钟大文件超时）。
/// </summary>
public class DingTalkClientService : IDingTalkClient
{
    private const string ContactsPath = "/api/dingtalk/contacts";
    private const string RobotSendPath = "/api/dingtalk/robot/send";

    private readonly HttpClient _http;

    public DingTalkClientService(string? serverUrl = null, HttpMessageHandler? handler = null)
    {
        var url = serverUrl ?? ConfigurationManager.AppSettings["ChatServerUrl"] ?? "http://localhost:5000";
        _http = handler is null
            ? new HttpClient { BaseAddress = new Uri(url), Timeout = TimeSpan.FromSeconds(15) }
            : new HttpClient(handler) { BaseAddress = new Uri(url), Timeout = TimeSpan.FromSeconds(15) };
    }

    public async Task<List<DingTalkContact>> GetContactsAsync()
    {
        using var resp = await _http.GetAsync(ContactsPath).ConfigureAwait(false);
        var body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);

        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException(
                $"获取钉钉通讯录失败（HTTP {(int)resp.StatusCode}）：{ExtractServerError(body)}");

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(body);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"钉钉通讯录响应不是合法 JSON：{body}", ex);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("users", out var users)
                || users.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidOperationException(
                    $"钉钉通讯录响应格式异常（缺少 users 数组）：{body}");
            }

            var list = new List<DingTalkContact>(users.GetArrayLength());
            foreach (var user in users.EnumerateArray())
            {
                list.Add(new DingTalkContact(
                    ReadString(user, "userId"),
                    ReadString(user, "name"),
                    ReadString(user, "deptNames")));
            }
            return list;
        }
    }

    public async Task<(bool Ok, string? Error)> SendRobotMessageAsync(
        IReadOnlyList<string> userIds, string content, string? title)
    {
        // 通知路径是 fire-and-forget：任何异常都必须转成 (false, error)，绝不冒泡。
        try
        {
            var payload = JsonSerializer.Serialize(new
            {
                userIds = userIds ?? Array.Empty<string>(),
                content = content ?? "",
                title = title ?? "",
            });
            using var resp = await _http.PostAsync(RobotSendPath,
                    new StringContent(payload, Encoding.UTF8, "application/json"))
                .ConfigureAwait(false);
            var body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);

            if (!resp.IsSuccessStatusCode)
                return (false, $"HTTP {(int)resp.StatusCode}: {ExtractServerError(body)}");

            if (string.IsNullOrWhiteSpace(body))
                return (true, null);

            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(body);
            }
            catch (JsonException)
            {
                // 2xx 但非 JSON：无法判定失败，按成功处理，避免重试风暴（与 FileServer 语义一致）。
                return (true, null);
            }

            using (doc)
            {
                var root = doc.RootElement;
                var ok = root.ValueKind == JsonValueKind.Object
                         && root.TryGetProperty("ok", out var okEl)
                         && okEl.ValueKind == JsonValueKind.True;
                if (ok) return (true, null);

                var error = ReadString(root, "error");
                return (false, string.IsNullOrWhiteSpace(error) ? body : error);
            }
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static string ReadString(JsonElement obj, string name)
        => obj.ValueKind == JsonValueKind.Object
           && obj.TryGetProperty(name, out var el)
           && el.ValueKind == JsonValueKind.String
            ? el.GetString() ?? ""
            : "";

    /// <summary>服务端非 200 时返回 {"error":"..."}；取 error 文本，取不到则原样返回响应体。</summary>
    private static string ExtractServerError(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "(空响应)";
        try
        {
            using var doc = JsonDocument.Parse(body);
            var error = ReadString(doc.RootElement, "error");
            if (!string.IsNullOrWhiteSpace(error)) return error;
        }
        catch (JsonException)
        {
            // 非 JSON 错误体：原样透出
        }
        return body;
    }
}
