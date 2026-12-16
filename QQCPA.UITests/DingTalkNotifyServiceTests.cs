using System;
using System.Collections.Generic;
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
/// 钉钉机器人提醒服务直测：
/// 1) 三个文案构造器与收件人筛选为纯函数，内存直测；
/// 2) Notify* 用 BackendSession 真库 + fake IDingTalkClient，全程不触网。
/// 每个真库用例用 "dt-test-{guid}" 前缀隔离临时映射行，finally 按快照 + 前缀清理。
/// </summary>
[Collection("QQCPA Backend")]
public class DingTalkNotifyServiceTests
{
    private readonly ITestOutputHelper _out;
    private readonly string _prefix = "dt-test-" + Guid.NewGuid().ToString("N");

    public DingTalkNotifyServiceTests(ITestOutputHelper output) => _out = output;

    // ---------------------------------------------------------------- 文案（纯）

    [Fact(DisplayName = "TC-DTN-01 BuildTextMessage 精确模板（无 URL：纯文本，链接缺省退化）")]
    public void BuildTextMessage_ExactTemplate()
    {
        Assert.Equal("【QQCPA·某项目】张三：今晚发版",
            DingTalkNotifyService.BuildTextMessage("某项目", "张三", "今晚发版", null));
    }

    [Fact(DisplayName = "TC-DTN-02 DomainLabel：Chat=群聊，ProjectFiles=文件管理")]
    public void DomainLabel_MapsBothDomains()
    {
        Assert.Equal("群聊", DingTalkNotifyService.DomainLabel(UploadTaskDomain.Chat));
        Assert.Equal("文件管理", DingTalkNotifyService.DomainLabel(UploadTaskDomain.ProjectFiles));
    }

    // ------------------------------------------------------- 通知推送（纯函数）

    [Fact(DisplayName = "TC-DTN-N5 ParseToUserIds：null/空串/非数字 → 空表")]
    public void ParseToUserIds_NullOrGarbage_ReturnsEmpty()
    {
        Assert.Empty(DingTalkNotifyService.ParseToUserIds(null));
        Assert.Empty(DingTalkNotifyService.ParseToUserIds(""));
        Assert.Empty(DingTalkNotifyService.ParseToUserIds("abc"));
    }

    [Fact(DisplayName = "TC-DTN-N6 ParseToUserIds：逗号分隔解析、Trim、过滤、去重保序")]
    public void ParseToUserIds_ParsesTrimsFiltersAndDistincts()
    {
        Assert.Equal(new List<int> { 211, 290 },
            DingTalkNotifyService.ParseToUserIds("211,290"));
        Assert.Equal(new List<int> { 211, 290 },
            DingTalkNotifyService.ParseToUserIds(" 211 , 290 "));
        Assert.Equal(new List<int> { 211, 290 },
            DingTalkNotifyService.ParseToUserIds("211,290,211,x"));
    }

    [Fact(DisplayName = "TC-DTN-N7 BuildInformationMessage 精确模板")]
    public void BuildInformationMessage_ExactTemplate()
    {
        Assert.Equal("【QQCPA·通知】张三：放假通知\n明天放假",
            DingTalkNotifyService.BuildInformationMessage("张三", "放假通知", "明天放假"));
    }

    [Fact(DisplayName = "TC-DTN-N8 BuildInformationTitle 精确模板")]
    public void BuildInformationTitle_ExactTemplate()
    {
        Assert.Equal("QQCPA·放假通知",
            DingTalkNotifyService.BuildInformationTitle("放假通知"));
    }

    [Fact(DisplayName = "TC-DTN-03 BuildUploadMessage 单文件：无枚举顿号")]
    public void BuildUploadMessage_SingleFile()
    {
        Assert.Equal("【QQCPA·某项目】张三 上传了文件 a.pdf（群聊）",
            DingTalkNotifyService.BuildUploadMessage(
                "某项目", "张三", new[] { "a.pdf" }, UploadTaskDomain.Chat, null));
    }

    [Fact(DisplayName = "TC-DTN-04 BuildUploadMessage 恰好 3 个文件全部列出")]
    public void BuildUploadMessage_ThreeFiles()
    {
        Assert.Equal("【QQCPA·某项目】张三 上传了文件 a.pdf、b.docx、c.xlsx（文件管理）",
            DingTalkNotifyService.BuildUploadMessage(
                "某项目", "张三", new[] { "a.pdf", "b.docx", "c.xlsx" },
                UploadTaskDomain.ProjectFiles, null));
    }

