using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>需求：在项目信息列表页点「项目名称」单元格，直接打开项目窗口。
///
/// 为什么这用例必须建真窗口：DXGrid 是虚拟化网格，未 Show 的树上没有实体单元格
/// （TC-PLIST-05 实测：Auto 列量不到内容），名称格里的 TextBlock 也就取不到、点不到。
///
/// 本用例模拟的是「鼠标按下已把该行设为焦点行」之后的抬起：本机没有合成鼠标输入，
/// 一次真实点击的按下/抬起无法在测试里走完。按下即聚焦这半步由 TC-PLIST-02 独立钉住
/// （焦点行变化驱动右列），此处只钉「抬起 → 用焦点行开窗」。</summary>
[Collection("QQCPA Backend")]
public class ProjectListPageOpenWindowTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(90);
    private readonly ITestOutputHelper _out;

    public ProjectListPageOpenWindowTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-PLIST-06 点「项目名称」单元格 → 打开该行项目窗；点「项目编号」格不打开")]
    public void ProjectNameCellClick_OpensProjectWindow()
    {
        BackendSession.LoginAsTestUser();
        var openedProjects = new List<int>();

        var observed = RunOnSta(async () =>
        {
            var page = new ProjectListPage();
            var grid = page.ProjectGridForTest;
            for (var i = 0; i < 300 && grid.ItemsSource is null; i++)
                await Task.Delay(50);
            if (grid.ItemsSource is not IEnumerable<ProjectListRow> source)
                throw new InvalidOperationException("LoadData 未在 15 秒内落地，点不到任何名称格");
            var rows = source.ToList();
            var target = rows[0];
            if (string.IsNullOrEmpty(target.Name))
                throw new InvalidOperationException("首行的项目名称为空，本用例的前提（格子里有字可点）不成立");

            var window = new Window { Width = 1600, Height = 900, ShowActivated = false, Content = page };
            window.Show();
            try
            {
                await Task.Delay(1200);                                  // 首屏渲染 + Auto 列自适应
                grid.View.FocusedRowHandle = grid.GetRowHandleByListIndex(0);
                await Task.Delay(300);

                // 名称格里的 TextBlock 按「手型光标 + 文本」定位：这两点都是需求的一部分
                // （老系统那一列就是超链接样式），顺带把「这一格长得像可点的东西」钉在渲染结果上。
                var nameCell = FindCellTextBlock(grid, target.Name, handCursor: true)
                    ?? throw new InvalidOperationException($"没找到已渲染的名称格 TextBlock（{target.Name}）");

                // 反例要落在「项目编号列」上，而不是笼统的「别处」。实测渲染结构是一行 11 个
                // LightweightCellEditor（CellsControl → OrdinaryStackVisibleIndexPanel → 每列一个），
                // 这里把「格序 == 列序」当场钉住，再用列序取到项目编号列对应的那个格子。
                var columns = grid.Columns.ToList();
                var cells = RowCells(nameCell);
                var nameIndex = cells.FindIndex(c => IsAncestorOf(c, nameCell));
                var columnIndexOfName = columns.FindIndex(c => c.FieldName == "Name");
                var columnIndexOfNumber = columns.FindIndex(c => c.FieldName == "ProjectNumber");
                if (cells.Count != columns.Count || nameIndex != columnIndexOfName)
                    throw new InvalidOperationException(
                        $"格序与列序不再一致（格数={cells.Count} 列数={columns.Count}，" +
                        $"名称格位={nameIndex} 名称列位={columnIndexOfName}），反例的落点无法确定");
                if (columnIndexOfNumber != nameIndex - 1)
                    throw new InvalidOperationException(
                        $"项目编号列不在名称列左边（{columnIndexOfNumber} vs {nameIndex - 1}），反例需要改写");
                var numberCell = cells[columnIndexOfNumber];

                // 开窗缝：只记录被要求的项目，不进真模态（真窗会进模态循环，测试里退不出来）。
                using (new LauncherScope(
                    begin: (o, s) => () => { },
                    create: (o, p) => { openedProjects.Add(p?.ProjectId ?? 0); return StubWindow(); }))
                {
                    RaiseLeftClick(nameCell);
                    await Task.Delay(300);
                    var afterNameClick = openedProjects.ToList();

                    RaiseLeftClick(numberCell);
                    await Task.Delay(300);
                    var afterNumberClick = openedProjects.ToList();

                    return (targetId: target.ProjectId, targetName: target.Name,
                            cells: cells.Count, nameIndex, afterNameClick, afterNumberClick);
                }
            }
            finally { window.Close(); }
        });

        _out.WriteLine($"被点行：{observed.targetName}（id={observed.targetId}）；一格共 {observed.cells} 个单元格，" +
                       $"名称格位 {observed.nameIndex}；点名称格后开窗={string.Join(",", observed.afterNameClick)}；" +
                       $"再点编号格后开窗={string.Join(",", observed.afterNumberClick)}");

        // 点名称格 → 恰好开一次窗，且开的是被点那一行的项目。
        // 会红的情形：XAML 里漏了 MouseLeftButtonUp="ProjectName_Click"（实测：一次都不开），
        // 或 handler 改成自己从模板 DataContext 里取行（那是 DevExpress 的单元格数据对象，取不到行）。
        Assert.Equal(new[] { observed.targetId }, observed.afterNameClick);

        // 反例：点「项目编号」格不打开。这一条把「点名称格」与「点这一行任意位置」区分开——
        // 若把点击处理挂到表格整体（比如 GridControl 的 MouseLeftButtonUp 而未判列），这一条会红。
        Assert.Equal(new[] { observed.targetId }, observed.afterNumberClick);
    }

    #region 测试脚手架

    /// <summary>装上两个直测缝，Dispose 时还原（静态属性不还原会污染同集合的后续用例）。</summary>
    private sealed class LauncherScope : IDisposable
    {
        private readonly Func<Window?, string, Action> _begin;
        private readonly Func<Window?, ProjBaseInfo?, Window> _create;

        public LauncherScope(Func<Window?, string, Action> begin, Func<Window?, ProjBaseInfo?, Window> create)
        {
            _begin = ProjectWindowLauncher.BeginWaitOverlay;
            _create = ProjectWindowLauncher.CreateWindow;
            ProjectWindowLauncher.BeginWaitOverlay = begin;
            ProjectWindowLauncher.CreateWindow = create;
        }

        public void Dispose()
        {
            ProjectWindowLauncher.BeginWaitOverlay = _begin;
            ProjectWindowLauncher.CreateWindow = _create;
        }
    }

    /// <summary>桩窗口：装载后自己结束模态循环，让 Open 返回。
    /// 不用 DialogResult 关窗（这里是 Close）：本用例不关心模态结果，只关心「有没有开窗」。</summary>
    private static Window StubWindow()
    {
        var w = new Window { Width = 200, Height = 150, ShowActivated = false };
        w.Loaded += (_, _) => w.Dispatcher.BeginInvoke(new Action(() => w.Close()),
            DispatcherPriority.Background);
        return w;
    }

    /// <summary>在渲染树里按「文本 + 是否手型光标」找某个单元格里的 TextBlock。</summary>
    private static TextBlock? FindCellTextBlock(DependencyObject root, string text, bool handCursor)
    {
        foreach (var tb in Descendants(root).OfType<TextBlock>())
        {
            if (tb.Text != text) continue;
            if ((tb.Cursor == Cursors.Hand) == handCursor) return tb;
        }
        return null;
    }

    /// <summary>该行各列的格子（按列序）。实测结构：CellsControl → OrdinaryStackVisibleIndexPanel → 每列一个格子。</summary>
    private static List<DependencyObject> RowCells(DependencyObject cellContent)
    {
        var cellsControl = cellContent;
        while (cellsControl is not null && cellsControl.GetType().Name != "CellsControl")
            cellsControl = VisualTreeHelper.GetParent(cellsControl);
        if (cellsControl is null)
            throw new InvalidOperationException("没找到单元格宿主的 CellsControl，取不到该行的格子");

        var panel = VisualChildren(cellsControl).FirstOrDefault()
            ?? throw new InvalidOperationException("CellsControl 没有子元素");
        return VisualChildren(panel).ToList();
    }

    private static IEnumerable<DependencyObject> VisualChildren(DependencyObject node)
    {
        var count = VisualTreeHelper.GetChildrenCount(node);
        for (var i = 0; i < count; i++) yield return VisualTreeHelper.GetChild(node, i);
    }

    private static bool IsAncestorOf(DependencyObject ancestor, DependencyObject node)
    {
        for (var cur = node; cur is not null; cur = VisualTreeHelper.GetParent(cur))
            if (ReferenceEquals(cur, ancestor)) return true;
        return false;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in VisualChildren(root))
        {
            yield return child;
            foreach (var grand in Descendants(child)) yield return grand;
        }
    }

    /// <summary>抬高一次鼠标左键抬起事件。用 RaiseEvent 而不是合成输入：
    /// 本机（RDP 会话）没有可用的合成鼠标输入，而这条路径要钉的正是「模板上的处理函数有没有挂上」，
    /// RaiseEvent 走的仍是 WPF 的路由事件派发，落到的是同一个处理函数。</summary>
    private static void RaiseLeftClick(DependencyObject element)
    {
        if (element is not UIElement ui)
            throw new InvalidOperationException($"{element.GetType().Name} 不是 UIElement，抬不起鼠标事件");
        ui.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
        {
            RoutedEvent = UIElement.MouseLeftButtonUpEvent,
            Source = ui
        });
    }

    private T RunOnSta<T>(Func<Task<T>> action)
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
                var task = action();
                var frame = new DispatcherFrame();
                _ = task.ContinueWith(_ => frame.Continue = false, CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                if (!task.IsCompleted) Dispatcher.PushFrame(frame);
                result = task.GetAwaiter().GetResult();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(StaTimeout))
            throw new TimeoutException($"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成");
        if (error is not null) throw new InvalidOperationException("STA 动作抛出", error);
        return result;
    }

    #endregion
}
