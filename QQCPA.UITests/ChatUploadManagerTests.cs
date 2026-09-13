using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// ChatUploadManager 直测。前置：FileServer 在线、**没有 QQCPA.exe 在跑**
/// （应用进程同样以 liujw 登录并持有同一个 Manager，会抢同一个上传任务：两进程并发向同一个
/// .part 追加分片会触发服务端偏移冲突）。
/// </summary>
[Collection("QQCPA Backend")]
public class ChatUploadManagerTests
{
    private const int ProjectId = 52987;
    private const string ServerChatRoot = @"C:\QQCPA_ChatFiles";
    private static readonly TimeSpan Terminal = TimeSpan.FromMinutes(10);

    private readonly ITestOutputHelper _out;

    public ChatUploadManagerTests(ITestOutputHelper output) => _out = output;

    /// <summary>应用进程在跑就直接失败：否则失败现象是难以定位的分片偏移冲突。</summary>
    internal static void RequireNoAppProcess()
    {
        var running = Process.GetProcessesByName("QQCPA");
        Assert.True(running.Length == 0,
            $"检测到 {running.Length} 个 QQCPA.exe 在运行：请先关闭被测程序再跑上传用例（两个进程会抢同一个 Proj_UploadTask）");
    }

    /// <summary>造一个临时源文件夹，返回 (根路径, 文件夹名, 文件数, 总字节)。</summary>
    internal static (string Path, string Name, int Files, long Bytes) MakeSourceFolder(string name, int fileCount, int sizeEach)
    {
        var root = Path.Combine(Path.GetTempPath(), "qqcpa-chatup-src", name);
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(Path.Combine(root, "sub"));
        for (var i = 0; i < fileCount; i++)
        {
            var target = i % 2 == 0 ? Path.Combine(root, $"f{i:D2}.txt") : Path.Combine(root, "sub", $"f{i:D2}.txt");
            File.WriteAllBytes(target, new byte[sizeEach]);
        }
        return (root, name, fileCount, (long)fileCount * sizeEach);
    }