    [Fact(DisplayName = "TC-DTN-05 BuildUploadMessage 4 个文件：前 3 个 + 等 4 个文件")]
    public void BuildUploadMessage_FourFiles()
    {
        Assert.Equal("【QQCPA·某项目】张三 上传了文件 a.pdf、b.docx、c.xlsx 等 4 个文件（群聊）",
            DingTalkNotifyService.BuildUploadMessage(
                "某项目", "张三", new[] { "a.pdf", "b.docx", "c.xlsx", "d.ppt" },
                UploadTaskDomain.Chat, null));
    }

    [Fact(DisplayName = "TC-DTN-06 BuildFolderMessage 精确模板")]
    public void BuildFolderMessage_ExactTemplate()
    {
        Assert.Equal("【QQCPA·某项目】张三 上传了文件夹 资料（3 个文件）（文件管理）",
            DingTalkNotifyService.BuildFolderMessage(
                "某项目", "张三", "资料", 3, UploadTaskDomain.ProjectFiles, null));
    }

    [Fact(DisplayName = "TC-DTN-07 SelectRecipients：排除发送者、离职 0/29，按 UserId 去重")]
    public void SelectRecipients_ExcludesSenderAndInactive_Dedupes()
    {
        var members = new List<(int UserId, short Status)>
        {
            (1, (short)27),   // 在职
            (2, (short)28),   // 发送者（也被排除）
            (3, (short)29),   // 终止
            (4, (short)0),    // 离职
            (1, (short)27),   // 重复行
            (5, (short)27),   // 在职
        };

        var recipients = DingTalkNotifyService.SelectRecipients(members, senderId: 2);

        Assert.Equal(new[] { 1, 5 }, recipients);
    }

    [Fact(DisplayName = "TC-DTN-12 BuildTextMessage 带 URL：项目名为 markdown 链接")]
    public void BuildTextMessage_WithUrl_ProjectNameIsMarkdownLink()
    {
        Assert.Equal(
            "【QQCPA·[某项目](https://x.hn.takin.cc/projects/390)】张三：今晚发版",
            DingTalkNotifyService.BuildTextMessage(
                "某项目", "张三", "今晚发版", "https://x.hn.takin.cc/projects/390"));
    }

    [Fact(DisplayName = "TC-DTN-13 项目名含方括号/反斜杠转义，链接不被破坏")]
    public void ProjectNameMarkdown_EscapesBrackets()
    {
        Assert.Equal(
            "[测试\\[一\\]期](https://x/projects/1)",
            DingTalkNotifyService.ProjectNameMarkdown("测试[一]期", "https://x/projects/1"));
        // 反斜杠本身也要转义（否则出现 \[ 这种半转义，破坏链接文本）
        Assert.Equal(
            "[测试\\\\一\\\\期](https://x/projects/1)",
            DingTalkNotifyService.ProjectNameMarkdown("测试\\一\\期", "https://x/projects/1"));
    }

    [Fact(DisplayName = "TC-DTN-14 BuildProjectUrl：null/空白/尾斜杠/正常")]
    public void BuildProjectUrl_TrimsAndFallsBackToNull()
    {
        Assert.Null(DingTalkNotifyService.BuildProjectUrl(1, null));
        Assert.Null(DingTalkNotifyService.BuildProjectUrl(1, "  "));
        Assert.Equal("https://x/projects/390", DingTalkNotifyService.BuildProjectUrl(
            390, "https://x/"));
        Assert.Equal("http://localhost:5002/projects/1", DingTalkNotifyService.BuildProjectUrl(
            1, "http://localhost:5002"));
    }

    [Fact(DisplayName = "TC-DTN-15 BuildTitle 精确模板")]
    public void BuildTitle_ExactTemplate()
        => Assert.Equal("QQCPA·某项目", DingTalkNotifyService.BuildTitle("某项目"));

    // ------------------------------------------------------------ 真库 Notify 流程

