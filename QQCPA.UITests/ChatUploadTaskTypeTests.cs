using System;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>任务域隔离直测（spec 2026-09-16 §5.2/§7）：TaskType 落库、去重键含域、
/// targetPrefix 拼接、GetTasksFor 按域过滤。前置：无 QQCPA.exe 在跑。</summary>
[Collection("QQCPA Backend")]
public class ChatUploadTaskTypeTests
{
    private const int ProjectId = 52987;
    private const string ProbePrefix = "TaskTypeProbe";

    private readonly ITestOutputHelper _out;
    public ChatUploadTaskTypeTests(ITestOutputHelper output) => _out = output;

    private static void Cleanup()
    {
        using var db = new SageLightDbContext();
        db.ProjUploadTasks.Where(t => t.ProjectId == ProjectId && t.FolderName.StartsWith(ProbePrefix)).ExecuteDelete();
    }

    private static string MakeSource(string name)
    {
        var root = Path.Combine(Path.GetTempPath(), "qqcpa-pftask-src", name);
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "f0.txt"), "hello");
        return root;
    }

    [Fact(DisplayName = "TC-PFTASK-01 Enqueue 写 TaskType 与 targetPrefix 拼接的 FolderName；去重键含域")]
    public void Enqueue_WritesDomain_AndComposedPrefix()
    {
        ChatUploadManagerTests.RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        Cleanup();
        var src = MakeSource(ProbePrefix + "A");
        // 死端口：worker 拿到任务只会网络停靠，不产生任何服务端副作用
        using var manager = new ChatUploadManager(new ChatFileService("http://localhost:9"), null);
        try
        {
            var t1 = manager.Enqueue(ProjectId, src, UploadTaskDomain.ProjectFiles, ProbePrefix + "/sub");
            var t2 = manager.Enqueue(ProjectId, src, UploadTaskDomain.ProjectFiles, ProbePrefix + "/sub");
            Assert.Equal(t1, t2);   // 同键非终态复用，不产生第二条

            using (var db = new SageLightDbContext())
            {
                var row = db.ProjUploadTasks.AsNoTracking().Single(t => t.UploadTaskId == t1);
                Assert.Equal((int)UploadTaskDomain.ProjectFiles, row.TaskType);
                Assert.Equal(ProbePrefix + "/sub/" + ProbePrefix + "A", row.FolderName);
            }

            // 同名源、不同域 → 不误判重（第二条独立任务行）
            var t3 = manager.Enqueue(ProjectId, src);
            Assert.NotEqual(t1, t3);
            using (var db = new SageLightDbContext())
            {
                var row3 = db.ProjUploadTasks.AsNoTracking().Single(t => t.UploadTaskId == t3);
                Assert.Equal((int)UploadTaskDomain.Chat, row3.TaskType);
                Assert.Equal(ProbePrefix + "A", row3.FolderName);   // 聊天域无 targetPrefix
            }

            Assert.Equal(UploadTaskDomain.ProjectFiles, manager.GetSnapshot(t1)!.Domain);
        }
        finally
        {
            Cleanup();
            try { Directory.Delete(Path.GetDirectoryName(src)!, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-PFTASK-02 GetTasksFor 按域过滤，两域互不串")]
    public void GetTasksFor_FiltersByDomain()
    {
        BackendSession.LoginAsTestUser();
        Cleanup();
        var user = Session.CurrentUser!;
        using (var db = new SageLightDbContext())
        {
            db.ProjUploadTasks.Add(new ProjUploadTask
            {
                ProjectId = ProjectId, SenderId = user.UserId, FolderName = ProbePrefix + "Chat",
                SourcePath = @"C:\__missing__", Status = (int)UploadTaskStatus.Paused,
                TaskType = (int)UploadTaskDomain.Chat, CreateTime = DateTime.Now
            });
            db.ProjUploadTasks.Add(new ProjUploadTask
            {
                ProjectId = ProjectId, SenderId = user.UserId, FolderName = ProbePrefix + "PF",
                SourcePath = @"C:\__missing__", Status = (int)UploadTaskStatus.Paused,
                TaskType = (int)UploadTaskDomain.ProjectFiles, CreateTime = DateTime.Now
            });
            db.SaveChanges();
        }
        try
        {
            using var reader = new ChatUploadManager();   // 只读库，不启动 worker
            var chat = reader.GetTasksFor(ProjectId, UploadTaskDomain.Chat);
            var pf = reader.GetTasksFor(ProjectId, UploadTaskDomain.ProjectFiles);
            Assert.Contains(chat, s => s.FolderName == ProbePrefix + "Chat");
            Assert.DoesNotContain(chat, s => s.FolderName == ProbePrefix + "PF");
            Assert.Contains(pf, s => s.FolderName == ProbePrefix + "PF");
            Assert.DoesNotContain(pf, s => s.FolderName == ProbePrefix + "Chat");
        }
        finally { Cleanup(); }
    }

    [Fact(DisplayName = "TC-PFTASK-03 EF 映射往返：TaskType 读写一致")]
    public void TaskType_RoundTrips()
    {
        using var db = new SageLightDbContext();
        var row = new ProjUploadTask
        {
            ProjectId = ProjectId, SenderId = 1, FolderName = ProbePrefix + "Map",
            SourcePath = @"C:\__missing__", Status = (int)UploadTaskStatus.Canceled,
            TaskType = (int)UploadTaskDomain.ProjectFiles, CreateTime = DateTime.Now
        };
        db.ProjUploadTasks.Add(row);
        db.SaveChanges();
        try
        {
            var back = db.ProjUploadTasks.AsNoTracking().Single(t => t.UploadTaskId == row.UploadTaskId);
            Assert.Equal((int)UploadTaskDomain.ProjectFiles, back.TaskType);
        }
        finally { Cleanup(); }
    }
}
