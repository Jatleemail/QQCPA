using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>MessageType=2 文件夹消息的落库与幂等判据直测。</summary>
[Collection("QQCPA Backend")]
public class ChatFolderMessageTests
{
    private const int ProjectId = 52987;
    private const string Prefix = "MsgProbe";
    private readonly ITestOutputHelper _out;

    public ChatFolderMessageTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-CHATMSG-01 AddFolderMessageAsync 落库字段齐全且幂等判据可查")]
    public async Task AddFolderMessage_WritesFieldsAndExistenceProbe()
    {
        var user = BackendSession.LoginAsTestUser();
        var chat = new ChatService();

        using (var db = new SageLightDbContext())
            db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath == Prefix).ExecuteDelete();

        try
        {
            Assert.False(chat.FolderMessageExists(ProjectId, Prefix));
            var msg = await chat.AddFolderMessageAsync(ProjectId, Prefix, Prefix, 4096, 12);

            using (var db = new SageLightDbContext())
            {
                var row = db.ProjChatMessages.AsNoTracking().First(m => m.MessageId == msg.MessageId);
                Assert.Equal(2, row.MessageType);
                Assert.Null(row.MessageContent);
                Assert.Equal(Prefix, row.FileName);
                Assert.Equal(Prefix, row.FilePath);
                Assert.Equal(4096, row.FileSize);
                Assert.Equal(12, row.FileCount);
                Assert.Equal(user.UserId, row.SenderId);
            }

            Assert.True(chat.FolderMessageExists(ProjectId, Prefix));
            _out.WriteLine($"MessageID={msg.MessageId}");
        }
        finally
        {
            using var db = new SageLightDbContext();
            db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath == Prefix).ExecuteDelete();
        }
    }

    [Fact(DisplayName = "TC-CHATMSG-02 系统项目文件夹通知落库为类型3（SenderID=null/系统），判重可查")]
    public async Task AddSystemProjectFolderMessage_WritesType3SystemRow()
    {
        BackendSession.LoginAsTestUser();
        var path = $"历史文件/报告信息 # Test-{Guid.NewGuid():N}";
        var chat = new ChatService();

        using (var db = new SageLightDbContext())
            db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath == path).ExecuteDelete();

        try
        {
            Assert.False(chat.ProjectFolderMessageExists(ProjectId, path));
            var msg = await chat.AddSystemProjectFolderMessageAsync(
                ProjectId, "报告信息 # Test", path, "已创建主报告文件夹，群组成员可上传。");

            using (var db = new SageLightDbContext())
            {
                var row = db.ProjChatMessages.AsNoTracking().First(m => m.MessageId == msg.MessageId);
                Assert.Equal(3, row.MessageType);
                Assert.Null(row.SenderId);
                Assert.Equal("系统", row.SenderName);
                Assert.Equal("已创建主报告文件夹，群组成员可上传。", row.MessageContent);
                Assert.Equal("报告信息 # Test", row.FileName);
                Assert.Equal(path, row.FilePath);
                Assert.Equal(0, row.FileSize);
                Assert.Equal(0, row.FileCount);
            }

            Assert.True(chat.ProjectFolderMessageExists(ProjectId, path));
            Assert.False(chat.ProjectFolderMessageExists(ProjectId, path + "-missing"));
            _out.WriteLine($"MessageID={msg.MessageId}");
        }
        finally
        {
            using var db = new SageLightDbContext();
            db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath == path).ExecuteDelete();
        }
    }

    [Fact(DisplayName = "TC-CHATMSG-03 MarkReadAsync 把 SenderID=null 的系统消息计为已读")]
    public async Task MarkRead_MarksNullSenderSystemMessage()
    {
        var user = BackendSession.LoginAsTestUser();
        var path = $"历史文件/报告信息 # Read-{Guid.NewGuid():N}";
        var chat = new ChatService();
        var messageId = 0;

        using (var db = new SageLightDbContext())
            db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath == path).ExecuteDelete();

        try
        {
            var msg = await chat.AddSystemProjectFolderMessageAsync(
                ProjectId, "报告信息 # Read", path, "说明");
            messageId = msg.MessageId;

            await chat.MarkReadAsync(ProjectId);

            using var db = new SageLightDbContext();
            Assert.True(db.ProjMessageReadStatuses.AsNoTracking()
                .Any(r => r.MessageId == messageId && r.UserId == user.UserId),
                "SenderID=null 的系统消息未被标记已读（SQL NULL 比较陷阱）");
        }
        finally
        {
            using var db = new SageLightDbContext();
            db.ProjMessageReadStatuses.Where(r => r.MessageId == messageId).ExecuteDelete();
            db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath == path).ExecuteDelete();
        }
    }
}
