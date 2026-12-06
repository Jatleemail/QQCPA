using QQCPA.Services;
using Xunit;

namespace QQCPA.ClientTests;

public class UpdateCheckerTests
{
    [Theory]
    [InlineData(null, UpdateChecker.ProdFeedUrl)]
    [InlineData("", UpdateChecker.ProdFeedUrl)]
    [InlineData("  ", UpdateChecker.ProdFeedUrl)]
    [InlineData(" http://alt/feed ", "http://alt/feed")]
    public void ResolveFeedUrl_FallsBackToProd_WhenUnset(string configured, string expected)
        => Assert.Equal(expected, UpdateChecker.ResolveFeedUrl(configured));

    [Theory]
    [InlineData(false, true, UpdateCheckKind.CheckSkipped)]   // VS 直跑/开发：不检查更新
    [InlineData(true, false, UpdateCheckKind.NoUpdate)]
    [InlineData(true, true, UpdateCheckKind.UpdateRequired)]
    [InlineData(false, false, UpdateCheckKind.CheckSkipped)]
    public void Decide_Policy(bool isInstalled, bool hasNewVersion, UpdateCheckKind expected)
        => Assert.Equal(expected, UpdateChecker.Decide(isInstalled, hasNewVersion));
}
