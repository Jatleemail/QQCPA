using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace QQCPA.Views.KnowledgeManagement;

/// <summary>进度状态：Done/Total 计数 + 当前正在处理的条目名（可空）。</summary>
public sealed record ProgressState(int Done, int Total, string? Current = null);

/// <summary>上传/删除的模态进度框（2026-10-13 用户要求）：无取消按钮，有进度条与文字。
///
/// 模态 + 异步的配合方式：先把工作任务启动起来（任务里的 await 续体会投回 UI 线程的
/// Dispatcher），再 ShowDialog——对话框自己的 DispatcherFrame 会泵这些续体，所以进度
/// 照常刷新；任务完成时通过 Dispatcher 关窗，ShowDialog 返回，调用方 await 拿结果/异常。
/// </summary>
public partial class ProgressDialog : Window
{
    public ProgressDialog() => InitializeComponent();

    /// <summary>更新进度。Total &lt;= 0 时退化为不确定滚动条（等待框语义）。
    /// 可从任意线程调（非 UI 线程自动转投 Dispatcher）。</summary>
    public void Report(ProgressState state)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => Report(state));
            return;
        }

        if (state.Total > 0)
        {
            bar.IsIndeterminate = false;
            bar.Maximum = state.Total;
            bar.Value = Math.Min(state.Done, state.Total);
            CountText.Text = $"{state.Done}/{state.Total}";
        }
        else
        {
            bar.IsIndeterminate = true;
            CountText.Text = "";
        }
        CurrentText.Text = state.Current ?? "";
    }

    /// <summary>模态地跑一项工作：开任务 → 弹框 → 完成即关。异常原样抛给调用方。</summary>
    public static Task RunModalAsync(string title, Func<ProgressDialog, Task> work)
        => RunModalAsync<object?>(title, async dlg => { await work(dlg); return null; });

    /// <summary>带返回值的版本（如上传文件夹要拿结果统计）。</summary>
    public static Task<TResult> RunModalAsync<TResult>(string title, Func<ProgressDialog, Task<TResult>> work)
    {
        var dlg = new ProgressDialog
        {
            Title = title,
            // Owner 不能认 Application.MainWindow：本应用它是登录后已关闭的 LoginWindow
            // （第一个 Show 的窗口），传给 Window.Owner 会抛「无法将 Owner 属性设置为
            // 之前未显示的 Window」。从当前打开的窗口里挑可见的那个。
            Owner = PickOwnerWindow(Application.Current?.Windows?.OfType<Window>()
                                     ?? Enumerable.Empty<Window>())
        };
        var task = work(dlg);
        _ = task.ContinueWith(_ => dlg.Dispatcher.BeginInvoke(dlg.Close), TaskScheduler.Default);
        dlg.ShowDialog();
        return task;
    }

    /// <summary>挑一个能当 Owner 的窗口：只认「当前可见」的（关闭的窗口不在 Windows 集合里，
    /// 双保险再滤一次 IsVisible）。必须是 public：本仓没有 InternalsVisibleTo，直测走这里。</summary>
    public static Window? PickOwnerWindow(IEnumerable<Window> windows) =>
        windows.LastOrDefault(w => w.IsVisible);
}