    [Fact(DisplayName = "TC-DTN-08 NotifyTextAsync：发送客户端抛异常也被吞掉（catch-all 契约）")]
    public async Task NotifyTextAsync_SendClientThrows_NeverPropagates()
    {
        BackendSession.LoginAsTestUser();
        var snapshot = SnapshotMappings();

        try
        {
            var pick = PickProjectWithNotifiableMembers();
            var distinct = DistinctMembers(pick.Members);
            var senderId = FirstActive(distinct).UserId;
            var recipient = UnmappedActiveRecipient(distinct, senderId);
            InsertMapping(recipient.UserId);

            var client = new ThrowOnSendClient();
            using (var db = new SageLightDbContext())
            {
                await new DingTalkNotifyService(db, client)
                    .NotifyTextAsync(pick.ProjectId, senderId, "测试消息");
            }

            _out.WriteLine($"发送尝试次数={client.SendAttempts}");
            Assert.True(client.SendAttempts > 0,
                "前置条件不满足：消息根本没走到发送客户端，无法验证 catch-all 契约");
        }
        finally
        {
            RestoreSnapshot(snapshot);
        }
    }

    [Fact(DisplayName = "TC-DTN-09 NotifyTextAsync：发往其它在职成员映射的钉钉 ID，文案含项目前后缀与发送者")]
    public async Task NotifyTextAsync_RealProject_SendsToOtherActiveMappedMembers()
    {
        BackendSession.LoginAsTestUser();
        var snapshot = SnapshotMappings();

        try
        {
            var pick = PickProjectWithNotifiableMembers();
            var distinct = DistinctMembers(pick.Members);
            var senderId = FirstActive(distinct).UserId;

            var recipients = DingTalkNotifyService.SelectRecipients(
                distinct.Select(m => (m.UserId, m.Status)).ToList(), senderId);
            Assert.NotEmpty(recipients);
            Assert.DoesNotContain(senderId, recipients);

            // 给尚无映射的收件人插临时映射；既有真实映射保留（同样应收到提醒）。
            List<int> alreadyMapped = LoadMappedUserIds(recipients);
            foreach (var userId in recipients.Where(id => !alreadyMapped.Contains(id)))
                InsertMapping(userId);

            var expectedDingTalkIds = LoadDingTalkIds(recipients);
            Assert.NotEmpty(expectedDingTalkIds);

            var senderName = LoadUserName(senderId);
            var projectName = LoadProjectName(pick.ProjectId);

            var client = new RecordingDingTalkClient();
            using (var db = new SageLightDbContext())
            {
                await new DingTalkNotifyService(db, client)
                    .NotifyTextAsync(pick.ProjectId, senderId, "今晚发版");
            }

            var call = Assert.Single(client.Calls);
            _out.WriteLine($"收件钉钉ID={string.Join(",", call.UserIds)}；文案={call.Content}");

            Assert.Equal(
                expectedDingTalkIds.OrderBy(id => id, StringComparer.Ordinal).ToList(),
                call.UserIds.OrderBy(id => id, StringComparer.Ordinal).ToList());
            Assert.Equal(
                DingTalkNotifyService.BuildTextMessage(projectName, senderName, "今晚发版", null),
                call.Content);
            Assert.Contains("【QQCPA·", call.Content);
            Assert.Contains(senderName, call.Content);
        }
        finally
        {
            RestoreSnapshot(snapshot);
        }
    }

    [Fact(DisplayName = "TC-DTN-10 NotifyUploadAsync 空清单不发机器人消息（无 SendRobotMessageAsync 调用）")]
    public async Task NotifyUploadAsync_EmptyOrNullList_DoesNotSend()
    {
        BackendSession.LoginAsTestUser();
        var snapshot = SnapshotMappings();

        try
        {
            var (projectId, senderId) = EnsureNotifiableTarget();

            var client = new RecordingDingTalkClient();
            using (var db = new SageLightDbContext())
            {
                var service = new DingTalkNotifyService(db, client);
                await service.NotifyUploadAsync(projectId, senderId,
                    Array.Empty<string>(), UploadTaskDomain.Chat);
                await service.NotifyUploadAsync(projectId, senderId,
                    null!, UploadTaskDomain.ProjectFiles);
            }

            Assert.Empty(client.Calls);
        }
        finally
        {
            RestoreSnapshot(snapshot);
        }
    }

