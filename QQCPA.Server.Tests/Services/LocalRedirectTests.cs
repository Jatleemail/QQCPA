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
    public void Sanitize_AcceptsOnlyLocalPaths(string? input, string expected)
        => Assert.Equal(expected, LocalRedirectUrl.Sanitize(input));
}
