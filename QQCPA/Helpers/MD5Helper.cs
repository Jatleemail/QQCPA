using System.Security.Cryptography;
using System.Text;

namespace QQCPA.Helpers;

public static class MD5Helper
{
    public static string ComputeHash(string input)
    {
        var bytes = MD5.HashData(Encoding.UTF8.GetBytes(input));
        var sb = new StringBuilder();
        foreach (var b in bytes)
            sb.Append(b.ToString("x2"));
        return sb.ToString();
    }
}