    [Fact(DisplayName = "TC-DTN-11 串行连续两次 NotifyTextAsync：两次都完整走完发送（信号量不吞单）")]
    public async Task NotifyTextAsync_TwoSequentialCalls_BothSend()
    {
        BackendSession.LoginAsTestUser();
        var snapshot = SnapshotMappings();

        try
        {
            var (projectId, senderId) = EnsureNotifiableTarget();

            var client = new RecordingDingTalkClient();
            using (var db = new SageLightDbContext())
            {
                var service = new DingTalkNotifyService(db, client);
                await service.NotifyTextAsync(projectId, senderId, "第一条");
                await service.NotifyTextAsync(projectId, senderId, "第二条");
            }

            Assert.Equal(2, client.Calls.Count);
            Assert.Contains(client.Calls, c => c.Content.Contains("第一条"));
            Assert.Contains(client.Calls, c => c.Content.Contains("第二条"));
        }
        finally
        {
            RestoreSnapshot(snapshot);
        }
    }

    [Fact(DisplayName = "TC-DTN-16 NotifyTextAsync 带 URL：发 markdown 文案与 title")]
    public async Task NotifyTextAsync_WithUrl_SendsMarkdownAndTitle()
    {
        BackendSession.LoginAsTestUser();
        var snapshot = SnapshotMappings();

        try
        {
            var pick = PickProjectWithNotifiableMembers();
            var distinct = DistinctMembers(pick.Members);
            var senderId = FirstActive(distinct).UserId;

            var recipients = DingTalkNotifyService.SelectRecipients(
                distinct.Select(m => (m.UserId, m.Status)).ToList(), senderId);
            var alreadyMapped = LoadMappedUserIds(recipients);
            foreach (var userId in recipients.Where(id => !alreadyMapped.Contains(id)))
                InsertMapping(userId);

            var senderName = LoadUserName(senderId);
            var projectName = LoadProjectName(pick.ProjectId);
            const string baseUrl = "https://x.hn.takin.cc";
            var expectedUrl = DingTalkNotifyService.BuildProjectUrl(pick.ProjectId, baseUrl);
            Assert.NotNull(expectedUrl);

            var client = new RecordingDingTalkClient();
            using (var db = new SageLightDbContext())
            {
                await new DingTalkNotifyService(db, client, baseUrl)
                    .NotifyTextAsync(pick.ProjectId, senderId, "今晚发版");
            }

            var call = Assert.Single(client.Calls);
            _out.WriteLine($"title={call.Title}；文案={call.Content}");

            Assert.Equal(DingTalkNotifyService.BuildTitle(projectName), call.Title);
            Assert.Equal(
                DingTalkNotifyService.BuildTextMessage(projectName, senderName, "今晚发版", expectedUrl),
                call.Content);
        }
        finally
        {
            RestoreSnapshot(snapshot);
        }
    }

    // ---------------------------------------------------- 通知推送（行为，真库）

    [Fact(DisplayName = "TC-DTN-N1 NotifyInformationAsync：ToUser 名单只发有映射者，排除发送者，文案/标题精确")]
    public async Task NotifyInformationAsync_ToUserList_SendsOnlyMappedRecipient()
    {
        BackendSession.LoginAsTestUser();
        var snapshot = SnapshotMappings();

        try
        {
            // 三个在职且无既有映射的真人：sender 也插临时映射（确保「排除发送者」真的被测到——
            // 若 sender 无映射，即使实现没排除也发不出去，测试会假绿）、a 插临时映射（唯一收件人）、c 无映射。
            var ids = PickActiveUnmappedUserIds(3);
            var senderId = ids[0];
            var a = ids[1];
            var c = ids[2];
            InsertMapping(senderId);
            InsertMapping(a);

            var senderDingTalkIds = LoadDingTalkIds(new List<int> { senderId });
            Assert.Single(senderDingTalkIds);
            var expectedDingTalkIds = LoadDingTalkIds(new List<int> { a });
            Assert.Single(expectedDingTalkIds);
            var senderName = LoadUserName(senderId);

            var client = new RecordingDingTalkClient();
            using (var db = new SageLightDbContext())
            {
                await new DingTalkNotifyService(db, client)
                    .NotifyInformationAsync($"{senderId},{a},{c}", senderId, "测试通知", "测试内容");
            }

            var call = Assert.Single(client.Calls);
            _out.WriteLine($"收件钉钉ID={string.Join(",", call.UserIds)}；标题={call.Title}；文案={call.Content}");

            Assert.Equal(expectedDingTalkIds, call.UserIds);
            Assert.DoesNotContain(senderDingTalkIds[0], call.UserIds);
            Assert.Equal(
                DingTalkNotifyService.BuildInformationMessage(senderName, "测试通知", "测试内容"),
                call.Content);
            Assert.Equal(
                DingTalkNotifyService.BuildInformationTitle("测试通知"), call.Title);
        }
        finally
        {
            RestoreSnapshot(snapshot);
        }
    }

