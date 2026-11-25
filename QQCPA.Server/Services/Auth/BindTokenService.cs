using Microsoft.AspNetCore.DataProtection;

namespace QQCPA.Server.Services.Auth;

/// <summary>
/// 首次绑定的短期签名令牌：/auth/dingtalk 用免登 code 换到 userid 后签发，
/// /auth/bind 只接受该令牌里的 userid，不再信任客户端表单/查询串里的原始值。
/// </summary>
public sealed class BindTokenService
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private readonly IDataProtector _protector;
    private readonly Func<DateTimeOffset> _now;

    public BindTokenService(IDataProtectionProvider provider, Func<DateTimeOffset>? now = null)
    {
        _protector = provider.CreateProtector("QQCPA.Server.BindToken.v1");
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    public string Create(string dingTalkUserid) =>
        _protector.Protect($"{dingTalkUserid}|{_now().ToUnixTimeSeconds()}");

    /// <summary>返回令牌里的钉钉 userid；伪造、篡改或过期一律返回 null。</summary>
    public string? Validate(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;

        try
        {
            var raw = _protector.Unprotect(token);
            var separator = raw.LastIndexOf('|');
            if (separator <= 0) return null;

            var userid = raw[..separator];
            if (userid.Length == 0) return null;

            if (!long.TryParse(raw[(separator + 1)..], out var seconds)) return null;

            var issuedAt = DateTimeOffset.FromUnixTimeSeconds(seconds);
            var now = _now();
            if (now - issuedAt > Lifetime) return null;
            if (issuedAt - now > TimeSpan.FromMinutes(1)) return null;

            return userid;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
