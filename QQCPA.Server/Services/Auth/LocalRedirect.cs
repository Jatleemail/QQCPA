using System.Linq;

namespace QQCPA.Server.Services.Auth;

/// <summary>
/// 登录后回跳地址的净化：只接受站内相对路径（以单个 / 开头、无反斜杠、无协议冒号），
/// 防止把用户带到外站；其余一律退回首页 /。深链（如 /projects/390）未登录被重定向到
/// /login?ReturnUrl=… 后，登录成功要落回原地址而不是固定 /。
/// </summary>
public static class LocalRedirectUrl
{
    private const int MaxLength = 2048;

    public static string Sanitize(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "/";
        if (url.Length > MaxLength) return "/";
        // 控制字符（TAB/CR/LF/NUL…）先拒：浏览器会剥离 TAB，/\t/evil 剩 //evil 即 open redirect。
        if (url.Any(char.IsControl)) return "/";
        if (url[0] != '/') return "/";
        if (url.StartsWith("//") || url.StartsWith("/\\")) return "/";
        if (url.Contains('\\') || url.Contains(':')) return "/";
        return url;
    }
}
