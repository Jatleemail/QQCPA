using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC013_ProjectChat;

/// <summary>聊天消息展示行。</summary>
public sealed record ChatMessageView(
    int MessageId,
    int? SenderId,
    string SenderName,
    string? Content,
    int MessageType,
    DateTime? SentAt,
    string FileName,
    string FilePath,
    long? FileSize,
    int? FileCount);

/// <summary>发送结果。</summary>
public sealed record ChatSendResult(bool Success, string? Error, ChatMessageView? Message);

/// <summary>钉钉机器人提醒（markdown 文案 + sampleMarkdown 标题）。</summary>
public sealed record DingTalkNotification(IReadOnlyList<string> UserIds, string Content, string Title);

/// <summary>
/// 群聊消息服务（移植 WPF ChatService 的落库/读取/已读/成员同步部分）。
/// WPF 端「客户端直写库 + hub 广播」的模式在 Web 不可行（浏览器无直连数据库能力），
/// 落库移到本服务，广播与钉钉提醒交给 FileServerBridge——写库与广播协议不变，
/// WPF 客户端收到的 MessageAdded 事件与桌面端自己发消息时完全一致。
/// </summary>
public sealed class ChatMessageService
{
    private const int RecentCount = 50;

    private readonly SageLightDbContext _db;
    private readonly string? _publicBaseUrl;

    public ChatMessageService(SageLightDbContext db, IConfiguration configuration)
    {
        _db = db;
        // App:PublicBaseUrl（钉钉 H5 公网地址）：未配置时提醒文案退化为纯文本（项目名不带链接）。
        _publicBaseUrl = configuration["App:PublicBaseUrl"];
    }

    // ---- 读取 ----

    /// <summary>最近 count 条消息（MessageID 升序返回）。</summary>
    public async Task<List<ChatMessageView>> LoadMessagesAsync(int projectId, int count = RecentCount)
        => await _db.ProjChatMessages.AsNoTracking()
            .Where(m => m.GroupId == projectId)
            .OrderByDescending(m => m.MessageId)
            .Take(count)
            .OrderBy(m => m.MessageId)
            .Select(m => ToView(m))
            .ToListAsync();

    /// <summary>更早的消息（比 beforeMessageId 更小）。</summary>
    public async Task<List<ChatMessageView>> LoadOlderAsync(int projectId, int beforeMessageId, int count = RecentCount)
        => await _db.ProjChatMessages.AsNoTracking()
            .Where(m => m.GroupId == projectId && m.MessageId < beforeMessageId)
            .OrderByDescending(m => m.MessageId)
            .Take(count)
            .OrderBy(m => m.MessageId)
            .Select(m => ToView(m))
            .ToListAsync();

    /// <summary>比 sinceMessageId 更新的消息（实时增量拉取）。</summary>
    public async Task<List<ChatMessageView>> LoadNewerAsync(int projectId, int sinceMessageId, int count = 200)
        => await _db.ProjChatMessages.AsNoTracking()
            .Where(m => m.GroupId == projectId && m.MessageId > sinceMessageId)
            .OrderBy(m => m.MessageId)
            .Take(count)
            .Select(m => ToView(m))
            .ToListAsync();

    public async Task<int> MemberCountAsync(int projectId)
        => await _db.ProjGroupMembers.AsNoTracking().CountAsync(m => m.ProjectId == projectId);

    /// <summary>用户显示名（聊天落库需要 SenderName；登录 claims 只有 LoginName）。</summary>
    public async Task<string?> GetUserNameAsync(int userId)
        => await _db.SysUsers.AsNoTracking()
            .Where(u => u.UserId == userId)
            .Select(u => u.Name)
            .FirstOrDefaultAsync();

    // ---- 发送（落库 + 广播由调用方编排） ----

    public async Task<ChatSendResult> SendTextAsync(int projectId, int userId, string userName, string content)
    {
        if (string.IsNullOrWhiteSpace(content)) return new ChatSendResult(false, "消息内容不能为空。", null);
        if (content.Length > 4000) return new ChatSendResult(false, "消息内容过长。", null);

        var msg = new ProjChatMessage
        {
            GroupId = projectId,
            SenderId = userId,
            SenderName = userName,
            MessageContent = content,
            MessageType = 0,
            DateTime = DateTime.Now,
            IsRead = false,
            IsDelivered = true
        };
        _db.ProjChatMessages.Add(msg);
        await _db.SaveChangesAsync();
        return new ChatSendResult(true, null, ToView(msg));
    }

