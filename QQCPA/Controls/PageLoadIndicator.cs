using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace QQCPA.Controls;

/// <summary>页面切换（左侧菜单 → 内容区）时的等待界面。
///
/// 为什么需要：切换页面时的停顿来自**各页构造器与 Loaded 处理器里的同步查库**，它们把 UI 线程占住，
/// 期间界面既没反应、也没有任何提示。这套机制把这段停顿盖住：切换前显示遮罩，等渲染与 Loaded
/// 那一轮跑完再收。
///
/// 为什么收在宿主一处（而不是逐页加）：停顿分散在 30+ 个页面、三种装载路径（构造器里同步查库 /
/// Loaded 处理器 / async 续体）里，逐页加既改不完也对不齐；宿主收口后所有页面统一生效。
///
/// 语义边界（有意为之）：只盖「UI 线程被占住」那一段。页面装载里**异步**的那部分（例如项目列表
/// 的 async 查库）落地时遮罩已经收了，那一段由各页自己的指示器负责——异步期间界面是活的，
/// 用户要的是「能看出它在动」，而不是被盖住。</summary>
public sealed class PageLoadIndicator
{
    private readonly Border _overlay;
    private readonly Dispatcher _dispatcher;
    private int _stamp;

    public PageLoadIndicator(Border overlay)
    {
        _overlay = overlay ?? throw new ArgumentNullException(nameof(overlay));
        _dispatcher = overlay.Dispatcher;
    }

    /// <summary>直测锚点：遮罩此刻是否可见。</summary>
    public bool IsVisible => _overlay.Visibility == Visibility.Visible;

    /// <summary>开始一次页面切换：显示遮罩，并**先把首帧刷出去**。
    /// 返回本次的世代号，收尾时原样交回。
    ///
    /// 强刷这一帧不是可选的：紧接其后的同步查库会把 UI 线程占死，若这一帧还没送进合成器，
    /// 用户看到的是旧页面纹丝不动——等待界面等于没加。`UpdateLayout` 只做测量/排布（不进队列），
    /// 真正把渲染那一轮排干的是那次 Render 优先级的 Invoke。</summary>
    public int Begin()
    {
        _stamp++;
        _overlay.Visibility = Visibility.Visible;
        _overlay.UpdateLayout();
        _dispatcher.Invoke(() => { }, DispatcherPriority.Render);
        return _stamp;
    }

    /// <summary>本次切换的收尾：把「收起遮罩」排到 <see cref="DispatcherPriority.Background"/>。
    ///
    /// 为什么是 Background（4）：它低于 Render（7）与 Loaded（6），所以这个钩子必然跑在
    /// 「内容区画过一帧、页面 Loaded 处理器里那批同步查库跑完」之后——正是停顿那一段的末尾。
    ///
    /// 为什么不用 ApplicationIdle（2）：只要有页面带常驻的后台 UI 活动（定时刷新、长轮询），
    /// Idle 可能永远轮不到，遮罩就会一直挂着。Background 有界，不会挂死。
    ///
    /// 世代守卫：连点菜单时，前一次导航的收尾会晚于后一次的 Begin 才排到，若不比对世代号，
    /// 它会把后一次的等待界面提前收掉。</summary>
    public void EndWhenRendered(int stamp)
    {
        if (stamp <= 0 || stamp != _stamp) return;   // 0 = 从未 Begin 过
        _dispatcher.BeginInvoke(new Action(() =>
        {
            if (stamp != _stamp) return;
            _overlay.Visibility = Visibility.Collapsed;
        }), DispatcherPriority.Background);
    }
}
