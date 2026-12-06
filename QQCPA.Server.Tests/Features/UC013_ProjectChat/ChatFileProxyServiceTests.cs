using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using QQCPA.Server.Features.UC013_ProjectChat;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC013_ProjectChat;

public class ChatFileProxyServiceTests
{
    private static FileServerBridge MakeBridge(string baseUrl)
        => new(new ConfigurationBuilder().AddInMemoryCollection(
               new Dictionary<string, string?> { ["FileServer:BaseUrl"] = baseUrl }).Build(),
               new ChatEventBus(), NullLogger<FileServerBridge>.Instance);

    [Theory]
    [InlineData("http://152.136.255.177:5000", "http://internal:5000",
        "http://152.136.255.177:5000/api/chat/files/3/a.pdf")]
    [InlineData("http://152.136.255.177:5000/", "http://internal:5000",
        "http://152.136.255.177:5000/api/chat/files/3/a.pdf")]          // 尾斜杠要裁掉
    [InlineData(null, "http://internal:5000",
        "http://internal:5000/api/chat/files/3/a.pdf")]                  // 未配置回退 BaseUrl
    public void BuildDownloadUrl_UsesPublicBaseUrlFirst(string? pub, string bridgeBase, string expected)
    {
        var cfg = new Dictionary<string, string?> { ["FileServer:BaseUrl"] = bridgeBase };
        if (pub is not null) cfg["FileServer:PublicBaseUrl"] = pub;
        var proxy = new ChatFileProxyService(MakeBridge(bridgeBase),
            new ConfigurationBuilder().AddInMemoryCollection(cfg).Build(),
            NullLogger<ChatFileProxyService>.Instance);
        Assert.Equal(expected, proxy.BuildDownloadUrl(3, "a.pdf"));
    }
}
