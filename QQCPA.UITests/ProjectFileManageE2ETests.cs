using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>文件管理域端到端（真 FileServer + 真库）。spec 2026-09-16 §10。
/// 前置：FileServer 在线（新代码）、无 QQCPA.exe 在跑。副作用：探针前缀自带清理。</summary>
[Collection("QQCPA Backend")]
public class ProjectFileManageE2ETests
{
    private const int ProjectId = 52987;
    private const string FilesRoot = @"C:\QQCPA_ProjectFiles";
    private const string ChatRoot = @"C:\QQCPA_ChatFiles";
    private static readonly TimeSpan Terminal = TimeSpan.FromMinutes(10);

    private readonly ITestOutputHelper _out;
    public ProjectFileManageE2ETests(ITestOutputHelper output) => _out = output;

    private static void RequireServer()
    {
        using var http = new HttpClient { BaseAddress = new Uri("http://localhost:5000") };
        var resp = http.GetAsync("/healthz").GetAwaiter().GetResult();
        Assert.True(resp.IsSuccessStatusCode, "FileServer 未在线：先启动 QQCPA.FileServer");
    }

    /// <summary>清掉探针前缀在两域的全部痕迹：任务行、聊天消息（防串）、两处服务端落盘、新根临时分片。</summary>
    private static void Reset(string prefix)
    {
        using var db = new SageLightDbContext();
        db.ProjUploadTasks.Where(t => t.ProjectId == ProjectId && t.FolderName.StartsWith(prefix)).ExecuteDelete();
        db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath != null
                                    && m.FilePath.StartsWith(prefix)).ExecuteDelete();
        try { Directory.Delete(Path.Combine(FilesRoot, ProjectId.ToString(), prefix), true); } catch { }
        try { Directory.Delete(Path.Combine(ChatRoot, ProjectId.ToString(), prefix), true); } catch { }
        // COS 迁移后 exists 读 COS：残留对象会让续传判定误以为文件已上传（跳过 → 本地无文件）。
        // 与 ChatUploadManagerTests.ResetFolder 同款：无凭据时 storage 为 null（无操作），失败尽力而为。
        try
        {
            var cos = CosTestConfig.CreateStorage();
            cos?.DeletePrefixAsync($"QQCPA/ProjectFiles/{ProjectId}/{prefix}/").GetAwaiter().GetResult();
            cos?.DeletePrefixAsync($"QQCPA/Chat/{ProjectId}/{prefix}/").GetAwaiter().GetResult();
        }
        catch { }
        var tempDir = Path.Combine(FilesRoot, "_temp");
        if (Directory.Exists(tempDir))
            foreach (var p in Directory.EnumerateFiles(tempDir, "*.part"))
                try { File.Delete(p); } catch { }
    }

    [Fact(DisplayName = "TC-PFE2E-01 文件夹上传落新根、零聊天消息、TaskType=1")]
    public async Task T1_FolderUpload_LandsInNewRoot_NoChatMessage()
    {
        ChatUploadManagerTests.RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        RequireServer();
        var (src, name, files, bytes) = ChatUploadManagerTests.MakeSourceFolder("PfE2E", 6, 2048);
        Reset("PfE2E");
        try
        {
            int msgBefore;
            using (var db = new SageLightDbContext())
                msgBefore = db.ProjChatMessages.AsNoTracking().Count(m => m.GroupId == ProjectId);

            using var manager = new ChatUploadManager();
            var taskId = manager.Enqueue(ProjectId, src, UploadTaskDomain.ProjectFiles);
            var done = await ChatUploadManagerTests.WaitTerminalAsync(manager, taskId, Terminal);
            _out.WriteLine($"状态={done.Status} 进度={done.DoneFiles}/{done.TotalFiles}");

            Assert.Equal(UploadTaskStatus.Completed, done.Status);
            Assert.Equal(files, done.TotalFiles);
            Assert.Equal(files, done.DoneFiles);
            using (var db = new SageLightDbContext())
            {
                Assert.Equal(msgBefore, db.ProjChatMessages.AsNoTracking().Count(m => m.GroupId == ProjectId));
                Assert.Equal((int)UploadTaskDomain.ProjectFiles,
                    db.ProjUploadTasks.AsNoTracking().Single(t => t.UploadTaskId == taskId).TaskType);
            }
            var destRoot = Path.Combine(FilesRoot, ProjectId.ToString(), name);
            Assert.True(Directory.Exists(destRoot), $"新根未落盘：{destRoot}");
            var destFiles = Directory.EnumerateFiles(destRoot, "*", SearchOption.AllDirectories).ToList();
            Assert.Equal(files, destFiles.Count);
            Assert.Equal(bytes, destFiles.Sum(f => new FileInfo(f).Length));
        }
        finally
        {
            Reset("PfE2E");
            try { Directory.Delete(src, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-PFE2E-02 上传中暂停→继续→完成；targetPrefix 落子目录")]
    public async Task T2_PauseResume_AndTargetPrefix()
    {
        ChatUploadManagerTests.RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        RequireServer();
        var (src, name, files, _) = ChatUploadManagerTests.MakeSourceFolder("PfE2EPause", 200, 4096);
        Reset("PfE2EPause");
        try
        {
            using var manager = new ChatUploadManager();
            var taskId = 0;
            var paused = false;
            manager.ProgressChanged += id =>
            {
                if (paused || id != taskId) return;
                if (manager.GetSnapshot(taskId) is { Status: UploadTaskStatus.Uploading, DoneFiles: >= 3 })
                {
                    manager.Pause(taskId);
                    paused = true;
                }
            };
            manager.TaskStateChanged += id =>
            {
                if (id != taskId) return;
                if (manager.GetSnapshot(taskId) is { Status: UploadTaskStatus.Paused })
                    manager.Resume(taskId);   // 模拟用户点「继续」
            };
            taskId = manager.Enqueue(ProjectId, src, UploadTaskDomain.ProjectFiles, "PfE2EPause");

            var done = await ChatUploadManagerTests.WaitTerminalAsync(manager, taskId, Terminal);
            Assert.Multiple(() =>
            {
                Assert.True(paused, "未观测到上传中窗口（用例失效，需加大文件数）");
                Assert.Equal(UploadTaskStatus.Completed, done.Status);
                Assert.Equal(files, done.TotalFiles);
            });
            // targetPrefix 生效：落盘在 PfE2EPause/<源文件夹名>/ 下
            var destRoot = Path.Combine(FilesRoot, ProjectId.ToString(), "PfE2EPause", name);
            Assert.True(Directory.Exists(destRoot), "targetPrefix 未生效");
            Assert.Equal(files, Directory.EnumerateFiles(destRoot, "*", SearchOption.AllDirectories).Count());
        }
        finally
        {
            Reset("PfE2EPause");
            try { Directory.Delete(src, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-PFE2E-03 单文件下载：半截 .part Range 续传到完整，内容逐字节一致")]
    public async Task T5_SingleFileDownload_ResumesFromPart()
    {
        ChatUploadManagerTests.RequireNoAppProcess();
        RequireServer();
        var content = new byte[10000];
        new Random(42).NextBytes(content);
        // 下载读 COS：经上传端点造数据（双写 COS+本地）
        await ServerProbeFiles.UploadAsync("projectfiles", ProjectId, "PfDl/a.dat", content);
        var targetDir = Path.Combine(Path.GetTempPath(), "qqcpa-pfdl-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(targetDir);
        try
        {
            var svc = new ChatFileService(null, "projectfiles");
            var target = Path.Combine(targetDir, "a.dat");
            var part = target + ChatFolderDownloader.PartSuffix;
            File.WriteAllBytes(part, content.Take(4000).ToArray());   // 模拟上次中断的半截

            var n = await svc.DownloadToFileAsync(ProjectId, "PfDl/a.dat", part, new Progress<long>(_ => { }));

            Assert.Equal(10000, n);   // 4000 起步 + Range 续传 6000
            Assert.True(File.ReadAllBytes(part).SequenceEqual(content));
            File.Move(part, target, true);   // 面板同款：长度校验后改名就位
            Assert.True(File.ReadAllBytes(target).SequenceEqual(content));
        }
        finally
        {
            try { Directory.Delete(targetDir, true); } catch { }
            try { Directory.Delete(Path.Combine(FilesRoot, ProjectId.ToString(), "PfDl"), true); } catch { }
            ServerProbeFiles.CleanupCos("projectfiles", ProjectId, "PfDl");
        }
    }

    [Fact(DisplayName = "TC-PFE2E-04 文件夹整包下载：文件级跳过 + .part 续传（下载器指向新根）")]
    public async Task T5b_FolderDownload_SkipsCompleteResumesPart()
    {
        RequireServer();
        var prefix = $"PfDlFolder-{Guid.NewGuid():N}";
        var root = Path.Combine(FilesRoot, ProjectId.ToString(), prefix);
        // 清单读 COS：经上传端点造数据（本地副本由双写生成，下载端仍从本地读取）
        await ServerProbeFiles.UploadAsync("projectfiles", ProjectId, $"{prefix}/a.txt", new byte[100]);
        await ServerProbeFiles.UploadAsync("projectfiles", ProjectId, $"{prefix}/b.bin", new byte[5000]);
        await ServerProbeFiles.UploadAsync("projectfiles", ProjectId, $"{prefix}/sub/c.txt", new byte[200]);
        var targetRoot = Path.Combine(Path.GetTempPath(), "qqcpa-pfdlf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(targetRoot);
        File.WriteAllBytes(Path.Combine(targetRoot, "a.txt"), new byte[100]);       // 已完整 → 跳过
        File.WriteAllBytes(Path.Combine(targetRoot, "b.bin.part"), new byte[2000]); // 半截 → 续传
        try
        {
            var svc = new ChatFileService(null, "projectfiles");
            var downloader = new ChatFolderDownloader(svc);
            var res = await downloader.RunAsync(ProjectId, prefix, targetRoot);

            Assert.Equal(0, res.FailedPaths.Count);
            Assert.Equal(1, res.Skipped);
            Assert.Equal(2, res.Downloaded);   // b.bin（续传）+ c.txt（全新）
            Assert.True(File.Exists(Path.Combine(targetRoot, "sub", "c.txt")));
            Assert.False(File.Exists(Path.Combine(targetRoot, "b.bin.part")));
        }
        finally
        {
            try { Directory.Delete(targetRoot, true); } catch { }
            try { Directory.Delete(root, true); } catch { }
            ServerProbeFiles.CleanupCos("projectfiles", ProjectId, prefix);
        }
    }
}
