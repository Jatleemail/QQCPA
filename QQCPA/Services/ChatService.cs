using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;
using System.Threading.Tasks;

namespace QQCPA.Services;

/// <summary>
/// 项目群聊客户端服务：成员同步/双重校验、消息落库读取、已读、SignalR 实时推送。
/// 约定：所有 DbContext 访问都在 WPF UI 线程（Dispatcher）上进行。
/// </summary>
public class ChatService
{
    private readonly SageLightDbContext _db = new();
    private readonly HubConnection _hub;
    private int _currentProjectId;

    /// <summary>收到服务器广播（projectId, messageId）时触发。</summary>
    public event Action<int, int>? MessageReceived;

    /// <summary>连接中断（重连中或已关闭）时触发。</summary>
    public event Action? ConnectionLost;

    /// <summary>重连成功并已重新入组后触发。</summary>
    public event Action? Reconnected;

    public ChatService()
    {
        var serverUrl = ConfigurationManager.AppSettings["ChatServerUrl"] ?? "http://localhost:5000";
        _hub = new HubConnectionBuilder()
            .WithUrl(serverUrl + "/chatHub")
            .WithAutomaticReconnect(new InfiniteRetryPolicy())
            .Build();
        _hub.On<int, int>("MessageAdded", (projectId, messageId) => MessageReceived?.Invoke(projectId, messageId));
        _hub.Reconnecting += _ => { ConnectionLost?.Invoke(); return Task.CompletedTask; };
        _hub.Closed += _ => { ConnectionLost?.Invoke(); return Task.CompletedTask; };
        _hub.Reconnected += async _ =>
        {
            if (_currentProjectId > 0)
            {
                try { await JoinProjectAsync(_currentProjectId); } catch { }
            }
            Reconnected?.Invoke();
        };
    }

    public bool IsConnected => _hub.State == HubConnectionState.Connected;

    public async Task ConnectAsync()
    {
        if (_hub.State == HubConnectionState.Disconnected)
        {
            try { await _hub.StartAsync(); }
            catch { /* 服务未启动时保持断开，UI 显示离线横幅 */ }
        }
    }

    public async Task JoinProjectAsync(int projectId)
    {
        await ConnectAsync();
        if (!IsConnected) return;
        if (_currentProjectId > 0 && _currentProjectId != projectId)
            await LeaveProjectAsync(_currentProjectId);
        await _hub.InvokeAsync("JoinProject", projectId);
        _currentProjectId = projectId;
    }

    public async Task LeaveProjectAsync(int projectId)
    {
        if (!IsConnected) return;
        try { await _hub.InvokeAsync("LeaveProject", projectId); }
        catch { }
        if (_currentProjectId == projectId) _currentProjectId = 0;
    }

    public async Task LeaveCurrentProjectAsync()
    {
        if (_currentProjectId <= 0) return;
        await LeaveProjectAsync(_currentProjectId);
    }

    public async Task NotifyNewMessageAsync(int projectId, int messageId)
    {
        if (!IsConnected) return;
        try { await _hub.InvokeAsync("NotifyNewMessage", projectId, messageId); }
        catch { }
    }

    /// <summary>双重校验：admin 或（模块 003 权限 且 在成员表中）。</summary>
    public bool CanAccessProjectChat(int projectId)
    {
        var user = Session.CurrentUser;
        if (user == null) return false;
        if (user.LoginName == "admin") return true;
        if (!Session.HasPermission("003")) return false;
        return _db.ProjGroupMembers.AsNoTracking()
            .Any(m => m.ProjectId == projectId && m.UserId == user.UserId);
    }

