using QQCPA.Controls;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19 §5.2：生命周期从 Loaded/Unloaded 搬到显式方法。
/// 切页签不再 Leave 群组（Loaded/Unloaded 只订阅/退订 Manager 事件），窗口关闭才 Close。</summary>
[Collection("QQCPA Backend")]
public class ProjectChatPanelLifecycleTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(60);

    public ProjectChatPanelLifecycleTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-PCLIFE-01 Unloaded 不再退群（切页签不会断群组）")]
    public void Unloaded_DoesNotLeaveProject()
    {
        BackendSession.LoginAsTestUser();
        var leftWhenUnloaded = RunOnSta(async () =>
        {
            var panel = new ProjectChatPanel();
            await panel.OpenProjectAsync(52987, "生命周期探针");
            var joined = panel.CurrentProjectIdForTest;
            panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
            // 退群是异步 fire-and-forget，等一拍再读
            await Task.Delay(300);
            return (joined, panel.CurrentProjectIdForTest);
        });

        Assert.Equal(52987, leftWhenUnloaded.Item1);
        Assert.Equal(52987, leftWhenUnloaded.Item2);   // Unloaded 后仍停留在该项目
    }

    [Fact(DisplayName = "TC-PCLIFE-02 同项目二次 OpenProjectAsync 不清空已加载消息（幂等）")]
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

        Assert.Equal(counts.Item1, counts.Item3);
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
