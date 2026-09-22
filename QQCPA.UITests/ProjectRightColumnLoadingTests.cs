using QQCPA.Controls;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>需求：点列表一行时，右列「群聊 / 文件管理」加载期间要有等待界面。
///
/// 怎么造出「加载中」这一瞬间：本机没有合成输入、也没有可控的网络延迟，所以两条腿都门控——
/// 群聊那路卡在 <see cref="ChatService.EnsureMembersAsync"/>（本仓既有的 virtual 直测缝）后面，
/// 文件那路卡在注入的 <see cref="HttpMessageHandler"/> 后面。放行时机由用例决定，
/// 「哪条腿已落地」也各有观测点：群聊那路看**标已读请求**（面板只在 prepare 成功且页签可见时才标），
/// 文件那路看 <c>ProjectFilePanel.LoadSettledForTest</c>。
///
/// 一个踩过的坑：**别拿文件面板状态栏那句「文件服务未连接」当落地信号**——它写在
/// `LoadAsync` 返回之前（后面还有 RenderUploadArea 等几步），照着它断言会读到偏早的状态。
///
/// 覆盖不到的（人工验收）：真机上遮罩的观感、DevExpress WaitIndicator 的动画。</summary>
[Collection("QQCPA Backend")]
public class ProjectRightColumnLoadingTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(90);
    private const int ProbeProjectId = 52987;   // 与既有右列用例同一个项目（有群聊权限）

    private readonly ITestOutputHelper _out;

    public ProjectRightColumnLoadingTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-RCLOAD-01 选中项目即出遮罩；一路已落地不收，两路都落地才收")]
    public void LoadingSwitch_ShowsOverlay_AndHidesOnlyAfterBothLegs()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new GatedChatService();
            chat.GateNextPrepare();
            var fileHandler = new GatedFailingHandler();       // 文件那路卡住，本用例中途才放行
            var column = NewColumn(chat, fileHandler);
            column.SelectChatTab();                            // 列表页的配置（页签停在群聊）——也是标已读那条观测成立的前提

            var task = column.SelectProjectAsync(ProbeProjectId, "右列加载态");   // 不 await：要读**飞行中**的状态

            for (var i = 0; i < 200 && chat.PrepareCalls == 0; i++) await Task.Delay(20);
            if (chat.PrepareCalls == 0)
                throw new InvalidOperationException("群聊那路没走到 EnsureMembersAsync，造不出加载态");

            // 放行**群聊**那路：它随即跑完整条（入群、拉消息、标已读）。
            // 「群聊那路已落地」以标已读请求为观测点——面板只在 prepare 成功且页签可见时才标，
            // 故它出现即证明整条群聊腿跑完了。
            chat.ReleasePrepare();
            for (var i = 0; i < 300 && chat.MarkReadCalls.Count == 0; i++) await Task.Delay(20);
            if (chat.MarkReadCalls.Count == 0)
                throw new InvalidOperationException("群聊那路没落地（没等到标已读），本用例的前提不成立");

            // 此刻：群聊已落地，文件那路**确定还在飞**（它的门没放行，锚点也为假）。
            var fileStillFlying = !column.FilePanel.LoadSettledForTest;
            if (!fileStillFlying)
                throw new InvalidOperationException("文件那路已落地，造不出「一路落地、一路在飞」");

            // 遮罩必须**持续**亮着直到文件那路也落地，故连续采样而不是读一次。
            var samples = new List<Visibility>();
            for (var i = 0; i < 10; i++)
            {
                samples.Add(column.LoadingOverlayVisibilityForTest);
                await Task.Delay(50);
            }
            var chatSettledFileFlying = (chat: column.LoadingOverlayVisibilityForTest,
                                         file: column.FileLoadingOverlayVisibilityForTest);

            fileHandler.Release();
            await task;
            var allSettled = (chat: column.LoadingOverlayVisibilityForTest,
                              file: column.FileLoadingOverlayVisibilityForTest);

            return (chatSettledFileFlying, allSettled, samples, fileStillFlying);
        });

        _out.WriteLine($"群聊落地/文件在飞（文件未落地={observed.fileStillFlying}）：" +
                       $"群聊页={observed.chatSettledFileFlying.chat} 文件页={observed.chatSettledFileFlying.file}；" +
                       $"500ms 采样={string.Join("|", observed.samples)}；全部落地：群聊页={observed.allSettled.chat} " +
                       $"文件页={observed.allSettled.file}");

        // 前置（非本用例的主张）：另一条腿确实还在飞，否则下面那条断言是「没东西可等」换来的。
        Assert.True(observed.fileStillFlying);

        // 选中即出遮罩，两层（群聊页 / 文件页）一起出。
        // 会红的情形：SetLoadingVisible 只写了一层（两层不同步会让用户在「已经加载完」的那页干等）。
        Assert.Equal(Visibility.Visible, observed.chatSettledFileFlying.chat);
        Assert.Equal(Visibility.Visible, observed.chatSettledFileFlying.file);

        // 关键一条：**一条腿落地不得收遮罩**，而且要持续不收。
        // 会红的情形：把收遮罩挂在群聊那路的续体上（在 `await fileTask` 之前补一句），
        // 或按「每条腿各收一次」写——那样用户会在文件清单还没到时先看到半截内容。
        Assert.All(observed.samples, v => Assert.Equal(Visibility.Visible, v));

        // 两路都落地才收，且两层一起收。
        Assert.Equal(Visibility.Collapsed, observed.allSettled.chat);
        Assert.Equal(Visibility.Collapsed, observed.allSettled.file);
    }

    [Fact(DisplayName = "TC-RCLOAD-02 加载抛异常（两路都失败）时遮罩也要收：不留一个永远转的遮罩")]
    public void LoadingSwitch_HidesOverlay_WhenLoadThrows()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new GatedChatService { ThrowOnPrepare = true };
            chat.GateNextPrepare();                 // 先卡住，读完「飞行中」再让它抛
            var column = NewColumn(chat, ReleasedHandler());

            // SelectProjectAsync 全域吞异常（spec §8），故这里不该抛出去——列表页每次点行都走它
            var task = column.SelectProjectAsync(ProbeProjectId, "右列加载态");
            for (var i = 0; i < 200 && chat.PrepareCalls == 0; i++) await Task.Delay(20);
            if (chat.PrepareCalls == 0)
                throw new InvalidOperationException("群聊那路没走到 EnsureMembersAsync，造不出加载态");

            var whileFlying = (chat: column.LoadingOverlayVisibilityForTest,
                               file: column.FileLoadingOverlayVisibilityForTest);

            chat.ReleasePrepare();                  // 放行 → 群聊那路抛异常
            await task;
            var afterThrow = (chat: column.LoadingOverlayVisibilityForTest,
                              file: column.FileLoadingOverlayVisibilityForTest);
            return (whileFlying, afterThrow);
        });

        _out.WriteLine($"飞行中：群聊页={observed.whileFlying.chat} 文件页={observed.whileFlying.file}；" +
                       $"抛异常后：群聊页={observed.afterThrow.chat} 文件页={observed.afterThrow.file}");

        // 先确认这一刻机制是活的（否则下面那条「收掉了」是「从来没亮过」换来的假绿）。
        Assert.Equal(Visibility.Visible, observed.whileFlying.chat);
        Assert.Equal(Visibility.Visible, observed.whileFlying.file);

        // 会红的情形：把收遮罩只写在正常路径（不用 try/finally）——异常一抛就留下一个永远转的遮罩。
        Assert.Equal(Visibility.Collapsed, observed.afterThrow.chat);
        Assert.Equal(Visibility.Collapsed, observed.afterThrow.file);
    }

    [Fact(DisplayName = "TC-RCLOAD-03 反例：取消选中（projectId ≤ 0）走 CloseAsync，全程不出遮罩")]
    public void LoadingSwitch_NotShownOnDeselect()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new GatedChatService();
            var column = NewColumn(chat, ReleasedHandler());

            // 先做一次选中的阳例：同一实例上机制确实是活的（否则下面「关闭时不亮」无从判定——
            // 一个永远不亮的遮罩也能让那条断言通过）。
            chat.GateNextPrepare();
            var selectTask = column.SelectProjectAsync(ProbeProjectId, "右列加载态");
            for (var i = 0; i < 200 && chat.PrepareCalls == 0; i++) await Task.Delay(20);
            if (chat.PrepareCalls == 0)
                throw new InvalidOperationException("群聊那路没走到 EnsureMembersAsync，造不出加载态");
            var duringSelect = column.LoadingOverlayVisibilityForTest;
            chat.ReleasePrepare();
            await selectTask;

            chat.GateNextLeave();                                           // 门控退群那一步，造出「关闭中」
            var closeTask = column.SelectProjectAsync(0, "");
            for (var i = 0; i < 200 && !chat.LeaveEntered; i++) await Task.Delay(20);
            if (!chat.LeaveEntered)
                throw new InvalidOperationException("关闭那一步没走到 LeaveProjectAsync，测不到「关闭中」");

            var duringClose = column.LoadingOverlayVisibilityForTest;
            chat.ReleaseLeave();
            await closeTask;

            return (duringSelect, duringClose, after: column.LoadingOverlayVisibilityForTest);
        });

        _out.WriteLine($"选中中={observed.duringSelect}，关闭中={observed.duringClose}，关闭后={observed.after}");

        // 前置（阳例，非本用例的主张）：机制在同一个实例上是活的。
        Assert.Equal(Visibility.Visible, observed.duringSelect);

        // 范围边界（需求选定的范围是「选项目那一段」）：取消选中/行消失走 CloseAsync，
        // 那一拍同样在等网络（退群），但屏幕内容是被清空而不是被加载，转遮罩会让人以为在加载。
        // 会红的情形：把 Begin/EndLoading 包到 SelectProjectAsync 的最外层（连 projectId ≤ 0 也包）。
        Assert.Equal(Visibility.Collapsed, observed.duringClose);
        Assert.Equal(Visibility.Collapsed, observed.after);
    }

    #region 测试脚手架

    /// <summary>右列 + 两个注入面板：文件服务走门控 handler（放行后立即失败，失败会被面板吞掉）。
    /// 群聊模式按**列表页的配置**（EagerOnSelect，spec 决策 D1）——本用例要测的就是
    /// 「点行即准备群聊」那一拍；列自身的默认是 LazyOnTab 且停在文件页，那种配置下
    /// `ShouldPrepareOn()` 为假、群聊那路根本不启动（实测：PrepareCalls 恒为 0）。</summary>
    private static ProjectRightColumn NewColumn(ChatService chat, GatedFailingHandler fileHandler) =>
        new(new ProjectChatPanel(chat),
            new ProjectFilePanel(
                new ChatFileService("http://127.0.0.1:9", fileHandler, "projectfiles"),
                new ChatFileService("http://127.0.0.1:9", fileHandler, "chat")))
        {
            ChatLoadMode = ChatLoadMode.EagerOnSelect
        };

    /// <summary>已放行的门控 handler：文件那路立即失败（用于不关心文件那路时机的用例）。</summary>
    private static GatedFailingHandler ReleasedHandler()
    {
        var handler = new GatedFailingHandler();
        handler.Release();
        return handler;
    }

    /// <summary>可门控的 handler：文件那路（`ProjectFilePanel.LoadAsync` 里的清单请求）卡在
    /// TaskCompletionSource 后面，放行后立即失败。
    /// 为什么非要门控它：起初用「状态栏出现『文件服务未连接』」当作「文件那路已落地」的观测点，
    /// **是错的**——那句话写在 LoadAsync 返回之前，它后面还有 RenderUploadArea 等几步，
    /// 照着它断言会读到偏早的状态（而且判不出「已落地」）。落地改由
    /// <c>ProjectFilePanel.LoadSettledForTest</c> 判，放行时机由用例决定。</summary>
    private sealed class GatedFailingHandler : HttpMessageHandler
    {
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => _gate.TrySetResult();

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await _gate.Task;
            throw new HttpRequestException("直测：文件服务不可用（本用例只要它失败）");
        }
    }

    /// <summary>可门控的 ChatService 替身：把 prepare / leave 卡在 TaskCompletionSource 后面，
    /// 让用例能在「飞行中」读遮罩状态。只覆写本仓已标 virtual 的那两个方法，其余走真实现
    /// （与既有 RecordingChatService 同一路数）。</summary>
    private sealed class GatedChatService : ChatService
    {
        private readonly Queue<TaskCompletionSource> _prepareGates = new();
        private TaskCompletionSource? _takenPrepareGate;   // 已被某次 prepare 取走的门（ReleasePrepare 的对象）
        private TaskCompletionSource? _leaveGate;

        /// <summary>本次加载是否抛异常（TC-RCLOAD-02 用）。</summary>
        public bool ThrowOnPrepare { get; set; }

        /// <summary>走到 prepare 门前的次数（用例据此确认「已经在飞」）。</summary>
        public int PrepareCalls { get; private set; }

        /// <summary>收到的标已读请求（用例据此确认「群聊那一路整条跑完了」）。</summary>
        public List<int> MarkReadCalls { get; } = new();

        public bool LeaveEntered { get; private set; }

        public void GateNextPrepare() =>
            _prepareGates.Enqueue(new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

        public void ReleasePrepare() => _takenPrepareGate?.TrySetResult();

        public void GateNextLeave() =>
            _leaveGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public void ReleaseLeave() => _leaveGate?.TrySetResult();

        public override async Task EnsureMembersAsync(int projectId)
        {
            // **先取门、再公布次数**：反过来的话，用例看到计数时门还在队列里，
            // 它的 ReleasePrepare 会把门取走，本方法随后就无门可等（实测报 Queue empty）。
            _takenPrepareGate = _prepareGates.Count > 0 ? _prepareGates.Dequeue() : null;
            PrepareCalls++;
            // 先过门再抛：抛在门后，用例才读得到「飞行中」（抛在门前就只有「已结束」可看）
            if (_takenPrepareGate is not null) await _takenPrepareGate.Task;
            if (ThrowOnPrepare) throw new InvalidOperationException("直测：群聊准备失败");
            await base.EnsureMembersAsync(projectId);
        }

        public override async Task LeaveProjectAsync(int projectId)
        {
            LeaveEntered = true;
            if (_leaveGate is not null) await _leaveGate.Task;
            await base.LeaveProjectAsync(projectId);
        }

        public override async Task MarkReadAsync(int projectId)
        {
            MarkReadCalls.Add(projectId);
            await base.MarkReadAsync(projectId);
        }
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
