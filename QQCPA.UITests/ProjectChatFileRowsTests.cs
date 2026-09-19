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
using System.Windows.Controls;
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

        InsertChat(ProjectId, folder, 2, user, 12_000, 40);
        InsertChat(ProjectId, fileRel, 1, user, 20_000, null);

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
                    // 断言整体条数会被真实数据带偏（本项目测试通行约束：只断言自己的探针行）
                    ChatCount = items.Count(x => x.Domain == FileDomain.Chat && x.Name.StartsWith(tag)),
                    Status = ((TextBlock)panel.FindName("StatusText")).Text,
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

            // 状态条必须干净：否则文件服务其实是停机的，本用例会悄悄走 catch 分支，
            // try 分支的根层合成就成了零覆盖（同 Ruling 1 的做法）
            Assert.DoesNotContain("文件服务未连接", state.Status);
        }
        finally
        {
            CleanupChat(ProjectId, tag);
        }
    }

    [Fact(DisplayName = "TC-PCROWS-02 无群聊权限时不显示聊天行")]
    public void NoChatPermission_HidesChatRows()
    {
        // 因果链必须是构造出来的：探针项目 + 探针成员行保证「是成员」恒为真，
        // 唯一被抽掉的变量是模块 003（spec §3.1 第二重校验，做法同 TC-PCACC-02）。
        var user = BackendSession.LoginAsTestUser();
        // 快照取在登录**之后**：还原时回到的是「已登录 + 003 在手」的状态，不把权限清空留给后续用例
        var savedUser = Session.CurrentUser;
        var savedModules = Session.ModulePermissions;
        var tag = "pfrows" + Guid.NewGuid().ToString("N").Substring(0, 6);
        // 字段集同 TC-PCACC-03（DB 中 Annual 等为 NOT NULL）
        var probe = new ProjBaseInfo
        {
            Name = "pfrows-" + Guid.NewGuid().ToString("N").Substring(0, 8),
            InstitutionId = 1,
            ServiceTypeId = 5,
            ReferenceId = 1,
            Annual = "2022",
            Description = "测试项目",
            SalesUserId = user.UserId,
            TransationGuid = Guid.NewGuid().ToString().ToUpper(),
            CreateTime = DateTime.Now,
            BeginTime = DateTime.Now,
            Status = 0,
            CreateUserId = user.UserId,
        };

        try
        {
            using (var db = new SageLightDbContext())
            {
                db.ProjBaseInfos.Add(probe);
                db.SaveChanges();
                // 显式插入成员行：测试用户确实是该探针项目的成员（不靠环境里的既有关系）
                db.ProjGroupMembers.Add(new ProjGroupMember
                {
                    ProjectId = probe.ProjectId,
                    UserId = user.UserId,
                    IsRead = true,
                    IsEdit = false,
                });
                db.SaveChanges();
            }
            InsertChat(probe.ProjectId, tag + "-hidden", 1, user, 10, null);

            // ① 基线：模块 003 在手 且 成员关系在案 → 可访问、聊天行可见
            using (var db = new SageLightDbContext())
            {
                Session.CurrentUser = user;
                Assert.True(Session.HasPermission("003"), "前置：liujw 应拥有模块 003，否则本用例无从验证闸门");
                Assert.True(ProjectChatAccess.CanAccess(db, probe.ProjectId));
            }
            var baseline = RunOnSta(async () =>
            {
                var panel = new ProjectFilePanel { CanManageResolver = () => true };
                await panel.LoadAsync(probe.ProjectId);
                return Items(panel).Count(x => x.Domain == FileDomain.Chat);
            });
            Assert.Equal(1, baseline);

            // ② 抽掉模块 003（成员关系原封不动）
            // 注意不能用 BackendSession.EnterRestrictedScope()：它清的是 Session.RolePermissions，
            // 而 ProjectChatAccess 走的 Session.HasPermission("003") 读的是 Session.ModulePermissions
            // （Session.cs:28-29），对它只是空转的杠杆。
            Session.ModulePermissions = new();
            // 前置断言：闸门确实已生效——环境漂移时本用例必须红，而不是退化成空转
            Assert.False(Session.HasPermission("003"));
            var count = RunOnSta(async () =>
            {
                var panel = new ProjectFilePanel { CanManageResolver = () => true };
                await panel.LoadAsync(probe.ProjectId);
                return Items(panel).Count(x => x.Domain == FileDomain.Chat);
            });
            Assert.Equal(0, count);
        }
        finally
        {
            Session.ModulePermissions = savedModules;
            Session.CurrentUser = savedUser;
            CleanupChat(probe.ProjectId, tag);
            using var db = new SageLightDbContext();
            db.ProjGroupMembers.Where(m => m.ProjectId == probe.ProjectId).ExecuteDelete();
            db.ProjBaseInfos.Where(p => p.ProjectId == probe.ProjectId).ExecuteDelete();
        }
    }

    [Fact(DisplayName = "TC-PCROWS-03 FileServer 停机：管理行清空但聊天行仍在（来自 DB）")]
    public void ServerDown_ChatRowsStillShown()
    {
        var user = BackendSession.LoginAsTestUser();
        var tag = "pfrows" + Guid.NewGuid().ToString("N").Substring(0, 6);
        var fileRel = tag + "-offline.txt";
        var histName = tag + "-hist.docx";
        InsertChat(ProjectId, fileRel, 1, user, 10, null);

        var histId = 0;
        try
        {
            // 探针历史行：FullPath 含项目号 → 面板根层的「基本信息」行（spec §6.2）
            using (var db = new SageLightDbContext())
            {
                var hist = new FileManagement
                {
                    Name = histName,
                    FullPath = $@"C:\probe\{ProjectId}\{histName}",
                    CreateTime = DateTime.Now,
                    CreateUserId = 1,
                };
                db.FileManagements.Add(hist);
                db.SaveChanges();
                histId = hist.FileId;
            }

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
                    HistRow = items.FirstOrDefault(x => x.Name == histName),
                    ManagedCount = items.Count(x => x.Domain == FileDomain.Managed),
                    Status = ((TextBlock)panel.FindName("StatusText")).Text,
                };
            });

            Assert.True(state.ChatRow, "聊天行来自数据库，不应因文件服务停机而消失");
            // 历史行同为本机 DB 派生：停机只清空管理行（spec §14 第 1 条 Δ）
            Assert.NotNull(state.HistRow);
            Assert.Equal(FileDomain.Historical, state.HistRow!.Domain);
            Assert.Equal(0, state.ManagedCount);
            Assert.Contains("文件服务未连接", state.Status);
        }
        finally
        {
            if (histId > 0)
            {
                using var db = new SageLightDbContext();
                db.FileManagements.Where(f => f.FileId == histId).ExecuteDelete();
            }
            CleanupChat(ProjectId, tag);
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
                InsertChat(ProjectId, fileRel, 1, BackendSession.LoginAsTestUser(), 10, null);
                await panel.RefreshAsync();
                var after = Items(panel).Count(x => x.Name == fileRel);
                return (before, after);
            });

            Assert.Equal(0, state.before);
            Assert.Equal(1, state.after);   // 根层刷新重查 DB（spec §6.2）
        }
        finally
        {
            CleanupChat(ProjectId, tag);
        }
    }

    // ---------- 辅助 ----------

    private static ObservableCollection<FilePanelItemVm> Items(ProjectFilePanel panel) =>
        (ObservableCollection<FilePanelItemVm>)
        ((DevExpress.Xpf.Grid.GridControl)panel.FindName("FileGrid")).ItemsSource!;

    private static void InsertChat(int projectId, string relPath, int messageType, SysUser user, long? size, int? count)
    {
        using var db = new SageLightDbContext();
        db.ProjChatMessages.Add(new ProjChatMessage
        {
            GroupId = projectId,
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

    private static void CleanupChat(int projectId, string tag)
    {
        using (var db = new SageLightDbContext())
            db.ProjChatMessages.Where(m => m.GroupId == projectId && m.FilePath.StartsWith(tag))
                               .ExecuteDelete();

        // 探针目录可能不存在（本任务的用例不真上传文件），容错删除
        var dir = Path.Combine(ChatRoot, projectId.ToString());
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
