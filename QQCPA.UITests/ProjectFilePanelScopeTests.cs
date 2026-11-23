using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Threading;
using QQCPA.Controls;
using Xunit;

namespace QQCPA.UITests;

/// <summary>ProjectFilePanel 的限定根（ScopeRoot）直测：报告窗口的“报告文件管理”
/// 必须只在“历史文件/报告信息 # {ReportId}”这棵树里浏览，返回上级/面包屑都出不去。
/// 前置：FileServer 在线（LoadAsync 拉清单）。</summary>
[Collection("QQCPA Backend")]
public sealed class ProjectFilePanelScopeTests
{
    private const int ProjectId = 52987;
    private const string ProbeReportFolder = "历史文件/报告信息 # 999999";
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(120);
    private static readonly string ProjectRoot =
        Path.Combine(@"C:\QQCPA_ProjectFiles", ProjectId.ToString());
    private static readonly string ScopeRootAbs =
        Path.Combine(ProjectRoot, "历史文件", "报告信息 # 999999");

    [Fact(DisplayName = "TC-PFSCOPE-01 限定根：面包屑从报告文件夹开始，返回上级不能越过它")]
    public void ScopeRoot_ClampsNavigation()
    {
        // 经上传/mkdir 端点造数据（清单读 COS；本地副本由双写生成）
        ServerProbeFiles.UploadAsync("projectfiles", ProjectId,
            $"{ProbeReportFolder}/scope_inside_probe.txt", "x"u8.ToArray()).GetAwaiter().GetResult();
        ServerProbeFiles.MkdirAsync("projectfiles", ProjectId, $"{ProbeReportFolder}/sub")
            .GetAwaiter().GetResult();
        ServerProbeFiles.UploadAsync("projectfiles", ProjectId, "scope_outside_probe.txt", "x"u8.ToArray())
            .GetAwaiter().GetResult();

        try
        {
            var s = RunOnSta(async () =>
            {
                TestConfigBootstrap.Ensure();
                ChatUploadManagerTests.RequireNoAppProcess();

                var panel = new ProjectFilePanel
                {
                    ScopeRoot = ProbeReportFolder,
                    CanManageResolver = () => true
                };
                await panel.LoadAsync(ProjectId);

                var crumb = (ItemsControl)panel.FindName("Breadcrumb");
                var up = (Button)panel.FindName("UpBtn");

                var atScopeRoot = (
                    Count: crumb.Items.Count,
                    Top: CrumbLabel(crumb, 0),
                    Up: up.IsEnabled,
                    HasInside: Names(panel).Contains("scope_inside_probe.txt"),
                    HasOutside: Names(panel).Contains("scope_outside_probe.txt"));

                await panel.NavigateToPathAsync(ProbeReportFolder + "/sub");
                var inSub = (Count: crumb.Items.Count, Up: up.IsEnabled);

                await panel.GoUpAsync();
                var backAtRoot = (Count: crumb.Items.Count, Top: CrumbLabel(crumb, 0), Up: up.IsEnabled);

                // 再点一次“返回上级”不能跑到项目根
                await panel.GoUpAsync();
                var stillAtRoot = (Count: crumb.Items.Count, Top: CrumbLabel(crumb, 0));

                // 外部传越界路径 → 落回限定根
                await panel.NavigateToPathAsync("");
                var clamped = (Count: crumb.Items.Count, Top: CrumbLabel(crumb, 0));

                return (atScopeRoot, inSub, backAtRoot, stillAtRoot, clamped);
            });

            Assert.Equal(1, s.atScopeRoot.Count);
            Assert.Equal("报告信息 # 999999", s.atScopeRoot.Top);
            Assert.False(s.atScopeRoot.Up, "限定根那一层不应能返回上级");
            Assert.True(s.atScopeRoot.HasInside, "报告文件夹内的文件应可见");
            Assert.False(s.atScopeRoot.HasOutside, "项目根的文件不应出现在报告面板");

            Assert.Equal(2, s.inSub.Count);
            Assert.True(s.inSub.Up, "子文件夹里应可返回上级");

            Assert.Equal(1, s.backAtRoot.Count);
            Assert.Equal("报告信息 # 999999", s.backAtRoot.Top);
            Assert.False(s.backAtRoot.Up);

            Assert.Equal(1, s.stillAtRoot.Count);
            Assert.Equal("报告信息 # 999999", s.stillAtRoot.Top);

            Assert.Equal(1, s.clamped.Count);
            Assert.Equal("报告信息 # 999999", s.clamped.Top);
        }
        finally
        {
            try { Directory.Delete(Path.Combine(ProjectRoot, "历史文件", "报告信息 # 999999"), true); } catch { }
            try { File.Delete(Path.Combine(ProjectRoot, "scope_outside_probe.txt")); } catch { }
            ServerProbeFiles.CleanupCos("projectfiles", ProjectId, ProbeReportFolder);
            ServerProbeFiles.CleanupCos("projectfiles", ProjectId, "scope_outside_probe.txt");
        }
    }

    private static string CrumbLabel(ItemsControl crumb, int index)
    {
        if (crumb.Items.Count <= index) return "";
        var item = crumb.Items[index];
        var prop = item.GetType().GetProperty("Label", BindingFlags.Public | BindingFlags.Instance);
        return prop?.GetValue(item)?.ToString() ?? "";
    }

    private static List<string> Names(ProjectFilePanel panel)
    {
        var grid = (DevExpress.Xpf.Grid.GridControl)panel.FindName("FileGrid");
        return ((IEnumerable)grid.ItemsSource!).Cast<FilePanelItemVm>()
            .Select(x => x.Name).ToList();
    }

    /// <summary>STA 线程 + DispatcherSynchronizationContext + DispatcherFrame 泵
    /// （与 ProjectFilePanelRenderTests 同构：面板的 await 需要消息泵）。</summary>
    private static T RunOnSta<T>(Func<Task<T>> action)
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
                _ = task.ContinueWith(_ => frame.Continue = false,
                    CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                if (!task.IsCompleted)
                    Dispatcher.PushFrame(frame);

                result = task.GetAwaiter().GetResult();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();

        if (!done.Wait(StaTimeout))
            throw new TimeoutException("STA 测试线程超时");
        if (error != null) throw new Exception("STA 测试线程异常", error);
        return result;
    }
}
