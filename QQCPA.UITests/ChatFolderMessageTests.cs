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
}
