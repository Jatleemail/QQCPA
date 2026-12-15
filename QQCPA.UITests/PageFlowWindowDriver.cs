using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DevExpress.Xpf.Editors;
using QQCPA.Models;
using QQCPA.Views.ProjectManagement;

namespace QQCPA.UITests;

/// <summary>
/// 驱动由编辑页按钮（启动/流转）以 ShowDialog 打开的 FlowWindow（同一 STA 线程内）。
/// 编辑页处理器阻塞在 ShowDialog 时，DispatcherTimer 仍在嵌套消息循环中触发：
/// 找到当前 FlowWindow，按流程名/下一节点名/意见选择并点击确认或退回。
/// 用法：new Driver(...) → 触发页面按钮点击 → 点击返回后检查 Error/Done。
/// </summary>
internal sealed class PageFlowWindowDriver : IDisposable
{
    private readonly DispatcherTimer _timer;
    private readonly string? _flowName;
    private readonly string? _nextNodeName;
    private readonly string? _opinion;
    private readonly bool _back;

    public bool Done { get; private set; }
    public Exception? Error { get; private set; }

    public PageFlowWindowDriver(string? flowName = null, string? nextNodeName = null,
        string? opinion = null, bool back = false)
    {
        _flowName = flowName;
        _nextNodeName = nextNodeName;
        _opinion = opinion;
        _back = back;
        _timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(80)
        };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
    }

    private void Tick()
    {
        if (Done || Error != null) return;
        FlowWindow? fw;
        try
        {
            fw = FindFlowWindow();
        }
        catch { return; }
        if (fw == null) return;

        try
        {
            var selectPanel = fw.FindName("FlowSelectPanel") as FrameworkElement;
            var flowCombo = fw.FindName("FlowComboBox") as ComboBoxEdit;
            var nextCombo = fw.FindName("NextNodeComboBox") as ComboBoxEdit;
            var currentFlow = fw.FindName("CurrentFlowText") as TextEdit;
            var currentNode = fw.FindName("CurrentNodeText") as TextEdit;
            var opinion = fw.FindName("OpinionText") as TextEdit;

            if (selectPanel?.Visibility == Visibility.Visible)
            {
                var items = Items<FlowBaseInfo>(flowCombo);
                if (items.Count == 0) return;
                var flow = _flowName == null
                    ? items[0]
                    : items.FirstOrDefault(f => f.FlowName == _flowName);
                if (flow == null)
                {
                    Error = new InvalidOperationException(
                        $"候选流程中没有「{_flowName}」：{string.Join("、", items.Select(f => f.FlowName))}");
                    Abort(fw);
                    return;
                }
                flowCombo!.SelectedItem = flow;
                flowCombo.EditValue = flow.FlowId;
                if (opinion != null && !string.IsNullOrEmpty(_opinion)) opinion.Text = _opinion;
                fw.UpdateLayout();
                Done = true;
                _timer.Stop();
                Click(fw, "ConfirmButton");
            }
            else
            {
                if (string.IsNullOrEmpty(currentFlow?.Text) && string.IsNullOrEmpty(currentNode?.Text))
                    return; // 尚未完成 LoadCurrentFlowInfo
                if (opinion != null && !string.IsNullOrEmpty(_opinion)) opinion.Text = _opinion;

                if (_back)
                {
                    fw.UpdateLayout();
                    Done = true;
                    _timer.Stop();
                    Click(fw, "BackButton");
                    return;
                }

                var nodes = Items<FlowNode>(nextCombo);
                if (_nextNodeName != null)
                {
                    var node = nodes.FirstOrDefault(n =>
                        n.NodeName?.Trim() == _nextNodeName.Trim());
                    if (node == null)
                    {
                        Error = new InvalidOperationException(
                            $"下一节点选项中没有「{_nextNodeName}」：{string.Join("、", nodes.Select(n => n.NodeName?.Trim()))}");
                        Abort(fw);
                        return;
                    }
                    nextCombo!.SelectedItem = node;
                    nextCombo.EditValue = node.NodeId;
                }
                else if (nodes.Count > 0)
                {
                    nextCombo!.SelectedIndex = 0;
                    if (nextCombo.EditValue == null) nextCombo.EditValue = nodes[0].NodeId;
                }
                fw.UpdateLayout();
                Done = true;
                _timer.Stop();
                Click(fw, "ConfirmButton");
            }
        }
        catch (Exception ex)
        {
            Error = ex;
            if (fw != null) Abort(fw);
        }
    }

    private static FlowWindow? FindFlowWindow()
    {
        var windows = new List<Window>();
        if (Application.Current != null)
            windows.AddRange(Application.Current.Windows.OfType<Window>());
        foreach (var source in PresentationSource.CurrentSources)
        {
            if (source is not System.Windows.Interop.HwndSource hs || hs.RootVisual == null) continue;
            var w = hs.RootVisual as Window ?? Window.GetWindow(hs.RootVisual);
            if (w != null) windows.Add(w);
        }
        return windows.OfType<FlowWindow>().FirstOrDefault(w =>
        {
            try { return w.IsLoaded && w.IsVisible; } catch { return false; }
        });
    }

    private void Abort(FlowWindow fw)
    {
        _timer.Stop();
        Done = true;
        try { fw.Close(); } catch { }
    }

    private static void Click(FlowWindow fw, string buttonName)
    {
        if (fw.FindName(buttonName) is UIElement el)
            el.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static List<T> Items<T>(ComboBoxEdit? combo) where T : class
        => (combo?.ItemsSource as IEnumerable)?.Cast<T>().ToList() ?? new List<T>();

    public void Dispose() => _timer.Stop();
}
