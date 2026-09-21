using QQCPA.Controls;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19 §5.2：生命周期从 Loaded/Unloaded 搬到显式方法。
/// 切页签不再 Leave 群组（Loaded/Unloaded 只订阅/退订 Manager 事件），窗口关闭才 Close。
///
/// 观察手段：注入 <see cref="RecordingChatService"/> 录制「退群请求」本身，而不是读面板字段——
/// `_projectId` 只有 Open/Close 两个写入点，`Panel_Unloaded` 若把 LeaveProjectAsync 加回去也读不出差别；
/// 且本机无 hub，真实 ChatService.LeaveProjectAsync 会在 `if (!IsConnected) return;` 处静默返回，
/// 行为结构性不可观测。录制请求则不依赖任何连接。</summary>
[Collection("QQCPA Backend")]
public class ProjectChatPanelLifecycleTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(60);

    /// <summary>死端口：确定性地断线（连接被拒是即时的）。世代守卫的观察不依赖 hub 是否连上
    /// （`JoinProjectAsync` 的第一行就记意图），而连上真实 hub 反而更差：那会把面板真正加进该项目组，
    /// 其它用例往 52987 发消息时的实时广播会在断言中途改 `_messages`。</summary>
    private const string DeadServer = "http://127.0.0.1:1";

    /// <summary>探针项目：liujw（UserId=211）在 `Proj_GroupMembers` 里有行，故有权；库里有 2 条消息。</summary>
    private const int ProjectA = 52987;

    /// <summary>第二个项目：同样有权；库里 0 条消息 —— 与 A 的条数刻意不同，使「面板换没换项目」可观测。</summary>
    private const int ProjectB = 52986;

    public ProjectChatPanelLifecycleTests() => TestConfigBootstrap.Ensure();

    /// <summary>录制「被请求退群」与「被请求标已读」的次数，与是否连上 hub 无关。</summary>
    private sealed class RecordingChatService : ChatService
    {
        public List<int> LeaveRequests { get; } = new();
        public List<int> MarkReadRequests { get; } = new();

        public override async Task LeaveProjectAsync(int projectId)
        {
            LeaveRequests.Add(projectId);
            await base.LeaveProjectAsync(projectId);
        }

        /// <summary>只录制、不调 base：base 的唯一副作用是往 Proj_MessageReadStatus 写真行，
        /// 而被测行为是「面板有没有请求标已读」，录制已经完整覆盖。
        /// 与 LeaveProjectAsync 那个 override（录制后再调 base）不同是刻意的：
        /// 后者在断线时 base 会立刻返回，本来就不写任何东西。</summary>
        public override Task MarkReadAsync(int projectId)
        {
            MarkReadRequests.Add(projectId);
            return Task.CompletedTask;
        }
    }

    /// <summary>可拦截 `EnsureMembersAsync` 的 ChatService：对指定项目的调用会停在闸门上，直到 `Release()`。
    ///
    /// **为什么需要它**：`PrepareProjectAsync` 的世代守卫（spec 2026-09-19B §7.1 的 Δ）的两行都紧跟在一个
    /// await 之后，而「一次 prepare 被另一次调用取代」这件事只有在那个 await 的**中途**才发生得出来。
    /// 本机没有合成输入、也不引墙钟，故只能把那个 await 停顿住 —— 这正是 `EnsureMembersAsync` 开
    /// `virtual` 的全部理由（与既有的 `LeaveProjectAsync`、`MarkReadAsync` 同一路数）。
    ///
    /// 断线（死端口）使 `JoinProjectAsync` 只记意图、不发协议也不真正连上 hub，故本类既不需要 FileServer
    /// 的 chatHub，也不会被别人的实时广播干扰。`base.EnsureMembersAsync` 照常调（真库查询是那次停顿的
    /// 对象本身，跳过它就把要测的窗口一起删了）。</summary>
    private sealed class GatedChatService : ChatService
    {
        private readonly TaskCompletionSource _gate =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly int _gatedProject;

        public GatedChatService(int gatedProject) : base(DeadServer) => _gatedProject = gatedProject;

        /// <summary>放行：此刻那次 prepare 的续体才被排进 dispatcher 队列（不会同步续跑）。</summary>
        public void Release() => _gate.TrySetResult();

        public override async Task EnsureMembersAsync(int projectId)
        {
            if (projectId == _gatedProject) await _gate.Task;
            await base.EnsureMembersAsync(projectId);
        }
    }

    [Fact(DisplayName = "TC-PCLIFE-01 Unloaded 不发退群请求（切页签不会断群组），CloseProjectAsync 才退群")]
    public void Unloaded_DoesNotLeaveProject()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new RecordingChatService();
            var panel = new ProjectChatPanel(chat);
            await panel.OpenProjectAsync(52987, "生命周期探针");
            var joined = panel.CurrentProjectIdForTest;

            panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
            // 退群是异步 fire-and-forget，等一拍再读
            await Task.Delay(300);
            var leaveCountAfterUnload = chat.LeaveRequests.Count;
            var projectIdAfterUnload = panel.CurrentProjectIdForTest;

            await panel.CloseProjectAsync();
            return (joined, leaveCountAfterUnload, projectIdAfterUnload, chat.LeaveRequests.ToArray());
        });

        Assert.Equal(52987, observed.joined);
        // 本任务的要点：Unloaded 一次退群请求都不许发
        Assert.Equal(0, observed.leaveCountAfterUnload);
        Assert.Equal(52987, observed.projectIdAfterUnload);   // Unloaded 后仍停留在该项目
        // 退群只能由 CloseProjectAsync 发起，且只发一次、退的是本项目
        Assert.Equal(new[] { 52987 }, observed.Item4);
    }

    [Fact(DisplayName = "TC-PCLIFE-02 同项目二次打开不推进加载序号（幂等）")]
    public void OpenProjectAsync_Idempotent()
    {
        BackendSession.LoginAsTestUser();
        var counts = RunOnSta(async () =>
        {
            var panel = new ProjectChatPanel();
            await panel.OpenProjectAsync(52987, "生命周期探针");
            var first = panel.LoadedMessageCountForTest;
            var firstStamp = panel.LoadStampForTest;

            await panel.OpenProjectAsync(52987, "生命周期探针");
            return (first, firstStamp, panel.LoadedMessageCountForTest, panel.LoadStampForTest);
        });

        // 前置条件（非本用例的探针）：LoadInitial 是对同一批行的确定性读取，
        // 消息条数无论守卫是否存在都会相等，故这条断言不可能失败。
        Assert.Equal(counts.Item1, counts.Item3);
        // 真正的探针：命中幂等守卫时加载序号不得推进（守卫若被挪到 _loadStamp++ 之后也会在这里失败）
        Assert.Equal(counts.Item2, counts.Item4);   // 未重新加载
    }

    [Fact(DisplayName = "TC-PCLIFE-03 CloseProjectAsync 退出项目上下文")]
    public async Task CloseProjectAsync_LeavesProject()
    {
        BackendSession.LoginAsTestUser();
        var after = RunOnSta(async () =>
        {
            var panel = new ProjectChatPanel();
            await panel.OpenProjectAsync(52987, "生命周期探针");
            await panel.CloseProjectAsync();
            return panel.CurrentProjectIdForTest;
        });

        Assert.Equal(0, after);
    }

    [Fact(DisplayName = "TC-PCLIFE-04 PrepareProjectAsync 只入群拉消息，不标已读（D2：点开页签才标）")]
    public void Prepare_DoesNotMarkRead()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new RecordingChatService();
            var panel = new ProjectChatPanel(chat);

            var prepared = await panel.PrepareProjectAsync(52987, "生命周期探针");
            return (prepared, projectId: panel.CurrentProjectIdForTest,
                    loads: panel.LoadStampForTest, markReads: chat.MarkReadRequests.ToArray());
        });

        Assert.True(observed.prepared);
        Assert.Equal(52987, observed.projectId);
        Assert.Equal(1, observed.loads);                        // 真的加载了
        Assert.Empty(observed.markReads);                       // 但一次都没标
    }

    [Fact(DisplayName = "TC-PCLIFE-05 MarkReadCurrentAsync 在已打开且有权时标一次")]
    public void MarkReadCurrent_MarksOpenProject()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new RecordingChatService();
            var panel = new ProjectChatPanel(chat);
            await panel.PrepareProjectAsync(52987, "生命周期探针");

            await panel.MarkReadCurrentAsync(52987);
            return chat.MarkReadRequests.ToArray();
        });

        Assert.Equal(new[] { 52987 }, observed);
    }

    [Fact(DisplayName = "TC-PCLIFE-08 标记已读只认「仍是当前项目」的 id：交叠的页签打开不得把新选中的项目标已读")]
    public void MarkReadCurrent_IgnoresProjectThatIsNotCurrent()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new RecordingChatService();
            var panel = new ProjectChatPanel(chat);
            await panel.PrepareProjectAsync(52987, "生命周期探针");

            // 模拟「切行与点页签交叠」：一个为**别的**项目发起的标记已读请求追了上来。
            // 52988 不必是真实项目——本用例断言的是控件**根本没向服务发出请求**
            // （RecordingChatService 在调 base 之前就记账），故与库里有几条消息无关。
            await panel.MarkReadCurrentAsync(52988);
            var afterStale = chat.MarkReadRequests.ToArray();

            await panel.MarkReadCurrentAsync(52987);   // 当前项目：照常标
            return (afterStale, after: chat.MarkReadRequests.ToArray());
        });

        // 会红的情形：MarkReadCurrentAsync 丢掉 `projectId != _projectId` 这一项守卫
        //（实测：去掉后这里变成 [52988]，即把用户从未点开的项目标成已读）。
        Assert.Empty(observed.afterStale);
        Assert.Equal(new[] { 52987 }, observed.after);
    }

    [Fact(DisplayName = "TC-PCLIFE-06 OpenProjectAsync 净语义不变：有权 → 标了已读")]
    public void OpenProject_StillMarksRead()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new RecordingChatService();
            var panel = new ProjectChatPanel(chat);

            await panel.OpenProjectAsync(52987, "生命周期探针");   // 编辑窗路径
            var afterFirst = chat.MarkReadRequests.Count;
            await panel.OpenProjectAsync(52987, "生命周期探针");   // 幂等命中
            return (afterFirst, afterSecond: chat.MarkReadRequests.Count);
        });

        // 有权 → 标一次
        Assert.Equal(1, observed.afterFirst);
        // 幂等命中（Prepare 返回 false）→ 不再标第二次，与拆分前的守卫语义一致
        Assert.Equal(1, observed.afterSecond);
    }

    [Fact(DisplayName = "TC-PCLIFE-07 无权项目的 PrepareProjectAsync 返回 false 且不标已读")]
    public void Prepare_NoPermission_ReturnsFalse()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var previous = Session.CurrentUser;
            try
            {
                // 内存对象、不落库，用真实项目号走**无权**分支。
                // ProjectChatAccess.CanAccess 的三道闸门都不放行：LoginName 为 null ≠ "admin"（无直通）；
                // 成员表里查 UserId = -1 必然没有行（EnsureMembersAsync 只收 id > 0 的项目关联人）。
                // 故这里否定它的是**成员表**这一道，与登录用户真实的 003 模块权限无关，结果确定。
                Session.CurrentUser = new SysUser { UserId = -1, Name = "无权探针" };

                var chat = new RecordingChatService();
                var panel = new ProjectChatPanel(chat);
                var prepared = await panel.PrepareProjectAsync(52987, "无权探针");
                return (prepared, markReads: chat.MarkReadRequests.Count);
            }
            finally { Session.CurrentUser = previous; }
        });

        // 无权 → 必须 false（Task 5 会把这个 bool 当作 chatOk 消费）
        Assert.False(observed.prepared);
        Assert.Equal(0, observed.markReads);
    }

    [Fact(DisplayName = "TC-PCLIFE-09 被取代的 prepare 不得入群：世代守卫的第一个检查点必须在入群之前")]
    public void Prepare_Superseded_DoesNotJoin()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new GatedChatService(ProjectA);
            var panel = new ProjectChatPanel(chat);

            // 1) 起一次对 A 的 prepare，把它按在 EnsureMembersAsync（真库查询）上 —— 这就是生产里的窗口：
            //    切行 A 挂在查询里，而宿主的另一条入口（点开群聊页签 / 关面板 / 再切行）又发起了一次。
            var superseded = panel.PrepareProjectAsync(ProjectA, "A");
            // 2) 用户改选 B：这次一路跑完（入群 + 渲染）。
            await panel.PrepareProjectAsync(ProjectB, "B");
            // 3) 放行 A 的续跑（这一步只是把它的续体排进 dispatcher 队列；`await` 才真的泵它）。
            chat.Release();
            var preparedSuperseded = await superseded;

            return (preparedSuperseded, intent: chat.CurrentProjectIdForTest);
        });

        // 主张 1：被取代的那次自报「已被更新的一次调用取代」（spec §7.1 的 Δ：返回 false 也包括这一种）。
        // 变异（实测）：两个检查点都删 → 变 True（它一路跑完）。
        Assert.False(observed.preparedSuperseded);
        // 主张 2：hub 的意图仍是 B —— 陈旧的那次从未向 `JoinProjectAsync` 请求过 A。
        // 变异（实测）：**只删第一个检查点**（第二个仍在）→ 变 52987：`JoinProjectAsync` 的第一行
        // `_currentProjectId = projectId` 已经把意图改成 A，而面板渲染的是 B —— 「面板显示 B、连接却在 A」，
        // 正是本分支要修的缺陷从页签/切行这扇门重新进来。第二个检查点在入群之后，挡不住这一行。
        Assert.Equal(ProjectB, observed.intent);
    }

    [Fact(DisplayName = "TC-PCLIFE-10 同项目重入不得杀掉在飞的那次：幂等早退必须在世代号自增之前")]
    public void Prepare_RedundantSameProject_DoesNotKillInFlight()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            // 期望值由另一个面板实例独立测得，不写死库里的条数（给探针项目发消息的用例会让它变）。
            // 角色分配要紧：**在飞的那个用有条数的项目**（当前库：A = 52987 有 2 条），先把 0 条的那个
            //（B = 52986）打开。
            // 理由：一次被丢弃的 prepare 在自增之前就已经跑过 `_messages.Clear()`，面板会停在**空**面板；
            // 若在飞的那个本身就是 0 条，「渲染过」与「清空后没再渲染」同值，主张 5 就恒真了（实测踩过）。
            var probe = new ProjectChatPanel(new ChatService(DeadServer));
            await probe.PrepareProjectAsync(ProjectA, "A");
            var expectedInFlight = probe.LoadedMessageCountForTest;

            var chat = new GatedChatService(ProjectA);
            var panel = new ProjectChatPanel(chat);

            // 先打开 B：这让 `_canChat` 为 true —— 幂等守卫第三个合取项要的前置。
            await panel.PrepareProjectAsync(ProjectB, "B");
            var loadedBefore = panel.LoadedMessageCountForTest;

            // A 在飞（停在 EnsureMembersAsync 上）：此刻 `_projectId`/`_openedProjectId` 已是 A
            //（都在 await 之前写），而 `_canChat` 还是上一步留下的 true。
            var inFlight = panel.PrepareProjectAsync(ProjectA, "A");
            var stampAfterStart = panel.LoadStampForTest;

            // 用户在 A 的加载期间又选了 A（同一行重复点选）。应当被幂等守卫**当场**吞掉。
            var redundant = panel.PrepareProjectAsync(ProjectA, "A");
            var redundantReturnedImmediately = redundant.IsCompleted;
            var stampAfterRedundant = panel.LoadStampForTest;

            chat.Release();
            var preparedInFlight = await inFlight;
            var redundantResult = await redundant;

            return (expectedInFlight, loadedBefore, stampAfterStart, stampAfterRedundant,
                    redundantReturnedImmediately, redundantResult, preparedInFlight,
                    intent: chat.CurrentProjectIdForTest,
                    loadedAfter: panel.LoadedMessageCountForTest);
        });

        // 主张 1：同项目重入**同步**返回（幂等守卫在第一个 await 之前，那条路径上没有 await）。
        // 变异（实测）：删掉幂等早退那一行 → 本用例变红，但**不是**红在这一行上：重入的那次也去 await
        // `EnsureMembersAsync`，闸门放行后两次真库查询撞在同一个 DbContext 上，lambda 里直接抛
        // InvalidOperationException（"A second operation was started on this context instance …"），
        // `RunOnSta` 原样抛出。即该变异的失败形态是**崩溃**（比断言更响），而不是返回 true。
        // 这一行钉的是「早退路径同步」这个取值本身（变异体里它为 false，但那次运行跑不到断言）。
        Assert.True(observed.redundantReturnedImmediately);
        // 主张 2：重入没有自增世代号 —— 即早退发生在 `var stamp = ++_loadStamp;` **之前**。
        // 变异（实测）：把 `var stamp = ++_loadStamp;` 挪到幂等守卫之前 → 红在本行（Expected: 2 / Actual: 3）。
        Assert.Equal(observed.stampAfterStart, observed.stampAfterRedundant);
        // 主张 3：在飞的那次没被杀掉，照常跑完。
        // 变异（实测）：同上（挪到守卫之前）→ 取值变 False（由一次只打值的诊断运行实测）。
        Assert.True(observed.preparedInFlight);
        // 主张 4：hub 的意图是在飞的那个项目 A。
        // 变异（实测）：同上 → 变 52986（A 从未入群，那个意图是先打开 B 时留下的）。
        Assert.Equal(ProjectA, observed.intent);
        // 主张 5：面板上渲染的是 A 的消息（2 条），而不是「清空后没再渲染」的空面板。
        // 变异（实测）：同上 → 变 0。注意缺陷形态是**空白群聊**而不是「停在旧项目」：
        // 被丢弃的那次在自增之前就已经 `_messages.Clear()` 过了。
        // 上面那行是这一项的前提（两者必须不等）—— 它自己也能失败（真库条数变了会红），
        // 但本次修复的任何变异都翻不动它，故它是前置、不是主张。
        Assert.NotEqual(observed.loadedBefore, observed.expectedInFlight);
        Assert.Equal(observed.expectedInFlight, observed.loadedAfter);
        // 主张 6：重入自报 false（幂等命中）。
        // 变异（实测）：把早退的 `return false;` 改成 `return true;` → **本行**变红
        //（Assert.False() Failure，Expected: False / Actual: True）。删掉整条早退则更早崩（见主张 1）。
        Assert.False(observed.redundantResult);
    }

    [Fact(DisplayName = "TC-PCLIFE-11 关面板后飞行中的 prepare 不得复活群组：CloseProjectAsync 也自增世代号")]
    public void Close_WhilePrepareInFlight_DoesNotResurrect()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var chat = new GatedChatService(ProjectA);
            var panel = new ProjectChatPanel(chat);

            var inFlight = panel.PrepareProjectAsync(ProjectA, "A");
            // 先 Release 再关：这是**最紧**的那种交叠 —— 续跑已经排在 dispatcher 队列里了。
            // 关闭仍然赢，因为它的 `_loadStamp++` 与 `_projectId = 0` 都同步跑在第一个 await 之前，
            // 而那一次 await（断线 → `LeaveProjectAsync` 同步返回）不会让出，故整段关闭不会被打断。
            chat.Release();
            await panel.CloseProjectAsync();
            var preparedInFlight = await inFlight;

            return (preparedInFlight, intent: chat.CurrentProjectIdForTest);
        });

        // 主张 1：关闭之后续跑的那次自报被取代。
        // 变异（实测）：删掉 `CloseProjectAsync` 里的 `_loadStamp++;` → 变 True（它一路跑到入群那一步）。
        Assert.False(observed.preparedInFlight);
        // 主张 2：hub 的意图仍是「无项目」—— 已释放的面板没有被重新入群。
        // 变异（实测）：同上 → 变 52987（`JoinProjectAsync(A)` 的第一行把意图改成 A：面板已关、连接却加入 A）。
        Assert.Equal(0, observed.intent);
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
}
