using System;
using System.Threading.Tasks;

namespace QQCPA.Services;

/// <summary>项目上下文切换器（spec 2026-09-19B §6.3）：严格串行 + 末次胜 + 同项目去重。
///
/// 纯类，零 WPF 依赖：宿主注入 activate/deactivate，故可直测。
///
/// **线程约束（spec §4.5）**：本类刻意用「await 前序 → 让出一拍 → 续跑」的接力方式，
/// 且**不加** ConfigureAwait(false)。宿主在 UI 线程调用 SelectAsync 时，
/// `await previous`（已完成）与 `await Task.Yield()` 都会捕获调用方的
/// DispatcherSynchronizationContext，于是整条链留在 UI 线程——activate 里改绑定到 UI 的
/// ObservableCollection 才合法。若改成 ContinueWith(..., TaskScheduler.Default)，
/// 泵会在线程池上开跑并丢掉 UI 上下文，activate 随即抛 NotSupportedException。</summary>
public sealed class ProjectContextSwitcher
{
    private readonly Func<int, Task> _activate;
    private readonly Func<int, Task> _deactivate;
    private readonly object _gate = new();

    private Task _chain = Task.CompletedTask;
    private int _desired;      // 期望所在的项目；0 = 无
    private int _current;      // 已生效的项目；0 = 无
    private bool _dirty;       // 是否有尚未被泵消费的期望

    public ProjectContextSwitcher(Func<int, Task> activate, Func<int, Task> deactivate)
    {
        _activate = activate ?? throw new ArgumentNullException(nameof(activate));
        _deactivate = deactivate ?? throw new ArgumentNullException(nameof(deactivate));
    }

    /// <summary>已生效的项目（0 = 无）。</summary>
    public int CurrentProjectId { get { lock (_gate) return _current; } }

    /// <summary>请求切到 projectId（0 = 关闭）。同项目已生效则直接返回；
    /// 飞行中到来的请求互相覆盖而不排队，故连点 N 次只多落一次激活。</summary>
    public Task SelectAsync(int projectId)
    {
        Task chain;
        lock (_gate)
        {
            if (projectId == _desired && projectId == _current) return Task.CompletedTask;
            _desired = projectId;
            _dirty = true;
            chain = _chain = RelayAsync(_chain);
        }
        return chain;
    }

    /// <summary>关闭：切到「无项目」。</summary>
    public Task CloseAsync() => SelectAsync(0);

    private async Task RelayAsync(Task previous)
    {
        await previous;      // 严格串行：同一时刻只有一个泵在跑
        // 刻意让出一拍：避免在 SelectAsync 的锁内同步续跑，从而杜绝
        // activate 重入 SelectAsync 时把新链覆盖掉的窗口；也保证 _chain 已赋值。
        await Task.Yield();
        await PumpAsync();
    }

    private async Task PumpAsync()
    {
        int target;
        lock (_gate)
        {
            if (!_dirty) return;     // 同一批请求已被前一个泵消费掉
            _dirty = false;
            target = _desired;
        }

        int from;
        lock (_gate) from = _current;
        if (target == from) return;

        if (from != 0) await _deactivate(from);      // 顺序：先离开旧项目
        if (target != 0) await _activate(target);    // 再激活新项目

        lock (_gate) _current = target;
    }
}
