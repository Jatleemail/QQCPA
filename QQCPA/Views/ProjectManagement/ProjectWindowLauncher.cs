using DevExpress.Mvvm;
using DevExpress.Xpf.Core;
using QQCPA.Models;
using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace QQCPA.Views.ProjectManagement;

/// <summary>打开 <see cref="ProjectWindow"/> 的统一入口：等待界面 + 建窗 + 模态。
///
/// 为什么要有等待界面：项目窗的重活（机构/字典/用户/合同/报告/流程）全在
/// <c>ProjectWindow.Window_Loaded</c> 里**同步**跑，而那一刻发生在 ShowDialog 内部——
/// 窗口此时已经挂到屏幕上但还没画出来，用户看到的是一个空白框。所以等待界面必须跨过
/// ShowDialog 这一层：只在 <c>new ProjectWindow()</c> 外面包一层，盖不住真正耗时的部分。
///
/// 收在一处的另一个理由：所有入口（列表页的新增/修改/名称单击/启动/流转、编辑窗内的
/// 「关联项目」双击）走的是同一段慢加载，行为一致才不会有的地方转、有的地方卡住不动。
///
/// 已知代价：DB 读取仍在 UI 线程上，所以等待指示器只画得出首帧、动画不会转（它和查库抢的
/// 是同一个线程）。要让动画持续转，需要把 Window_Loaded 的数据读取拆成「后台取数 + UI 绑定」
/// 两段——那是另一轮的事。</summary>
public static class ProjectWindowLauncher
{
    /// <summary>等待界面上那句提示。</summary>
    private const string StatusText = "正在打开项目窗口…";

    /// <summary>直测缝：开等待界面，返回「关等待界面」的动作。**本类保证该动作最多被调用一次**，
    /// 故注入的实现不必自己幂等。默认实现 = DevExpress 等待指示器（DXSplashScreen）。</summary>
    public static Func<Window?, string, Action> BeginWaitOverlay { get; set; } = ShowWaitIndicator;

    /// <summary>直测缝：建窗那一步。默认 = new ProjectWindow(project)（project 为 null 即新建）。</summary>
    public static Func<Window?, ProjBaseInfo?, Window> CreateWindow { get; set; } = DefaultCreateWindow;

    /// <summary>开窗，返回窗口的模态结果（列表页靠 `== true` 决定要不要重载列表）。</summary>
    public static bool? Open(Window? owner, ProjBaseInfo? project)
    {
        var closeOverlay = BeginWaitOverlaySafely(owner);
        try
        {
            var window = CreateWindow(owner, project);
            if (owner is not null) window.Owner = owner;

            // 首次装载跑完再关等待界面。靠「后挂的处理函数后跑」：XAML 里声明的
            // Loaded="Window_Loaded" 在建窗那一刻（InitializeComponent）就挂上了，早于这一行，
            // 故它先跑完——用户看到的是「等待界面 → 已装载好的项目窗」，而不是先闪一个空窗。
            window.Loaded += (_, _) => closeOverlay();

            return window.ShowDialog();
        }
        finally
        {
            // 兜底：建窗或装载抛异常时等待界面也必须关掉，否则屏幕上留一个盖着主窗、点不动的
            // 等待框——此时用户既进不去也退不出。
            closeOverlay();
        }
    }

    private static Window DefaultCreateWindow(Window? owner, ProjBaseInfo? project) =>
        project is null ? new ProjectWindow() : new ProjectWindow(project);

    /// <summary>等待界面是**装饰**：起不来就退化成「没有等待界面」，绝不能拦住开窗。
    /// 返回值带「最多关一次」的保证：装载完成那条路关过之后，Open 的 finally 兜底不得再关。</summary>
    private static Action BeginWaitOverlaySafely(Window? owner)
    {
        Action? close = null;
        try
        {
            close = BeginWaitOverlay(owner, StatusText);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"等待界面启动失败（退化为无等待界面）: {ex.Message}");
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

    /// <summary>DXSplashScreen 等待指示器。参数名与语义见 DevExpress 文档：
    /// Show(owner, 初始位置, 是否跟随宿主移动, 输入封锁模式, 初始化优先时长)。
    /// 输入不封锁：紧接着就进模态循环（ShowDialog 自己会禁用宿主），这里再锁一层没有意义。</summary>
    private static Action ShowWaitIndicator(Window? owner, string status)
    {
        // 没有宿主就没有居中/置顶的依据，不如不起。
        if (owner is null) return () => { };

        var splash = SplashScreenManager.CreateWaitIndicator(new DXSplashScreenViewModel
        {
            Status = status,
            IsIndeterminate = true
        });
        splash.Show(owner, WindowStartupLocation.CenterOwner, false, InputBlockMode.None, 0);

        // 把首帧逼出来：紧随其后的 ShowDialog 会让 UI 线程一头扎进同步查库，
        // 不先渲染一帧的话，用户看到的就是一个还没画完的空框。
        splash.SplashScreenWindow?.UpdateLayout();
        owner.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);

        return () => splash.Close(true);
    }
}
