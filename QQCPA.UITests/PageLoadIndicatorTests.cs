using QQCPA.Controls;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>需求：从左侧菜单切换到某个页面时，界面会短暂停顿（各页构造器/Loaded 里的同步查库），
/// 这段时间要有等待界面；「以此类推，其他页面」由宿主一处收口，故本类只测那个机制本身，
/// 不依赖 MainWindow（接线由「真应用启动 + 菜单导航」用例与人工验收覆盖）。
///
/// 时序断言都靠 Dispatcher 的优先级差，不靠 sleep 时长：渲染(7) &gt; Loaded(6) &gt; Background(4)，
/// 收尾排在 Background，于是它必然晚于「内容区画过一帧、页面 Loaded 处理器跑完」。</summary>
[Collection("QQCPA Backend")]
public class PageLoadIndicatorTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(90);
    private readonly ITestOutputHelper _out;

    public PageLoadIndicatorTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-PLOAD-01 基本配对：Begin 后可见，收尾排到 Background，泵一拍后才隐藏")]
    public void Begin_Shows_EndHides()
    {
        var observed = RunOnSta(async () =>
        {
            var (window, overlay, host) = NewHost();
            try
            {
                var indicator = new PageLoadIndicator(overlay);

                var stamp = indicator.Begin();
                var visibleAfterBegin = indicator.IsVisible;

                indicator.EndWhenRendered(stamp);
                var visibleBeforePump = indicator.IsVisible;   // 收尾排在 Background：此刻还没轮到
                for (var i = 0; i < 50 && indicator.IsVisible; i++) await Task.Delay(10);

                return (visibleAfterBegin, visibleBeforePump, visibleAtEnd: indicator.IsVisible);
            }
            finally { window.Close(); }
        });

        _out.WriteLine($"Begin 后={observed.visibleAfterBegin}；收尾排队后（未泵）={observed.visibleBeforePump}；" +
                       $"泵完={observed.visibleAtEnd}");

        Assert.True(observed.visibleAfterBegin);
        Assert.True(observed.visibleBeforePump);
        Assert.False(observed.visibleAtEnd);
    }

    [Fact(DisplayName = "TC-PLOAD-02 收尾晚于页面装载：页面 Loaded 那一刻遮罩必须还亮着")]
    public void End_HappensAfterPageLoad()
    {
        var observed = RunOnSta(async () =>
        {
            var (window, overlay, host) = NewHost();
            try
            {
                var indicator = new PageLoadIndicator(overlay);
                var stamp = indicator.Begin();

                // 模拟导航：把页面挂进内容区。页面的 Loaded 处理器就是「构造器 + Loaded 那段同步查库」
                // 的末尾 —— 用户抱怨的停顿正落在这里。
                var visibleAtLoaded = new List<bool>();
                var page = new UserControl();
                page.Loaded += (_, _) => visibleAtLoaded.Add(indicator.IsVisible);
                host.Content = page;
                indicator.EndWhenRendered(stamp);

                for (var i = 0; i < 100 && visibleAtLoaded.Count == 0; i++) await Task.Delay(10);
                if (visibleAtLoaded.Count == 0)
                    throw new InvalidOperationException("页面 Loaded 没触发，测不到时序（宿主窗口没显示？）");

                for (var i = 0; i < 50 && indicator.IsVisible; i++) await Task.Delay(10);
                return (atLoaded: visibleAtLoaded[0], atEnd: indicator.IsVisible);
            }
            finally { window.Close(); }
        });

        _out.WriteLine($"页面 Loaded 那一刻={observed.atLoaded}；收尾后={observed.atEnd}");

        // 会红的情形：把收尾排到 Render/Loaded 之上（例如直接用 DispatcherPriority.Send 或同步收），
        // 那样遮罩会在页面还没画出来之前就消失 —— 停顿那一段又变成「什么都不显示」。
        Assert.True(observed.atLoaded);
        Assert.False(observed.atEnd);
    }

    [Fact(DisplayName = "TC-PLOAD-03 世代守卫：连点两页时，前一次的收尾不得收起后一次的等待界面")]
    public void End_FromStaleNavigation_DoesNotHide()
    {
        var observed = RunOnSta(async () =>
        {
            var (window, overlay, host) = NewHost();
            try
            {
                var indicator = new PageLoadIndicator(overlay);

                var first = indicator.Begin();
                var second = indicator.Begin();          // 用户又点了一次菜单
                indicator.EndWhenRendered(first);        // 前一次的收尾这时才排到
                for (var i = 0; i < 20; i++) await Task.Delay(10);
                var afterStaleEnd = indicator.IsVisible;

                indicator.EndWhenRendered(second);
                for (var i = 0; i < 50 && indicator.IsVisible; i++) await Task.Delay(10);
                return (afterStaleEnd, afterLatestEnd: indicator.IsVisible);
            }
            finally { window.Close(); }
        });

        _out.WriteLine($"前一次的收尾之后={observed.afterStaleEnd}；最后一次的收尾之后={observed.afterLatestEnd}");

        // 会红的情形：去掉世代守卫 —— 前一次导航的收尾会把后一次的遮罩提前收掉，
        // 用户连点菜单时第二个页面在「没有等待界面」的状态下停顿。
        Assert.True(observed.afterStaleEnd);
        Assert.False(observed.afterLatestEnd);
    }

    [Fact(DisplayName = "TC-PLOAD-04 Begin 会先把渲染队列刷一遍（否则首帧来不及画出来）")]
    public void Begin_FlushesRenderQueue()
    {
        var observed = RunOnSta(async () =>
        {
            var (window, overlay, host) = NewHost();
            try
            {
                var indicator = new PageLoadIndicator(overlay);
                var renderQueueDrained = false;
                // 排一个 Render 优先级的标记：Begin 内部的「强刷一帧」若真的做了，
                // 它在 Begin 返回前就该跑过（同优先级 FIFO）。
                overlay.Dispatcher.BeginInvoke(new Action(() => renderQueueDrained = true),
                    DispatcherPriority.Render);

                indicator.Begin();
                var drainedAtBeginReturn = renderQueueDrained;
                await Task.Delay(50);
                return (drainedAtBeginReturn, drainedEventually: renderQueueDrained);
            }
            finally { window.Close(); }
        });

        _out.WriteLine($"Begin 返回时渲染队列已刷={observed.drainedAtBeginReturn}（最终={observed.drainedEventually}）");

        // 会红的情形：去掉 Begin 里的 Dispatcher.Invoke(..., Render) —— 紧接其后的同步查库会占住
        // UI 线程，遮罩这一帧根本来不及送进合成器，用户看到的仍是旧页面。
        Assert.True(observed.drainedAtBeginReturn);
    }

    [Fact(DisplayName = "TC-PLOAD-05 反例：没 Begin 过就收尾——不抛、也不去动遮罩")]
    public void End_WithoutBegin_IsNoOp()
    {
        var observed = RunOnSta(async () =>
        {
            var (window, overlay, host) = NewHost();
            try
            {
                var indicator = new PageLoadIndicator(overlay);
                overlay.Visibility = Visibility.Visible;   // 假设这层被别处显示着
                Exception? thrown = null;
                try { indicator.EndWhenRendered(0); }      // 从未 Begin 过的收尾
                catch (Exception ex) { thrown = ex; }
                for (var i = 0; i < 20; i++) await Task.Delay(10);
                return (thrown, stillVisible: indicator.IsVisible);
            }
            finally { window.Close(); }
        });

        _out.WriteLine($"抛异常={observed.thrown?.GetType().Name ?? "无"}；遮罩仍可见={observed.stillVisible}");

        Assert.Null(observed.thrown);
        Assert.True(observed.stillVisible);
    }

    #region 测试脚手架

    /// <summary>内容区宿主：一个真窗口 + 内容控件 + 遮罩（页面的 Loaded 要真窗口才会触发）。</summary>
    private static (Window window, Border overlay, ContentControl host) NewHost()
    {
        var host = new ContentControl();
        var overlay = new Border { Visibility = Visibility.Collapsed };
        var root = new Grid();
        root.Children.Add(host);
        root.Children.Add(overlay);
        var window = new Window
        {
            Width = 600, Height = 400, ShowActivated = false, Content = root
        };
        window.Show();
        return (window, overlay, host);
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
