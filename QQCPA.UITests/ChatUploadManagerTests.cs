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
