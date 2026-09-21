using QQCPA.Controls;
using QQCPA.Views.ProjectManagement;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19B §6 / TC-PLIST-*：列表页右列的接线。
/// 列表页构造期就会 LoadData（真库查询），故沿用后端集合串行跑。</summary>
[Collection("QQCPA Backend")]
public class ProjectListPageRightColumnTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(90);
    private readonly ITestOutputHelper _out;

    public ProjectListPageRightColumnTests(ITestOutputHelper output)
    {
        _out = output;
        TestConfigBootstrap.Ensure();
    }

    [Fact(DisplayName = "TC-PLIST-01 页面构造（离线）不抛；加载落地后右列仍折叠、未准备群聊，群聊模式为 EagerOnSelect")]
    public void Construct_Offline_SteadyStateStaysCollapsed()
    {
        BackendSession.LoginAsTestUser();
        // 必须用泵版 RunOnSta：同步版会在构造器返回时立刻返回，读到的只是**加载前**的瞬时状态
        // ——那样的断言对本用例要钉的东西（加载后右列不得自动打开）结构性失明，改前改后都绿。
        var observed = RunOnSta(async () =>
        {
            var page = new ProjectListPage();
            var grid = page.ProjectGridForTest;

            // 等 LoadData 落地。这一条门就够：赋值 ItemsSource 之后该续体**不再有 await**，
            // 会一口气跑到 finally 结束（dispatcher 回调之间不互相抢占），故我们**看见** ItemsSource
            // 非空时，finally 里的恢复已经跑完 —— 读到的就是稳态，不是瞬时态。
            for (var i = 0; i < 300 && grid.ItemsSource is null; i++)
                await Task.Delay(50);
            if (grid.ItemsSource is null)
                throw new InvalidOperationException("LoadData 未在 15 秒内落地，读不到稳态");

            // 再让出一拍（**不是**「等 bug 出现」，是一次有序性保证）：切换器的接力在 `Task.Yield()`
            // 之后才跑，而那一刻它的续体已经排在 dispatcher 队列里，故这一个 delay 的续体（50ms 后才入队）
            // 必然排在它后面 → activate 一定已跑过。没有这一拍，下面「群聊已准备」只能区分「还没轮到」，
            // 分不出「没有发生」——而本用例要断言的恰恰是后者。
            await Task.Delay(50);

            return (chatMode: page.RightColumnForTest.ChatLoadMode,
                    visibility: page.RightColumnForTest.Visibility,
                    current: page.RightColumnForTest.CurrentProjectId,
                    // 自动展开的真正伤害是 EagerOnSelect 下替首行项目 prepare/入群：
                    // 这一项只有「什么都没准备」才为 0。
                    chatPrepared: page.RightColumnForTest.ChatPanel.CurrentProjectIdForTest,
                    focusedHandle: grid.View.FocusedRowHandle,
                    hasRows: (grid.ItemsSource as IEnumerable<ProjectListRow>)?.Any() == true);
        });

        _out.WriteLine($"加载落地后的稳态：visibility={observed.visibility} current={observed.current} " +
                       $"群聊已准备={observed.chatPrepared} FocusedRowHandle={observed.focusedHandle} " +
                       $"有行={observed.hasRows}");

        Assert.Equal(ChatLoadMode.EagerOnSelect, observed.chatMode);
        // 加载落地后仍折叠：DXGrid 隐式聚焦首行不得驱动右列（spec §6.1）。
        // 会红的情形：去掉 LoadData 里的 `_suppressFocusEvents++`（实测：稳态变 Visible）。
        Assert.Equal(Visibility.Collapsed, observed.visibility);
        Assert.Equal(0, observed.current);
        // 会红的情形：同上（实测：稳态下群聊已准备 = 首行项目的 ProjectId）。
        Assert.Equal(0, observed.chatPrepared);
        // 复位被真的执行了：`RestoreRightColumnAfterReload` 的 else 支路把焦点行设成 -1，
        // 而不是留在 DXGrid 隐式聚焦的第 0 行（spec §6.1 的原意：把「谁都没选」变成确定状态）。
        // 用 `!= 0` 而**不是** `== -1`：-1 是 DevExpress 的内部哨兵取值，本仓没有别处依赖它，
        // 钉住「不是首行」这个语义即可。会红的情形：删掉 `ProjectGridView.FocusedRowHandle = -1;`
        //（实测：句柄变成 0，即行看着被选中而右列是折叠的）。
        Assert.NotEqual(0, observed.focusedHandle);
        // 前置（非本用例的主张）：库里确有行，否则上面三项是「没东西可选」换来的，说明不了问题。
        Assert.True(observed.hasRows, "库里没有项目行，本用例的折叠断言失去意义");
    }

    [Fact(DisplayName = "TC-PLIST-02 选中一行 → 右列指向该行的项目并展开")]
    public void FocusedRow_PointsRightColumnAtThatProject()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var page = new ProjectListPage();
            var grid = page.ProjectGridForTest;

            // 1) 等 LoadData 落地（门同 TC-PLIST-01：赋值 ItemsSource 后续体一口气跑到 finally 结束）。
            //    本重载在 PushFrame 里泵消息，故 DB 查询的续体有机会跑（同步版 RunOnSta 里它永不跑）。
            for (var i = 0; i < 300 && grid.ItemsSource is null; i++)
                await Task.Delay(50);
            if (grid.ItemsSource is not IEnumerable<ProjectListRow> source)
                throw new InvalidOperationException("LoadData 未在 15 秒内落地，无法驱动选中");
            var rows = source.ToList();

            // 2) 记录**起点**：句柄与项目都要与下面选中的目标不同，否则设焦点行不触发事件、
            //    断言会假通过（本用例初版正因起点与目标同为隐式聚焦的首行而假通过过一次）。
            var beforeHandle = grid.View.FocusedRowHandle;
            var before = page.RightColumnForTest.CurrentProjectId;
            var beforeVisibility = page.RightColumnForTest.Visibility;

            // 3) 选中一行——真实路径：设焦点行 → DevExpress 触发 FocusedRowChanged → 页面 handler。
            //    用列表索引→行句柄转换（与 RestoreRightColumnAfterReload 同一 API，不假设「句柄 == 索引」）。
            //    目标行必须「句柄与起点不同」（保证事件真的触发）且「项目与起点不同」（保证断言不是本来就对）。
            var targetIndex = -1;
            for (var i = 0; i < rows.Count; i++)
            {
                if (grid.GetRowHandleByListIndex(i) == beforeHandle) continue;
                if (rows[i].ProjectId == before) continue;
                targetIndex = i; break;
            }
            if (targetIndex < 0)
                throw new InvalidOperationException("找不到「句柄与当前不同、项目也不同的行」，无法驱动选中");
            var targetHandle = grid.GetRowHandleByListIndex(targetIndex);
            grid.View.FocusedRowHandle = targetHandle;
            var focused = grid.GetFocusedRow() as ProjectListRow;
            if (focused is null || focused.ProjectId != rows[targetIndex].ProjectId)
                throw new InvalidOperationException(
                    $"设焦点行未生效：handle={targetHandle}，GetFocusedRow={focused?.ProjectId.ToString() ?? "null"}");

            // 切换器是「让出一拍的接力」（spec §4.5）：焦点事件返回时激活还在飞行中，故轮询等它落地
            for (var i = 0; i < 300 && page.RightColumnForTest.CurrentProjectId != focused.ProjectId; i++)
                await Task.Delay(50);
            var afterSelect = (focusedId: focused.ProjectId,
                               current: page.RightColumnForTest.CurrentProjectId,
                               visibility: page.RightColumnForTest.Visibility);

            // 4) 清空焦点行 → handler 的「焦点行不是 ProjectListRow」支路：右列必须收起、切换器归零。
            //    起点句柄此刻是有效句柄，故这次一定触发事件（不是空操作）。
            //    （边界：spec §6.4 第 3 条「行已消失 → CloseAsync」的代码在 RestoreRightColumnAfterReload
            //     的 else 支路，**没有**用例覆盖——本步走的是 handler 的支路，不是那一段。见报告。）
            grid.View.FocusedRowHandle = -1;
            for (var i = 0; i < 300
                    && (page.RightColumnForTest.Visibility != Visibility.Collapsed
                        || page.RightColumnForTest.CurrentProjectId != 0); i++)
                await Task.Delay(50);
            var afterClear = (visibility: page.RightColumnForTest.Visibility,
                              current: page.RightColumnForTest.CurrentProjectId);

            return (before, beforeHandle, beforeVisibility, afterSelect, afterClear);
        });

        _out.WriteLine($"选中前：current={observed.before} handle={observed.beforeHandle} " +
                       $"visibility={observed.beforeVisibility}；" +
                       $"选中 {observed.afterSelect.focusedId} 后：current={observed.afterSelect.current} " +
                       $"visibility={observed.afterSelect.visibility}；" +
                       $"清空焦点行后：visibility={observed.afterClear.visibility} current={observed.afterClear.current}");

        // 右列**实际**切到了焦点行的项目。会红的情形：handler 没挂上（XAML 少 FocusedRowChanged，变异 B 实测红）、
        // handler 只写可见性不写切换器、切换器没被推——三者都让 current 停在选中的起点值。
        Assert.Equal(observed.afterSelect.focusedId, observed.afterSelect.current);
        // 整列真的展开。会红的情形：handler 漏写可见性，或可见性写成 Collapsed/隐藏。
        Assert.Equal(Visibility.Visible, observed.afterSelect.visibility);
        // 清空焦点行 → 右列收起。会红的情形：handler 的「不是 ProjectListRow」支路没写可见性，
        // 或漏了 CloseAsync（后者由下一项 current==0 钉住）。
        Assert.Equal(Visibility.Collapsed, observed.afterClear.visibility);
        Assert.Equal(0, observed.afterClear.current);
    }

    [Fact(DisplayName = "TC-PLIST-03 右列列宽归宿主：折叠时列宽 0（表格拿满），选中后 300")]
    public void RightColumn_ColumnWidth_FollowsVisibility()
    {
        BackendSession.LoginAsTestUser();
        // 本用例测的是**布局**（列宽），不是渲染：本机 RDP 不渲染，但 WPF 的
        // Measure/Arrange 在未 Show 的树上照常跑（实测可行），故列宽可判。
        // 仍**不可**验证的部分：分隔条的拖拽本身（需合成鼠标输入）—— 留给人工验收。
        var observed = RunOnSta(async () =>
        {
            // (1) 折叠态 = XAML 初值。列宽必须是 0：固定列不会因子元素 Collapsed 而消失，
            //     若把 300 写在列上而不随可见性归零，未选中行时表格也会被挖走 300px（实测 1300）。
            var collapsedPage = new ProjectListPage();
            var collapsedGrid = (Grid)collapsedPage.FindName("RootGrid")!;
            collapsedPage.Measure(new Size(1600, 900));
            collapsedPage.Arrange(new Rect(0, 0, 1600, 900));

            // (2) 展开态：走**真实路径**（等 LoadData 落地 → 设焦点行 → 等切换器落地），
            //     不是直接把 Visibility 设成 Visible —— 后者绕开 SetRightColumnVisible，
            //     列宽仍会是 0，测不到「列宽与可见性一起切」这条产品行为。
            var page = new ProjectListPage();
            var grid = page.ProjectGridForTest;
            for (var i = 0; i < 300 && grid.ItemsSource is null; i++)
                await Task.Delay(50);
            if (grid.ItemsSource is not IEnumerable<ProjectListRow> source)
                throw new InvalidOperationException("LoadData 未在 15 秒内落地，无法驱动选中");

            var rows = source.ToList();
            var beforeHandle = grid.View.FocusedRowHandle;
            var before = page.RightColumnForTest.CurrentProjectId;
            var targetIndex = -1;
            for (var i = 0; i < rows.Count; i++)
            {
                if (grid.GetRowHandleByListIndex(i) == beforeHandle) continue;
                if (rows[i].ProjectId == before) continue;
                targetIndex = i; break;
            }
            if (targetIndex < 0)
                throw new InvalidOperationException("找不到「句柄与当前不同、项目也不同的行」，无法驱动选中");

            grid.View.FocusedRowHandle = grid.GetRowHandleByListIndex(targetIndex);
            var focused = grid.GetFocusedRow() as ProjectListRow;
            for (var i = 0; i < 300
                    && page.RightColumnForTest.CurrentProjectId != focused!.ProjectId; i++)
                await Task.Delay(50);

            page.Measure(new Size(1600, 900));
            page.Arrange(new Rect(0, 0, 1600, 900));
            var shownGrid = (Grid)page.FindName("RootGrid")!;

            return (collapsedRight: collapsedGrid.ColumnDefinitions[4].ActualWidth,
                    collapsedTable: collapsedGrid.ColumnDefinitions[2].ActualWidth,
                    shownRight: shownGrid.ColumnDefinitions[4].ActualWidth,
                    shownTable: shownGrid.ColumnDefinitions[2].ActualWidth,
                    current: page.RightColumnForTest.CurrentProjectId,
                    visibility: page.RightColumnForTest.Visibility);
        });

        _out.WriteLine($"折叠：右列={observed.collapsedRight} 表格={observed.collapsedTable}；" +
                       $"展开：右列={observed.shownRight} 表格={observed.shownTable} " +
                       $"current={observed.current} vis={observed.visibility}");

        // 折叠：列宽 0，表格拿满（1600 = 我传入的测量宽度）。
        // 会红的情形：把 XAML 的列宽写成 300（实测：折叠时表格变 1300）。
        Assert.Equal(0, observed.collapsedRight);
        Assert.Equal(1600, observed.collapsedTable);
        // 展开：列宽 300（spec §4.1 的取值），表格让出 300 + 3px 分隔条。
        // 会红的情形：删掉 SetRightColumnVisible 里的列宽赋值（实测：列宽仍是 0、表格仍是 1600），
        // 或把宽度写回控件自己的 Width（无 Width 时 Auto 列取内容宽度 = 407，实测）。
        Assert.Equal(Visibility.Visible, observed.visibility);
        Assert.Equal(300, observed.shownRight);
        Assert.Equal(1297, observed.shownTable);
    }

    private T RunOnSta<T>(Func<T> action)
    {
        Exception? error = null;
        T result = default!;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
                var task = Task.FromResult(action());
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

    /// <summary>与上面同构，只是动作本身是异步的：任务未完成时 PushFrame 泵消息，
    /// 使 DispatcherSynchronizationContext 上的续体（DB 查询回填、切换器的接力）得以推进。
    /// 选中行为必须走这一版——同步版里 LoadData 的续体与切换器都永远不会跑。</summary>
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
}