    /// <summary>把项目关联人（业务员/项目经理/助理/读者/编辑）同步进成员表（不存在才插入）。</summary>
    public async Task EnsureMembersAsync(int projectId)
    {
        var project = await _db.ProjBaseInfos.AsNoTracking().FirstOrDefaultAsync(p => p.ProjectId == projectId);
        if (project == null) return;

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

    public int MemberCount(int projectId) =>
        _db.ProjGroupMembers.AsNoTracking().Count(m => m.ProjectId == projectId);

    /// <summary>最近 count 条消息（MessageID 升序返回）。</summary>
    public List<ProjChatMessage> LoadMessages(int projectId, int count = 50) =>
        _db.ProjChatMessages.AsNoTracking()
            .Where(m => m.GroupId == projectId)
            .OrderByDescending(m => m.MessageId)
            .Take(count)
            .OrderBy(m => m.MessageId)
            .ToList();

    /// <summary>更早的消息（比 beforeMessageId 更小）。</summary>
    public List<ProjChatMessage> LoadOlder(int projectId, int beforeMessageId, int count = 50) =>
        _db.ProjChatMessages.AsNoTracking()
            .Where(m => m.GroupId == projectId && m.MessageId < beforeMessageId)
            .OrderByDescending(m => m.MessageId)
            .Take(count)
            .OrderBy(m => m.MessageId)
            .ToList();

    /// <summary>比 sinceMessageId 更新的消息（实时重连增量拉取）。</summary>
    public List<ProjChatMessage> LoadNewer(int projectId, int sinceMessageId, int count = 200) =>
        _db.ProjChatMessages.AsNoTracking()
            .Where(m => m.GroupId == projectId && m.MessageId > sinceMessageId)
            .OrderBy(m => m.MessageId)
            .Take(count)
            .ToList();

    public ProjChatMessage? GetMessage(int messageId) =>
        _db.ProjChatMessages.AsNoTracking().FirstOrDefault(m => m.MessageId == messageId);

    /// <summary>同一项目下同相对路径的文件消息已存在？用于拖拽重复上传去重。</summary>
    public bool FileMessageExists(int projectId, string relativePath) =>
        _db.ProjChatMessages.AsNoTracking()
            .Any(m => m.GroupId == projectId && m.FilePath == relativePath);

    public async Task<ProjChatMessage> SendTextAsync(int projectId, string content)
    {
        var user = Session.CurrentUser ?? throw new InvalidOperationException("未登录");
        var msg = new ProjChatMessage
        {
            GroupId = projectId,
            SenderId = user.UserId,
            SenderName = user.Name,
            MessageContent = content,
            MessageType = 0,
            DateTime = DateTime.Now,
            IsRead = false,
            IsDelivered = true
        };
        _db.ProjChatMessages.Add(msg);
        await _db.SaveChangesAsync();
        return msg;
    }

    public async Task<ProjChatMessage> AddFileMessageAsync(int projectId, string fileName, string relativePath, long size)
    {
        var user = Session.CurrentUser ?? throw new InvalidOperationException("未登录");
        var msg = new ProjChatMessage
        {
            GroupId = projectId,
            SenderId = user.UserId,
            SenderName = user.Name,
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
        return msg;
    }

    /// <summary>文件夹上传完成时写**唯一一条** MessageType=2 消息（上传过程中不写任何消息）。</summary>
    public async Task<ProjChatMessage> AddFolderMessageAsync(int projectId, string folderName,
        string relativePrefix, long totalSize, int fileCount)
    {
        var user = Session.CurrentUser ?? throw new InvalidOperationException("未登录");
        var msg = new ProjChatMessage
        {
            GroupId = projectId,
            SenderId = user.UserId,
            SenderName = user.Name,
            MessageContent = null,
            MessageType = 2,
            FileName = folderName,
            FilePath = relativePrefix,
            FileSize = totalSize,
            FileCount = fileCount,
            DateTime = DateTime.Now,
            IsRead = false,
            IsDelivered = true
        };
        _db.ProjChatMessages.Add(msg);
        await _db.SaveChangesAsync();
        return msg;
    }

    /// <summary>该文件夹是否已发过消息（GroupID + MessageType=2 + FilePath=前缀）。
    /// 用于消息幂等：暂停后重跑、多轮收尾竞态都不得写出第二条。</summary>
    public bool FolderMessageExists(int projectId, string relativePrefix) =>
        _db.ProjChatMessages.AsNoTracking()
            .Any(m => m.GroupId == projectId && m.MessageType == 2 && m.FilePath == relativePrefix);

    /// <summary>把本项目内他人发来的消息记入已读表（去重，幂等）。</summary>
    public async Task MarkReadAsync(int projectId)
    {
        var userId = Session.CurrentUser?.UserId;
        if (userId == null) return;
        var unreadIds = await _db.ProjChatMessages.AsNoTracking()
            .Where(m => m.GroupId == projectId && m.SenderId != userId)
            .Select(m => m.MessageId)
            .ToListAsync();
        if (unreadIds.Count == 0) return;
        var existing = await _db.ProjMessageReadStatuses.AsNoTracking()
            .Where(r => r.GroupId == projectId && r.UserId == userId)
            .Select(r => r.MessageId)
            .ToListAsync();
        var existingSet = existing.Where(x => x.HasValue).Select(x => x!.Value).ToHashSet();
        foreach (var mid in unreadIds)
        {
            if (existingSet.Contains(mid)) continue;
            _db.ProjMessageReadStatuses.Add(new ProjMessageReadStatus
            {
                MessageId = mid,
                GroupId = projectId,
                UserId = userId,
                ReadAtTime = DateTime.Now
            });
        }
        await _db.SaveChangesAsync();
    }

    /// <summary>永不放弃的重试策略：1s,2s,4s,8s,16s 后恒定 30s。</summary>
    private sealed class InfiniteRetryPolicy : IRetryPolicy
    {
        public TimeSpan? NextRetryDelay(RetryContext retryContext) =>
            TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, retryContext.PreviousRetryCount)));
    }
}
