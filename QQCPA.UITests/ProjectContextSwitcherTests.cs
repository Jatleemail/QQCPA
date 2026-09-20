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

        public async Task ActivateAsync(int projectId)
        {
            Calls.Add($"activate({projectId})");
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
        await rec.Entered.Task;
        var second = switcher.SelectAsync(202);

        rec.Gate.SetResult();
        await first;
        await second;

        // 串行性的判据放在**顺序**上，而不是「某时刻它还没开始」：
        // 若 RelayAsync 丢掉了 `await previous`，chain2 的泵不再等 chain1，会在 _current 仍是 0 时抢跑，
        // 于是 `from == 0` → 不发 deactivate，记录变成 ["activate(101)", "activate(202)"]，与期望序列不同。
        // 反之，真正串行的实现序列是确定的：deactivate(101) 必然出现在 activate(202) 之前。
        // 保留一句实话：本用例对该变异的检出**不是 100%**——它要求 chain2 的泵在 chain1 完成前被调度到；
        // 若被排到其后，它会读到 _current == 101，补出的序列与正确实现一字不差（该调度下两者行为等价），
        // 任何断言都判不出来。实测检出率约 6/10（详见 task-4-report.md）。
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
}
