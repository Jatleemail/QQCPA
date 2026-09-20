using QQCPA.Controls;
using QQCPA.Views.ProjectManagement;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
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

    [Fact(DisplayName = "TC-PLIST-01 页面构造（离线）不抛，且右列初始折叠、群聊模式为 EagerOnSelect")]
    public void Construct_Offline_DoesNotThrow()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(() =>
        {
            var page = new ProjectListPage();
            return (chatMode: page.RightColumnForTest.ChatLoadMode,
                    visibility: page.RightColumnForTest.Visibility,
                    current: page.RightColumnForTest.CurrentProjectId);
        });

        // 边界（如实标注）：本重载不泵消息——`Task.FromResult(action())` 恒为已完成，故从不 PushFrame，
        // 构造期启动的 LoadData 续体因此不会跑。这三项读到的是「XAML 默认 + 构造器同步部分」的状态，
        // 不是「加载落地后」的状态：加载落地后 DXGrid 会隐式聚焦首行，右列随即展开（见 TC-PLIST-02 的诊断）。
        // 要断言那个状态必须走 TC-PLIST-02 的泵版 RunOnSta。
        Assert.Equal(ChatLoadMode.EagerOnSelect, observed.chatMode);
        Assert.Equal(Visibility.Collapsed, observed.visibility);   // 此刻尚无任何行，更无选中行
        Assert.Equal(0, observed.current);
    }

    [Fact(DisplayName = "TC-PLIST-02 选中一行 → 右列指向该行的项目并展开")]
    public void FocusedRow_PointsRightColumnAtThatProject()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var page = new ProjectListPage();
            var grid = page.ProjectGridForTest;

            // 1) LoadData 是构造期启动的 async void，没有句柄可等：轮询 ItemsSource。
            //    本重载在 PushFrame 里泵消息，故 DB 查询的续体有机会跑（同步版 RunOnSta 里它永不跑）。
            for (var i = 0; i < 300 && grid.ItemsSource is null; i++)
                await Task.Delay(50);
            if (grid.ItemsSource is not IEnumerable<ProjectListRow> source)
                throw new InvalidOperationException("LoadData 未在 15 秒内落地，无法驱动选中");
            var rows = source.ToList();

            // 2) 先等加载期那一次切换跑完。实测：ItemsSource 赋值会让 DXGrid 隐式聚焦首行，
            //    焦点事件随即推过一次 SelectAsync；不等它落地，下一步的轮询会被这个**飞行中**的
            //    激活满足，断言就成了假通过（本用例初版正是如此）。
            var loadedRow = grid.GetFocusedRow() as ProjectListRow;
            for (var i = 0; i < 300 && loadedRow is not null
                    && page.RightColumnForTest.CurrentProjectId != loadedRow.ProjectId; i++)
                await Task.Delay(50);
            var afterLoad = (projectId: page.RightColumnForTest.CurrentProjectId,
                             visibility: page.RightColumnForTest.Visibility,
                             rowId: loadedRow?.ProjectId ?? 0);

            // 3) 清空焦点行 → handler 的「焦点行不是 ProjectListRow」支路：右列必须收起，
            //    并把切换器带回「无项目」。这一步同时让第 4 步的断言有牙：切换前 current 必为 0。
            //    （边界：spec §6.4 第 3 条「行已消失 → CloseAsync」的代码在 RestoreRightColumnAfterReload
            //     的 else 支路，**没有**用例覆盖——本步走的是 handler 的支路，不是那一段。见报告。）
            grid.View.FocusedRowHandle = -1;
            for (var i = 0; i < 300
                    && (page.RightColumnForTest.Visibility != Visibility.Collapsed
                        || page.RightColumnForTest.CurrentProjectId != 0); i++)
                await Task.Delay(50);
            var afterClear = (visibility: page.RightColumnForTest.Visibility,
                              current: page.RightColumnForTest.CurrentProjectId);

            // 4) 选中一行——真实路径：设焦点行 → DevExpress 触发 FocusedRowChanged → 页面 handler。
            //    用列表索引→行句柄转换（与 ProjectListPage.RestoreRightColumnAfterReload 同一 API，
            //    不假设「句柄 == 索引」）。优先挑一个**既不是**加载期隐式聚焦的那一行、
            //    **也不是**右列当前项目的行：断言因此钉住「换行会换项目」，而不只是「从 0 变为某个项目」。
            var targetIndex = rows.FindIndex(r => r.ProjectId != afterClear.current
                                                  && r.ProjectId != afterLoad.rowId);
            if (targetIndex < 0) targetIndex = rows.FindIndex(r => r.ProjectId != afterClear.current);
            if (targetIndex < 0) throw new InvalidOperationException("没有可切换的行");
            var targetHandle = grid.GetRowHandleByListIndex(targetIndex);
            grid.View.FocusedRowHandle = targetHandle;
            var focused = grid.GetFocusedRow() as ProjectListRow;
            if (focused is null || focused.ProjectId != rows[targetIndex].ProjectId)
                throw new InvalidOperationException(
                    $"设焦点行未生效：handle={targetHandle}，GetFocusedRow={focused?.ProjectId.ToString() ?? "null"}");

            // 切换器是「让出一拍的接力」（spec §4.5）：焦点事件返回时激活还在飞行中，故轮询等它落地
            for (var i = 0; i < 300 && page.RightColumnForTest.CurrentProjectId != focused.ProjectId; i++)
                await Task.Delay(50);

            return (afterLoad, afterClear,
                    focusedId: focused.ProjectId,
                    current: page.RightColumnForTest.CurrentProjectId,
                    visibility: page.RightColumnForTest.Visibility);
        });

        _out.WriteLine($"加载落地后：current={observed.afterLoad.projectId} visibility={observed.afterLoad.visibility} " +
                       $"焦点行={observed.afterLoad.rowId}；清空焦点行后：visibility={observed.afterClear.visibility} " +
                       $"current={observed.afterClear.current}；选中 {observed.focusedId} 后：current={observed.current} " +
                       $"visibility={observed.visibility}");

        // 清空焦点行 → 右列收起。会红的情形：handler 的「不是 ProjectListRow」支路没写可见性，
        // 或漏了 CloseAsync（后者由下一项 current==0 钉住）。
        Assert.Equal(Visibility.Collapsed, observed.afterClear.visibility);
        Assert.Equal(0, observed.afterClear.current);
        // 右列**实际**切到了焦点行的项目。会红的情形：handler 没挂上（XAML 少 FocusedRowChanged）、
        // handler 只写可见性不写切换器、切换器没被推——三者都让 current 停在清空后的 0。
        Assert.Equal(observed.focusedId, observed.current);
        // 整列真的展开。会红的情形：handler 漏写可见性，或可见性写成 Collapsed/隐藏。
        Assert.Equal(Visibility.Visible, observed.visibility);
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
