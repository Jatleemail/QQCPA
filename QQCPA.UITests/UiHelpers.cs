using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using FlaUI.UIA3;

namespace QQCPA.UITests;

/// <summary>
/// FlaUI 通用辅助方法：等待、按 AutomationId / Name / 控件类型查找、截图。
/// </summary>
public static class UiHelpers
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);

    /// <summary>读取当前前台窗口标题（用于诊断点击是否落在被测窗口）。</summary>
    public static string ForegroundTitle()
    {
        try
        {
            var h = GetForegroundWindow();
            var sb = new StringBuilder(256);
            GetWindowText(h, sb, 256);
            return sb.ToString();
        }
        catch { return "<err>"; }
    }

    /// <summary>用 Win32 强制把指定句柄窗口提到前台（先 ShowWindow 还原再 SetForegroundWindow）。</summary>
    public static void ForceForeground(IntPtr handle)
    {
        try
        {
            ShowWindow(handle, 9 /*SW_RESTORE*/);
            SetForegroundWindow(handle);
        }
        catch { }
    }

    /// <summary>轮询直到条件返回非空，超时返回 null。</summary>
    public static T? Poll<T>(Func<T?> action, TimeSpan? timeout = null) where T : class
    {
        var result = Retry.WhileNull(action, timeout ?? TestConfig.DefaultTimeout,
            interval: TimeSpan.FromMilliseconds(300));
        return result.Result;
    }

    /// <summary>在指定根下按 AutomationId 查找元素（带等待）。</summary>
    public static AutomationElement? FindById(AutomationElement root, string automationId, TimeSpan? timeout = null)
        => Poll(() => root.FindFirstDescendant(cf => cf.ByAutomationId(automationId)), timeout);

    /// <summary>在指定根下按 Name 查找元素（带等待）。</summary>
    public static AutomationElement? FindByName(AutomationElement root, string name, TimeSpan? timeout = null)
        => Poll(() => root.FindFirstDescendant(cf => cf.ByName(name)), timeout);

    /// <summary>在指定根下按控件类型查找第一个元素（带等待）。</summary>
    public static AutomationElement? FindByType(AutomationElement root, ControlType controlType, TimeSpan? timeout = null)
        => Poll(() => root.FindFirstDescendant(cf => cf.ByControlType(controlType)), timeout);

    /// <summary>查找名称包含指定子串的窗口（在应用所有顶层窗口中）。</summary>
    public static Window? FindWindow(Application app, UIA3Automation automation, string titleContains, TimeSpan? timeout = null)
    {
        return Poll(() =>
        {
            try
            {
                var windows = app.GetAllTopLevelWindows(automation);
                return windows.FirstOrDefault(w =>
                {
                    try { return w.Title?.Contains(titleContains) == true; }
                    catch { return false; }
                });
            }
            // 模态 ShowDialog 阻塞被测程序 UI 线程时，UIA 枚举顶层窗口可能瞬时超时抛 COMException；
            // 吞掉异常返回 null 让 Poll 继续重试，待目标窗口加载完成后即可命中。
            catch (System.Runtime.InteropServices.COMException) { return null; }
        }, timeout);
    }

    /// <summary>
    /// 在整个桌面范围查找标题含指定子串的窗口。
    /// 原生文件对话框 / 部分弹窗未必出现在 app 顶层窗口集合中，故用桌面级查找作为可靠回退。
    /// </summary>
    public static Window? FindWindowAnywhere(Application app, UIA3Automation automation, string titleContains, TimeSpan? timeout = null)
    {
        return Poll(() =>
        {
            try
            {
                // 先 app 级（更快）
                var appWin = app.GetAllTopLevelWindows(automation).FirstOrDefault(w =>
                {
                    try { return w.Title?.Contains(titleContains) == true; }
                    catch { return false; }
                });
                if (appWin != null) return appWin;

                // 再桌面级
                var desktop = automation.GetDesktop();
                var match = desktop.FindAllChildren(cf => cf.ByControlType(ControlType.Window))
                    .FirstOrDefault(w =>
                    {
                        try { return w.Name?.Contains(titleContains) == true; }
                        catch { return false; }
                    });
                return match?.AsWindow();
            }
            // 模态 ShowDialog 阻塞被测程序 UI 线程时，UIA 枚举顶层窗口可能瞬时超时抛 COMException；
            // 吞掉异常返回 null 让 Poll 继续重试，待目标窗口加载完成后即可命中。
            catch (System.Runtime.InteropServices.COMException) { return null; }
        }, timeout);
    }

    /// <summary>在指定根下按 Name 查找指定控件类型的元素（带等待）。
    /// 用于区分同名的不同控件（如 OverviewPage 中同名 TextBlock 标题与 Button 入口）。</summary>
    public static AutomationElement? FindByNameAndType(AutomationElement root, string name,
        ControlType controlType, TimeSpan? timeout = null)
        => Poll(() => root.FindFirstDescendant(cf =>
            cf.ByName(name).And(cf.ByControlType(controlType))), timeout);

    /// <summary>截图保存到 artifacts 目录，返回文件路径。</summary>
    public static string Capture(AutomationElement element, string name)
    {
        var path = System.IO.Path.Combine(TestConfig.ArtifactsDir, $"{name}_{DateTime.Now:HHmmss}.png");
        try
        {
            var img = element.Capture();
            img.Save(path);
        }
        catch { /* 截图失败不影响测试 */ }
        return path;
    }

    public static void Sleep(int ms) => Thread.Sleep(ms);

    /// <summary>
    /// 用 ValuePattern 设置文本框/密码框的值（COM 接口，不依赖合成键盘输入，
    /// 因而不受 Windows UIPI 输入隔离影响——前台存在更高完整性级别窗口时也能写入）。
    /// ValuePattern 不可用时回退 AsTextBox().Text。返回是否成功。
    /// </summary>
    public static bool SetTextSafe(AutomationElement element, string text)
    {
        try
        {
            if (element.Patterns.Value.IsSupported)
            {
                element.Patterns.Value.Pattern.SetValue(text);
                return true;
            }
        }
        catch { }
        try
        {
            element.AsTextBox().Text = text;
            return true;
        }
        catch { return false; }
    }

    /// <summary>
    /// 驱动原生 Win32 文件对话框（OpenFileDialog / SaveFileDialog）：
    /// 在应用顶层窗口中等待标题含 <paramref name="titleContains"/> 的对话框出现，
    /// 在文件名编辑框填入完整路径并点击「打开/保存」按钮。
    /// 返回是否成功驱动。
    /// </summary>
    public static bool DriveFileDialog(Application app, UIA3Automation automation,
        string titleContains, string fullPath, string confirmButton,
        TimeSpan? timeout = null)
    {
        var dlg = FindWindowAnywhere(app, automation, titleContains, timeout ?? TimeSpan.FromSeconds(15));
        if (dlg == null) return false;

        // 文件名输入框：常见 AutomationId "1148"，回退到「文件名:」组合框内的 Edit，或第一个可编辑框
        var edit = Poll(() =>
        {
            var byId = dlg.FindFirstDescendant(cf => cf.ByAutomationId("1148"));
            if (byId != null) return byId;
            var combo = dlg.FindFirstDescendant(cf => cf.ByControlType(ControlType.ComboBox));
            var inCombo = combo?.FindFirstDescendant(cf => cf.ByControlType(ControlType.Edit));
            if (inCombo != null) return inCombo;
            return dlg.FindFirstDescendant(cf => cf.ByControlType(ControlType.Edit));
        }, TimeSpan.FromSeconds(8));
        if (edit == null) return false;

        edit.Focus();
        edit.AsTextBox().Text = fullPath;
        Sleep(300);

        // 确认按钮：按名「打开(O)」/「保存(S)」可能带助记符，先精确名再回退按 AutomationId 1
        var btn = dlg.FindFirstDescendant(cf => cf.ByName(confirmButton))
                  ?? Poll(() =>
                  {
                      var byName = dlg.FindAllDescendants(cf => cf.ByControlType(ControlType.Button))
                          .FirstOrDefault(b =>
                          {
                              try { return b.Name?.Contains(confirmButton) == true; }
                              catch { return false; }
                          });
                      if (byName != null) return byName;
                      return dlg.FindFirstDescendant(cf => cf.ByAutomationId("1"));
                  }, TimeSpan.FromSeconds(5));
        if (btn == null) return false;

        btn.AsButton().Invoke();
        return true;
    }

    /// <summary>
    /// 等待标题含指定子串的 MessageBox 弹窗，读取其正文文本后点击「确定」关闭。
    /// 返回正文文本（未找到返回 null）。
    /// </summary>
    public static string? DismissDialog(Application app, UIA3Automation automation,
        string titleContains, TimeSpan? timeout = null)
    {
        var dlg = FindWindowAnywhere(app, automation, titleContains, timeout ?? TimeSpan.FromSeconds(15));
        if (dlg == null) return null;

        string? text = null;
        try
        {
            var textEl = dlg.FindAllDescendants(cf => cf.ByControlType(ControlType.Text))
                .FirstOrDefault();
            text = textEl?.Name;
        }
        catch { }

        try
        {
            var ok = dlg.FindFirstDescendant(cf => cf.ByName("确定"))
                     ?? dlg.FindFirstDescendant(cf => cf.ByControlType(ControlType.Button));
            ok?.AsButton().Invoke();
        }
        catch { }

        return text;
    }
}