    [Fact(DisplayName = "TC-DTN-N2 NotifyInformationAsync：ToUser 为空 → 广播全体在职（排除发送者）有映射用户")]
    public async Task NotifyInformationAsync_EmptyToUser_BroadcastsAllActiveMapped()
    {
        BackendSession.LoginAsTestUser();
        var snapshot = SnapshotMappings();

        try
        {
            // 发送者与收件人各插临时映射（发送者虽有映射也必须被排除），
            // 再给一个离职/终止用户插临时映射（不得收到广播）。
            var ids = PickActiveUnmappedUserIds(2);
            var senderId = ids[0];
            var target = ids[1];
            InsertMapping(senderId);
            InsertMapping(target);
            var inactiveId = PickInactiveUnmappedUserIds(1)[0];
            InsertMapping(inactiveId);

            var senderDingTalkIds = LoadDingTalkIds(new List<int> { senderId });
            var targetDingTalkIds = LoadDingTalkIds(new List<int> { target });
            var inactiveDingTalkIds = LoadDingTalkIds(new List<int> { inactiveId });
            Assert.Single(senderDingTalkIds);
            Assert.Single(targetDingTalkIds);
            Assert.Single(inactiveDingTalkIds);

            // 预言不走实现的 SQL 谓词：按 DingTalkUserMatcher.IsActive 在内存里判在职。
            List<int> activeAll;
            using (var db0 = new SageLightDbContext())
            {
                var users = db0.SysUsers.AsNoTracking()
                    .Select(u => new { u.UserId, u.Status })
                    .ToList();
                activeAll = users.Where(u => DingTalkUserMatcher.IsActive(u.Status))
                    .Select(u => u.UserId)
                    .ToList();
            }
            var expected = LoadDingTalkIds(activeAll.Where(id => id != senderId).ToList());
            Assert.NotEmpty(expected);

            var client = new RecordingDingTalkClient();
            using (var db = new SageLightDbContext())
            {
                await new DingTalkNotifyService(db, client)
                    .NotifyInformationAsync("", senderId, "广播通知", "全员内容");
            }

            var call = Assert.Single(client.Calls);
            _out.WriteLine($"广播收件数={call.UserIds.Count}");

            Assert.Equal(
                expected.OrderBy(id => id, StringComparer.Ordinal).ToList(),
                call.UserIds.OrderBy(id => id, StringComparer.Ordinal).ToList());
            Assert.DoesNotContain(senderDingTalkIds[0], call.UserIds);
            Assert.Contains(targetDingTalkIds[0], call.UserIds);
            Assert.DoesNotContain(inactiveDingTalkIds[0], call.UserIds);
            Assert.Contains("广播通知", call.Title);
            Assert.Contains("全员内容", call.Content);
        }
        finally
        {
            RestoreSnapshot(snapshot);
        }
    }

    [Fact(DisplayName = "TC-DTN-N9 NotifyInformationAsync：ToUser 中的离职/终止用户（即使有钉钉映射）不得收到")]
    public async Task NotifyInformationAsync_InactiveRecipientExcluded()
    {
        BackendSession.LoginAsTestUser();
        var snapshot = SnapshotMappings();

        try
        {
            var inactiveId = PickInactiveUnmappedUserIds(1)[0];
            InsertMapping(inactiveId);

            var ids = PickActiveUnmappedUserIds(2);
            var senderId = ids[0];
            var recipient = ids[1];
            InsertMapping(recipient);

            var inactiveDingTalk = LoadDingTalkIds(new List<int> { inactiveId });
            var recipientDingTalk = LoadDingTalkIds(new List<int> { recipient });
            Assert.Single(inactiveDingTalk);
            Assert.Single(recipientDingTalk);

            var client = new RecordingDingTalkClient();
            using (var db = new SageLightDbContext())
            {
                await new DingTalkNotifyService(db, client)
                    .NotifyInformationAsync($"{inactiveId},{recipient}", senderId, "标题", "内容");
            }

            var call = Assert.Single(client.Calls);
            _out.WriteLine($"收件钉钉ID={string.Join(",", call.UserIds)}");

            Assert.Equal(recipientDingTalk, call.UserIds);
            Assert.DoesNotContain(inactiveDingTalk[0], call.UserIds);
        }
        finally
        {
            RestoreSnapshot(snapshot);
        }
    }

