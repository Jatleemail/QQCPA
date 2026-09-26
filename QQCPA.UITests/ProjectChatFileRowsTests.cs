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
    private const string ProjectFilesRoot = @"C:\QQCPA_ProjectFiles";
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

    [Fact(DisplayName = "TC-PCNAV-01 下钻聊天文件夹：走 /api/chat 清单，返回上级回根层")]
    public async Task DrillIntoChatFolder_UsesChatRoute()
    {
        RequireServer();
        var user = BackendSession.LoginAsTestUser();
        var tag = "pfnav" + Guid.NewGuid().ToString("N").Substring(0, 6);
        var folder = tag + "-folder";

        // 真上传两个文件到聊天根的该前缀下（下钻才有内容可断言）
        var chat = new ChatFileService(null, "chat");
        var tmp = Path.Combine(Path.GetTempPath(), tag + "-src");
        Directory.CreateDirectory(tmp);
        try
        {
            for (var i = 1; i <= 2; i++)
            {
                var local = Path.Combine(tmp, $"f{i}.bin");
                await File.WriteAllBytesAsync(local, new byte[1024 * i]);
                await chat.UploadFileAsync(ProjectId, $"{folder}/f{i}.bin", local);
            }
            InsertChat(ProjectId, folder, 2, user, 3072, 2);

            var state = RunOnSta(async () =>
            {
                var panel = new ProjectFilePanel { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                var row = Items(panel).FirstOrDefault(x => x.Name == folder);
                Assert.NotNull(row);

                await panel.NavigateIntoAsync(row!);
                // 连同行对象一起带出：域断言必须落在 VmFromEntry 造的行上，而不是栈顶的 CurrentDomain
                var inside = Items(panel).OrderBy(x => x.Name).ToArray();
                var domainInside = panel.CurrentDomain;

                await panel.GoUpAsync();
                var backToRoot = panel.CurrentDomain;
                var rowStillThere = Items(panel).Any(x => x.Name == folder);

                return (inside, domainInside, backToRoot, rowStillThere);
            });

            // 下钻层只有服务端清单：聊天行来自 /api/chat/upload/folder?prefix=<folder>（spec §6.1）
            Assert.Equal(new[] { "f1.bin", "f2.bin" }, state.inside.Select(x => x.Name).ToArray());
            Assert.Equal(FileDomain.Chat, state.domainInside);      // 子层继承聊天域
            // 下钻层每一行的 Domain 也必须由栈顶域派生（VmFromEntry 的 Domain = CurrentDomain）：
            // 硬编码成 Managed 时本层会照旧列名正确、却改走 /api/projectfiles/*（spec §6.1 的两域路由）
            Assert.All(state.inside, x => Assert.Equal(FileDomain.Chat, x.Domain));
            Assert.Equal(FileDomain.Managed, state.backToRoot);     // 返回上级回管理域（根层）
            Assert.True(state.rowStillThere);
        }
        finally
        {
            CleanupChat(ProjectId, tag);
            try { Directory.Delete(tmp, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-PCNAV-02 同名跨域：管理 Photos 与聊天 Photos 各自下钻互不串")]
    public async Task SameNameAcrossDomains_DoNotCross()
    {
        RequireServer();
        var user = BackendSession.LoginAsTestUser();
        var tag = "pfnav" + Guid.NewGuid().ToString("N").Substring(0, 6);
        var shared = tag + "-Photos";

        var managed = new ChatFileService(null, "projectfiles");
        var chat = new ChatFileService(null, "chat");
        var tmp = Path.Combine(Path.GetTempPath(), tag + "-src");
        Directory.CreateDirectory(tmp);
        try
        {
            var managedFile = Path.Combine(tmp, "managed.txt");
            var chatFile = Path.Combine(tmp, "chat.txt");
            await File.WriteAllTextAsync(managedFile, "managed");
            await File.WriteAllTextAsync(chatFile, "chat");

            // 同名、同前缀，但分别落在两个物理隔离的根（spec §6.1：域由栈顶决定，不靠前缀区分）
            await managed.UploadFileAsync(ProjectId, $"{shared}/managed.txt", managedFile);
            await chat.UploadFileAsync(ProjectId, $"{shared}/chat.txt", chatFile);
            InsertChat(ProjectId, shared, 2, user, new FileInfo(chatFile).Length, 1);

            var state = RunOnSta(async () =>
            {
                var panel = new ProjectFilePanel { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                var sameName = Items(panel).Where(x => x.Name == shared).ToList();

                var managedRow = sameName.First(x => x.Domain == FileDomain.Managed);
                await panel.NavigateIntoAsync(managedRow);
                var managedInside = Items(panel).ToArray();

                await panel.GoUpAsync();
                var chatRow = Items(panel).First(x => x.Name == shared && x.Domain == FileDomain.Chat);
                await panel.NavigateIntoAsync(chatRow);
                var chatInside = Items(panel).ToArray();

                return (sameNameCount: sameName.Count, managedInside, chatInside);
            });

            Assert.Equal(2, state.sameNameCount);                        // 两行同名，一行一域
            Assert.Equal(new[] { "managed.txt" }, state.managedInside.Select(x => x.Name).ToArray());   // ActiveFile 按栈顶域选服务
            Assert.Equal(new[] { "chat.txt" }, state.chatInside.Select(x => x.Name).ToArray());
            // 下钻层的行域必须由栈顶域派生（VmFromEntry），而非清单来源的常量：
            // 两域都钉住，否则聊天侧被硬编码成 Managed 时仍照旧列名正确（spec §6.1 的两域路由）
            Assert.All(state.managedInside, x => Assert.Equal(FileDomain.Managed, x.Domain));
            Assert.All(state.chatInside, x => Assert.Equal(FileDomain.Chat, x.Domain));
        }
        finally
        {
            CleanupChat(ProjectId, tag);
            CleanupProjectFiles(tag);
            try { Directory.Delete(tmp, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-PCNAV-03 聊天消息还在但服务端文件已被删：行保留、下钻为空且不抛")]
    public async Task ChatFileMissingOnServer_RowKeptDrillEmpty()
    {
        RequireServer();
        var user = BackendSession.LoginAsTestUser();
        var tag = "pfnav" + Guid.NewGuid().ToString("N").Substring(0, 6);
        var folder = tag + "-gone";

        InsertChat(ProjectId, folder, 2, user, 100, 1);   // 只写消息，故意不落任何服务端文件

        try
        {
            var state = RunOnSta(async () =>
            {
                var panel = new ProjectFilePanel { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                var row = Items(panel).FirstOrDefault(x => x.Name == folder);
                Assert.NotNull(row);   // 根层聊天行来自 DB，与服务端文件是否存在无关（spec §6.2）

                await panel.NavigateIntoAsync(row!);          // 清单为空，但不抛
                var inside = Items(panel).Count;
                var status = ((TextBlock)panel.FindName("StatusText")).Text;
                return (inside, status);
            });

            Assert.Equal(0, state.inside);
            // 断言「没掉进服务停机分支」而非状态栏文案：正常空清单的状态栏是空的，
            // 只有 catch(Exception) 分支才会写「文件服务未连接」（Task 6 引入只读提示后才另有文案）
            Assert.DoesNotContain("文件服务未连接", state.status);
        }
        finally
        {
            CleanupChat(ProjectId, tag);
        }
    }

    [Fact(DisplayName = "TC-PCRO-01 聊天域内：上传按钮禁用、状态栏提示只读")]
    public async Task ChatDomain_ReadOnlyGating()
    {
        RequireServer();
        var user = BackendSession.LoginAsTestUser();
        var tag = "pfro" + Guid.NewGuid().ToString("N").Substring(0, 6);
        var folder = tag + "-ro";

        var chat = new ChatFileService(null, "chat");
        var tmp = Path.Combine(Path.GetTempPath(), tag + "-src");
        Directory.CreateDirectory(tmp);
        try
        {
            var local = Path.Combine(tmp, "a.txt");
            await File.WriteAllTextAsync(local, "a");
            await chat.UploadFileAsync(ProjectId, $"{folder}/a.txt", local);
            InsertChat(ProjectId, folder, 2, user, 1, 1);

            var state = RunOnSta(async () =>
            {
                var panel = new ProjectFilePanel { CanManageResolver = () => true };   // 有权限
                await panel.LoadAsync(ProjectId);
                var rootUploadEnabled = ((System.Windows.Controls.Button)panel.FindName("UploadFileBtn")).IsEnabled;

                var row = Items(panel).First(x => x.Name == folder);
                await panel.NavigateIntoAsync(row);

                return new
                {
                    RootUploadEnabled = rootUploadEnabled,
                    UploadEnabled = ((System.Windows.Controls.Button)panel.FindName("UploadFileBtn")).IsEnabled,
                    UploadFolderEnabled = ((System.Windows.Controls.Button)panel.FindName("UploadFolderBtn")).IsEnabled,
                    Status = ((System.Windows.Controls.TextBlock)panel.FindName("StatusText")).Text,
                };
            });

            Assert.True(state.RootUploadEnabled, "根层（管理域）仍应可上传");
            Assert.False(state.UploadEnabled);
            Assert.False(state.UploadFolderEnabled);
            Assert.Contains("群聊文件（只读）", state.Status);
        }
        finally
        {
            CleanupChat(ProjectId, tag);
            try { Directory.Delete(tmp, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-PCROWS-05 上传用户列：聊天行取发送人、历史行 join Sys_User")]
    public void UploaderColumn_Sources()
    {
        var user = BackendSession.LoginAsTestUser();
        var tag = "pfrows" + Guid.NewGuid().ToString("N").Substring(0, 6);
        var fileRel = tag + "-who.txt";
        var histName = tag + "-hist-who.docx";
        InsertChat(ProjectId, fileRel, 1, user, 10, null);

        var histId = 0;
        try
        {
            string histUploaderName;
            using (var db = new SageLightDbContext())
            {
                // 用库里真实存在的用户：断言才钉得住「查到了谁」与「名字原样透出」
                var uploader = db.SysUsers.AsNoTracking().First(u => u.Name != null && u.Name != "");
                histUploaderName = uploader.Name;

                var hist = new FileManagement
                {
                    Name = histName,
                    FullPath = $@"C:\probe\{ProjectId}\{histName}",
                    CreateTime = DateTime.Now,
                    CreateUserId = uploader.UserId,
                };
                db.FileManagements.Add(hist);
                db.SaveChanges();
                histId = hist.FileId;
            }

            var state = RunOnSta(async () =>
            {
                // 死端口：本用例只关心本机 DB 派生的两类行，与文件服务无关（同 TC-PCROWS-03）
                var dead = new ChatFileService("http://localhost:59999", "projectfiles");
                var panel = new ProjectFilePanel(dead, dead) { CanManageResolver = () => true };
                await panel.LoadAsync(ProjectId);
                var items = Items(panel);
                return new
                {
                    Chat = items.FirstOrDefault(x => x.Name == fileRel),
                    Hist = items.FirstOrDefault(x => x.Name == histName),
                };
            });

            Assert.NotNull(state.Chat);
            Assert.Equal(user.Name, state.Chat!.UploaderName);

            Assert.NotNull(state.Hist);
            Assert.Equal(histUploaderName, state.Hist!.UploaderName);

            // 未覆盖：管理域与聊天下钻层的「留空」在本用例里没有对应行（停机 ⇒ 无管理行），
            // 而 VmFromEntry 本就没有赋值语句——空值是 C# 默认，不是本用例的断言对象。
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

    // ---------- 辅助 ----------

    /// <summary>前置：FileServer 必须在跑（本任务的用例真上传）。应用不会自动拉起它。</summary>
    private static void RequireServer()
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        try
        {
            var r = http.GetAsync("http://localhost:5000/healthz").GetAwaiter().GetResult();
            if (!r.IsSuccessStatusCode)
                throw new InvalidOperationException($"FileServer 健康检查返回 {r.StatusCode}");
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                "FileServer 未就绪（测试前置：先手动启动 QQCPA.FileServer，应用不会自动拉起）", ex);
        }
    }

    private static void CleanupProjectFiles(string tag)
    {
        var dir = Path.Combine(ProjectFilesRoot, ProjectId.ToString());
        if (Directory.Exists(dir))
            foreach (var d in Directory.GetDirectories(dir, tag + "*"))
                try { Directory.Delete(d, true); } catch { }
    }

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
