using Microsoft.EntityFrameworkCore;
using QQCPA.Controls;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19 §6.2/§6.3/§8.1/§9：文件管理面板根层把群聊文件一并列出。
/// 数据全部走**探针**（前缀 + Guid），finally 清理 DB 行与聊天根目录。</summary>
[Collection("QQCPA Backend")]
public class ProjectChatFileRowsTests
{
    private const int ProjectId = 52987;
    private const string ChatRoot = @"C:\QQCPA_ChatFiles";
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(120);

    public ProjectChatFileRowsTests()
    {
        TestConfigBootstrap.Ensure();
        ChatUploadManagerTests.RequireNoAppProcess();
    }

    [Fact(DisplayName = "TC-PCROWS-01 根层同时出现管理行、历史行与聊天行；聊天行带来源标签")]
    public void RootLevel_MergesChatRows()
    {
        var user = BackendSession.LoginAsTestUser();
        var tag = "pfrows" + Guid.NewGuid().ToString("N").Substring(0, 6);
        var folder = tag + "-现场照片";
        var fileRel = tag + "-说明.docx";

        InsertChat(folder, 2, user, 12_000, 40);
        InsertChat(fileRel, 1, user, 20_000, null);

        try
        {
            var state = RunOnSta(async () =>
            {
                var panel = new ProjectFilePanel { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                var items = Items(panel);
                return new
                {
                    Folder = items.FirstOrDefault(x => x.Name == folder),
                    File = items.FirstOrDefault(x => x.Name == fileRel),
                    // 只数探针行：项目 52987 的库里本就有真实群聊文件（AnimeProductionStudio），
                    // 断言整体条数会被真实数据带偏（探针原则，spec 2026-09-19 §9）
                    ChatCount = items.Count(x => x.Domain == FileDomain.Chat && x.Name.StartsWith(tag)),
                };
            });

            Assert.NotNull(state.Folder);
            Assert.True(state.Folder!.IsFolder);
            Assert.Equal(FileDomain.Chat, state.Folder.Domain);
            Assert.Equal("群聊·" + user.Name, state.Folder.SourceLabel);

            Assert.NotNull(state.File);
            Assert.False(state.File!.IsFolder);
            Assert.Equal(FileDomain.Chat, state.File.Domain);
            Assert.Equal(fileRel, state.File.RelativePath);

            Assert.Equal(2, state.ChatCount);   // 两个探针各一行，不多不少
        }
        finally
        {
            CleanupChat(tag);
        }
    }

    [Fact(DisplayName = "TC-PCROWS-02 无群聊权限时不显示聊天行")]
    public void NoChatPermission_HidesChatRows()
    {
        var user = BackendSession.LoginAsTestUser();
        var tag = "pfrows" + Guid.NewGuid().ToString("N").Substring(0, 6);
        InsertChat(tag + "-hidden", 1, user, 10, null);

        // 抹掉模块 003 权限。注意不能用 BackendSession.EnterRestrictedScope()：它清的是
        // Session.RolePermissions，而 ProjectChatAccess 走的 Session.HasPermission("003")
        // 读的是 Session.ModulePermissions（Session.cs:28-29），对它只是空转的杠杆
        // （同 TC-PCACC-02 的结论）。
        var savedModules = Session.ModulePermissions;
        Session.ModulePermissions = new();
        try
        {
            var count = RunOnSta(async () =>
            {
                var panel = new ProjectFilePanel { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                return Items(panel).Count(x => x.Domain == FileDomain.Chat);
            });
            Assert.Equal(0, count);
        }
        finally
        {
            Session.ModulePermissions = savedModules;
            BackendSession.LoginAsTestUser();
            CleanupChat(tag);
        }
    }

    [Fact(DisplayName = "TC-PCROWS-03 FileServer 停机：管理行清空但聊天行仍在（来自 DB）")]
    public void ServerDown_ChatRowsStillShown()
    {
        var user = BackendSession.LoginAsTestUser();
        var tag = "pfrows" + Guid.NewGuid().ToString("N").Substring(0, 6);
        var fileRel = tag + "-offline.txt";
        InsertChat(fileRel, 1, user, 10, null);

        try
        {
            var state = RunOnSta(async () =>
            {
                // 死端口：模拟 FileServer 不可用（spec §11.1 T8）
                var dead = new ChatFileService("http://localhost:59999", "projectfiles");
                var panel = new ProjectFilePanel(dead, dead) { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                var items = Items(panel);
                return new
                {
                    ChatRow = items.FirstOrDefault(x => x.Name == fileRel) != null,
                    ManagedCount = items.Count(x => x.Domain == FileDomain.Managed),
                    Status = ((System.Windows.Controls.TextBlock)panel.FindName("StatusText")).Text,
                };
            });

            Assert.True(state.ChatRow, "聊天行来自数据库，不应因文件服务停机而消失");
            Assert.Equal(0, state.ManagedCount);
            Assert.Contains("文件服务未连接", state.Status);
        }
        finally
        {
            CleanupChat(tag);
        }
    }

    [Fact(DisplayName = "TC-PCROWS-04 根层刷新重查聊天行：加载后新到的群聊文件点刷新即出现")]
    public void RootRefresh_ReQueriesChatRows()
    {
        BackendSession.LoginAsTestUser();
        var tag = "pfrows" + Guid.NewGuid().ToString("N").Substring(0, 6);
        var fileRel = tag + "-late.txt";

        try
        {
            var state = RunOnSta(async () =>
            {
                var panel = new ProjectFilePanel { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                var before = Items(panel).Count(x => x.Name == fileRel);

                // 加载后群里又传了文件（他人上传 / 本机聊天域任务完成都会写 MessageType 消息）
                InsertChat(fileRel, 1, BackendSession.LoginAsTestUser(), 10, null);
                await panel.RefreshAsync();
                var after = Items(panel).Count(x => x.Name == fileRel);
                return (before, after);
            });

            Assert.Equal(0, state.before);
            Assert.Equal(1, state.after);   // 根层刷新重查 DB（spec §6.2）
        }
        finally
        {
            CleanupChat(tag);
        }
    }

    // ---------- 辅助 ----------

    private static ObservableCollection<FilePanelItemVm> Items(ProjectFilePanel panel) =>
        (ObservableCollection<FilePanelItemVm>)
        ((DevExpress.Xpf.Grid.GridControl)panel.FindName("FileGrid")).ItemsSource!;

    private static void InsertChat(string relPath, int messageType, SysUser user, long? size, int? count)
    {
        using var db = new SageLightDbContext();
        db.ProjChatMessages.Add(new ProjChatMessage
        {
            GroupId = ProjectId,
            SenderId = user.UserId,
            SenderName = user.Name,
            MessageType = messageType,
            FileName = relPath,
            FilePath = relPath,
            FileSize = size,
            FileCount = count,
            DateTime = DateTime.Now,
            IsRead = false,
            IsDelivered = true,
        });
        db.SaveChanges();
    }

    private static void CleanupChat(string tag)
    {
        using (var db = new SageLightDbContext())
            db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath.StartsWith(tag))
                               .ExecuteDelete();

        // 探针目录可能不存在（本任务的用例不真上传文件），容错删除
        var dir = Path.Combine(ChatRoot, ProjectId.ToString());
        if (!Directory.Exists(dir)) return;
        foreach (var d in Directory.GetDirectories(dir, tag + "*"))
            try { Directory.Delete(d, true); } catch { /* 清理尽力而为 */ }
        foreach (var f in Directory.GetFiles(dir, tag + "*"))
            try { File.Delete(f); } catch { /* 清理尽力而为 */ }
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
            throw new TimeoutException($"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成（疑似卡在模态框）");
        if (error is not null) throw new InvalidOperationException("STA 动作抛出", error);
        return result;
    }
}
