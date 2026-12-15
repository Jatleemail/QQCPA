using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace QQCPA.UITests;

/// <summary>
/// 连续处理本进程弹出的原生 MessageBox（#32770），直到 Dispose。
/// 用于 STA 窗口直测：点击保存/删除处理器时可能先后弹出「确认删除」与「删除成功」/「保存成功」，
/// 需要后台自动点击「确定/是」并收集弹窗正文，避免模态阻塞测试线程。
/// </summary>
internal sealed class UiAutoDialogCloser : IDisposable
{
    private const uint BmClick = 0x00F5;
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder className, int maxCount);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    private readonly CancellationTokenSource _cts = new();
    private readonly Thread _thread;
    private readonly List<string> _texts = new();
    private readonly object _lock = new();
    private int _clicked;

    public IReadOnlyList<string> Texts
    {
        get { lock (_lock) return _texts.ToArray(); }
    }

    public UiAutoDialogCloser()
    {
        _thread = new Thread(Watch) { IsBackground = true };
        _thread.Start();
    }

    private void Watch()
    {
        while (!_cts.IsCancellationRequested)
        {
            var dialog = FindProcessDialog();
            if (dialog != IntPtr.Zero)
            {
                var title = ReadText(dialog);
                string? body = null;
                var ok = IntPtr.Zero;
                var yes = IntPtr.Zero;
                EnumChildWindows(dialog, (child, _) =>
                {
                    var cls = new StringBuilder(64);
                    GetClassName(child, cls, cls.Capacity);
                    var text = ReadText(child);
                    if (cls.ToString() == "Button")
                    {
                        if (text.Contains("确定") || text.Contains("OK")) ok = child;
                        else if (text.Contains("是")) yes = child;
                    }
                    else if (cls.ToString() == "Static" && text.Length > 0 && body == null)
                    {
                        body = text;
                    }
                    return true;
                }, IntPtr.Zero);

                var message = body ?? title;
                lock (_lock) _texts.Add(message);
                var target = yes != IntPtr.Zero ? yes : ok;
                if (target != IntPtr.Zero)
                {
                    SendMessage(target, BmClick, IntPtr.Zero, IntPtr.Zero);
                    Interlocked.Increment(ref _clicked);
                    Thread.Sleep(150);
                }
            }
            Thread.Sleep(50);
        }
    }

    private static IntPtr FindProcessDialog()
    {
        var found = IntPtr.Zero;
        var processId = (uint)Environment.ProcessId;
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out var ownerProcessId);
            if (ownerProcessId != processId) return true;
            var className = new StringBuilder(64);
            GetClassName(window, className, className.Capacity);
            if (className.ToString() != "#32770") return true;
            found = window;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    private static string ReadText(IntPtr hWnd)
    {
        var buffer = new StringBuilder(1024);
        GetWindowText(hWnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    public void Dispose()
    {
        _cts.Cancel();
        _thread.Join(TimeSpan.FromSeconds(5));
        _cts.Dispose();
    }
}