    /// <summary>清掉某文件夹前缀在本项目的全部痕迹：消息、任务行、服务端落盘、临时分片。</summary>
    internal static void ResetFolder(string prefix)
    {
        using (var db = new SageLightDbContext())
        {
            db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath != null
                                          && m.FilePath.StartsWith(prefix)).ExecuteDelete();
            db.ProjUploadTasks.Where(t => t.ProjectId == ProjectId && t.FolderName == prefix).ExecuteDelete();
        }
        try { Directory.Delete(Path.Combine(ServerChatRoot, ProjectId.ToString(), prefix), true); } catch { }
        var tempDir = Path.Combine(ServerChatRoot, "_temp");
        if (Directory.Exists(tempDir))
            foreach (var p in Directory.EnumerateFiles(tempDir, "*.part"))
                try { File.Delete(p); } catch { }
    }

    internal static async Task<UploadTaskSnapshot> WaitTerminalAsync(ChatUploadManager m, int taskId, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            var s = m.GetSnapshot(taskId);
            if (s is not null && s.Status is UploadTaskStatus.Completed or UploadTaskStatus.Failed or UploadTaskStatus.Canceled)
                return s;
            await Task.Delay(100);
        }
        throw new TimeoutException($"任务 {taskId} 未在 {timeout} 内到达终态，当前={m.GetSnapshot(taskId)?.Status}");
    }

    internal static async Task WaitForAsync(Func<bool> cond, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            if (cond()) return;
            await Task.Delay(50);
        }
        throw new TimeoutException($"条件未在 {timeout} 内成立");
    }

    [Fact(DisplayName = "TC-CHATUP-F01 小文件夹上传：恰好一条 MessageType=2，落盘逐字节一致")]
    public async Task Pass_WritesExactlyOneFolderMessage_AndAllBytesOnServer()
    {
        RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        var (src, name, fileCount, bytes) = MakeSourceFolder("ManagerProbeA", 3, 1024);
        ResetFolder(name);

        try
        {
            using var manager = new ChatUploadManager();
            var taskId = manager.Enqueue(ProjectId, src);
            var done = await WaitTerminalAsync(manager, taskId, Terminal);

            Assert.Equal(UploadTaskStatus.Completed, done.Status);
            Assert.Equal(fileCount, done.DoneFiles);
            Assert.Equal(bytes, done.DoneBytes);
            Assert.Equal(1.0, done.Percent, 3);

            using (var db = new SageLightDbContext())
            {
                var folderMsgs = db.ProjChatMessages.AsNoTracking()
                    .Where(m => m.GroupId == ProjectId && m.MessageType == 2 && m.FilePath == name).ToList();
                Assert.Single(folderMsgs);
                Assert.Equal(fileCount, folderMsgs[0].FileCount);
                Assert.Equal(bytes, folderMsgs[0].FileSize);

                var fileMsgs = db.ProjChatMessages.AsNoTracking()
                    .Count(m => m.GroupId == ProjectId && m.MessageType == 1 && m.FilePath.StartsWith(name));
                Assert.Equal(0, fileMsgs);
            }

            var dest = Path.Combine(ServerChatRoot, ProjectId.ToString(), name);
            var destFiles = Directory.EnumerateFiles(dest, "*", SearchOption.AllDirectories).ToList();
            Assert.Equal(fileCount, destFiles.Count);
            Assert.Equal(bytes, destFiles.Sum(f => new FileInfo(f).Length));
            _out.WriteLine($"落盘 {destFiles.Count} 个文件 / {bytes} 字节");
        }
        finally
        {
            ResetFolder(name);
            try { Directory.Delete(src, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATUP-F02 Enqueue 去重：同 (项目,用户,文件夹) 的非终态任务复用同一条")]
    public async Task Enqueue_ReusesNonTerminalTask()
    {
        RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        var (src, name, _, _) = MakeSourceFolder("ManagerProbeB", 2, 512);
        ResetFolder(name);

        try
        {
            // 用死端口把任务钉在待传状态，避免它在我们断言前就跑完
            using var blocked = new ChatUploadManager(new ChatFileService("http://localhost:59999"));
            var first = blocked.Enqueue(ProjectId, src);
            var second = blocked.Enqueue(ProjectId, src);
            Assert.Equal(first, second);

            using (var db = new SageLightDbContext())
                Assert.Equal(1, db.ProjUploadTasks.Count(t => t.ProjectId == ProjectId && t.FolderName == name));
        }
        finally
        {
            ResetFolder(name);
            try { Directory.Delete(src, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATUP-F03 服务端 500 持续失败：fail-forward 到 Failed，不无限停靠")]
    public async Task Server500_FailsForwardToFailed_NotParked()
    {
        RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        var (src, name, _, _) = MakeSourceFolder("ManagerProbeC", 2, 512);
        ResetFolder(name);

        var port = GetFreePort();
        var listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Start();
        _ = Task.Run(() => Serve500Async(listener));

        try
        {
            using var manager = new ChatUploadManager(new ChatFileService($"http://localhost:{port}"));
            var taskId = manager.Enqueue(ProjectId, src);
            var done = await WaitTerminalAsync(manager, taskId, Terminal);

            Assert.Equal(UploadTaskStatus.Failed, done.Status);
            Assert.Contains("查询服务端文件失败", done.LastError ?? "");
            Assert.False(done.NetworkDown);
        }
        finally
        {
            try { if (listener.IsListening) listener.Stop(); } catch { }
            try { listener.Close(); } catch { }
            ResetFolder(name);
            try { Directory.Delete(src, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATUP-F04 第 8 个文件时暂停：状态=暂停、进度不再增长，继续后自动续到完成且不重传")]
    public async Task Pause_StopsAtFileBoundary_ResumeContinuesWithoutReupload()
    {
        RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        var (src, name, fileCount, bytes) = MakeSourceFolder("ManagerProbeC", 20, 64 * 1024);
        ResetFolder(name);

        try
        {
            using var manager = new ChatUploadManager();
            var taskId = manager.Enqueue(ProjectId, src);

            // 在进度回调里按暂停（回调在 worker 线程上同步触发）
            var pauseRequested = false;
            manager.ProgressChanged += id =>
            {
                if (id != taskId || pauseRequested) return;
                var s = manager.GetSnapshot(taskId);
                if (s is not null && s.Status == UploadTaskStatus.Uploading && s.DoneFiles >= 8)
                {
                    pauseRequested = true;
                    manager.Pause(taskId);
                }
            };

            await WaitForAsync(() => manager.GetSnapshot(taskId)?.Status == UploadTaskStatus.Paused, TimeSpan.FromMinutes(2));
            var paused = manager.GetSnapshot(taskId)!;
            _out.WriteLine($"暂停于 {paused.DoneFiles}/{paused.TotalFiles}");
            Assert.True(paused.DoneFiles is >= 8 and < 20, $"暂停点应在 8..19，实际 {paused.DoneFiles}");

            // 暂停后进度不得再增长（也不得自动恢复）
            var snapshotAtPause = paused.DoneFiles;
            await Task.Delay(1500);
            Assert.Equal(UploadTaskStatus.Paused, manager.GetSnapshot(taskId)!.Status);
            Assert.Equal(snapshotAtPause, manager.GetSnapshot(taskId)!.DoneFiles);

            // 记下一个已上传文件的落盘时间，用于断言「未重传」
            var destDir = Path.Combine(ServerChatRoot, ProjectId.ToString(), name);
            var already = Directory.EnumerateFiles(destDir, "*", SearchOption.AllDirectories).First();
            var writeTimeBefore = File.GetLastWriteTimeUtc(already);

            manager.Resume(taskId);
            var done = await WaitTerminalAsync(manager, taskId, Terminal);
            Assert.Equal(UploadTaskStatus.Completed, done.Status);
            Assert.Equal(fileCount, done.DoneFiles);
            Assert.Equal(bytes, done.DoneBytes);
            Assert.Equal(writeTimeBefore, File.GetLastWriteTimeUtc(already));   // 已传文件未被重传

            using (var db = new SageLightDbContext())
                Assert.Equal(1, db.ProjChatMessages.Count(m => m.GroupId == ProjectId && m.MessageType == 2 && m.FilePath == name));
        }
        finally
        {
            ResetFolder(name);
            try { Directory.Delete(src, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATUP-F05 取消：状态=取消、不再增长、不产生文件夹消息")]
    public async Task Cancel_StopsAndWritesNoFolderMessage()
    {
        RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        var (src, name, _, _) = MakeSourceFolder("ManagerProbeD", 20, 64 * 1024);
        ResetFolder(name);

        try
        {
            using var manager = new ChatUploadManager();
            var taskId = manager.Enqueue(ProjectId, src);
            await WaitForAsync(() => (manager.GetSnapshot(taskId)?.DoneFiles ?? 0) >= 4, TimeSpan.FromMinutes(2));

            manager.Cancel(taskId);
            await WaitForAsync(() => manager.GetSnapshot(taskId)?.Status == UploadTaskStatus.Canceled, TimeSpan.FromSeconds(30));

            // Cancel 只在文件边界收手，worker 最多再完成一个在途文件；等它真正停下再取基线
            await Task.Delay(1500);
            var atCancel = manager.GetSnapshot(taskId)!.DoneFiles;
            await Task.Delay(1200);
            Assert.Equal(atCancel, manager.GetSnapshot(taskId)!.DoneFiles);

            using var db = new SageLightDbContext();
            Assert.Equal(0, db.ProjChatMessages.Count(m => m.GroupId == ProjectId && m.MessageType == 2 && m.FilePath == name));
        }
        finally
        {
            ResetFolder(name);
            try { Directory.Delete(src, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATUP-F06 失败路径：源文件夹不存在 / 为空 / 改名")]
    public async Task FailurePaths_SourceMissingOrEmpty()
    {
        RequireNoAppProcess();
        BackendSession.LoginAsTestUser();

        // (a) 存在的空文件夹
        var emptyName = "ManagerProbeE";
        var emptyRoot = Path.Combine(Path.GetTempPath(), "qqcpa-chatup-src", emptyName);
        ResetFolder(emptyName);
        try
        {
            if (Directory.Exists(emptyRoot)) Directory.Delete(emptyRoot, true);
            Directory.CreateDirectory(emptyRoot);
            using var manager = new ChatUploadManager();
            var taskId = manager.Enqueue(ProjectId, emptyRoot);
            var done = await WaitTerminalAsync(manager, taskId, TimeSpan.FromMinutes(2));
            Assert.Equal(UploadTaskStatus.Failed, done.Status);
            Assert.Contains("为空", done.LastError);
        }
        finally
        {
            ResetFolder(emptyName);
            try { Directory.Delete(emptyRoot, true); } catch { }
        }

        // (b) 改名模拟：Enqueue 后把源文件夹移走，任务转失败且 LastError 指明路径
        var (src, name, _, _) = MakeSourceFolder("ManagerProbeF", 2, 512);
        ResetFolder(name);
        var moved = src + "_moved";
        try
        {
            using var blocked = new ChatUploadManager(new ChatFileService("http://localhost:59999"));
            var taskId = blocked.Enqueue(ProjectId, src);
            await WaitForAsync(() => blocked.GetSnapshot(taskId)?.NetworkDown == true, TimeSpan.FromSeconds(30));
            Directory.Move(src, moved);

            using var live = new ChatUploadManager();
            var done = await WaitTerminalAsync(live, taskId, TimeSpan.FromMinutes(2));
            Assert.Equal(UploadTaskStatus.Failed, done.Status);
            Assert.Contains(name, done.LastError);
        }
        finally
        {
            ResetFolder(name);
            try { Directory.Delete(moved, true); } catch { }
            try { Directory.Delete(src, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATUP-F07 重启模拟：Status 强改为 1 的孤儿任务被 ScanAndResumeAsync 重置并续传到完成")]
    public async Task ScanAndResume_ResetsOrphanedUploadingTaskAndCompletes()
    {
        RequireNoAppProcess();
        var user = BackendSession.LoginAsTestUser();
        var (src, name, fileCount, bytes) = MakeSourceFolder("ManagerProbeG", 4, 1024);
        ResetFolder(name);

        try
        {
            // 手工写一行 Status=1（模拟上次进程被杀留下的孤儿任务），完全不经过 Enqueue，避免 worker 抢跑
            int taskId;
            using (var db = new SageLightDbContext())
            {
                var t = new QQCPA.Models.ProjUploadTask
                {
                    ProjectId = ProjectId, SenderId = user.UserId, FolderName = name, SourcePath = src,
                    Status = (int)UploadTaskStatus.Uploading, FailCount = 0,
                    CreateTime = DateTime.Now, UpdateTime = DateTime.Now
                };
                db.ProjUploadTasks.Add(t);
                db.SaveChanges();
                taskId = t.UploadTaskId;
            }

            using var manager = new ChatUploadManager();
            Assert.Equal(UploadTaskStatus.Uploading, manager.GetSnapshot(taskId)!.Status);

            await manager.ScanAndResumeAsync();
            var done = await WaitTerminalAsync(manager, taskId, Terminal);

            Assert.Equal(UploadTaskStatus.Completed, done.Status);
            Assert.Equal(fileCount, done.DoneFiles);
            Assert.Equal(bytes, done.DoneBytes);
            using (var db = new SageLightDbContext())
                Assert.Equal(1, db.ProjChatMessages.Count(m => m.GroupId == ProjectId && m.MessageType == 2 && m.FilePath == name));
        }
        finally
        {
            ResetFolder(name);
            try { Directory.Delete(src, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATUP-F08 断网：静默停在待传且无消息；服务恢复后续传到完成")]
    public async Task Offline_ParksSilently_ThenCompletesAfterRecovery()
    {
        RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        var (src, name, fileCount, bytes) = MakeSourceFolder("ManagerProbeH", 3, 1024);
        ResetFolder(name);

        try
        {
            // 死端口 Manager 代表「FileServer 停机」（测试进程里无法真的停掉在线服务）
            using var offline = new ChatUploadManager(new ChatFileService("http://localhost:59999"));
            var taskId = offline.Enqueue(ProjectId, src);
            await WaitForAsync(() => offline.GetSnapshot(taskId)?.NetworkDown == true, TimeSpan.FromSeconds(30));

            // 停在那里：不抛异常、状态仍是待传、不产生任何消息
            await Task.Delay(1500);
            var parked = offline.GetSnapshot(taskId)!;
            Assert.Equal(UploadTaskStatus.Pending, parked.Status);
            Assert.True(parked.NetworkDown);
            Assert.Contains("网络中断", parked.DisplayText);
            using (var db = new SageLightDbContext())
                Assert.Equal(0, db.ProjChatMessages.Count(m => m.GroupId == ProjectId && m.FilePath == name && m.MessageType == 2));

            // 服务端仍不可用时：恢复信号本身不得抛，也不得让任务「跑起来」
            await offline.OnNetworkRecoveredAsync();
            // 唤醒后 worker 会再试一次并失败，随后重新停靠。死端口拒连耗时不定（本机防火墙可能丢 SYN），
            // 故等待重新停靠（NetworkDown 再次为 true，等价于回到待传）而非固定延时。
            await WaitForAsync(() => offline.GetSnapshot(taskId)?.NetworkDown == true, TimeSpan.FromSeconds(30));
            Assert.Equal(UploadTaskStatus.Pending, offline.GetSnapshot(taskId)!.Status);

            // 服务恢复（新 Manager 接管同一任务行）→ 续传到完成，只写一条消息
            using var live = new ChatUploadManager();
            await live.OnNetworkRecoveredAsync();
            var done = await WaitTerminalAsync(live, taskId, Terminal);

            Assert.Equal(UploadTaskStatus.Completed, done.Status);
            Assert.Equal(fileCount, done.DoneFiles);
            Assert.Equal(bytes, done.DoneBytes);
            using (var db = new SageLightDbContext())
                Assert.Equal(1, db.ProjChatMessages.Count(m => m.GroupId == ProjectId && m.MessageType == 2 && m.FilePath == name));
        }
        finally
        {
            ResetFolder(name);
            try { Directory.Delete(src, true); } catch { }
        }
    }

    /// <summary>取一个空闲 localhost 端口（bind 0 再释放），避免监听端口冲突。</summary>
    private static int GetFreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    /// <summary>对每个请求都返回 HTTP 500，模拟服务端持续故障。</summary>
    private static async Task Serve500Async(HttpListener listener)
    {
        while (listener.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = await listener.GetContextAsync(); }
            catch { return; }
            try
            {
                ctx.Response.StatusCode = 500;
                ctx.Response.Close();
            }
            catch { }
        }
    }
}
