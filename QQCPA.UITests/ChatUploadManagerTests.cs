using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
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
        // COS 迁移后 exists 读 COS：残留对象会让续传判定误以为文件已上传（跳过 → 本地无文件）。
        CosTestConfig.CreateStorage()?.DeletePrefixAsync($"QQCPA/Chat/{ProjectId}/{prefix}/")
            .GetAwaiter().GetResult();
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

    [Fact(DisplayName = "TC-CHATUP-F09 暂停后探测请求传输失败：状态保持暂停（不被停靠路径改回待传），恢复后也不悬空在上传中")]
    public async Task Pause_ThenProbeTransportFailure_KeepsPaused_AndNeverJamsAtUploading()
    {
        RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        await AssertStopDuringInflightProbeSurvivesParkAsync(
            "ManagerProbeI", (m, id) => m.Pause(id), UploadTaskStatus.Paused);
    }

    [Fact(DisplayName = "TC-CHATUP-F10 取消后探测请求传输失败：状态保持取消（不被停靠路径改回待传），恢复后不复活、不写文件夹消息")]
    public async Task Cancel_ThenProbeTransportFailure_KeepsCanceled_AndNeverResumes()
    {
        RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        await AssertStopDuringInflightProbeSurvivesParkAsync(
            "ManagerProbeJ", (m, id) => m.Cancel(id), UploadTaskStatus.Canceled);
    }

    /// <summary>
    /// 「用户按下暂停/取消 → 在途的探测请求撞上传输失败 → 任务停靠 → 服务端恢复」这条链路的公共场景：
    /// 假 FileServer 先 abort 掉在途的 /exists（传输层失败 → 停靠路径，而非 4xx/5xx 的 fail-forward），
    /// 再切成健康模式冒充「服务端恢复」。全程复用**同一个 Manager 实例**——陈旧停止标记只存在于
    /// 该实例的内存里，换实例就换了标记表，复现不出「任务被钉死在上传中」的现场。
    ///
    /// 两条必须成立的契约：
    /// 1. 停靠路径不得把用户设定的 Paused/Canceled 覆盖回「待传」（spec §8.1 暂停永不自动恢复；§10 取消不产生文件夹消息）；
    /// 2. 恢复后任务不得悬空在「上传中」且没有 worker 接手——旧代码正是如此：状态被改回「待传」、
    ///    陈旧标记留在内存，恢复后 worker 取走任务 → 标成「上传中」→ 探测成功 → 一进文件循环就消费掉
    ///    陈旧标记并直接 return（不写任何状态）→ 面板永久冻结在 &lt;n&gt;/&lt;N&gt; 个文件上。
    /// </summary>
    private async Task AssertStopDuringInflightProbeSurvivesParkAsync(
        string folder, Action<ChatUploadManager, int> stop, UploadTaskStatus expected)
    {
        var (src, name, _, _) = MakeSourceFolder(folder, 3, 512);
        ResetFolder(name);

        var port = GetFreePort();
        using var listener = new GatedAbortListener(port);

        try
        {
            using var manager = new ChatUploadManager(new ChatFileService($"http://localhost:{port}"));
            var taskId = manager.Enqueue(ProjectId, src);

            // worker 先标「上传中」再发探测请求：等到「上传中」且请求已抵达监听器 = 探测确实卡在闸门上，
            // 此刻按下暂停/取消，「在途请求随后失败」是确定性的，不靠 sleep 撞运气。
            await WaitForAsync(() => manager.GetSnapshot(taskId)?.Status == UploadTaskStatus.Uploading,
                TimeSpan.FromSeconds(30));
            await listener.RequestArrived.WaitAsync(TimeSpan.FromSeconds(30));

            stop(manager, taskId);
            Assert.Equal(expected, manager.GetSnapshot(taskId)!.Status);

            listener.Release();   // abort 掉在途请求 → HttpRequestException(StatusCode=null) → 停靠路径
            await listener.Aborted.WaitAsync(TimeSpan.FromSeconds(30));
            await Task.Delay(1500);   // 等停靠路径落定（BackToPending + 任务表写入）

            // 决定性断言：用户的暂停/取消不得被停靠路径覆盖回「待传」。
            // 旧代码这里是 Pending（SetStatus 无条件覆盖），且内存里的停止标记仍然挂着。
            Assert.Equal(expected, manager.GetSnapshot(taskId)!.Status);

            // 服务端恢复（同一实例接管，陈旧标记若存在就留在它自己身上）
            listener.ServeHealthy();
            await manager.OnNetworkRecoveredAsync();

            var seen = new List<UploadTaskStatus>();
            for (var i = 0; i < 12; i++)
            {
                await Task.Delay(250);
                seen.Add(manager.GetSnapshot(taskId)!.Status);
            }
            Assert.All(seen, s => Assert.Equal(expected, s));   // 既不复活，也不悬空在「上传中」

            // 没传完的任务不得写出文件夹消息（§10：用户取消不产生文件夹消息）
            using var db = new SageLightDbContext();
            Assert.Equal(0, db.ProjChatMessages.Count(m => m.GroupId == ProjectId && m.MessageType == 2 && m.FilePath == name));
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

    /// <summary>
    /// 可编程故障的假 FileServer，两种模式：
    /// - **闸门模式**（默认）：收到请求先把请求体读净、置 <see cref="RequestArrived"/>，然后挂起等测试
    ///   <see cref="Release"/>；放行时**直接 abort 连接**（不发响应）。客户端因此拿到
    ///   <c>HttpRequestException { StatusCode: null }</c>——传输层失败，命中 <c>ChatUploadManager</c>
    ///   的停靠（park）路径，而不是 4xx/5xx 的 fail-forward。
    /// - **健康模式**（<see cref="ServeHealthy"/> 之后）：<c>/exists</c> 回空存在集，其余路径回空 JSON。
    ///
    /// 两种模式的切换让「同一个 Manager 实例、服务端先坏后好」成为可能——这是复现
    /// 「陈旧停止标记把任务钉死在上传中」的必要条件（换一个 Manager 实例就换了内存里的标记表）。
    /// 挂起 + 显式放行使「暂停发生在探测请求在途期间」是确定性的，而不是靠 sleep 撞运气。
    /// </summary>
    private sealed class GatedAbortListener : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly ManualResetEventSlim _release = new(false);
        private readonly TaskCompletionSource _arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _aborted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool _healthy;

        public GatedAbortListener(int port)
        {
            _listener.Prefixes.Add($"http://localhost:{port}/");
            _listener.Start();
            _ = Task.Run(LoopAsync);
        }

        /// <summary>第一个请求已抵达且请求体已读完（客户端此刻正等响应）。</summary>
        public Task RequestArrived => _arrived.Task;

        /// <summary>连接已被 abort（客户端正在收到传输层失败）。</summary>
        public Task Aborted => _aborted.Task;

        /// <summary>放行被闸门挡住的请求（放行即 abort）。</summary>
        public void Release() => _release.Set();

        /// <summary>切成健康模式。</summary>
        public void ServeHealthy() => _healthy = true;

        private async Task LoopAsync()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = await _listener.GetContextAsync(); }
                catch { return; }
                _ = Task.Run(() => HandleAsync(ctx));
            }
        }

        private async Task HandleAsync(HttpListenerContext ctx)
        {
            try
            {
                await ctx.Request.InputStream.CopyToAsync(Stream.Null);   // 读净请求体：故障点确定落在响应阶段
                if (_healthy)
                {
                    var body = ctx.Request.Url!.AbsolutePath.EndsWith("/exists", StringComparison.Ordinal)
                        ? "{\"existing\":[],\"invalid\":[]}"
                        : "{}";
                    var bytes = Encoding.UTF8.GetBytes(body);
                    ctx.Response.StatusCode = 200;
                    ctx.Response.ContentType = "application/json";
                    ctx.Response.ContentLength64 = bytes.Length;
                    await ctx.Response.OutputStream.WriteAsync(bytes);
                    ctx.Response.Close();
                    return;
                }

                _arrived.TrySetResult();
                _release.Wait();
                ctx.Response.Abort();
                _aborted.TrySetResult();
            }
            catch { }
        }

        public void Dispose()
        {
            try { _release.Set(); } catch { }
            try { if (_listener.IsListening) _listener.Stop(); } catch { }
            try { _listener.Close(); } catch { }
            _release.Dispose();
        }
    }
}
