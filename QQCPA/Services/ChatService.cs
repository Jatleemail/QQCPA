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

    /// <summary>
    /// 群聊相关操作的钉钉机器人提醒器。保持 nullable 且不进入构造器：
    /// 直测/无接线环境下为 null，所有触发点用 null 条件调用。
    /// 生产面板在**自建** ChatService 的构造处注入，测试注入的替身保持原样。
    /// </summary>
    public DingTalkNotifyService? DingTalkNotifier { get; set; }

    /// <summary>收到服务器广播（projectId, messageId）时触发。</summary>
    public event Action<int, int>? MessageReceived;

    /// <summary>连接中断（重连中或已关闭）时触发。</summary>
    public event Action? ConnectionLost;

    /// <summary>重连成功并已重新入组后触发。</summary>
    public event Action? Reconnected;

    /// <summary>直测用只读视图：本面板**意图**所在的组（0 = 无）。
    /// 必须是 public：本仓没有 InternalsVisibleTo，internal 在测试程序集里编译不过
    /// （既有 ProjectChatPanel.CurrentProjectIdForTest 也是 public）。</summary>
    public int CurrentProjectIdForTest => _currentProjectId;

    public ChatService() : this(null) { }

    /// <summary>可注入服务地址：直测需要「确定性地连不上」以观察断线路径（spec 2026-09-19B §7.2），
    /// 与 <see cref="ChatFileService(string?)"/> 同一路数。</summary>
    public ChatService(string? serverUrl)
    {
        var url = serverUrl ?? ConfigurationManager.AppSettings["ChatServerUrl"] ?? "http://localhost:5000";
        _hub = new HubConnectionBuilder()
            .WithUrl(url + "/chatHub")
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
        // 先记意图：断线也要记住「本面板想要在 projectId 这个组」，
        // 否则 Reconnected 处理器会按过期的 _currentProjectId 加入旧组（spec 2026-09-19B §7.2）。
        var previous = _currentProjectId;
        _currentProjectId = projectId;

        await ConnectAsync();
        if (!IsConnected) return;
        if (previous > 0 && previous != projectId)
            await LeaveProjectAsync(previous);
        await _hub.InvokeAsync("JoinProject", projectId);
    }

    /// <summary>virtual 只为直测可观察：测试注入录制替身，与是否连上 hub 无关（spec 2026-09-19 §5.2）。</summary>
    public virtual async Task LeaveProjectAsync(int projectId)
    {
        // 先清意图：未连接也要清，否则已关闭的群会在重连时复活（spec 2026-09-19B §7.2）。
        if (_currentProjectId == projectId) _currentProjectId = 0;
        if (!IsConnected) return;
        try { await _hub.InvokeAsync("LeaveProject", projectId); }
        catch { }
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

    /// <summary>双重校验：admin 或（模块 003 权限 且 在成员表中）。规则见 ProjectChatAccess（spec 2026-09-19 §3.1）。</summary>
    public bool CanAccessProjectChat(int projectId) => ProjectChatAccess.CanAccess(_db, projectId);

    /// <summary>把项目关联人同步进成员表（不存在才插入）。规则见 ProjectChatAccess（spec 2026-09-19 §3.1）。
    /// virtual 只为直测可观察：`PrepareProjectAsync` 的世代守卫（spec 2026-09-19B §7.1 的 Δ）落在本方法的
    /// await 之后，测试注入替身把它停在指定时刻，才能确定性地造出「一次 prepare 被另一次取代」的交叠
    /// （TC-PCLIFE-09/10/11）。与既有的 `LeaveProjectAsync`、`MarkReadAsync` 同一路数。</summary>
    public virtual Task EnsureMembersAsync(int projectId) => ProjectChatAccess.EnsureMembersAsync(_db, projectId);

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

    /// <summary>该路径是否已发过项目文件夹通知（GroupID + MessageType=3 + FilePath）。
    /// 桌面端多保存/重试时不得写出第二条通知。</summary>
    public bool ProjectFolderMessageExists(int projectId, string relativePath) =>
        _db.ProjChatMessages.AsNoTracking()
            .Any(m => m.GroupId == projectId && m.MessageType == 3 && m.FilePath == relativePath);

    /// <summary>系统发送的“项目文件夹已创建”通知：SenderID=null、显示名“系统”、类型3。
    /// 指向项目文件管理域（/api/projectfiles），与聊天域的 MessageType=2 区分。
    /// 落库前补齐群成员表，确保项目关联人都在群里。</summary>
    public async Task<ProjChatMessage> AddSystemProjectFolderMessageAsync(
        int projectId, string folderName, string relativePath, string description)
    {
        await ProjectChatAccess.EnsureMembersAsync(_db, projectId);
        var msg = new ProjChatMessage
        {
            GroupId = projectId,
            SenderId = null,
            SenderName = "系统",
            MessageContent = description,
            MessageType = 3,
            FileName = folderName,
            FilePath = relativePath,
            FileSize = 0,
            FileCount = 0,
            DateTime = DateTime.Now,
            IsRead = false,
            IsDelivered = true
        };
        _db.ProjChatMessages.Add(msg);
        await _db.SaveChangesAsync();
        return msg;
    }

    /// <summary>把本项目内他人发来的消息记入已读表（去重，幂等）。
    /// virtual 只为直测可观察：测试注入录制替身（spec 2026-09-19B §7.1）。</summary>
    public virtual async Task MarkReadAsync(int projectId)
    {
        var userId = Session.CurrentUser?.UserId;
        if (userId == null) return;
        // SQL 的 NULL 比较不会命中：系统消息 SenderID=null，必须显式纳入，
        // 否则“系统”发的文件夹通知会永远未读。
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
