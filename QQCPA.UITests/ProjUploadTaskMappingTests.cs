using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// Proj_UploadTask 与 Proj_ChatMessage.FileCount 的 EF 映射直测：
/// 真库写入 → 读回，确认 [Table]/[Column] 与 database/*.sql 的列名一致（拼错列名只有真库才报错）。
/// </summary>
[Collection("QQCPA Backend")]
public class ProjUploadTaskMappingTests
{
    private const int ProjectId = 52987;
    private readonly ITestOutputHelper _out;

    public ProjUploadTaskMappingTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-CHATTASK-01 ProjUploadTask 往返读写与默认值")]
    public void ProjUploadTask_RoundTrip()
    {
        var user = BackendSession.LoginAsTestUser();
        var probe = new ProjUploadTask
        {
            ProjectId = ProjectId,
            SenderId = user.UserId,
            FolderName = "MapProbe",
            SourcePath = @"C:\Work\AnimeProductionStudio",
            Status = 0,
            FailCount = 0,
            CreateTime = DateTime.Now,
            UpdateTime = DateTime.Now
        };

        using (var db = new SageLightDbContext())
        {
            db.ProjUploadTasks.Add(probe);
            db.SaveChanges();
        }
        _out.WriteLine($"插入 UploadTaskID={probe.UploadTaskId}");

        try
        {
            using var db = new SageLightDbContext();
            var back = db.ProjUploadTasks.AsNoTracking().First(t => t.UploadTaskId == probe.UploadTaskId);
            Assert.Equal(ProjectId, back.ProjectId);
            Assert.Equal(user.UserId, back.SenderId);
            Assert.Equal("MapProbe", back.FolderName);
            Assert.Equal(@"C:\Work\AnimeProductionStudio", back.SourcePath);
            Assert.Equal(0, back.Status);
            Assert.Null(back.TotalFiles);
            Assert.Null(back.DoneBytes);
            Assert.Null(back.LastError);
        }
        finally
        {
            using var db = new SageLightDbContext();
            db.ProjUploadTasks.Where(t => t.UploadTaskId == probe.UploadTaskId).ExecuteDelete();
        }
    }

    [Fact(DisplayName = "TC-CHATTASK-02 Proj_ChatMessage.FileCount 往返读写")]
    public void ChatMessage_FileCount_RoundTrip()
    {
        var user = BackendSession.LoginAsTestUser();
        var probe = new ProjChatMessage
        {
            GroupId = ProjectId,
            SenderId = user.UserId,
            SenderName = user.Name,
            MessageType = 2,
            FileName = "MapProbe",
            FilePath = "MapProbe",
            FileSize = 123,
            FileCount = 7,
            DateTime = DateTime.Now,
            IsRead = false,
            IsDelivered = true
        };

        using (var db = new SageLightDbContext())
        {
            db.ProjChatMessages.Add(probe);
            db.SaveChanges();
        }

        try
        {
            using var db = new SageLightDbContext();
            var back = db.ProjChatMessages.AsNoTracking().First(m => m.MessageId == probe.MessageId);
            Assert.Equal(2, back.MessageType);
            Assert.Equal(7, back.FileCount);
        }
        finally
        {
            using var db = new SageLightDbContext();
            db.ProjChatMessages.Where(m => m.MessageId == probe.MessageId).ExecuteDelete();
        }
    }
}
