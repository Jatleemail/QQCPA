using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// Task 7 触发点接线直测：
/// 1) DingTalkNotifier=null 时各触发形态（null 条件调用）不抛出；
/// 2) ChatUploadManager 的文件夹收尾仅在**本轮有新上传文件**时、两个域各发一次 NotifyFolderAsync；
///    全部「已存在跳过」的重拖任务不发（spec §通知粒度）。
///
/// 面板的「本轮新文件聚合」无法在后端直测里驱动 WPF，故用 Manager 的 Finisher 直测缝
/// （FinishTaskForTestAsync，与 worker 的 FinishAsync 同一实现）代替；空清单不发单由
/// DingTalkNotifyServiceTests.TC-DTN-10 覆盖。
/// </summary>
[Collection("QQCPA Backend")]
public class DingTalkNotifyWiringTests
{
    private readonly ITestOutputHelper _out;
    private readonly string _prefix = "dt-test-wire-" + Guid.NewGuid().ToString("N");

    public DingTalkNotifyWiringTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-DTW-01 DingTalkNotifier=null：三个触发点用 null 条件调用均不抛出")]
    public void NullNotifier_NullConditionalCalls_DoNotThrow()
    {
        var chat = new ChatService("http://localhost:59999");
        Assert.Null(chat.DingTalkNotifier);

        // 与面板/Manager 生产代码完全一致的 fire-and-forget 形态。
        _ = chat.DingTalkNotifier?.NotifyTextAsync(projectId: 1, senderId: 1, content: "文本");
        _ = chat.DingTalkNotifier?.NotifyUploadAsync(
            projectId: 1, senderId: 1, new[] { "a.pdf" }, UploadTaskDomain.Chat);
        _ = chat.DingTalkNotifier?.NotifyFolderAsync(
            projectId: 1, senderId: 1, folderName: "资料", fileCount: 2,
            domain: UploadTaskDomain.ProjectFiles);

        // 工厂确实会创建非空实例（接线路径可用）。
        Assert.NotNull(DingTalkNotifyService.Create());
    }

    [Theory(DisplayName = "TC-DTW-02 文件夹任务完成：仅本轮有新上传文件才发一条提醒（两域）")]
    [InlineData(UploadTaskDomain.Chat, 3)]
    [InlineData(UploadTaskDomain.Chat, 0)]
    [InlineData(UploadTaskDomain.ProjectFiles, 3)]
    [InlineData(UploadTaskDomain.ProjectFiles, 0)]
    public async Task CompletedFolderTask_NotifiesOnlyWhenNewFilesUploaded(
        UploadTaskDomain domain, int newFilesUploaded)
    {
        BackendSession.LoginAsTestUser();
        var (projectId, senderId, _) = PickProjectWithActivePair();
        EnsureMappedRecipient(projectId, senderId);

        var folder = "dtwire-" + Guid.NewGuid().ToString("N")[..8];
        var client = new RecordingDingTalkClient();

        using var db = new SageLightDbContext();
        var notifier = new DingTalkNotifyService(db, client);
        var chat = new ChatService();
        chat.DingTalkNotifier = notifier;

        using var manager = new ChatUploadManager(chatService: chat);
        var task = new ProjUploadTask
        {
            ProjectId = projectId,
            SenderId = senderId,
            FolderName = folder,
            TaskType = (int)domain,
            Status = (int)UploadTaskStatus.Pending,
        };

        try
        {
            await manager.FinishTaskForTestAsync(
                task, totalFiles: 3, newFilesUploaded: newFilesUploaded);

            if (newFilesUploaded > 0)
            {
                WaitFor(() => client.Calls.Count > 0, TimeSpan.FromSeconds(20));
                var call = Assert.Single(client.Calls);
                _out.WriteLine($"域={domain}；文案={call.Content}");

                Assert.StartsWith("【QQCPA·", call.Content);
                Assert.Contains(folder, call.Content);
                Assert.Contains("3 个文件", call.Content);
                Assert.Contains(DingTalkNotifyService.DomainLabel(domain), call.Content);
            }
            else
            {
                // 全部「已存在跳过」：收尾照常完成，但不得发提醒。给错误实现留出足够时间暴露。
                await Task.Delay(TimeSpan.FromSeconds(2));
                Assert.Empty(client.Calls);
                _out.WriteLine($"域={domain}；全部跳过 → 未发送提醒（符合预期）");
            }

            using (var check = new SageLightDbContext())
            {
                var hasFolderMessage = check.ProjChatMessages.AsNoTracking().Any(
                    m => m.GroupId == projectId && m.MessageType == 2 && m.FilePath == folder);
                // 聊天域写唯一一条文件夹消息；文件管理域本来就不写消息，但提醒照发。
                Assert.Equal(domain == UploadTaskDomain.Chat, hasFolderMessage);
            }
        }
        finally
        {
            CleanupMappings();
            try
            {
                using var db2 = new SageLightDbContext();
                db2.ProjChatMessages
                    .Where(m => m.GroupId == projectId && m.MessageType == 2 && m.FilePath == folder)
                    .ExecuteDelete();
            }
            catch (Exception ex) { _out.WriteLine($"清理文件夹消息失败: {ex.Message}"); }
        }
    }

