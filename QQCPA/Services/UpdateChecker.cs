using System;
using System.Configuration;
using System.Threading;
using System.Threading.Tasks;
using Velopack;

namespace QQCPA.Services;

/// <summary>启动时更新检查的结果类别。</summary>
public enum UpdateCheckKind
{
    /// <summary>非 Velopack 安装环境（VS 直跑等），不做检查。</summary>
    CheckSkipped,
    /// <summary>已是最新。</summary>
    NoUpdate,
    /// <summary>有新版本，必须更新后才能使用。</summary>
    UpdateRequired,
    /// <summary>检查失败（网络/feed 不可达）。按设计 fail-open：放行进登录。</summary>
    CheckFailed,
}

/// <summary>Target 为 Velopack 的 UpdateInfo（下载 DownloadUpdatesAsync 与重启 ApplyUpdatesAndRestart 都需要它）。</summary>
public record UpdateCheckOutcome(UpdateCheckKind Kind, UpdateInfo Target = null, string Error = null);

/// <summary>
/// 启动时强制更新的事实源（设计 2026-12-06 §5.3）：
/// - 未安装（开发直跑）→ 跳过；
/// - 检查失败 → 放行（fail-open），不把客户端锁死在启动；
/// - 有新版本 → 必须更新（无跳过路径）。
/// </summary>
public static class UpdateChecker
{
    /// <summary>生产更新源（IIS 静态目录）。可被 App.config 的 Update:FeedUrl 覆盖。</summary>
    public const string ProdFeedUrl = "http://152.136.255.177/qqcpa-releases/";

    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);

    /// <summary>配置值为空/空白时回退生产地址；非空则去掉首尾空白。</summary>
    public static string ResolveFeedUrl(string configured)
        => string.IsNullOrWhiteSpace(configured) ? ProdFeedUrl : configured.Trim();

    /// <summary>决策策略（纯函数，便于单测固定行为）。</summary>
    public static UpdateCheckKind Decide(bool isInstalled, bool hasNewVersion)
        => !isInstalled
            ? UpdateCheckKind.CheckSkipped
            : hasNewVersion
                ? UpdateCheckKind.UpdateRequired
                : UpdateCheckKind.NoUpdate;

    /// <summary>执行一次更新检查。任何异常都返回 CheckFailed（放行），绝不向上抛。</summary>
    public static async Task<UpdateCheckOutcome> CheckAsync(TimeSpan? timeout = null)
    {
        try
        {
            var configured = ConfigurationManager.AppSettings["Update:FeedUrl"];
            var manager = new UpdateManager(ResolveFeedUrl(configured));

            if (!manager.IsInstalled)
                return new UpdateCheckOutcome(UpdateCheckKind.CheckSkipped);

            // Velopack 1.2.161 的 CheckForUpdatesAsync 不接受 CancellationToken；
            // 用 WhenAny 实现超时，超时按 CheckFailed 放行（fail-open）。
            var limit = timeout ?? DefaultTimeout;
            var checkTask = manager.CheckForUpdatesAsync();
            var finished = await Task.WhenAny(checkTask, Task.Delay(limit)).ConfigureAwait(false);
            if (finished != checkTask)
            {
                _ = checkTask.ContinueWith(t => _ = t.Exception,
                    TaskContinuationOptions.OnlyOnFaulted);
                return new UpdateCheckOutcome(UpdateCheckKind.CheckFailed, null, "更新检查超时");
            }

            var target = await checkTask.ConfigureAwait(false);
            return new UpdateCheckOutcome(Decide(true, target != null), target);
        }
        catch (Exception ex)
        {
            return new UpdateCheckOutcome(UpdateCheckKind.CheckFailed, null, ex.Message);
        }
    }
}