    public async Task<ChatSendResult> AddFileMessageAsync(
        int projectId, int userId, string userName, string fileName, string relativePath, long size)
    {
        var msg = new ProjChatMessage
        {
            GroupId = projectId,
            SenderId = userId,
            SenderName = userName,
            MessageContent = null,
            MessageType = 1,
            FileName = fileName,
            FilePath = relativePath,
            FileSize = size,
            DateTime = DateTime.Now,
            IsRead = false,
            IsDelivered = true
        };
        _db.ProjChatMessages.Add(msg);
        await _db.SaveChangesAsync();
        return new ChatSendResult(true, null, ToView(msg));
    }

    /// <summary>同一项目下同相对路径的文件消息已存在？（防重复消息，与 WPF FileMessageExists 同口径）。</summary>
    public async Task<bool> FileMessageExistsAsync(int projectId, string relativePath)
        => await _db.ProjChatMessages.AsNoTracking()
            .AnyAsync(m => m.GroupId == projectId && m.FilePath == relativePath);

    /// <summary>把本项目内他人发来的消息记入已读表（去重、幂等；系统消息 SenderID=null 必须纳入）。</summary>
    public async Task MarkReadAsync(int projectId, int userId)
    {
        var unreadIds = await _db.ProjChatMessages.AsNoTracking()
            .Where(m => m.GroupId == projectId && (m.SenderId == null || m.SenderId != userId))
            .Select(m => m.MessageId)
            .ToListAsync();
        if (unreadIds.Count == 0) return;

        var existing = await _db.ProjMessageReadStatuses.AsNoTracking()
            .Where(r => r.GroupId == projectId && r.UserId == userId)
            .Select(r => r.MessageId)
            .ToListAsync();
        var existingSet = existing.Where(x => x.HasValue).Select(x => x!.Value).ToHashSet();

        var toInsert = unreadIds.Where(mid => !existingSet.Contains(mid)).ToList();
        if (toInsert.Count == 0) return;

        foreach (var mid in toInsert)
            _db.ProjMessageReadStatuses.Add(new ProjMessageReadStatus
            {
                MessageId = mid,
                GroupId = projectId,
                UserId = userId,
                ReadAtTime = DateTime.Now
            });
        await _db.SaveChangesAsync();
    }

    // ---- 权限与成员（移植 ProjectChatAccess） ----

    /// <summary>双重校验：admin 或（模块 003 权限 且 在成员表中）。</summary>
    public async Task<bool> CanAccessAsync(PermissionService permissions, int userId, string loginName, int projectId)
    {
        if (loginName == "admin" || permissions.IsSuperUser) return true;
        if (!permissions.CanLook("003")) return false;
        return await _db.ProjGroupMembers.AsNoTracking()
            .AnyAsync(m => m.ProjectId == projectId && m.UserId == userId);
    }

    /// <summary>把项目关联人（业务员/项目经理/助理/读者/编辑）同步进成员表（不存在才插入）。幂等。</summary>
    public async Task EnsureMembersAsync(int projectId)
    {
        var project = await _db.ProjBaseInfos.AsNoTracking()
            .FirstOrDefaultAsync(p => p.ProjectId == projectId);
        if (project is null) return;

        var userIds = new HashSet<int>();
        void AddUser(int? id) { if (id is > 0) userIds.Add(id.Value); }
        void AddUsers(string? csv)
        {
            if (string.IsNullOrWhiteSpace(csv)) return;
            foreach (var part in csv.Split(',', StringSplitOptions.RemoveEmptyEntries))
                if (int.TryParse(part.Trim(), out var id) && id > 0) userIds.Add(id);
        }
        AddUser(project.SalesUserId);
        AddUser(project.PmuserId);
        AddUsers(project.AssistantUserIds);
        AddUsers(project.ReaderId);
        AddUsers(project.EditorId);

        if (userIds.Count == 0) return;
        var existing = await _db.ProjGroupMembers
            .Where(m => m.ProjectId == projectId && userIds.Contains(m.UserId ?? 0))
            .Select(m => m.UserId)
            .ToListAsync();
        var existingSet = existing.Where(x => x.HasValue).Select(x => x!.Value).ToHashSet();

        foreach (var uid in userIds)
        {
            if (existingSet.Contains(uid)) continue;
            _db.ProjGroupMembers.Add(new ProjGroupMember
            {
                ProjectId = projectId,
                UserId = uid,
                IsRead = true,
                IsEdit = false
            });
        }
        await _db.SaveChangesAsync();
    }

    // ---- 钉钉提醒数据（移植 DingTalkNotifyService 的筛选，HTTP 交给 FileServerBridge） ----

