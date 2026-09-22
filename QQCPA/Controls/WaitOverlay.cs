using DevExpress.Mvvm;
using DevExpress.Xpf.Core;
using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace QQCPA.Controls;

/// <summary>「包住一段同步耗时操作」的等待界面入口。
///
/// 为什么需要:页面内按钮触发的重活(比如合同财务总表的「修改」按钮——保存后要整页重载,
/// 重载跑的是一条聚合查询)在 UI 线程上同步执行,期间界面卡死、没有任何反馈,用户报告的
/// 就是「点了修改没反应,卡一阵子」。这段停顿不在页面切换的路径上,
/// <see cref="PageLoadIndicator"/> 的宿主遮罩盖不到它,得由按钮自己的等待界面盖。
///
/// 与 <see cref="Views.ProjectManagement.ProjectWindowLauncher"/> 的分工:那边包「建窗 + 模态装载」,
/// 这边包任意一段 Action;两边视觉(DevExpress 等待指示器)、首帧强刷、finally 兜底与直测缝同构。
///
/// 已知代价(与 ProjectWindowLauncher 一致):耗时操作仍在 UI 线程上,等待指示器只画得出
/// 首帧、动画不会转——用户要的是「能看出它在忙」,而不是真的动画。</summary>
public static class WaitOverlay
{
    /// <summary>直测缝:开等待界面,返回「关等待界面」的动作。**本类保证该动作最多被调用一次**,
    /// 故注入的实现不必自己幂等。默认实现 = DevExpress 等待指示器(DXSplashScreen)。</summary>
    public static Func<Window?, string, Action> BeginWaitOverlay { get; set; } = ShowWaitIndicator;

    /// <summary>在等待界面下执行 <paramref name="action"/>。action 抛异常时等待界面也会被关掉
    /// (finally 兜底),不会留一个盖着宿主、点不动的等待框。</summary>
    public static void Run(Window? owner, string status, Action action)
    {
        if (action is null) throw new ArgumentNullException(nameof(action));

        var closeOverlay = BeginWaitOverlaySafely(owner, status);
        try
        {
            action();
        }
        finally
        {
            closeOverlay();
        }
    }

    /// <summary>等待界面是**装饰**:起不来就退化成「没有等待界面」,绝不能拦住正事。
    /// 返回值带「最多关一次」的保证:正常路径关过之后,Run 的 finally 兜底不得再关。</summary>
    private static Action BeginWaitOverlaySafely(Window? owner, string status)
    {
        Action? close = null;
        try
        {
            close = BeginWaitOverlay(owner, status);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"等待界面启动失败(退化为无等待界面): {ex.Message}");
        }

        var closed = false;
        return () =>
        {
            if (closed) return;
            closed = true;
            try { close?.Invoke(); }
            catch (Exception ex) { Debug.WriteLine($"等待界面关闭失败: {ex.Message}"); }
        };
    }

    /// <summary>DXSplashScreen 等待指示器。参数名与语义见 DevExpress 文档:
    /// Show(owner, 初始位置, 是否跟随宿主移动, 输入封锁模式, 初始化优先时长)。
    /// 输入不封锁:盖住的操作跑在 UI 线程上,窗口本来就不响应,这里再锁一层没有意义。</summary>
    private static Action ShowWaitIndicator(Window? owner, string status)
    {
        // 没有宿主就没有居中/置顶的依据,不如不起。
        if (owner is null) return () => { };

        var splash = SplashScreenManager.CreateWaitIndicator(new DXSplashScreenViewModel
        {
            Status = status,
            IsIndeterminate = true
        });
        splash.Show(owner, WindowStartupLocation.CenterOwner, false, InputBlockMode.None, 0);

        // 把首帧逼出来:紧随其后的同步查库会把 UI 线程占死,不先渲染一帧的话,
        // 用户看到的仍然是纹丝不动的旧界面——等待界面等于没加。
        splash.SplashScreenWindow?.UpdateLayout();
        owner.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);

        return () => splash.Close(true);
    }
}
