using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace QQCPA.UITests;

/// <summary>
/// 后台监看本进程的 MessageBox（DevExpress/WPF 弹窗是原生 #32770），
/// 读出正文并点「确定」——模态提示会阻塞 STA 线程，不关掉测试就挂死。
/// （自 ProjectWindowReportSelectionTests 提取为共享测试工具。）
/// </summary>
internal sealed class MessageBoxWatcher : IDisposable
{
    private const uint BmClick = 0x00F5;
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder className, int maxCount);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    private readonly CancellationTokenSource _cts = new();
    private readonly Thread _thread;

    public string? Text { get; private set; }

    public MessageBoxWatcher()
    {
        _thread = new Thread(Watch) { IsBackground = true };
        _thread.Start();
    }

    /// <summary>
    /// 点掉进程内已存在的模态对话框（前序测试超时泄漏的确认框），
    /// 避免随后启动的监看误读别的测试遗留弹窗。
    /// </summary>
    public static void DismissExisting(int maxRounds = 5)
    {
        for (var i = 0; i < maxRounds; i++)
        {
            var dialog = FindProcessDialog();
            if (dialog == IntPtr.Zero) return;

            var button = IntPtr.Zero;
            EnumChildWindows(dialog, (child, _) =>
            {
                if (IsButton(child)) { button = child; return false; }
                return true;
            }, IntPtr.Zero);

            if (button == IntPtr.Zero) return;
            SendMessage(button, BmClick, IntPtr.Zero, IntPtr.Zero);
            Thread.Sleep(100);
        }
    }

    private static bool IsButton(IntPtr hWnd)
    {
        var className = new StringBuilder(64);
        GetClassName(hWnd, className, className.Capacity);
        return className.ToString() == "Button";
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
                var okButton = IntPtr.Zero;

                EnumChildWindows(dialog, (child, _) =>
                {
                    var text = ReadText(child);
                    if (text is "确定" or "OK")
                        okButton = child;
                    else if (body == null && text.Length > 0 && text != title)
                        body = text;
                    return true; // 枚举完所有子控件：按钮可能排在正文之前
                }, IntPtr.Zero);

                Text = body ?? title;
                if (okButton != IntPtr.Zero)
                    SendMessage(okButton, BmClick, IntPtr.Zero, IntPtr.Zero);
                return;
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
    }
}