    /// <summary>
    /// 计算文本消息的钉钉提醒收件人、markdown 文案（项目名带项目页超链接）与 title：项目成员、
    /// 排除发送者、排除非在职（29 终止/0 离职）、需要 Sys_UserDingTalk 映射。
    /// 返回 null = 无收件人（静默不发）。
    /// </summary>
    public async Task<DingTalkNotification?> BuildTextNotificationAsync(
        int projectId, int senderId, string senderName, string content)
    {
        const string unknownProjectName = "未知项目";
        const string unknownSenderName = "未知用户";

        var projectName = await _db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ProjectId == projectId)
            .Select(p => p.Name)
            .FirstOrDefaultAsync() ?? unknownProjectName;

        var members = await _db.ProjGroupMembers.AsNoTracking()
            .Where(m => m.ProjectId == projectId)
            .Select(m => m.UserId)
            .ToListAsync();
        var memberIds = members.Where(x => x.HasValue).Select(x => x!.Value)
            .Where(id => id != senderId)
            .Distinct()
            .ToList();
        if (memberIds.Count == 0) return null;

        // 非在职（Status 29 终止 / 0 离职）不发
        var activeUserIds = await _db.SysUsers.AsNoTracking()
            .Where(u => memberIds.Contains(u.UserId) && u.Status != 29 && u.Status != 0)
            .Select(u => u.UserId)
            .ToListAsync();
        if (activeUserIds.Count == 0) return null;

        var dingUserIds = await _db.SysUserDingTalks.AsNoTracking()
            .Where(d => activeUserIds.Contains(d.UserId))
            .Select(d => d.DingTalkUserId)
            .Distinct()
            .ToListAsync();
        if (dingUserIds.Count == 0) return null;

        var sender = string.IsNullOrWhiteSpace(senderName) ? unknownSenderName : senderName;
        var projectUrl = RobotMessageText.BuildProjectUrl(projectId, _publicBaseUrl);
        var message = RobotMessageText.BuildTextMessage(projectName, sender, content, projectUrl);
        return new DingTalkNotification(
            dingUserIds, message, RobotMessageText.BuildTitle(projectName));
    }

    /// <summary>文件上传提醒文案（≤3 全列，>3 列前 3 + 等 N 个文件；项目名带项目页超链接）。</summary>
    public async Task<DingTalkNotification?> BuildUploadNotificationAsync(
        int projectId, int senderId, string senderName, IReadOnlyList<string> fileNames)
    {
        if (fileNames.Count == 0) return null;

        const string unknownProjectName = "未知项目";
        const string unknownSenderName = "未知用户";
        var projectName = await _db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ProjectId == projectId)
            .Select(p => p.Name)
            .FirstOrDefaultAsync() ?? unknownProjectName;

        var members = await _db.ProjGroupMembers.AsNoTracking()
            .Where(m => m.ProjectId == projectId)
            .Select(m => m.UserId)
            .ToListAsync();
        var memberIds = members.Where(x => x.HasValue).Select(x => x!.Value)
            .Where(id => id != senderId)
            .Distinct()
            .ToList();
        if (memberIds.Count == 0) return null;

        var activeUserIds = await _db.SysUsers.AsNoTracking()
            .Where(u => memberIds.Contains(u.UserId) && u.Status != 29 && u.Status != 0)
            .Select(u => u.UserId)
            .ToListAsync();
        if (activeUserIds.Count == 0) return null;

        var dingUserIds = await _db.SysUserDingTalks.AsNoTracking()
            .Where(d => activeUserIds.Contains(d.UserId))
            .Select(d => d.DingTalkUserId)
            .Distinct()
            .ToListAsync();
        if (dingUserIds.Count == 0) return null;

        var sender = string.IsNullOrWhiteSpace(senderName) ? unknownSenderName : senderName;
        var projectUrl = RobotMessageText.BuildProjectUrl(projectId, _publicBaseUrl);
        var message = RobotMessageText.BuildUploadMessage(projectName, sender, fileNames, projectUrl);
        return new DingTalkNotification(
            dingUserIds, message, RobotMessageText.BuildTitle(projectName));
    }

    // ---- 内部 ----

    private static ChatMessageView ToView(ProjChatMessage m) => new(
        m.MessageId,
        m.SenderId,
        m.SenderName ?? "",
        m.MessageContent,
        m.MessageType ?? 0,
        m.DateTime,
        m.FileName ?? "",
        m.FilePath ?? "",
        m.FileSize,
        m.FileCount);
}
