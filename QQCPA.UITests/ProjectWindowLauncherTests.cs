using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>开窗前的等待界面与开窗的配对关系（需求：打开 ProjectWindow 前要有等待界面）。
///
/// 本类不碰数据库，但会改 <see cref="ProjectWindowLauncher"/> 的直测缝——那是**静态**属性，
/// 故与列表页用例同属后端集合串行（DisableParallelization），避免并行用例读到彼此的桩。
///
/// 覆盖不到的部分（留给人工验收）：真正的 DXSplashScreen 等待指示器长什么样，以及
/// 「UI 线程被 Window_Loaded 的同步查库占住」期间它停在首帧。缝以外的那条真实实现
/// （等待界面默认实现）在本机测试进程里起不来（没有 Application），故不在此钉。</summary>
[Collection("QQCPA Backend")]
public class ProjectWindowLauncherTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(90);
    private readonly ITestOutputHelper _out;

    public ProjectWindowLauncherTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-PWIN-01 开窗被等待界面包住：界面先开 → 建窗 → 窗口装载完成 → 界面关，且只关一次")]
    public void Open_BracketsWindowLoad()
    {
        var log = new List<string>();
        var overlayCloses = 0;
        bool? result = null;
        // 归属关系在**关上宿主之前**读出来：owner 关闭后 WPF 会连带关掉它拥有的窗口，
        // 那时再读 Owner 已经不能代表开窗当时的样子了。
        var openedOwner = default(Window);
        var owner0 = default(Window);

        RunOnSta(() =>
        {
            var owner = NewShownWindow();
            owner0 = owner;
            try
            {
                var stub = NewStubWindow(log, "窗口装载", dialogResult: true);
                using (StubLauncher(
                    begin: (o, status) =>
                    {
                        log.Add($"等待界面开({status})");
                        return () => { overlayCloses++; log.Add("等待界面关"); };
                    },
                    create: (o, p) => { log.Add("建窗"); return stub; }))
                {
                    result = ProjectWindowLauncher.Open(owner, project: null);
                    openedOwner = stub.Owner;
                }
            }
            finally { owner.Close(); }
        });

        _out.WriteLine($"日志：{string.Join(" → ", log)}；等待界面被关 {overlayCloses} 次");

        // 等待界面必须跨过整段装载：关的时刻在「窗口装载」之后。
        // 会红的情形：把关闭写在 ShowDialog 之前或紧随其后（不改装载），也就是只在
        // new ProjectWindow() 外面包一层的那类写法——日志里「等待界面关」会跑到「窗口装载」前面。
        Assert.Equal(new[] { "等待界面开(正在打开项目窗口…)", "建窗", "窗口装载", "等待界面关" }, log);

        // 只关一次：装载完成那条路关过之后，Open 的 finally 兜底不得再关第二次。
        // 会红的情形：去掉 launcher 里那个「最多调用一次」的包装。
        Assert.Equal(1, overlayCloses);

        // 模态结果要透出去：列表页靠 `== true` 决定要不要重新加载列表。
        Assert.True(result);

        // 归属关系：模态窗必须有宿主，否则它不随主窗居中/置顶（窗口 XAML 是 CenterScreen）。
        Assert.Same(owner0, openedOwner);
    }

    [Fact(DisplayName = "TC-PWIN-02 等待界面起不来时不得拦路：照样开窗，只是没有等待界面")]
    public void Open_WhenOverlayFails_StillOpensWindow()
    {
        var log = new List<string>();
        bool? result = null;

        RunOnSta(() =>
        {
            var owner = NewShownWindow();
            try
            {
                var stub = NewStubWindow(log, "窗口装载", dialogResult: true);
                using (StubLauncher(
                    begin: (o, status) => throw new InvalidOperationException(
                        "等待界面起不来（模拟：无 Application / 主题未注册）"),
                    create: (o, p) => { log.Add("建窗"); return stub; }))
                {
                    result = ProjectWindowLauncher.Open(owner, project: null);
                }
            }
            finally { owner.Close(); }
        });

        _out.WriteLine($"日志：{string.Join(" → ", log)}");

        // 等待界面是装饰：它失败只是退化成「没有等待界面」，不能让用户根本打不开项目窗。
        Assert.Equal(new[] { "建窗", "窗口装载" }, log);
        Assert.True(result);
    }

    [Fact(DisplayName = "TC-PWIN-03 建窗抛异常时等待界面仍被关闭（不留一个关不掉的等待窗口）")]
    public void Open_WhenCreateThrows_ClosesOverlay()
    {
        var overlayCloses = 0;
        Exception? thrown = null;

        RunOnSta(() =>
        {
            var owner = NewShownWindow();
            try
            {
                using (StubLauncher(
                    begin: (o, status) => () => overlayCloses++,
                    create: (o, p) => throw new InvalidOperationException("建窗失败（模拟：数据库连不上）")))
                {
                    try { ProjectWindowLauncher.Open(owner, project: null); }
                    catch (Exception ex) { thrown = ex; }
                }
            }
            finally { owner.Close(); }
        });

        // 异常照常抛出（不吞）：开窗失败要让上层看到，而不是安静地什么都不发生。
        Assert.IsType<InvalidOperationException>(thrown);
        // 但等待界面必须关掉——否则屏幕上留一个盖着主窗的等待框，用户既点不动也退不出。
        // 会红的情形：去掉 Open 的 try/finally（实测：等待界面一直挂着）。
        Assert.Equal(1, overlayCloses);
    }

    #region 测试脚手架

    /// <summary>装上两个直测缝，Dispose 时还原（静态属性不还原会污染同集合的后续用例）。</summary>
    private static IDisposable StubLauncher(
        Func<Window?, string, Action> begin,
        Func<Window?, ProjBaseInfo?, Window> create) => new SeamScope(begin, create);

    private sealed class SeamScope : IDisposable
    {
        private readonly Func<Window?, string, Action> _begin;
        private readonly Func<Window?, ProjBaseInfo?, Window> _create;

        public SeamScope(Func<Window?, string, Action> begin, Func<Window?, ProjBaseInfo?, Window> create)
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

    /// <summary>宿主窗口：ShowDialog 要求 owner 已显示，故先 Show 再交出去。</summary>
    private static Window NewShownWindow()
    {
        var w = new Window { Width = 400, Height = 300, ShowActivated = false };
        w.Show();
        return w;
    }

    /// <summary>桩窗口：装载完成时记一笔，随后（延后一拍）结束模态循环。
    /// 延后一拍是必要的：在 Loaded 处理函数里直接设 DialogResult 会在**同一次事件派发中途**关窗，
    /// 那样 launcher 挂在后面的「关等待界面」处理函数就跑不到了，日志顺序会失真。</summary>
    private static Window NewStubWindow(List<string> log, string loadEntry, bool dialogResult)
    {
        var w = new Window { Width = 200, Height = 150, ShowActivated = false };
        w.Loaded += (_, _) =>
        {
            log.Add(loadEntry);
            w.Dispatcher.BeginInvoke(new Action(() => w.DialogResult = dialogResult),
                DispatcherPriority.Background);
        };
        return w;
    }

    private void RunOnSta(Action action)
    {
        Exception? error = null;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(StaTimeout))
            throw new TimeoutException($"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成");
        if (error is not null) throw new InvalidOperationException("STA 动作抛出", error);
    }

    #endregion
}
