using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19B §6.3 / TC-PSWITCH-*：切项目调度的四条语义。
/// 纯类，无 WPF、无数据库，故直测；不标 Backend collection。</summary>
public class ProjectContextSwitcherTests
{
    /// <summary>记录调用顺序；activate 可被要求「卡住」以制造飞行中的窗口。</summary>
    private sealed class Recorder
    {
        public List<string> Calls { get; } = new();
        public TaskCompletionSource? Gate { get; set; }

        /// <summary>activate 一被**进入**就置位：用它替代 Task.Delay 同步，去掉整份用例对线程池调度的墙钟假设。
        /// 用 TrySetResult 而非 SetResult —— 飞行窗口结束后还会有 activate（如 TC-03 的 404），二次置位不该抛。</summary>
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>故障注入：第 N 次 activate 一进入就抛（1 = 首次）。0 = 不抛（默认）。
        /// 用于 TC-PSWITCH-08：宿主侧的 activate 是 `ProjectRightColumn.SelectProjectAsync`，
        /// 其内部的 `_hub.InvokeAsync` 无 try/catch，抛异常是真实路径而非构造。</summary>
        public int ThrowOnActivateNumber { get; set; }
        private int _activateCount;

        public async Task ActivateAsync(int projectId)
        {
            Calls.Add($"activate({projectId})");
            if (++_activateCount == ThrowOnActivateNumber)
                throw new InvalidOperationException("activate 故障注入");
            Entered.TrySetResult();
            if (Gate != null) await Gate.Task;
        }

        public Task DeactivateAsync(int projectId)
        {
            Calls.Add($"deactivate({projectId})");
            return Task.CompletedTask;
        }
    }

    [Fact(DisplayName = "TC-PSWITCH-01 顺序：先离开旧项目，再激活新项目")]
    public async Task Switch_DeactivatesBeforeActivating()
    {
        var rec = new Recorder();
        var switcher = new ProjectContextSwitcher(rec.ActivateAsync, rec.DeactivateAsync);

        await switcher.SelectAsync(101);
        await switcher.SelectAsync(202);

        Assert.Equal(new[] { "activate(101)", "deactivate(101)", "activate(202)" }, rec.Calls);
        Assert.Equal(202, switcher.CurrentProjectId);
    }

    [Fact(DisplayName = "TC-PSWITCH-02 同项目去重：连选三次只激活一次")]
    public async Task SameProject_ActivatedOnce()
    {
        var rec = new Recorder();
        var switcher = new ProjectContextSwitcher(rec.ActivateAsync, rec.DeactivateAsync);

        await switcher.SelectAsync(101);
        await switcher.SelectAsync(101);
        await switcher.SelectAsync(101);

        Assert.Equal(new[] { "activate(101)" }, rec.Calls);
        Assert.Equal(101, switcher.CurrentProjectId);
    }

    [Fact(DisplayName = "TC-PSWITCH-03 末次胜 + 合并：飞行中连来 B/C/D 只多落一次激活，且落的是 D")]
    public async Task RapidSelects_CoalesceToLast()
    {
        var rec = new Recorder();
        var switcher = new ProjectContextSwitcher(rec.ActivateAsync, rec.DeactivateAsync);

        rec.Gate = new TaskCompletionSource();          // 让 activate(101) 卡住
        var first = switcher.SelectAsync(101);
        await rec.Entered.Task;                          // 确保 101 已在飞
        Assert.Equal(new[] { "activate(101)" }, rec.Calls);

        _ = switcher.SelectAsync(202);                   // B、C、D 都在飞行中到来
        _ = switcher.SelectAsync(303);
        var last = switcher.SelectAsync(404);

        rec.Gate.SetResult();                            // 放行
        await first;
        await last;

        // 101 一次、404 一次；202/303 被合并掉（这正是「方向键扫 10 行只落 1 次加载」）
        Assert.Equal(new[] { "activate(101)", "deactivate(101)", "activate(404)" }, rec.Calls);
        Assert.Equal(404, switcher.CurrentProjectId);
    }

