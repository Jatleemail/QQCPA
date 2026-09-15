using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using QQCPA.Controls;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// ProjectChatPanel 上传进度区的**运行时渲染**直测。
///
/// 背景：Task 8（f74e323）只做了编译期 XAML 校验与事件处理器接线，从未在运行时真正实例化
/// 面板跑过 <c>RenderUploadArea()</c>——实现者的冒烟启动没开过该面板，计划里的 UI 用例因本机
/// 无法注入合成输入而被 Skip。本用例在专用 STA 线程上构造 WPF 面板，走公开的
/// <see cref="ProjectChatPanel.OpenProjectAsync"/> 真实路径（成员同步 / 已读 / SignalR 入组），
/// 再断言进度区各按钮的可见性，把两条此前不可见的缺陷暴露出来：
/// 1) 失败态应显示「重试 + 取消」，当前整块进度区被折叠；
/// 2) 打开无权限项目后应折叠进度区，当前因提前 return 未重渲染而残留上一项目的进度区。
/// </summary>
[Collection("QQCPA Backend")]
public class ProjectChatPanelRenderTests
{
    private const int ProjectId = 52987;
    private const string FolderPrefix = "PanelRenderProbe";

    /// <summary>STA 线程兜底超时：宁可超时失败，也不让 xUnit 线程卡死在模态框 / Dispatcher 等待上。</summary>
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);

    private readonly ITestOutputHelper _out;

    public ProjectChatPanelRenderTests(ITestOutputHelper output)
    {
        _out = output;
        RequireNoAppProcess();
    }

    // ---- 断言 1 + 2：默认折叠 + 行号（当前应通过） ----

    [Fact(DisplayName = "TC-PANEL-R10 文件夹气泡标题行含「下载」按钮，与「查看文件」并存")]
    public void FolderBubble_TitleRowHasWholeFolderDownloadButton()
    {
        BackendSession.LoginAsTestUser();
        SeedFolderMessage();
        try
        {
            var found = RunOnSta(async () =>
            {
                TestConfigBootstrap.Ensure();
                var panel = new ProjectChatPanel();
                await panel.OpenProjectAsync(ProjectId, "渲染探针项目");
                // ItemsControl 的 DataTemplate 要到布局阶段才展开；无窗口托管时必须手动 measure/arrange
                panel.Measure(new Size(420, 900));
                panel.Arrange(new Rect(0, 0, 420, 900));
                panel.UpdateLayout();
                return FindFolderTitleRowDownloadButton(panel) is not null;
            });

            Assert.True(found, "文件夹气泡标题行（含 📁 的那行）未找到「下载」按钮");
        }
        finally
        {
            CleanupFolderMessage();
        }
    }

    /// <summary>定位文件夹气泡的标题行再在其中找「下载」按钮。
    /// 不能全局按 Content 搜：单文件卡片上也有个同名「下载」按钮，会误命中。</summary>
    private static Button? FindFolderTitleRowDownloadButton(DependencyObject root)
    {
        foreach (var node in Descendants(root))
        {
            if (node is not TextBlock { Text: "📁" } icon || icon.Parent is not Panel titleRow) continue;
            foreach (var sibling in titleRow.Children)
                if (sibling is Button { Content: "下载" } btn)
                    return btn;
        }
        return null;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    private const string FolderProbePrefix = "PanelRenderFolderProbe";

    private static void SeedFolderMessage() =>
        new ChatService().AddFolderMessageAsync(ProjectId, FolderProbePrefix, FolderProbePrefix, 4096, 12)
            .GetAwaiter().GetResult();

    private static void CleanupFolderMessage()
    {
        using var db = new SageLightDbContext();
        db.ProjChatMessages
            .Where(m => m.GroupId == ProjectId && m.FilePath == FolderProbePrefix)
            .ExecuteDelete();
    }

    /// <summary>上传区与下载区同处第 3 行的 ProgressArea 容器内（可同时显示、互不挤占）。
    /// 行号由此容器承担：StackPanel 忽略子元素的 Grid.Row，把行号留在子元素上是无意义的。</summary>
    [Fact(DisplayName = "TC-PANEL-R01 默认：构造后进度区折叠，且行号 3/4 正确")]
    public void Default_UploadPanelCollapsed_AndRowsAreThreeAndFour()
    {
        TestConfigBootstrap.Ensure();
        var layout = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            var panel = new ProjectChatPanel();
            var progressArea = (FrameworkElement)panel.FindName("ProgressArea");
            var uploadPanel = (FrameworkElement)panel.FindName("UploadPanel");
            var downloadPanel = (FrameworkElement)panel.FindName("DownloadPanel");
            var inputGrid = GetInputGrid(panel);
            return new LayoutState(Grid.GetRow(progressArea), Grid.GetRow(inputGrid), uploadPanel.Visibility,
                downloadPanel.Visibility);
        });

        _out.WriteLine($"默认态: UploadPanel={layout.UploadPanel} DownloadPanel={layout.DownloadPanel} " +
                       $"行号 Progress={layout.UploadRow} Input={layout.InputRow}");
        Assert.Equal(Visibility.Collapsed, layout.UploadPanel);     // 断言 1
        Assert.Equal(Visibility.Collapsed, layout.DownloadPanel);   // 下载区默认同样折叠
        Assert.Equal(3, layout.UploadRow);                          // 断言 2a
        Assert.Equal(4, layout.InputRow);                           // 断言 2b
    }

    // ---- 断言 3：上传中（当前应通过） ----

    [Fact(DisplayName = "TC-PANEL-R02 上传中：进度区可见，暂停/取消可见，继续/重试折叠")]
    public void Uploading_ShowsPauseAndCancel()
    {
        var user = BackendSession.LoginAsTestUser();
        SeedTask(user.UserId, UploadTaskStatus.Uploading);
        try
        {
            var s = OpenAndCapture(ProjectId);
            _out.WriteLine($"上传中: UploadPanel={s.UploadPanel} Pause={s.Pause} Cancel={s.Cancel} Resume={s.Resume} Retry={s.Retry}");
            Assert.Equal(Visibility.Visible, s.UploadPanel);
            Assert.Equal(Visibility.Visible, s.Pause);
            Assert.Equal(Visibility.Visible, s.Cancel);
            Assert.Equal(Visibility.Collapsed, s.Resume);
            Assert.Equal(Visibility.Collapsed, s.Retry);
        }
        finally
        {
            CleanupProbe();
        }
    }

    // ---- 断言 4：暂停（当前应通过） ----

    [Fact(DisplayName = "TC-PANEL-R03 暂停：继续/取消可见，暂停/重试折叠")]
    public void Paused_ShowsResumeAndCancel()
    {
        var user = BackendSession.LoginAsTestUser();
        SeedTask(user.UserId, UploadTaskStatus.Paused);
        try
        {
            var s = OpenAndCapture(ProjectId);
            _out.WriteLine($"暂停: UploadPanel={s.UploadPanel} Pause={s.Pause} Cancel={s.Cancel} Resume={s.Resume} Retry={s.Retry}");
            Assert.Equal(Visibility.Visible, s.Resume);
            Assert.Equal(Visibility.Visible, s.Cancel);
            Assert.Equal(Visibility.Collapsed, s.Pause);
            Assert.Equal(Visibility.Collapsed, s.Retry);
        }
        finally
        {
            CleanupProbe();
        }
    }

    // ---- 断言 5：失败（红：重试与取消均应可见，当前整块折叠） ----

    [Fact(DisplayName = "TC-PANEL-R04 失败：重试与取消均应可见（红：当前整块折叠）")]
    public void Failed_ShowsRetryAndCancel()
    {
        var user = BackendSession.LoginAsTestUser();
        SeedTask(user.UserId, UploadTaskStatus.Failed);
        try
        {
            var s = OpenAndCapture(ProjectId);
            _out.WriteLine($"失败: UploadPanel={s.UploadPanel} Pause={s.Pause} Cancel={s.Cancel} Resume={s.Resume} Retry={s.Retry}");
            Assert.Multiple(() =>
            {
                // 先钉住容器本身：按钮的 Visibility 默认为 Visible，只因祖先被折叠才「看不见」，
                // 少了这一条，下面两条可能在整块进度区仍折叠时空洞通过（面板没渲染 = 失败态无路可走）。
                Assert.Equal(Visibility.Visible, s.UploadPanel);
                Assert.Equal(Visibility.Visible, s.Retry);   // spec §9.2/§10：失败态要「重试」
                Assert.Equal(Visibility.Visible, s.Cancel);  // spec §9.2/§10：失败态也要「取消」
            });
        }
        finally
        {
            CleanupProbe();
        }
    }

    // ---- 断言 6：仅终态（当前应通过） ----

    [Fact(DisplayName = "TC-PANEL-R05 仅终态：进度区折叠")]
    public void TerminalOnly_Collapses()
    {
        var user = BackendSession.LoginAsTestUser();
        SeedTask(user.UserId, UploadTaskStatus.Completed);
        try
        {
            var s = OpenAndCapture(ProjectId);
            _out.WriteLine($"仅终态: UploadPanel={s.UploadPanel}");
            Assert.Equal(Visibility.Collapsed, s.UploadPanel);
        }
        finally
        {
            CleanupProbe();
        }
    }

    // ---- 断言 7：无权限（红：未重渲染，残留上一项目的进度区） ----

    [Fact(DisplayName = "TC-PANEL-R06 无权限：打开无权限项目后进度区应折叠（红：未重渲染）")]
    public void NoPermission_CollapsesProgressArea()
    {
        var user = BackendSession.LoginAsTestUser();
        SeedTask(user.UserId, UploadTaskStatus.Uploading);
        try
        {
            var s = RunOnSta(async () =>
            {
                TestConfigBootstrap.Ensure();
                var panel = new ProjectChatPanel();
                await panel.OpenProjectAsync(ProjectId, "渲染探针项目");
                var before = Vis(panel, "UploadPanel");
                await panel.OpenProjectAsync(0, "无权限项目");
                var after = Vis(panel, "UploadPanel");
                return new NoPermissionState(before, after);
            });

            _out.WriteLine($"无权限路径: 打开52987后={s.Before}，再打开项目0后={s.After}");
            Assert.Multiple(() =>
            {
                Assert.Equal(Visibility.Visible, s.Before);    // 前提：先能渲染出进度区
                Assert.Equal(Visibility.Collapsed, s.After);   // 预期 Collapsed，当前 Visible（未重渲染）
            });
        }
        finally
        {
            CleanupProbe();
        }
    }

    // ---- 断言 8：订阅随加载生命周期（F3：构造器订阅 + 从不退订 ⇒ 每次导航留下一个活订阅者） ----

    [Fact(DisplayName = "TC-PANEL-R07 订阅随生命周期：Loaded 挂接一次、Unloaded 解绑、重复加载与多轮构造都不累积")]
    public void Subscriptions_FollowLoadLifecycle()
    {
        TestConfigBootstrap.Ensure();
        var state = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            int beforeProgress = SubscriberCount("ProgressChanged");
            int beforeState = SubscriberCount("TaskStateChanged");
            int peakProgress = beforeProgress, peakState = beforeState;
            int afterCtor = -1, afterLoad = -1, afterDoubleLoad = -1, afterUnload = -1;

            for (var i = 0; i < 5; i++)
            {
                var panel = new ProjectChatPanel();   // 每次导航都会 new 一个（MainWindow / OverviewPage）

                // 构造器一个都不许订阅：否则「构造器订阅 + Unloaded 退订」的回归会溜过本用例
                // （那种写法下 Loaded 后的计数同样是基线+1，峰值也不涨，只有这里能发现）
                var ctorCount = SubscriberCount("ProgressChanged");
                if (i == 0) afterCtor = ctorCount;
                peakProgress = Math.Max(peakProgress, ctorCount);
                peakState = Math.Max(peakState, SubscriberCount("TaskStateChanged"));

                panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                var loaded = SubscriberCount("ProgressChanged");
                if (i == 0) afterLoad = loaded;
                peakProgress = Math.Max(peakProgress, loaded);
                peakState = Math.Max(peakState, SubscriberCount("TaskStateChanged"));

                // 重复 Loaded 不得重复挂接（实现里先退订再订阅）
                panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                if (i == 0) afterDoubleLoad = SubscriberCount("ProgressChanged");
                peakProgress = Math.Max(peakProgress, SubscriberCount("ProgressChanged"));

                panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
                if (i == 0) afterUnload = SubscriberCount("ProgressChanged");
            }

            return new SubscriptionState(beforeProgress, afterCtor, afterLoad, afterDoubleLoad, afterUnload,
                peakProgress, SubscriberCount("ProgressChanged"),
                beforeState, peakState, SubscriberCount("TaskStateChanged"));
        });

        _out.WriteLine($"ProgressChanged 订阅数: 基线={state.BeforeProgress} 构造后={state.AfterCtor} " +
                       $"Loaded后={state.AfterLoad} 重复Loaded后={state.AfterDoubleLoad} " +
                       $"Unloaded后={state.AfterUnload} 峰值={state.PeakProgress} 末态={state.FinalProgress}");
        _out.WriteLine($"TaskStateChanged 订阅数: 基线={state.BeforeState} 峰值={state.PeakState} 末态={state.FinalState}");

        Assert.Multiple(() =>
        {
            Assert.Equal(state.BeforeProgress, state.AfterCtor);            // 构造器不得订阅
            Assert.Equal(state.BeforeProgress + 1, state.AfterLoad);        // Loaded 恰好挂接一次
            Assert.Equal(state.BeforeProgress + 1, state.AfterDoubleLoad);  // 重复 Loaded 幂等
            Assert.Equal(state.BeforeProgress, state.AfterUnload);          // Unloaded 解绑
            Assert.Equal(state.BeforeProgress + 1, state.PeakProgress);     // 5 轮构造/卸载从未累积
            Assert.Equal(state.BeforeProgress, state.FinalProgress);
            Assert.Equal(state.BeforeState + 1, state.PeakState);           // 另一个事件同样成对
            Assert.Equal(state.BeforeState, state.FinalState);
        });
    }

    /// <summary>数某事件当前的订阅者：字段式事件的后备委托存于同名私有字段，反射读取其调用列表。</summary>
    private static int SubscriberCount(string eventName)
    {
        var field = typeof(ChatUploadManager).GetField(eventName, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"未找到 ChatUploadManager.{eventName} 的私有委托字段");
        var handler = (Delegate?)field.GetValue(ChatUploadManager.Instance);
        return handler?.GetInvocationList().Length ?? 0;
    }

    // ---- 断言 9：排序（F5：陈旧的失败任务不得遮挡更新的活任务） ----

    [Fact(DisplayName = "TC-PANEL-R08 排序：陈旧失败任务不遮挡更新的暂停/待传任务")]
    public void StaleFailed_DoesNotMaskNewerLiveTask()
    {
        var user = BackendSession.LoginAsTestUser();
        CleanupRankProbe();
        // 播种顺序即 id 顺序：失败行先插（id 更小 = 更陈旧），暂停行后插（id 更大 = 更新）
        var failedName = RankFolderPrefix + "Failed";
        var pausedName = RankFolderPrefix + "Paused";
        SeedTask(user.UserId, UploadTaskStatus.Failed, failedName, "陈旧失败：" + failedName);
        SeedTask(user.UserId, UploadTaskStatus.Paused, pausedName);

        try
        {
            var pick = RunOnSta(async () =>
            {
                TestConfigBootstrap.Ensure();
                var panel = new ProjectChatPanel();
                await panel.OpenProjectAsync(ProjectId, "渲染探针项目");
                return new RankPickState(
                    ((TextBlock)panel.FindName("UploadText")).Text,
                    Vis(panel, "UploadPanel"),
                    Vis(panel, "UploadResumeBtn"),
                    Vis(panel, "UploadRetryBtn"));
            });

            _out.WriteLine($"排序: Text=\"{pick.Text}\" Panel={pick.UploadPanel} Resume={pick.Resume} Retry={pick.Retry}");
            Assert.Multiple(() =>
            {
                Assert.Equal(Visibility.Visible, pick.UploadPanel);
                // 文案里的文件夹名指向「更新的暂停任务」：失败态的 DisplayText 只含 LastError，
                // 故把文件夹名塞进 LastError，让「选中了哪一条」在渲染文案上直接可判
                Assert.Contains(pausedName, pick.Text);
                Assert.DoesNotContain(failedName, pick.Text);
                Assert.Equal(Visibility.Visible, pick.Resume);              // 暂停态才有「继续」
                Assert.Equal(Visibility.Collapsed, pick.Retry);             // 说明没选中那条失败任务
            });
        }
        finally
        {
            CleanupRankProbe();
        }
    }

    // ---- 断言 10：失败态「取消」真的生效（F1 的另一半） ----

    [Fact(DisplayName = "TC-PANEL-R09 失败态取消：点「取消」把任务置为已取消并收起进度区")]
    public void CancelOnFailed_ReallyCancels_AndCollapses()
    {
        var user = BackendSession.LoginAsTestUser();
        CleanupRankProbe();
        var name = RankFolderPrefix + "Cancel";
        SeedTask(user.UserId, UploadTaskStatus.Failed, name, "探针失败：等待取消");

        try
        {
            var s = RunOnSta(async () =>
            {
                TestConfigBootstrap.Ensure();
                var panel = new ProjectChatPanel();
                await panel.OpenProjectAsync(ProjectId, "渲染探针项目");
                var beforePanel = Vis(panel, "UploadPanel");
                var beforeCancel = Vis(panel, "UploadCancelBtn");
                var beforeRetry = Vis(panel, "UploadRetryBtn");

                // 走真实点击路径：按钮 Click → UploadCancelBtn_Click → ChatUploadManager.Cancel
                ((Button)panel.FindName("UploadCancelBtn"))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                return new CancelState(beforePanel, beforeCancel, beforeRetry,
                    StatusOfTask(name), Vis(panel, "UploadPanel"));
            });

            _out.WriteLine($"失败态取消: 点击前 Panel={s.BeforePanel} Cancel={s.BeforeCancel} Retry={s.BeforeRetry} " +
                           $"→ 点击后 Status={s.StatusAfter} Panel={s.PanelAfter}");
            Assert.Multiple(() =>
            {
                Assert.Equal(Visibility.Visible, s.BeforeCancel);                    // 前提：失败态确实给出「取消」
                Assert.Equal(UploadTaskStatus.Canceled, s.StatusAfter);              // 取消真的落库，不是空操作
                Assert.Equal(Visibility.Collapsed, s.PanelAfter);                    // 已取消 ⇒ 进度区收起
            });
        }
        finally
        {
            CleanupRankProbe();
        }
    }

    /// <summary>本次新增排序/取消用例的探针行前缀（与既有 FolderPrefix 独立，清理精确）。</summary>
    private const string RankFolderPrefix = "PanelRankProbe";

    private static void CleanupRankProbe()
    {
        using var db = new SageLightDbContext();
        db.ProjUploadTasks
            .Where(t => t.ProjectId == ProjectId && t.FolderName.StartsWith(RankFolderPrefix))
            .ExecuteDelete();
    }

    private static UploadTaskStatus StatusOfTask(string folderName)
    {
        using var db = new SageLightDbContext();
        return (UploadTaskStatus)db.ProjUploadTasks.AsNoTracking()
            .Where(t => t.ProjectId == ProjectId && t.FolderName == folderName)
            .Select(t => t.Status)
            .First();
    }

    // ---- 基础设施 ----

    /// <summary>在 STA 线程上构造面板、打开项目并抓取进度区各元素可见性。</summary>
    private PanelState OpenAndCapture(int projectId) =>
        RunOnSta(async () =>
        {
            TestConfigBootstrap.Ensure();
            var panel = new ProjectChatPanel();
            await panel.OpenProjectAsync(projectId, "渲染探针项目");
            return new PanelState(
                Vis(panel, "UploadPanel"),
                Vis(panel, "UploadPauseBtn"),
                Vis(panel, "UploadResumeBtn"),
                Vis(panel, "UploadRetryBtn"),
                Vis(panel, "UploadCancelBtn"));
        });

    /// <summary>写一条探针任务行（Status 永不为 0，避免被 ChatUploadManager 轮询抢走）。
    /// 播种顺序即 id 顺序：先插的 id 更小（更「陈旧」），排序用例依赖这一点。</summary>
    private void SeedTask(int senderId, UploadTaskStatus status,
                          string folderName = FolderPrefix, string? lastError = null)
    {
        using var db = new SageLightDbContext();
        // 先清掉上次失败运行可能残留的探针行，保证每个用例都从干净状态开始
        db.ProjUploadTasks
            .Where(t => t.ProjectId == ProjectId && t.FolderName == folderName)
            .ExecuteDelete();

        var t = new ProjUploadTask
        {
            ProjectId = ProjectId,
            SenderId = senderId,
            FolderName = folderName,
            SourcePath = @"C:\__PanelRenderProbe_missing__",
            Status = (int)status,
            TotalFiles = 10,
            TotalBytes = 1000,
            DoneFiles = 3,
            DoneBytes = 300,
            FailCount = 0,
            LastError = lastError ?? (status == UploadTaskStatus.Failed ? "探针失败：渲染路径测试" : ""),
            CreateTime = DateTime.Now,
            UpdateTime = DateTime.Now
        };
        db.ProjUploadTasks.Add(t);
        db.SaveChanges();
    }

    /// <summary>精确删除本用例写下的探针行（按 Distinctive FolderName），不留残余。</summary>
    private static void CleanupProbe()
    {
        using var db = new SageLightDbContext();
        db.ProjUploadTasks
            .Where(t => t.ProjectId == ProjectId && t.FolderName == FolderPrefix)
            .ExecuteDelete();
    }

    /// <summary>应用进程在跑就直接失败：否则两个进程共享同一个 liujw 会话会互相干扰。</summary>
    private static void RequireNoAppProcess()
    {
        var running = Process.GetProcessesByName("QQCPA");
        Assert.True(running.Length == 0,
            $"检测到 {running.Length} 个 QQCPA.exe 在运行：请先关闭被测程序再跑面板渲染用例");
    }

    private static Visibility Vis(ProjectChatPanel panel, string name) =>
        ((FrameworkElement)panel.FindName(name)).Visibility;

    /// <summary>输入区是唯一一个 Grid.Row=4 的 Grid；从进度区容器的兄弟中按行号找它。
    /// 注意起点是 ProgressArea 而非 UploadPanel——后者现在嵌在 ProgressArea 内，父级是 StackPanel。</summary>
    private static Grid GetInputGrid(ProjectChatPanel panel)
    {
        var progressArea = (FrameworkElement)panel.FindName("ProgressArea");
        var root = (Grid)progressArea.Parent;
        foreach (var child in root.Children)
        {
            if (child is Grid g && Grid.GetRow(g) == 4)
                return g;
        }
        throw new InvalidOperationException("未在第 4 行找到输入区 Grid");
    }

    private T RunOnSta<T>(Func<T> action) =>
        RunOnSta(() => Task.FromResult(action()));

    /// <summary>
    /// 在专用 STA 线程上执行 WPF 动作并把异常/结果送回 xUnit 线程。
    /// 关键：给线程装上 DispatcherSynchronizationContext，再在 await 挂起时用 DispatcherFrame
    /// 泵消息——否则 OpenProjectAsync 内部第一个 await 之后的延续会落到线程池，触碰线程亲和的
    /// WPF 元素而抛跨线程异常。任务完成即通过 ContinueWith 关掉 frame，绝不无限阻塞。
    /// </summary>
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
                _ = task.ContinueWith(
                    _ => frame.Continue = false,
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
                if (!task.IsCompleted)
                    Dispatcher.PushFrame(frame);

                result = task.GetAwaiter().GetResult();   // 有错则在此抛出，保留原始堆栈
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                done.Set();
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();

        if (!done.Wait(StaTimeout))
            throw new TimeoutException(
                $"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成（疑似卡在模态框或 Dispatcher 等待）");
        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }

    private sealed record LayoutState(int UploadRow, int InputRow, Visibility UploadPanel, Visibility DownloadPanel);

    private sealed record PanelState(
        Visibility UploadPanel,
        Visibility Pause,
        Visibility Resume,
        Visibility Retry,
        Visibility Cancel);

    private sealed record NoPermissionState(Visibility Before, Visibility After);

    private sealed record SubscriptionState(
        int BeforeProgress, int AfterCtor, int AfterLoad, int AfterDoubleLoad, int AfterUnload,
        int PeakProgress, int FinalProgress, int BeforeState, int PeakState, int FinalState);

    private sealed record RankPickState(string Text, Visibility UploadPanel, Visibility Resume, Visibility Retry);

    private sealed record CancelState(
        Visibility BeforePanel, Visibility BeforeCancel, Visibility BeforeRetry,
        UploadTaskStatus StatusAfter, Visibility PanelAfter);
}