    [Fact(DisplayName = "TC-DTN-N3 NotifyInformationAsync：ToUser 非空但全无映射 → 静默不发")]
    public async Task NotifyInformationAsync_AllUnmapped_DoesNotSend()
    {
        BackendSession.LoginAsTestUser();
        var snapshot = SnapshotMappings();

        try
        {
            // 两个在职且无映射的真人：一个当发送者、一个当收件人。
            var ids = PickActiveUnmappedUserIds(2);
            var senderId = ids[0];
            var c = ids[1];

            var client = new RecordingDingTalkClient();
            using (var db = new SageLightDbContext())
            {
                await new DingTalkNotifyService(db, client)
                    .NotifyInformationAsync(c.ToString(), senderId, "标题", "内容");
            }

            Assert.Empty(client.Calls);
        }
        finally
        {
            RestoreSnapshot(snapshot);
        }
    }

    [Fact(DisplayName = "TC-DTN-N4 NotifyInformationAsync：机器人发送抛异常 → await 不抛（catch-all 契约）")]
    public async Task NotifyInformationAsync_ClientThrows_NeverPropagates()
    {
        BackendSession.LoginAsTestUser();
        var snapshot = SnapshotMappings();

        try
        {
            var ids = PickActiveUnmappedUserIds(2);
            var senderId = ids[0];
            var a = ids[1];
            InsertMapping(a);

            var client = new ThrowOnSendClient();
            using (var db = new SageLightDbContext())
            {
                // 不抛即通过（契约：任何异常绝不向调用方传播）。
                await new DingTalkNotifyService(db, client)
                    .NotifyInformationAsync(a.ToString(), senderId, "标题", "内容");
            }
            Assert.Equal(1, client.SendAttempts);
        }
        finally
        {
            RestoreSnapshot(snapshot);
        }
    }

    /// <summary>挑 count 个在职且无任何钉钉映射的真人 UserId（在职判定走 DingTalkUserMatcher.IsActive，
    /// 不用实现的 SQL 谓词做预言——避免循环验证）。</summary>
    private static List<int> PickActiveUnmappedUserIds(int count)
    {
        List<int> candidates;
        using (var db = new SageLightDbContext())
        {
            var users = db.SysUsers.AsNoTracking()
                .OrderBy(u => u.UserId)
                .Select(u => new { u.UserId, u.Status })
                .ToList();
            candidates = users.Where(u => DingTalkUserMatcher.IsActive(u.Status))
                .Select(u => u.UserId)
                .ToList();
        }

        var mapped = LoadMappedUserIds(candidates);
        var picked = candidates.Where(id => !mapped.Contains(id)).Take(count).ToList();
        if (picked.Count < count)
            throw new InvalidOperationException($"前置条件不满足：在职未映射用户不足 {count} 个");
        return picked;
    }

    /// <summary>挑 count 个离职(0)/终止(29)且无任何钉钉映射的真人 UserId。</summary>
    private static List<int> PickInactiveUnmappedUserIds(int count)
    {
        List<int> candidates;
        using (var db = new SageLightDbContext())
        {
            var users = db.SysUsers.AsNoTracking()
                .OrderBy(u => u.UserId)
                .Select(u => new { u.UserId, u.Status })
                .ToList();
            candidates = users.Where(u => !DingTalkUserMatcher.IsActive(u.Status))
                .Select(u => u.UserId)
                .ToList();
        }

        var mapped = LoadMappedUserIds(candidates);
        var picked = candidates.Where(id => !mapped.Contains(id)).Take(count).ToList();
        if (picked.Count < count)
            throw new InvalidOperationException($"前置条件不满足：离职/终止且未映射用户不足 {count} 个");
        return picked;
    }

    /// <summary>挑一个真实项目，给全部非发送者的在职成员补齐临时映射：保证通知一定会走到发送客户端。</summary>
    private (int ProjectId, int SenderId) EnsureNotifiableTarget()
    {
        var pick = PickProjectWithNotifiableMembers();
        var distinct = DistinctMembers(pick.Members);
        var senderId = FirstActive(distinct).UserId;

        var recipients = DingTalkNotifyService.SelectRecipients(
            distinct.Select(m => (m.UserId, m.Status)).ToList(), senderId);
        var alreadyMapped = LoadMappedUserIds(recipients);
        foreach (var userId in recipients.Where(id => !alreadyMapped.Contains(id)))
            InsertMapping(userId);

        return (pick.ProjectId, senderId);
    }

