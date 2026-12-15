using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DevExpress.Xpf.Editors;
using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// FlowWindow 直测的公共驱动：在 STA 线程中打开窗口、按流程名/节点名选择、点击确认/退回，
/// 并用 Win32 MessageBox 监看器读出失败弹窗文本、点击「确定」，避免模态框挂死测试。
/// 参照 ReportFlowWindowStartTests 的既有模式。
/// </summary>
internal static class FlowWindowTestKit
{
    public static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);

    public static void RunOnSta(Action action) => RunOnSta<object?>(() => { action(); return null; });

    public static T RunResult<T>(Func<T> action) => RunOnSta(action);

    public static T RunOnSta<T>(Func<T> action)
    {
        Exception? error = null;
        T result = default!;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(dispatcher));
                result = action();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        Assert.True(done.Wait(StaTimeout), "STA 测试超时");
        if (error != null) throw new AggregateException("STA 测试线程异常", error);
        return result;
    }

    public static (bool Success, string? Error) Start(
        string moduleId, string guid, int? serviceTypeId, string flowName,
        string? opinion = null, string businessName = "项目")
    {
        var win = new FlowWindow(moduleId, isStart: true, guid, serviceTypeId, businessName);
        try
        {
            win.Show();
            var flowCombo = (ComboBoxEdit)win.FindName("FlowComboBox");
            var confirm = (UIElement)win.FindName("ConfirmButton");
            var opinionEdit = (TextEdit)win.FindName("OpinionText");

            PumpUntil(() => Items<FlowBaseInfo>(flowCombo).Count > 0, TimeSpan.FromSeconds(15));
            var flow = Items<FlowBaseInfo>(flowCombo).FirstOrDefault(f => f.FlowName == flowName);
            Assert.True(flow != null,
                $"候选流程中没有「{flowName}」：{string.Join("、", Items<FlowBaseInfo>(flowCombo).Select(f => f.FlowName))}");

            flowCombo.SelectedItem = flow;
            flowCombo.EditValue = flow!.FlowId;
            if (!string.IsNullOrEmpty(opinion)) opinionEdit.Text = opinion;
            win.UpdateLayout();

            string? error;
            using (var watcher = new DialogWatcher())
            {
                confirm.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                error = watcher.Text;
            }
            return (win.IsSuccessStart, error);
        }
        finally { try { win.Close(); } catch { } }
    }

    public static (bool Success, string? Error) Goto(
        string moduleId, string guid, int? serviceTypeId,
        string? nextNodeName = null, string? opinion = null, string businessName = "项目")
    {
        var win = new FlowWindow(moduleId, isStart: false, guid, serviceTypeId, businessName);
        try
        {
            win.Show();
            var nextCombo = (ComboBoxEdit)win.FindName("NextNodeComboBox");
            var currentFlow = (TextEdit)win.FindName("CurrentFlowText");
            var currentNode = (TextEdit)win.FindName("CurrentNodeText");
            var confirm = (UIElement)win.FindName("ConfirmButton");
            var opinionEdit = (TextEdit)win.FindName("OpinionText");

            PumpUntil(() => !string.IsNullOrEmpty(currentFlow.Text) || !string.IsNullOrEmpty(currentNode.Text),
                TimeSpan.FromSeconds(15));
            var nodes = Items<FlowNode>(nextCombo);
            if (nextNodeName != null)
            {
                var node = nodes.FirstOrDefault(n => n.NodeName?.Trim() == nextNodeName.Trim());
                Assert.True(node != null,
                    $"下一节点选项中没有「{nextNodeName}」：{string.Join("、", nodes.Select(n => n.NodeName?.Trim()))}");
                nextCombo.SelectedItem = node;
                nextCombo.EditValue = node!.NodeId;
            }
            else if (nodes.Count > 0)
            {
                nextCombo.SelectedIndex = 0;
                if (nextCombo.EditValue == null) nextCombo.EditValue = nodes[0].NodeId;
            }
            if (!string.IsNullOrEmpty(opinion)) opinionEdit.Text = opinion;
            win.UpdateLayout();

            string? error;
            using (var watcher = new DialogWatcher())
            {
                confirm.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                error = watcher.Text;
            }
            return (win.IsSuccessGoto, error);
        }
        finally { try { win.Close(); } catch { } }
    }

    public static (bool Success, string? Error) Back(
        string moduleId, string guid, int? serviceTypeId,
        string? opinion = null, string businessName = "项目")
    {
        var win = new FlowWindow(moduleId, isStart: false, guid, serviceTypeId, businessName);
        try
        {
            win.Show();
            var currentFlow = (TextEdit)win.FindName("CurrentFlowText");
            var back = (UIElement)win.FindName("BackButton");
            var opinionEdit = (TextEdit)win.FindName("OpinionText");

            PumpUntil(() => !string.IsNullOrEmpty(currentFlow.Text), TimeSpan.FromSeconds(15));
            if (!string.IsNullOrEmpty(opinion)) opinionEdit.Text = opinion;
            win.UpdateLayout();

            string? error;
            using (var watcher = new DialogWatcher())
            {
                back.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                error = watcher.Text;
            }
            return (win.IsSuccessBack, error);
        }
        finally { try { win.Close(); } catch { } }
    }

    public static List<T> Items<T>(ComboBoxEdit combo) where T : class
        => (combo.ItemsSource as IEnumerable)?.Cast<T>().ToList() ?? new List<T>();

    private static void PumpUntil(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition()) return;
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,
                new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
            Thread.Sleep(20);
        }
    }

    /// <summary>后台监看本进程的本机 MessageBox：读出正文并点「确定」，防止失败路径挂死。</summary>
    private sealed class DialogWatcher : IDisposable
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

        public string? Text { get; private set; }

        public DialogWatcher()
        {
            _thread = new Thread(Watch) { IsBackground = true };
            _thread.Start();
            Thread.Sleep(80);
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
                        if (text is "确定" or "OK") okButton = child;
                        else if (body == null && text.Length > 0 && text != title) body = text;
                        return true;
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
}
