using QQCPA.Services;
using Xunit;

namespace QQCPA.ClientTests;

public class ForcedUpdateGuardTests
{
    [Fact]
    public void Guard_StartsClosed()
    {
        var guard = new ForcedUpdateGuard();
        Assert.False(guard.CanClose);
    }

    [Fact]
    public void Guard_AllowsCloseOnceApplyBegins()
    {
        var guard = new ForcedUpdateGuard();
        guard.BeginApply();
        Assert.True(guard.CanClose);
    }

    [Fact]
    public void Guard_ClosesAgainWhenApplyFails()
    {
        // 回归：ApplyUpdatesAndRestart 抛异常（进程未退出）后，_applying 曾停在 true，
        // 窗口变为可关闭 = 强制更新可被绕过。
        var guard = new ForcedUpdateGuard();
        guard.BeginApply();
        guard.ApplyFailed();
        Assert.False(guard.CanClose);
    }
}
