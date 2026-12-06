namespace QQCPA.Services;

/// <summary>
/// 强制更新窗的关闭守卫（设计 2026-12-06 §5.3）：
/// 只有真正进入「应用更新」阶段（进程即将被更新器接管）后才允许窗口关闭；
/// 应用阶段失败（进程未退出）必须回到不可关闭状态，否则用户可以关窗绕过强制更新。
/// </summary>
public sealed class ForcedUpdateGuard
{
    private bool _applying;

    /// <summary>true = 允许关闭（更新器正在接管进程）。</summary>
    public bool CanClose => _applying;

    /// <summary>即将调用 ApplyUpdatesAndRestart。</summary>
    public void BeginApply() => _applying = true;

    /// <summary>应用更新失败、进程仍在运行：重新锁死窗口，只留重试。</summary>
    public void ApplyFailed() => _applying = false;
}
