using System;
using System.ComponentModel;
using System.Windows;
using Velopack;

namespace QQCPA;

/// <summary>
/// 强制更新窗（设计 2026-12-06 §5.3）：无关闭按钮、Closing 一律取消，
/// 加载即自动下载，完成后应用更新并重启；失败只能重试，不能跳过。
/// </summary>
public partial class ForcedUpdateWindow : Window
{
    private readonly UpdateManager _manager;
    private readonly UpdateInfo _target;
    private readonly Services.ForcedUpdateGuard _guard = new();
    private bool _downloading;

    public ForcedUpdateWindow(UpdateManager manager, UpdateInfo target)
    {
        InitializeComponent();
        _manager = manager;
        _target = target;

        var current = manager.CurrentVersion?.ToString() ?? "?";
        VersionText.Text = $"当前版本 {current}  →  新版本 {target.TargetFullRelease.Version}";
        StatusText.Text = "正在准备下载...";

        Loaded += async (_, __) => await StartDownloadAsync();
    }

    /// <summary>Alt+F4 / 系统关闭一律拦下：更新程序没有跳过路径（更新器接管进程后才放行）。</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_guard.CanClose)
            e.Cancel = true;
        base.OnClosing(e);
    }

    private async void RetryButton_Click(object sender, RoutedEventArgs e)
        => await StartDownloadAsync();

    private async System.Threading.Tasks.Task StartDownloadAsync()
    {
        if (_downloading) return;
        _downloading = true;
        RetryButton.Visibility = Visibility.Collapsed;
        Progress.Value = 0;
        StatusText.Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush");
        StatusText.Text = "正在下载更新，请勿关闭...";

        try
        {
            await _manager.DownloadUpdatesAsync(_target, percent =>
            {
                Dispatcher.Invoke(() =>
                {
                    Progress.Value = percent;
                    StatusText.Text = $"正在下载更新... {percent}%";
                });
            });

            Dispatcher.Invoke(() =>
            {
                Progress.Value = 100;
                StatusText.Text = "下载完成，正在安装并重启...";
            });

            // 应用更新并重启：此调用会退出当前进程；窗口只在此时才允许关闭。
            _guard.BeginApply();
            _manager.ApplyUpdatesAndRestart(_target.TargetFullRelease);
        }
        catch (Exception ex)
        {
            // 进程未退出（应用阶段失败）：重新锁死窗口，只留重试，不能绕过强制更新。
            _guard.ApplyFailed();
            StatusText.Foreground = (System.Windows.Media.Brush)FindResource("ErrorBrush");
            StatusText.Text = "更新失败：" + ex.Message;
            RetryButton.Visibility = Visibility.Visible;
        }
        finally
        {
            _downloading = false;
        }
    }
}