    // ---------------------------------------------------------------------- fakes

    /// <summary>记录每次机器人发送（含 title）；通讯录不涉及，返回空。</summary>
    private sealed class RecordingDingTalkClient : IDingTalkClient
    {
        public List<(List<string> UserIds, string Content, string? Title)> Calls { get; } = new();

        public Task<List<DingTalkContact>> GetContactsAsync()
            => Task.FromResult(new List<DingTalkContact>());

        public Task<(bool Ok, string? Error)> SendRobotMessageAsync(
            IReadOnlyList<string> userIds, string content, string? title)
        {
            Calls.Add((userIds.ToList(), content, title));
            return Task.FromResult((true, (string?)null));
        }
    }

    /// <summary>发送恒抛异常：用于验证服务的 catch-all 契约。</summary>
    private sealed class ThrowOnSendClient : IDingTalkClient
    {
        public int SendAttempts { get; private set; }

        public Task<List<DingTalkContact>> GetContactsAsync()
            => Task.FromResult(new List<DingTalkContact>());

        public Task<(bool Ok, string? Error)> SendRobotMessageAsync(
            IReadOnlyList<string> userIds, string content, string? title)
        {
            SendAttempts++;
            throw new InvalidOperationException("测试：机器人发送失败");
        }
    }

    // -------------------------------------------------------------------- DB 工具

    /// <summary>取一个真实项目：至少 2 名在职成员，且至少 1 名非发送者的在职成员尚无钉钉映射。</summary>
    private (int ProjectId, List<(int UserId, short Status, string Name)> Members)
        PickProjectWithNotifiableMembers()
    {
        using var db = new SageLightDbContext();

        var projectIds = db.ProjGroupMembers.AsNoTracking()
            .Where(m => m.ProjectId != null && m.UserId != null)
            .Select(m => m.ProjectId!.Value)
            .Distinct()
            .Take(100)
            .ToList();

        foreach (var projectId in projectIds)
        {
            var members = LoadMembers(db, projectId);
            var distinct = DistinctMembers(members);
            var active = distinct.Where(m => DingTalkUserMatcher.IsActive(m.Status)).ToList();
            if (active.Count < 2) continue;

            var senderId = active[0].UserId;
            var mapped = LoadMappedUserIds(otherIds: distinct.Select(m => m.UserId).ToList());
            if (active.Skip(1).Any(m => !mapped.Contains(m.UserId)))
                return (projectId, distinct);
        }

        throw new InvalidOperationException(
            "真实库中找不到满足提醒测试条件的项目（至少 2 名在职成员，且有一名未映射的非发送者）");
    }

    private static List<(int UserId, short Status, string Name)> LoadMembers(
        SageLightDbContext db, int projectId)
    {
        var userIds = db.ProjGroupMembers.AsNoTracking()
            .Where(m => m.ProjectId == projectId && m.UserId != null)
            .Select(m => m.UserId!.Value)
            .Distinct()
            .ToList();
        if (userIds.Count == 0) return new List<(int, short, string)>();

        var users = db.SysUsers.AsNoTracking()
            .Where(u => userIds.Contains(u.UserId))
            .Select(u => new { u.UserId, u.Status, u.Name })
            .ToList();
        return users.Select(u => (u.UserId, u.Status, u.Name ?? string.Empty)).ToList();
    }

    private static List<(int UserId, short Status, string Name)> DistinctMembers(
        IReadOnlyList<(int UserId, short Status, string Name)> members)
        => members.GroupBy(m => m.UserId).Select(g => g.First()).ToList();

    private static (int UserId, short Status, string Name) FirstActive(
        IReadOnlyList<(int UserId, short Status, string Name)> members)
        => members.First(m => DingTalkUserMatcher.IsActive(m.Status));

    private static (int UserId, short Status, string Name) UnmappedActiveRecipient(
        IReadOnlyList<(int UserId, short Status, string Name)> members, int senderId)
    {
        var mapped = LoadMappedUserIds(members.Select(m => m.UserId).ToList());
        var recipient = members.FirstOrDefault(m =>
            m.UserId != senderId
            && DingTalkUserMatcher.IsActive(m.Status)
            && !mapped.Contains(m.UserId));
        if (recipient.UserId == 0)
            throw new InvalidOperationException("前置条件不满足：找不到未映射的在职收件人");
        return recipient;
    }