    [Fact(DisplayName = "TC-PSWITCH-04 严格串行：同一时刻只有一个 activate 在飞")]
    public async Task NeverOverlaps()
    {
        var rec = new Recorder();
        var switcher = new ProjectContextSwitcher(rec.ActivateAsync, rec.DeactivateAsync);

        rec.Gate = new TaskCompletionSource();
        var first = switcher.SelectAsync(101);
        await rec.Entered.Task;                     // 前置：activate(101) 已进入且卡在门上，故 _current 仍是 0
        var second = switcher.SelectAsync(202);

        // 无时钟的调度排空：串行实现下 chain2 的泵被 `await previous` 挡住，让出多少拍都不新增记录；
        // 非串行实现下它正好在这段时间里抢跑，被下面的负向断言逮住。
        for (int i = 0; i < 8; i++) await Task.Yield();

        // 负向判据：101 还卡在门上，202 的 activate 绝不许已经开始。
        // 覆盖关系要说清：`Calls` 是只追加的，下面那条**有序序列**断言（含 deactivate(101) 与
        // activate(202)）是这条的**超集**——它单独存在时序列断言同样会红。故本断言唯一独有的性质
        // 只是**更早失败**（在这一拍就能定位「抢跑了」，不用等放行后看整条序列）。
        // 实话：检出率**不是 100%**，实测 19/20（本用例单跑 20 次，1 次漏检）。
        // 漏检**不是假绿**——按机制（属我的机制解释，**非**实测所得）：漏检对应 chain2 的泵被排到
        // chain1 写完 `_current = 101` 之后才跑的调度，此时它会读到 _current == 101 并补出
        // deactivate(101)/activate(202)，调用序列与正确实现一字不差，即该调度下变异体与正确实现
        // 行为等价，本就判别不了。
        // 根因：检出「不再等待前序」的变异只能靠它抢跑，而抢跑与否取决于调度——门控窗口方案下
        // 不存在确定性判据（除非引入墙钟，本项目明确不引）。故这里的取舍是**明知**放弃 100% 检出
        // 来换取「不引墙钟」。
        Assert.Equal(new[] { "activate(101)" }, rec.Calls);

        rec.Gate.SetResult();
        await first;
        await second;

        // 放行后的顺序断言：一为复钉「先离旧、再激新」的顺序语义；二为兜住「排空结束 → 放行」
        // 之间那一小段窗口——chain2 的泵若恰好落在其中，上面的负向断言已放行，这里仍能判红。
        Assert.Equal(new[] { "activate(101)", "deactivate(101)", "activate(202)" }, rec.Calls);
        Assert.Equal(202, switcher.CurrentProjectId);
    }

    [Fact(DisplayName = "TC-PSWITCH-05 CloseAsync：离开当前项目并把当前置 0")]
    public async Task Close_DeactivatesAndClears()
    {
        var rec = new Recorder();
        var switcher = new ProjectContextSwitcher(rec.ActivateAsync, rec.DeactivateAsync);
        await switcher.SelectAsync(101);

        await switcher.CloseAsync();

        Assert.Equal(0, switcher.CurrentProjectId);
        Assert.Equal(new[] { "activate(101)", "deactivate(101)" }, rec.Calls);
    }

    [Fact(DisplayName = "TC-PSWITCH-06 未选任何项目时 CloseAsync 是空操作")]
    public async Task Close_WhenNothingSelected_IsNoOp()
    {
        var rec = new Recorder();
        var switcher = new ProjectContextSwitcher(rec.ActivateAsync, rec.DeactivateAsync);

        await switcher.CloseAsync();

        Assert.Empty(rec.Calls);
        Assert.Equal(0, switcher.CurrentProjectId);
    }

    [Fact(DisplayName = "TC-PSWITCH-07 重选「已在飞行中的」项目不得产生多余的退/激对")]
    public async Task ReselectInFlightProject_NoExtraPair()
    {
        var rec = new Recorder();
        var switcher = new ProjectContextSwitcher(rec.ActivateAsync, rec.DeactivateAsync);

        rec.Gate = new TaskCompletionSource();
        var first = switcher.SelectAsync(101);
        await rec.Entered.Task;                     // 101 已在飞
        Assert.Equal(new[] { "activate(101)" }, rec.Calls);

        // 同一个项目再选一次：此时 _desired == 101 但 _current == 0，
        // 故 SelectAsync 的去重**不**生效（它要求两者都等于 projectId），会追加一条链。
        // 这条链的泵必须被 `if (target == from) return;` 拦下——
        // 那是本场景唯一的防线（_dirty 管不了它）。
        var second = switcher.SelectAsync(101);

        rec.Gate.SetResult();
        await first;
        await second;

        // 若泵的守卫被删，这里会多出 deactivate(101)/activate(101) 一对
        Assert.Equal(new[] { "activate(101)" }, rec.Calls);
        Assert.Equal(101, switcher.CurrentProjectId);
    }

    [Fact(DisplayName = "TC-PSWITCH-08 activate 抛异常：异常浮出，但切换器不得被永久毒死")]
    public async Task ActivateFaults_SurfacesOnce_ThenSwitcherStillWorks()
    {
        var rec = new Recorder { ThrowOnActivateNumber = 1 };
        var switcher = new ProjectContextSwitcher(rec.ActivateAsync, rec.DeactivateAsync);

        // 第一次：异常必须浮出（宿主据此吞进 Debug.WriteLine，spec §8）。
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => switcher.SelectAsync(101));
        Assert.Equal("activate 故障注入", ex.Message);
        Assert.Equal(new[] { "activate(101)" }, rec.Calls);

        // 第二次（关键）：链已在上面故障过。若 RelayAsync 的 `await previous` 不吞前序故障，
        // 新链会在 `await previous` 处**同步**抛，泵从此再也跑不到 —— 切换器变成一次性的，
        // 列表页右列永久不响应选行、CloseAsync 再也退不了群。
        await switcher.SelectAsync(202);

        Assert.Equal(new[] { "activate(101)", "activate(202)" }, rec.Calls);
        Assert.Equal(202, switcher.CurrentProjectId);
    }
}
