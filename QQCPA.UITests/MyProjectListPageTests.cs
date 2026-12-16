using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Views.PersonalManagement;
using QQCPA.Views.ProjectManagement;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 「我的项目」列表页（设计 2026-12-16 §3）：
/// - 行构造复用 ProjectListPage 同款 ProjectListRow（状态流程优先/名称查字典）；
/// - 列集合与项目列表同款 9 列（无批量删除勾选列、无「报告修改」列）；
/// - 双击/名称格点击经 ProjectWindowLauncher 打开项目窗（编辑权限由 ProjectWindow 内部既有逻辑判定）。
///
/// in-proc STA 直测（模式同 ProjectListPageOpenWindowTests）：登录 liujw（UserID=211，
/// 真实库里有数千条 SalesUserID/PMUserID=211 的项目），不触网、不真开 ProjectWindow（注入桩）。
/// </summary>
[Collection("QQCPA Backend")]
public class MyProjectListPageTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(90);
    private readonly ITestOutputHelper _out;

    public MyProjectListPageTests(ITestOutputHelper output) => _out = output;

    private static readonly string[] ExpectedHeaders =
    {
        "状态", "项目编号", "项目名称", "业务人员", "服务类型",
        "子服务类型", "开始日期", "项目经理", "项目助理"
    };

    [Fact(DisplayName = "TC-MYPROJ-01 我的项目：加载当前用户相关项目且行字段满足 Sales/Pm 归属")]
    public void TC_MYPROJ_01_LoadsOnlyCurrentUserProjects()
    {
        var user = BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var page = new MyProjectListPage();
            var grid = page.GridControlForTest;
            for (var i = 0; i < 300 && grid.ItemsSource is null; i++)
                await Task.Delay(50);

            var rows = (grid.ItemsSource as IEnumerable<ProjectListRow>)?.ToList();
            return (rowCount: rows?.Count ?? -1,
                    allMatch: rows?.All(r => r.SalesUserId == user.UserId || r.PmuserId == user.UserId) ?? false,
                    firstStatusText: rows?.FirstOrDefault()?.StatusText);
        });

        _out.WriteLine($"用户 {user.Name}({user.UserId}) 我的项目行数={observed.rowCount}；" +
                       $"全部归属当前用户={observed.allMatch}；首行状态文本={observed.firstStatusText}");
        Assert.True(observed.rowCount > 0, "liujw 的我的项目列表不应为空");
        Assert.True(observed.allMatch, "每行都应满足 SalesUserId==当前用户 || PmuserId==当前用户");
    }

    [Fact(DisplayName = "TC-MYPROJ-02 我的项目：列与项目列表同款 9 列且顺序一致")]
    public void TC_MYPROJ_02_ColumnsMatchProjectList()
    {
        BackendSession.LoginAsTestUser();
        var headers = RunOnSta(async () =>
        {
            var page = new MyProjectListPage();
            await Task.Delay(100);
            return page.GridControlForTest.Columns
                .Select(c => c.Header?.ToString() ?? "")
                .ToList();
        });

        _out.WriteLine("我的项目列：" + string.Join(" | ", headers));
        Assert.Equal(ExpectedHeaders, headers);
    }

    [Fact(DisplayName = "TC-MYPROJ-03 我的项目：OpenFocusedProject 经 Launcher 打开焦点行对应的 ProjBaseInfo")]
    public void TC_MYPROJ_03_OpenFocusedProject_LaunchesProjectWindow()
    {
        BackendSession.LoginAsTestUser();
        var openedProjects = new List<int>();

        var observed = RunOnSta(async () =>
        {
            var page = new MyProjectListPage();
            var grid = page.GridControlForTest;
            for (var i = 0; i < 300 && grid.ItemsSource is null; i++)
                await Task.Delay(50);
            if (grid.ItemsSource is not IEnumerable<ProjectListRow> source)
                throw new InvalidOperationException("LoadData 未在 15 秒内落地");

            var rows = source.ToList();
            var target = rows[0];

            var window = new Window { Width = 1400, Height = 800, ShowActivated = false, Content = page };
            window.Show();
            try
            {
                await Task.Delay(1200);
                grid.View.FocusedRowHandle = grid.GetRowHandleByListIndex(0);
                await Task.Delay(300);

                using (new LauncherScope(
                    begin: (o, s) => () => { },
                    create: (o, p) => { openedProjects.Add(p?.ProjectId ?? 0); return StubWindow(); }))
                {
                    page.OpenFocusedProject();
                }
                return target.ProjectId;
            }
            finally { window.Close(); }
        });

        _out.WriteLine($"焦点行项目ID={observed}，开窗记录={string.Join(",", openedProjects)}");
        Assert.Equal(new[] { observed }, openedProjects);
    }

    [Fact(DisplayName = "TC-MYPROJ-04 并发两次加载不炸（每次独立 DbContext），最终 ItemsSource 有数据")]
    public void TC_MYPROJ_04_ConcurrentLoadsDoNotCrash()
    {
        BackendSession.LoginAsTestUser();
        var rowCount = RunOnSta(async () =>
        {
            var page = new MyProjectListPage();
            var t1 = page.LoadDataAsync();
            var t2 = page.LoadDataAsync();
            await Task.WhenAll(t1, t2);
            var grid = page.GridControlForTest;
            for (var i = 0; i < 100 && grid.ItemsSource is null; i++)
                await Task.Delay(50);
            return (grid.ItemsSource as IEnumerable<ProjectListRow>)?.Count() ?? -1;
        });

        _out.WriteLine($"并发加载后行数={rowCount}");
        Assert.True(rowCount > 0);
    }

    #region 测试脚手架（同 ProjectListPageOpenWindowTests）

    private sealed class LauncherScope : IDisposable
    {
        private readonly Func<Window?, string, Action> _begin;
        private readonly Func<Window?, ProjBaseInfo?, Window> _create;

        public LauncherScope(Func<Window?, string, Action> begin, Func<Window?, ProjBaseInfo?, Window> create)
        {
            _begin = ProjectWindowLauncher.BeginWaitOverlay;
            _create = ProjectWindowLauncher.CreateWindow;
            ProjectWindowLauncher.BeginWaitOverlay = begin;
            ProjectWindowLauncher.CreateWindow = create;
        }

        public void Dispose()
        {
            ProjectWindowLauncher.BeginWaitOverlay = _begin;
            ProjectWindowLauncher.CreateWindow = _create;
        }
    }

    private static Window StubWindow()
    {
        var w = new Window { Width = 200, Height = 150, ShowActivated = false };
        w.Loaded += (_, _) => w.Dispatcher.BeginInvoke(new Action(() => w.Close()),
            DispatcherPriority.Background);
        return w;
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