    private static List<int> LoadMappedUserIds(IReadOnlyList<int> otherIds)
    {
        using var db = new SageLightDbContext();
        return db.SysUserDingTalks.AsNoTracking()
            .Where(m => otherIds.Contains(m.UserId))
            .Select(m => m.UserId)
            .ToList();
    }

    private static List<string> LoadDingTalkIds(IReadOnlyList<int> userIds)
    {
        using var db = new SageLightDbContext();
        var ids = db.SysUserDingTalks.AsNoTracking()
            .Where(m => userIds.Contains(m.UserId))
            .Select(m => m.DingTalkUserId)
            .ToList();
        return ids.Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct()
            .ToList();
    }

    /// <summary>插入一条临时 auto 映射（DingTalkUserID 带本用例唯一前缀）。</summary>
    private void InsertMapping(int userId)
    {
        var stamp = new DateTime(2026, 11, 17, 8, 0, 0);
        using var db = new SageLightDbContext();
        db.SysUserDingTalks.Add(new SysUserDingTalk
        {
            UserId = userId,
            // DingTalkUserID 列为 64 字符：前缀 40 + "-" + 8 位 = 49，留足余量。
            DingTalkUserId = _prefix + "-" + Guid.NewGuid().ToString("N")[..8],
            DingTalkName = "测试钉钉",
            DingTalkDept = "",
            MatchType = "auto",
            SyncTime = stamp,
            CreateTime = stamp,
        });
        db.SaveChanges();
    }

    private static string LoadUserName(int userId)
    {
        using var db = new SageLightDbContext();
        var name = db.SysUsers.AsNoTracking()
            .Where(u => u.UserId == userId)
            .Select(u => u.Name)
            .FirstOrDefault();
        return string.IsNullOrWhiteSpace(name) ? "未知用户" : name;
    }

    private static string LoadProjectName(int projectId)
    {
        using var db = new SageLightDbContext();
        var name = db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ProjectId == projectId)
            .Select(p => p.Name)
            .FirstOrDefault();
        return string.IsNullOrWhiteSpace(name) ? "未知项目" : name;
    }

    /// <summary>真库全表快照；finally 用它补回本用例期间被意外改动的真实映射行。</summary>
    private static List<SysUserDingTalk> SnapshotMappings()
    {
        using var db = new SageLightDbContext();
        return db.SysUserDingTalks.AsNoTracking().ToList();
    }

    /// <summary>先清本用例前缀行，再把快照里缺失的真实行补回（跳过已被占用的 UserID/DingTalkUserID）。</summary>
    private void RestoreSnapshot(IReadOnlyList<SysUserDingTalk> snapshot)
    {
        CleanupByPrefix();
        if (snapshot.Count == 0) return;

        try
        {
            using var db = new SageLightDbContext();
            var existing = db.SysUserDingTalks.AsNoTracking()
                .Select(m => new { m.UserId, m.DingTalkUserId })
                .ToList();

            var missing = snapshot
                .Where(s => !existing.Any(e =>
                    e.UserId == s.UserId
                    || string.Equals(e.DingTalkUserId, s.DingTalkUserId, StringComparison.Ordinal)))
                .ToList();

            foreach (var s in missing)
            {
                db.SysUserDingTalks.Add(new SysUserDingTalk
                {
                    UserId = s.UserId,
                    DingTalkUserId = s.DingTalkUserId,
                    DingTalkName = s.DingTalkName,
                    DingTalkDept = s.DingTalkDept,
                    MatchType = s.MatchType,
                    SyncTime = s.SyncTime,
                    CreateTime = s.CreateTime,
                });
            }

            if (missing.Count > 0)
            {
                db.SaveChanges();
                _out.WriteLine($"已还原 {missing.Count} 行测试期间被删除的真实映射");
            }
        }
        catch (Exception ex)
        {
            _out.WriteLine($"还原映射行失败: {ex.Message}");
        }
    }

    private void CleanupByPrefix()
    {
        try
        {
            using var db = new SageLightDbContext();
            db.SysUserDingTalks.Where(m => m.DingTalkUserId.StartsWith(_prefix))
                .ExecuteDelete();
        }
        catch (Exception ex)
        {
            _out.WriteLine($"清理映射行失败: {ex.Message}");
        }
    }
}
