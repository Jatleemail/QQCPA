using System.Security.Cryptography;
using System.Text;

namespace QQCPA.Server.Services.Auth;

/// <summary>与 WPF 端一致的 MD5 小写十六进制摘要（兼容早期用 MD5 写库的用户）。</summary>
public static class MD5Helper
{
    public static string ComputeHash(string input)
    {
        var bytes = MD5.HashData(Encoding.UTF8.GetBytes(input));
        var builder = new StringBuilder(bytes.Length * 2);
        foreach (var b in bytes)
            builder.Append(b.ToString("x2"));
        return builder.ToString();
    }
}
