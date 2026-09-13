using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 「进度可见范围：仅上传者可见」（spec §2）与「只有发起人本人」（spec §3.2）的直测。
///
/// 背景：<see cref="ChatUploadManager.GetTasksFor"/> 原先只按 ProjectId 过滤，快照也不带 SenderId，
/// 且 Pause/Resume/Retry/Cancel 完全没有归属校验——同一项目的其他成员既能看到别人上传的
/// 文件夹名 / 文件数 / 进度，也能暂停或取消别人的上传。
///
/// 构造方式：**不需要第二次登录**。过滤与守卫都以任务行的 SenderId 为准，与另一个用户是否真的
/// 登录无关，因此插一行 SenderId=库中另一位真实用户 的探针任务即可复刻该场景。
/// 探针行的 Status 一律不为 0（待传），避免被 worker 的轮询抢走。
/// </summary>
[Collection("QQCPA Backend")]
public class ChatUploadOwnershipTests
{
    private const int ProjectId = 52987;

    /// <summary>本人探针行前缀（用于确认「本人可见」的正向路径）。</summary>
    private const string MinePrefix = "OwnershipProbeMine";

    /// <summary>他人探针行前缀（独立可辨，清理精确）。</summary>
    private const string ForeignPrefix = "ForeignOwnerProbe";

    private readonly ITestOutputHelper _out;

    public ChatUploadOwnershipTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-CHATUP-F09 归属隔离：GetTasksFor 只返回本人的任务，非发起人的控制调用一律空操作")]
    public void Tasks_AndControls_AreScopedToOwner()
    {
        ChatUploadManagerTests.RequireNoAppProcess();
        var me = BackendSession.LoginAsTestUser();
        var foreign = PickForeignUserId(me.UserId);

        Cleanup();
        SeedTask(me.UserId, MinePrefix, UploadTaskStatus.Uploading);
        SeedTask(foreign, ForeignPrefix + "-uploading", UploadTaskStatus.Uploading);
        SeedTask(foreign, ForeignPrefix + "-paused", UploadTaskStatus.Paused);
        SeedTask(foreign, ForeignPrefix + "-failed", UploadTaskStatus.Failed, "别人的失败原因");

        try
        {
            var mineId = TaskIdOf(MinePrefix);
            var foreignUploading = TaskIdOf(ForeignPrefix + "-uploading");
            var foreignPaused = TaskIdOf(ForeignPrefix + "-paused");
            var foreignFailed = TaskIdOf(ForeignPrefix + "-failed");
            var manager = ChatUploadManager.Instance;   // 面板用的就是这一个实例

            // 1) 仅上传者可见：本人的行在，别人的行全不在，且返回集合里没有任何一条不属于本人
            var tasks = manager.GetTasksFor(ProjectId);
            _out.WriteLine($"GetTasksFor 返回 {tasks.Count} 条；本人 {mineId} 在={tasks.Any(t => t.TaskId == mineId)}，" +
                           $"他人 {foreignUploading}/{foreignPaused}/{foreignFailed} 在=" +
                           $"{tasks.Any(t => t.TaskId == foreignUploading)}/{tasks.Any(t => t.TaskId == foreignPaused)}/{tasks.Any(t => t.TaskId == foreignFailed)}");
            Assert.Contains(tasks, t => t.TaskId == mineId);
            Assert.DoesNotContain(tasks, t => t.TaskId == foreignUploading);
            Assert.DoesNotContain(tasks, t => t.TaskId == foreignPaused);
            Assert.DoesNotContain(tasks, t => t.TaskId == foreignFailed);
            Assert.All(tasks, t => Assert.Equal(me.UserId, t.SenderId));

            // 2) GetSnapshot 保持不过滤：测试与 UI 之外的消费者依赖它
            var foreignSnap = manager.GetSnapshot(foreignUploading);
            Assert.NotNull(foreignSnap);
            Assert.Equal(foreign, foreignSnap!.SenderId);
            Assert.Equal(UploadTaskStatus.Uploading, foreignSnap.Status);

            // 3) 非发起人的四个控制调用全是空操作：状态、时间戳与其余列一格不动。
            //    逐个挑「若为本人则确实会生效」的状态，证明拦下它们的是归属校验而不是状态门。
            AssertNoOp("他人任务 Pause(上传中)", foreignUploading, () => manager.Pause(foreignUploading));
            AssertNoOp("他人任务 Cancel(上传中)", foreignUploading, () => manager.Cancel(foreignUploading));
            AssertNoOp("他人任务 Resume(已暂停)", foreignPaused, () => manager.Resume(foreignPaused));
            AssertNoOp("他人任务 Cancel(已暂停)", foreignPaused, () => manager.Cancel(foreignPaused));
            AssertNoOp("他人任务 Retry(失败)", foreignFailed, () => manager.Retry(foreignFailed));

            // 4) 反向对照：同一个调用换成本人就生效——守卫是「有分辨力」的，不是无差别拒绝
            manager.Pause(mineId);
            Assert.Equal(UploadTaskStatus.Paused, StatusOf(mineId));
            manager.Resume(mineId);
            Assert.Equal(UploadTaskStatus.Pending, StatusOf(mineId));
            _out.WriteLine($"本人路径对照：Pause→Paused、Resume→Pending 均生效（任务 {mineId}）");

            // 5) 别人的任务在上面所有调用之后仍是原样（最终再确认一次终态未被触碰）
            Assert.Equal(UploadTaskStatus.Uploading, StatusOf(foreignUploading));
            Assert.Equal(UploadTaskStatus.Paused, StatusOf(foreignPaused));
            Assert.Equal(UploadTaskStatus.Failed, StatusOf(foreignFailed));
        }
        finally
        {
            Cleanup();
        }
    }

