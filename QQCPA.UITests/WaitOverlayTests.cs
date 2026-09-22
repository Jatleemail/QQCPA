using QQCPA.Controls;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>「包住任意同步耗时操作」的等待界面(<see cref="WaitOverlay.Run"/>)的配对关系。
/// 需求:合同财务总表点「修改」后,保存 + 整页重载那一段要有等待画面。
///
/// 本类不碰数据库,但会改 <see cref="WaitOverlay"/> 的直测缝——那是**静态**属性,
/// 故与开窗用例同属后端集合串行(DisableParallelization),避免并行用例读到彼此的桩。
///
/// 覆盖不到的部分(留给人工验收):真正的 DXSplashScreen 等待指示器长什么样,以及
/// 「UI 线程被同步查库占住」期间它停在首帧。缝以外的那条真实实现在本机测试进程里
/// 起不来(没有 Application),故不在此钉。</summary>
[Collection("QQCPA Backend")]
public class WaitOverlayTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(90);
    private readonly ITestOutputHelper _out;

    public WaitOverlayTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-WAIT-01 操作被等待界面包住：界面开(带提示语) → 操作 → 界面关，且只关一次")]
    public void Run_BracketsAction()
    {
        var log = new List<string>();
        var overlayCloses = 0;
        var statusSeen = string.Empty;

        RunOnSta(() =>
        {
            var owner = NewShownWindow();
            try
            {
                using (StubOverlay((o, status) =>
                {
                    statusSeen = status;
                    log.Add($"等待界面开({status})");
                    return () => { overlayCloses++; log.Add("等待界面关"); };
                }))
                {
                    WaitOverlay.Run(owner, "正在更新结算状态…", () => log.Add("操作"));
                }
            }
            finally { owner.Close(); }
        });

        _out.WriteLine($"日志：{string.Join(" → ", log)}；等待界面被关 {overlayCloses} 次");

        // 会红的情形：关闭没写在操作之后(Run 只是在 action 前后各调一次)之外的任何顺序错乱。
        Assert.Equal(new[] { "等待界面开(正在更新结算状态…)", "操作", "等待界面关" }, log);
        Assert.Equal("正在更新结算状态…", statusSeen);

        // 只关一次：正常路径关过之后,Run 的 finally 兜底不得再关第二次。
        // 会红的情形：去掉 Run 里那个「最多调用一次」的包装。
        Assert.Equal(1, overlayCloses);
    }

    [Fact(DisplayName = "TC-WAIT-02 等待界面起不来时不得拦路：操作照跑，只是没有等待界面")]
    public void Run_WhenOverlayFails_StillRunsAction()
    {
        var log = new List<string>();

        RunOnSta(() =>
        {
            var owner = NewShownWindow();
            try
            {
                using (StubOverlay((o, status) => throw new InvalidOperationException(
                    "等待界面起不来（模拟：无 Application / 主题未注册）")))
                {
                    WaitOverlay.Run(owner, "正在更新结算状态…", () => log.Add("操作"));
                }
            }
            finally { owner.Close(); }
        });

        // 等待界面是装饰：它失败只是退化成「没有等待界面」，不能把正事拦下。
        _out.WriteLine($"日志：{string.Join(" → ", log)}");
        Assert.Equal(new[] { "操作" }, log);
    }

    [Fact(DisplayName = "TC-WAIT-03 操作抛异常时等待界面仍被关闭（不留一个关不掉的等待框），异常照常透出")]
    public void Run_WhenActionThrows_ClosesOverlay()
    {
        var overlayCloses = 0;
        Exception? thrown = null;

        RunOnSta(() =>
        {
            var owner = NewShownWindow();
            try
            {
                using (StubOverlay((o, status) => () => overlayCloses++))
                {
                    try
                    {
                        WaitOverlay.Run(owner, "正在更新结算状态…",
                            () => throw new InvalidOperationException("操作失败（模拟：数据库连不上）"));
                    }
                    catch (Exception ex) { thrown = ex; }
                }
            }
            finally { owner.Close(); }
        });

        // 异常照常抛出（不吞）：重载失败要让上层看到,而不是安静地什么都不发生。
        Assert.IsType<InvalidOperationException>(thrown);
        // 但等待界面必须关掉——否则屏幕上留一个盖着宿主的等待框,用户既点不动也退不出。
        // 会红的情形：去掉 Run 的 try/finally（实测：等待界面一直挂着）。
        Assert.Equal(1, overlayCloses);
    }

    [Fact(DisplayName = "TC-WAIT-04 无宿主（owner=null）不拦路：直测缝收到 null，操作照跑")]
    public void Run_WithoutOwner_StillRunsAction()
    {
        var log = new List<string>();
        Window? ownerSeen = null;

        // 不需要 STA：此用例不构造任何 WPF 窗口,只钉「null 宿主透传给缝、不因缺宿主失败」。
        using (StubOverlay((o, status) => { ownerSeen = o; return () => log.Add("等待界面关"); }))
        {
            WaitOverlay.Run(null, "正在更新结算状态…", () => log.Add("操作"));
        }

        _out.WriteLine($"日志：{string.Join(" → ", log)}");
        Assert.Null(ownerSeen);
        // null 宿主时默认实现返回的是空动作（没有居中/置顶依据,不如不起）,操作必须照跑、正常关。
        Assert.Equal(new[] { "操作", "等待界面关" }, log);
    }

    #region 测试脚手架

    /// <summary>装上直测缝,Dispose 时还原（静态属性不还原会污染同集合的后续用例）。</summary>
    private static IDisposable StubOverlay(Func<Window?, string, Action> begin) => new SeamScope(begin);

    private sealed class SeamScope : IDisposable
    {
        private readonly Func<Window?, string, Action> _begin;

        public SeamScope(Func<Window?, string, Action> begin)
        {
            _begin = WaitOverlay.BeginWaitOverlay;
            WaitOverlay.BeginWaitOverlay = begin;
        }

        public void Dispose() => WaitOverlay.BeginWaitOverlay = _begin;
    }

    /// <summary>宿主窗口：真实调用点（页面按钮）传的是 Window.GetWindow(this),已显示。</summary>
    private static Window NewShownWindow()
    {
        var w = new Window { Width = 400, Height = 300, ShowActivated = false };
        w.Show();
        return w;
    }

    private static void RunOnSta(Action action)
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
