using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using QQCPA.Controls;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>ProjectFilePanel 渲染直测：STA 线程构造面板走公开真实路径。
/// 前置：FileServer 在线（LoadAsync 拉清单）、无 QQCPA.exe 在跑（面板含 Manager 事件与探针任务行）。</summary>
[Collection("QQCPA Backend")]
public class ProjectFilePanelRenderTests
{
    private const int ProjectId = 52987;
    private const string ProbePrefix = "PanelPfProbe";
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);
    private static readonly string FilesRoot = @"C:\QQCPA_ProjectFiles";

    private readonly ITestOutputHelper _out;
    public ProjectFilePanelRenderTests(ITestOutputHelper output)
    {
        _out = output;
        ChatUploadManagerTests.RequireNoAppProcess();
    }

    private static void RequireServer()
    {
        using var http = new HttpClient { BaseAddress = new Uri("http://localhost:5000") };
        var resp = http.GetAsync("/healthz").GetAwaiter().GetResult();
        Assert.True(resp.IsSuccessStatusCode, "FileServer 未在线：先启动 QQCPA.FileServer");
    }

    // ---- 断言 1：默认态 ----

    [Fact(DisplayName = "TC-PFPANEL-01 默认态：进度区折叠、面包屑=项目根、AllowDrop 已开")]
    public void Default_State()
    {
        var s = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            var panel = new ProjectFilePanel();
            return new DefaultState(
                Vis(panel, "UploadPanel"), Vis(panel, "DownloadPanel"),
                ((ItemsControl)panel.FindName("Breadcrumb")).Items.Count,
                ((Button)panel.FindName("UpBtn")).IsEnabled,
                panel.AllowDrop);
        });
        Assert.Multiple(() =>
        {
            Assert.Equal(Visibility.Collapsed, s.UploadPanel);
            Assert.Equal(Visibility.Collapsed, s.DownloadPanel);
            Assert.Equal(1, s.CrumbCount);      // 只有「项目根」
            Assert.False(s.UpEnabled);          // 根层无上级
            Assert.True(s.AllowDrop);
        });
    }

    // ---- 断言 2：清单渲染（真 HTTP） ----

    [Fact(DisplayName = "TC-PFPANEL-02 LoadAsync 后服务端文件出现在网格（含子文件夹折叠）")]
    public void LoadAsync_ListsServerFiles()
    {
        RequireServer();
        // 经上传端点造数据（清单读 COS；本地副本由双写生成）
        ServerProbeFiles.UploadAsync("projectfiles", ProjectId, $"{ProbePrefix}/sub/probe.txt", "x"u8.ToArray())
            .GetAwaiter().GetResult();
        try
        {
            var s = RunOnSta(async () =>
            {
                TestConfigBootstrap.Ensure();
                var panel = new ProjectFilePanel { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                var items = (System.Collections.ObjectModel.ObservableCollection<FilePanelItemVm>)
                    ((DevExpress.Xpf.Grid.GridControl)panel.FindName("FileGrid")).ItemsSource!;
                var folder = items.FirstOrDefault(x => x.Name == ProbePrefix);
                return new ListingState(folder != null, folder?.IsFolder ?? false,
                    Vis(panel, "UploadPanel"));
            });
            Assert.Multiple(() =>
            {
                Assert.True(s.Found, "根层未出现服务端文件夹");
                Assert.True(s.IsFolder);
                Assert.Equal(Visibility.Collapsed, s.UploadPanel);
            });
        }
        finally
        {
            try { Directory.Delete(Path.Combine(FilesRoot, ProjectId.ToString(), ProbePrefix), true); } catch { }
            ServerProbeFiles.CleanupCos("projectfiles", ProjectId, ProbePrefix);
        }
    }

    // ---- 断言 3：权限门控（下载/删除与选中行相关，不在此断言初始态） ----

    [Fact(DisplayName = "TC-PFPANEL-03 无权限：上传/删除禁用、刷新可用；ShowNotSavedHint 只读")]
    public void NoPermission_ButtonsDisabled()
    {
        RequireServer();
        var s = RunOnSta(async () =>
        {
            TestConfigBootstrap.Ensure();
            var panel = new ProjectFilePanel { CanManageResolver = () => false };
            await panel.LoadAsync(ProjectId);
            var perm = new PermState(
                En(panel, "UploadFileBtn"), En(panel, "UploadFolderBtn"),
                En(panel, "DeleteBtn"), En(panel, "RefreshBtn"), En(panel, "DownloadBtn"));

            panel.ShowNotSavedHint();
            var hint = (TextBlock)panel.FindName("EmptyHint");
            return new Both(perm, new NotSavedState(
                En(panel, "UploadFileBtn"), En(panel, "DeleteBtn"),
                hint.Visibility, hint.Text));
        });
        Assert.Multiple(() =>
        {
            Assert.False(s.Perm.UploadFile);
            Assert.False(s.Perm.UploadFolder);
            Assert.False(s.Perm.Delete);
            Assert.True(s.Perm.Refresh);
            Assert.False(s.NotSaved.UploadFile);
            Assert.False(s.NotSaved.Delete);
            Assert.Equal(Visibility.Visible, s.NotSaved.HintVis);
            Assert.Contains("保存", s.NotSaved.HintText);
        });
    }

    // ---- 断言 4：任务域过滤（文件管理域任务进进度区，聊天域不进） ----

    [Fact(DisplayName = "TC-PFPANEL-04 文件管理域任务驱动进度区；聊天域任务不进面板")]
    public void DomainFilter_OnlyProjectFilesTasksRender()
    {
        BackendSession.LoginAsTestUser();
        SeedTask((int)UploadTaskDomain.ProjectFiles, UploadTaskStatus.Uploading, ProbePrefix + "PF");
        SeedTask((int)UploadTaskDomain.Chat, UploadTaskStatus.Uploading, ProbePrefix + "Chat");
        try
        {
            var s = RunOnSta(async () =>
            {
                TestConfigBootstrap.Ensure();
                var panel = new ProjectFilePanel { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                return new TaskRenderState(
                    Vis(panel, "UploadPanel"),
                    ((TextBlock)panel.FindName("UploadText")).Text);
            });
            Assert.Multiple(() =>
            {
                Assert.Equal(Visibility.Visible, s.UploadPanel);
                Assert.Contains(ProbePrefix + "PF", s.Text);      // 选中文件管理域任务
                Assert.DoesNotContain(ProbePrefix + "Chat", s.Text);
            });
        }
        finally { CleanupProbe(); }
    }

    // ---- 断言 5：订阅随加载生命周期（聊天面板踩过的坑，同规复核） ----

    [Fact(DisplayName = "TC-PFPANEL-05 订阅随生命周期：Loaded 挂接一次、Unloaded 解绑、重复加载不累积")]
    public void Subscriptions_FollowLoadLifecycle()
    {
        var state = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            int before = SubscriberCount("ProgressChanged");
            int peak = before, afterCtor = -1, afterLoad = -1, afterDoubleLoad = -1, afterUnload = -1;

            for (var i = 0; i < 5; i++)
            {
                var panel = new ProjectFilePanel();
                var ctor = SubscriberCount("ProgressChanged");
                if (i == 0) afterCtor = ctor;
                peak = Math.Max(peak, ctor);

                panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                if (i == 0) afterLoad = SubscriberCount("ProgressChanged");
                peak = Math.Max(peak, SubscriberCount("ProgressChanged"));

                panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));   // 重复 Loaded 幂等
                if (i == 0) afterDoubleLoad = SubscriberCount("ProgressChanged");
                peak = Math.Max(peak, SubscriberCount("ProgressChanged"));

                panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
                if (i == 0) afterUnload = SubscriberCount("ProgressChanged");
            }
            return new SubState(before, afterCtor, afterLoad, afterDoubleLoad, afterUnload, peak,
                SubscriberCount("ProgressChanged"));
        });

        Assert.Multiple(() =>
        {
            Assert.Equal(state.Before, state.AfterCtor);
            Assert.Equal(state.Before + 1, state.AfterLoad);
            Assert.Equal(state.Before + 1, state.AfterDoubleLoad);
            Assert.Equal(state.Before, state.AfterUnload);
            Assert.Equal(state.Before + 1, state.Peak);
            Assert.Equal(state.Before, state.Final);
        });
    }

    // ---- 断言 6：列结构（上传用户列紧随来源列） ----

    [Fact(DisplayName = "TC-PFPANEL-06 列结构：来源右侧紧跟「上传用户」列")]
    public void UploaderColumn_FollowsSource()
    {
        // 只构面板、不 LoadAsync：列结构是 XAML 声明事实，无需 FileServer
        var cols = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            var grid = (DevExpress.Xpf.Grid.GridControl)new ProjectFilePanel().FindName("FileGrid");
            return grid.Columns.Select(c => $"{c.FieldName}={c.Header}").ToArray();
        });

        Assert.Equal(new[]
        {
            "Name=名称", "SourceLabel=来源", "UploaderName=上传用户", "SizeText=大小", "MtimeText=时间",
        }, cols);
    }

    [Fact(DisplayName = "TC-PFPANEL-07 空目录显示；NavigateToPathAsync 下钻到指定路径")]
    public void EmptyFolder_Visible_And_NavigateToPath()
    {
        RequireServer();
        var prefix = $"PfEmpty-{Guid.NewGuid():N}";
        const string reportFolder = "报告信息 # 1";
        ServerProbeFiles.MkdirAsync("projectfiles", ProjectId, $"{prefix}/{reportFolder}")
            .GetAwaiter().GetResult();
        try
        {
            var s = RunOnSta(async () =>
            {
                TestConfigBootstrap.Ensure();
                var panel = new ProjectFilePanel { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                var items = (System.Collections.ObjectModel.ObservableCollection<FilePanelItemVm>)
                    ((DevExpress.Xpf.Grid.GridControl)panel.FindName("FileGrid")).ItemsSource!;
                var folder = items.FirstOrDefault(x => x.Name == prefix && x.IsFolder);

                await panel.NavigateToPathAsync($"{prefix}/{reportFolder}");

                return new EmptyFolderState(
                    folder != null,
                    ((ItemsControl)panel.FindName("Breadcrumb")).Items.Count,
                    ((Button)panel.FindName("UpBtn")).IsEnabled,
                    panel.CurrentDomain);
            });
            Assert.Multiple(() =>
            {
                Assert.True(s.Found, "空目录未出现在根层");
                Assert.Equal(3, s.CrumbCount);
                Assert.True(s.UpEnabled);
                Assert.Equal(FileDomain.Managed, s.Domain);
            });
        }
        finally
        {
            try { Directory.Delete(Path.Combine(FilesRoot, ProjectId.ToString(), prefix), true); } catch { }
            ServerProbeFiles.CleanupCos("projectfiles", ProjectId, prefix);
        }
    }

    // ---- 基础设施 ----

    private sealed record DefaultState(Visibility UploadPanel, Visibility DownloadPanel,
        int CrumbCount, bool UpEnabled, bool AllowDrop);
    private sealed record ListingState(bool Found, bool IsFolder, Visibility UploadPanel);
    private sealed record PermState(bool UploadFile, bool UploadFolder, bool Delete, bool Refresh, bool Download);
    private sealed record NotSavedState(bool UploadFile, bool Delete, Visibility HintVis, string HintText);
    private sealed record Both(PermState Perm, NotSavedState NotSaved);
    private sealed record TaskRenderState(Visibility UploadPanel, string Text);
    private sealed record EmptyFolderState(bool Found, int CrumbCount, bool UpEnabled, FileDomain Domain);
    private sealed record SubState(int Before, int AfterCtor, int AfterLoad, int AfterDoubleLoad,
        int AfterUnload, int Peak, int Final);

    private static Visibility Vis(ProjectFilePanel panel, string name) =>
        ((FrameworkElement)panel.FindName(name)).Visibility;

    private static bool En(ProjectFilePanel panel, string name) =>
        ((FrameworkElement)panel.FindName(name)).IsEnabled;

    /// <summary>写一条探针任务行（Status 非 0，避免被 Manager 轮询抢走；SourcePath 指向不存在路径）。</summary>
    private static void SeedTask(int taskType, UploadTaskStatus status, string folderName)
    {
        using var db = new SageLightDbContext();
        db.ProjUploadTasks
            .Where(t => t.ProjectId == ProjectId && t.FolderName == folderName)
            .ExecuteDelete();
        db.ProjUploadTasks.Add(new ProjUploadTask
        {
            ProjectId = ProjectId,
            SenderId = Session.CurrentUser!.UserId,
            FolderName = folderName,
            SourcePath = @"C:\__PanelPfProbe_missing__",
            Status = (int)status,
            TaskType = taskType,
            TotalFiles = 10, TotalBytes = 1000, DoneFiles = 3, DoneBytes = 300,
            CreateTime = DateTime.Now, UpdateTime = DateTime.Now
        });
        db.SaveChanges();
    }

    private static void CleanupProbe()
    {
        using var db = new SageLightDbContext();
        db.ProjUploadTasks
            .Where(t => t.ProjectId == ProjectId && t.FolderName.StartsWith(ProbePrefix))
            .ExecuteDelete();
    }

    private static int SubscriberCount(string eventName)
    {
        var field = typeof(ChatUploadManager).GetField(eventName, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"未找到 ChatUploadManager.{eventName} 的私有委托字段");
        var handler = (Delegate?)field.GetValue(ChatUploadManager.Instance);
        return handler?.GetInvocationList().Length ?? 0;
    }

    private T RunOnSta<T>(Func<T> action) => RunOnSta(() => Task.FromResult(action()));

    /// <summary>STA 线程 + DispatcherSynchronizationContext + DispatcherFrame 泵（与聊天面板渲染直测同构）。</summary>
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
            throw new TimeoutException($"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成（疑似卡在模态框）");
        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }
}