    /// <summary>调用前后整行不变。UpdateTime 刻意播种为可辨识的旧值，任何写入都会暴露。</summary>
    private void AssertNoOp(string label, int taskId, Action call)
    {
        var before = ReadRow(taskId);
        call();
        var after = ReadRow(taskId);
        _out.WriteLine($"{label}: Status={before.Status}→{after.Status} UpdateTime={before.UpdateTime:HH:mm:ss}→{after.UpdateTime:HH:mm:ss}");
        Assert.Equal(before, after);
    }

    private sealed record RowState(
        int Status, DateTime UpdateTime, int? FailCount, string? LastError,
        int? TotalFiles, long? TotalBytes, int? DoneFiles, long? DoneBytes);

    private static RowState ReadRow(int taskId)
    {
        using var db = new SageLightDbContext();
        return db.ProjUploadTasks.AsNoTracking()
            .Where(t => t.UploadTaskId == taskId)
            .Select(t => new RowState(t.Status, t.UpdateTime ?? default, t.FailCount, t.LastError,
                                      t.TotalFiles, t.TotalBytes, t.DoneFiles, t.DoneBytes))
            .First();
    }

    private static UploadTaskStatus StatusOf(int taskId)
    {
        using var db = new SageLightDbContext();
        return (UploadTaskStatus)db.ProjUploadTasks.AsNoTracking()
            .Where(t => t.UploadTaskId == taskId).Select(t => t.Status).First();
    }

    private static int TaskIdOf(string folderName)
    {
        using var db = new SageLightDbContext();
        return db.ProjUploadTasks.AsNoTracking()
            .Where(t => t.ProjectId == ProjectId && t.FolderName == folderName)
            .Select(t => t.UploadTaskId)
            .First();
    }

    /// <summary>取库中一位**不是**当前登录用户的其他真实用户 id（本机库中即 admin）。</summary>
    private static int PickForeignUserId(int myUserId)
    {
        using var db = new SageLightDbContext();
        var id = db.SysUsers.AsNoTracking()
            .Select(u => u.UserId)
            .Where(u => u != myUserId)
            .OrderBy(u => u)
            .FirstOrDefault();
        if (id <= 0)
            throw new InvalidOperationException("库中没有第二位用户，无法构造「非发起人」场景");
        return id;
    }

    private static void SeedTask(int senderId, string folderName, UploadTaskStatus status, string? lastError = null)
    {
        using var db = new SageLightDbContext();
        db.ProjUploadTasks.Add(new ProjUploadTask
        {
            ProjectId = ProjectId,
            SenderId = senderId,
            FolderName = folderName,
            SourcePath = @"C:\__ownership_probe_missing__",
            Status = (int)status,
            TotalFiles = 10,
            TotalBytes = 1000,
            DoneFiles = 3,
            DoneBytes = 300,
            FailCount = 0,
            LastError = lastError ?? "",
            CreateTime = DateTime.Now,
            // 刻意取一个可辨识的旧时间：SetStatus/TrySetStatus 都会写 UpdateTime=Now，
            // 用 Now 播种会与真实写入落进同一时间刻度而掩盖空操作断言。
            UpdateTime = DateTime.Now.AddMinutes(-5)
        });
        db.SaveChanges();
    }

    /// <summary>精确删除本用例写下的两类探针行。</summary>
    private static void Cleanup()
    {
        using var db = new SageLightDbContext();
        db.ProjUploadTasks
            .Where(t => t.ProjectId == ProjectId
                        && (t.FolderName.StartsWith(MinePrefix) || t.FolderName.StartsWith(ForeignPrefix)))
            .ExecuteDelete();
    }
}