    // ---------------------------------------------------------------------- fakes

    private sealed class RecordingDingTalkClient : IDingTalkClient
    {
        public List<(List<string> UserIds, string Content)> Calls { get; } = new();

        public Task<List<DingTalkContact>> GetContactsAsync()
            => Task.FromResult(new List<DingTalkContact>());

        public Task<(bool Ok, string? Error)> SendRobotMessageAsync(
            IReadOnlyList<string> userIds, string content, string? title)
        {
            Calls.Add((userIds.ToList(), content));
            return Task.FromResult((true, (string?)null));
        }
    }

    // -------------------------------------------------------------------- DB 工具

    /// <summary>取一个真实项目：至少 2 名在职成员；返回 (项目, 发送者, 收件人候选)。</summary>
    private static (int ProjectId, int SenderId, int RecipientId) PickProjectWithActivePair()
    {
        using var db = new SageLightDbContext();
        var projectIds = db.ProjGroupMembers.AsNoTracking()
            .Where(m => m.ProjectId != null && m.UserId != null)
            .Select(m => m.ProjectId!.Value)
            .Distinct()
            .Take(200)
            .ToList();

        foreach (var projectId in projectIds)
        {
            var userIds = db.ProjGroupMembers.AsNoTracking()
                .Where(m => m.ProjectId == projectId && m.UserId != null)
                .Select(m => m.UserId!.Value)
                .Distinct()
                .ToList();
            if (userIds.Count < 2) continue;

            var users = db.SysUsers.AsNoTracking()
                .Where(u => userIds.Contains(u.UserId))
                .Select(u => new { u.UserId, u.Status })
                .ToList();
            var active = users
                .Where(u => DingTalkUserMatcher.IsActive(u.Status))
                .Select(u => u.UserId)
                .ToList();
            if (active.Count >= 2)
                return (projectId, active[0], active[1]);
        }

        throw new InvalidOperationException(
            "真实库中找不到满足接线测试条件的项目（至少 2 名在职成员）");
    }

    /// <summary>保证发送者之外至少一名在职成员有非空钉钉映射；没有行时插入本用例前缀的临时行。</summary>
    private void EnsureMappedRecipient(int projectId, int senderId)
    {
        using var db = new SageLightDbContext();
        var memberIds = db.ProjGroupMembers.AsNoTracking()
            .Where(m => m.ProjectId == projectId && m.UserId != null)
            .Select(m => m.UserId!.Value)
            .Distinct()
            .ToList();
        var activeIds = db.SysUsers.AsNoTracking()
            .Where(u => memberIds.Contains(u.UserId))
            .Select(u => new { u.UserId, u.Status })
            .ToList()
            .Where(u => u.UserId != senderId && DingTalkUserMatcher.IsActive(u.Status))
            .Select(u => u.UserId)
            .ToList();
        Assert.NotEmpty(activeIds);

        var existing = db.SysUserDingTalks.AsNoTracking()
            .Where(m => activeIds.Contains(m.UserId))
            .Select(m => new { m.UserId, m.DingTalkUserId })
            .ToList();

        var mapped = existing
            .Where(m => !string.IsNullOrWhiteSpace(m.DingTalkUserId))
            .Select(m => m.UserId)
            .ToList();
        if (mapped.Count > 0) return;

        var target = activeIds.FirstOrDefault(id => existing.All(e => e.UserId != id));
        Assert.True(target != 0,
            "前置条件不满足：所有在职收件人都已有空映射行，无法插入临时映射");

        var stamp = new DateTime(2026, 11, 17, 8, 0, 0);
        db.SysUserDingTalks.Add(new SysUserDingTalk
        {
            UserId = target,
            DingTalkUserId = _prefix + "-" + Guid.NewGuid().ToString("N")[..8],
            DingTalkName = "测试钉钉",
            DingTalkDept = "",
            MatchType = "manual",
            SyncTime = stamp,
            CreateTime = stamp,
        });
        db.SaveChanges();
    }

    private void CleanupMappings()
    {
        try
        {
            using var db = new SageLightDbContext();
            db.SysUserDingTalks
                .Where(m => m.DingTalkUserId.StartsWith(_prefix))
                .ExecuteDelete();
        }
        catch (Exception ex) { _out.WriteLine($"清理临时映射失败: {ex.Message}"); }
    }

    private static void WaitFor(Func<bool> condition, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            if (condition()) return;
            System.Threading.Thread.Sleep(50);
        }
        throw new TimeoutException($"条件未在 {timeout} 内成立");
    }
}
