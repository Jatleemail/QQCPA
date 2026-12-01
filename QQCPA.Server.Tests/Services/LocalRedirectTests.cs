using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Services;

public class LocalRedirectTests
{
    [Theory]
    [InlineData("/projects/390", "/projects/390")]
    [InlineData(null, "/")]
    [InlineData("", "/")]
    [InlineData("   ", "/")]
    [InlineData("http://evil.com/x", "/")]   // 外站绝对地址
    [InlineData("//evil.com", "/")]          // 协议相对
    [InlineData("/\\evil", "/")]             // 反斜杠绕径
    [InlineData("https://x", "/")]
    [InlineData("/login", "/login")]
    // 控制字符（TAB/CR/LF）：浏览器先剥掉 TAB，/\t/evil 即 //evil → open redirect
    [InlineData("/\t/evil.example", "/")]
    [InlineData("/\r\n//evil.example", "/")]
    [InlineData("/projects/1\u0000", "/")]
    public void Sanitize_AcceptsOnlyLocalPaths(string? input, string expected)
        => Assert.Equal(expected, LocalRedirectUrl.Sanitize(input));
}
