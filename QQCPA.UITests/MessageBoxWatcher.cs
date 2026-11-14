using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace QQCPA.UITests;

/// <summary>
/// 后台监看本进程的 MessageBox（DevExpress/WPF 弹窗是原生 #32770），
/// 读出正文并按需求点按钮——模态提示会阻塞 STA 线程，不关掉测试就挂死。
///
/// 为什么用 Win32（EnumWindows / BM_CLICK）而不是 FlaUI：本机实测表明，
/// 当同一 STA 线程已 Show 过 WPF 窗口时，该 MessageBox 不会作为 UIA 桌面根
/// 的直接子元素被枚举到（UIA 只看到 WPF 窗口），桌面级 FindFirstChild 永远
/// 找不到它；Win32 EnumWindows 则始终能找到。故弹窗处理一律走 Win32。
///
/// 设计要点（避免“随便点掉一个弹窗就返回”的老问题）：
///   · 只处理本进程的 #32770，绝不碰其它进程（VS/浏览器等）的对话框；
///   · 指定 expectedTextContains 时，只有正文/标题命中才按 preferredButtonText 点，
///     并标记 Detected；
///   · 未命中的本进程弹窗（多为前序用例超时泄漏的）按“中性”按钮（否/取消/确定）
///     点掉并继续等待，既不解开错误分支，也不会让它挡住真正要等的弹窗；
///   · 没有固定 20 秒截止——由调用方的 STA 等待时限兜底，慢机器上不会提前放弃。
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

    private static readonly object LastSeenLock = new();
    private static string? _lastSeenDialog;

    /// <summary>最近一次看到的本进程弹窗摘要（标题/正文/按钮），供超时信息诊断用。</summary>
    public static string? LastSeenDialog
    {
        get { lock (LastSeenLock) return _lastSeenDialog; }
    }

    private readonly CancellationTokenSource _cts = new();
    private readonly Thread _thread;
    private readonly string? _expectedTextContains;
    private readonly string _preferredButtonText;

    /// <summary>最近一次处理的弹窗正文。</summary>
    public string? Text { get; private set; }

    /// <summary>是否见到了匹配 expectedTextContains 的弹窗（未指定 expected 时，见到任意弹窗即为 true）。</summary>
    public bool Detected { get; private set; }

    /// <summary>遇到但不匹配 expected 的本进程弹窗摘要（已按中性按钮点掉）。</summary>
    public string? UnexpectedText { get; private set; }

    /// <param name="expectedTextContains">弹窗标题或正文中应包含的文字；null 表示任意本进程弹窗。</param>
    /// <param name="preferredButtonText">命中后优先点的按钮文字前缀（是/确定/否/取消）。</param>
    public MessageBoxWatcher(string? expectedTextContains = null, string preferredButtonText = "确定")
    {
        _expectedTextContains = expectedTextContains;
        _preferredButtonText = preferredButtonText;
        _thread = new Thread(Watch) { IsBackground = true };
        _thread.Start();
    }

    /// <summary>
    /// 点掉本进程已存在的模态对话框（前序测试超时泄漏的确认框），
    /// 避免随后启动的监看误读别的测试遗留弹窗。
    /// 只点标准按钮（取消/否优先，其次确定），绝不点陌生按钮。
    /// </summary>
    public static void DismissExisting(int maxRounds = 5)
    {
        for (var i = 0; i < maxRounds; i++)
        {
            var dialog = FindProcessDialog();
            if (dialog == IntPtr.Zero) return;

            var info = ReadDialog(dialog);
            RecordLastSeen(info);
            ClickButton(info, ButtonChoice.Neutral);
            Thread.Sleep(100);
        }
    }

    private void Watch()
    {
        while (!_cts.IsCancellationRequested)
        {
            var dialog = FindProcessDialog();
            if (dialog != IntPtr.Zero)
            {
                var info = ReadDialog(dialog);
                RecordLastSeen(info);

                var matched = _expectedTextContains == null ||
                              info.AllText.Contains(_expectedTextContains);
                if (matched)
                {
                    Detected = true;
                    Text = info.Body.Length > 0 ? info.Body : info.Title;
                    ClickButton(info, ButtonChoice.Preferred, _preferredButtonText);
                    return; // 命中期望弹窗（或未指定期望）后收工，不再干扰后续弹窗
                }

                // 不匹配的本进程弹窗（多为前序用例泄漏）：用中性按钮点掉后继续等。
                UnexpectedText = info.Summary;
                ClickButton(info, ButtonChoice.Neutral);
            }
            Thread.Sleep(50);
        }
    }

    private enum ButtonChoice { Preferred, Neutral }

    private sealed class DialogInfo
    {
        public string Title = "";
        public string Body = "";
        public readonly List<string> Buttons = new();
        public IntPtr OkButton, YesButton, NoButton, CancelButton, FirstButton;
        public string AllText => Title + " " + Body + " " + string.Join(" ", Buttons);
        public string Summary => $"title=[{Title}] body=[{Body}] buttons=[{string.Join("/", Buttons)}]";
    }

    private static DialogInfo ReadDialog(IntPtr dialog)
    {
        var info = new DialogInfo();
        info.Title = ReadText(dialog);

        var bodyParts = new List<string>();
        EnumChildWindows(dialog, (child, _) =>
        {
            var className = new StringBuilder(64);
            GetClassName(child, className, className.Capacity);
            var text = ReadText(child);

            if (className.ToString() == "Button")
            {
                info.Buttons.Add(text);
                if (info.FirstButton == IntPtr.Zero) info.FirstButton = child;
                if (text.Contains("确定") || text.Contains("OK")) info.OkButton = child;
                else if (text.Contains("是")) info.YesButton = child;
                else if (text.Contains("否")) info.NoButton = child;
                else if (text.Contains("取消")) info.CancelButton = child;
            }
            else if (className.ToString() == "Static" && text.Length > 0)
            {
                bodyParts.Add(text);
            }
            return true;
        }, IntPtr.Zero);

        info.Body = string.Join(" ", bodyParts);
        return info;
    }

    private static void ClickButton(DialogInfo info, ButtonChoice choice, string? preferredText = null)
    {
        IntPtr target;
        if (choice == ButtonChoice.Preferred)
        {
            target = PickByText(info, preferredText ?? "确定");
            if (target == IntPtr.Zero) target = PickNeutral(info);
        }
        else
        {
            target = PickNeutral(info);
        }

        if (target != IntPtr.Zero)
        {
            try { SendMessage(target, BmClick, IntPtr.Zero, IntPtr.Zero); }
            catch { }
        }
    }

    private static IntPtr PickByText(DialogInfo info, string preferred)
    {
        if (preferred.Contains("是")) return info.YesButton;
        if (preferred.Contains("否")) return info.NoButton;
        if (preferred.Contains("取消")) return info.CancelButton;
        if (preferred.Contains("确定") || preferred.Contains("OK")) return info.OkButton;
        return IntPtr.Zero;
    }

    /// <summary>中性按钮优先顺序：取消 → 否 → 确定 → 任意按钮（避免误走“是”分支）。</summary>
    private static IntPtr PickNeutral(DialogInfo info)
    {
        if (info.CancelButton != IntPtr.Zero) return info.CancelButton;
        if (info.NoButton != IntPtr.Zero) return info.NoButton;
        if (info.OkButton != IntPtr.Zero) return info.OkButton;
        return info.FirstButton;
    }

    private static void RecordLastSeen(DialogInfo info)
    {
        lock (LastSeenLock)
            _lastSeenDialog = info.Summary;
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
