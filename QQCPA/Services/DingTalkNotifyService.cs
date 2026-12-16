using System;
using System.Collections.Generic;
using System.Configuration;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;

namespace QQCPA.Services;

/// <summary>
/// 钉钉机器人提醒（fire-and-forget）：按项目成员筛收件人 → 查映射 → 拼文案 → 单次批量发送。
///
/// 契约（spec §通知粒度）：
/// - 所有 Notify* 方法 catch-all，任何异常只写 <see cref="Debug"/>，绝不向调用方抛出；
/// - 无收件人（或收件人都没有钉钉映射）时静默返回，不发 HTTP；
/// - 排除发送者本人、排除非在职（29 终止 / 0 离职，见 <see cref="DingTalkUserMatcher.IsActive"/>）；
/// - 映射不分 MatchType：auto 与 manual 都发；按 UserId 去重。
///
/// 文案/筛选函数均为静态纯函数，便于内存直测（见 DingTalkNotifyServiceTests）。
/// </summary>
public class DingTalkNotifyService
{
    public const string UnknownProjectName = "未知项目";
    public const string UnknownSenderName = "未知用户";

    /// <summary>超过该数量的文件只列前 N 个，其余用「等 N 个文件」概括。</summary>
    private const int MaxListedFiles = 3;

    private readonly SageLightDbContext _db;
    private readonly IDingTalkClient _dingtalk;

    /// <summary>QQCPA.Server 公网 H5 地址（App.config 键 ServerPublicUrl）。
    /// 空/未配置时文案退化为纯文本（项目名不带链接），不影响发送。</summary>
    private readonly string? _serverPublicUrl;

    /// <summary>服务实例被多个面板共享，而 DbContext 不是线程安全的；串行化整条发送流程。
    /// 每次等待后都在 finally 里释放，确保异常/提前返回都不会把信号量吞掉。</summary>
    private readonly SemaphoreSlim _sendGate = new(1, 1);

    public DingTalkNotifyService(SageLightDbContext db, IDingTalkClient dingtalk,
        string? serverPublicUrl = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _dingtalk = dingtalk ?? throw new ArgumentNullException(nameof(dingtalk));
        _serverPublicUrl = NormalizeBaseUrl(serverPublicUrl);
    }

    /// <summary>生产入口：无参 DbContext（与项目现有用法一致）+ 默认 HTTP 客户端
    /// + App.config 的 ServerPublicUrl（QQCPA.Server 公网 H5 地址；隧道重建后需同步改）。</summary>
    public static DingTalkNotifyService Create()
        => new(new SageLightDbContext(), new DingTalkClientService(),
            ConfigurationManager.AppSettings["ServerPublicUrl"]);

    public Task NotifyTextAsync(int projectId, int senderId, string content)
        => NotifyCoreAsync(projectId, senderId,
            (projectName, projectUrl, senderName) =>
                BuildTextMessage(projectName, senderName, content, projectUrl));

    public Task NotifyUploadAsync(
        int projectId, int senderId, IReadOnlyList<string> fileNames, UploadTaskDomain domain)
    {
        // 空批次（全部「已存在」跳过 / 取消 / 零新文件）不发提醒，也不触发任何查库。
        if (fileNames is null || fileNames.Count == 0) return Task.CompletedTask;
        return NotifyCoreAsync(projectId, senderId,
            (projectName, projectUrl, senderName) =>
                BuildUploadMessage(projectName, senderName, fileNames, domain, projectUrl));
    }

    public Task NotifyFolderAsync(
        int projectId, int senderId, string folderName, int fileCount, UploadTaskDomain domain)
        => NotifyCoreAsync(projectId, senderId,
            (projectName, projectUrl, senderName) =>
                BuildFolderMessage(projectName, senderName, folderName, fileCount, domain, projectUrl));

    /// <summary>
    /// 通知通告推送（设计 2026-12-16 §2，方案 A）：通知保存后把标题+正文发给钉钉机器人。
    /// 收件人：ToUser 名单里的在职用户（排除发送者本人）；名单为空/全解析不出 → 全体在职有映射用户
    /// （仍排除发送者）。名单非空但全无映射 → 静默不发。契约与其它 Notify* 相同：catch-all、不抛出。
    /// </summary>
    public async Task NotifyInformationAsync(
        string? toUser, int senderId, string noticeTitle, string noticeContent)
    {
        try
        {
            await _sendGate.WaitAsync().ConfigureAwait(false);
            try
            {
                var ids = ParseToUserIds(toUser);

                // 名单为空 → 全体在职用户；非空 → 名单用户（仍查 Sys_User 过滤在职）。
                IQueryable<int> userQuery = ids.Count > 0
                    ? _db.SysUsers.AsNoTracking()
                        .Where(u => u.Status != 0 && u.Status != 29 && ids.Contains(u.UserId))
                        .Select(u => u.UserId)
                    : _db.SysUsers.AsNoTracking()
                        .Where(u => u.Status != 0 && u.Status != 29)
                        .Select(u => u.UserId);

                var recipients = await userQuery
                    .Where(u => u != senderId)
                    .ToListAsync()
                    .ConfigureAwait(false);

                var dingTalkUserIds = await LoadDingTalkUserIdsAsync(recipients).ConfigureAwait(false);
                if (dingTalkUserIds.Count == 0) return;

                var senderName = await LoadSenderNameAsync(senderId).ConfigureAwait(false);
                var message = BuildInformationMessage(senderName, noticeTitle, noticeContent);
                var title = BuildInformationTitle(noticeTitle);

                var (ok, error) = await _dingtalk
                    .SendRobotMessageAsync(dingTalkUserIds, message, title)
                    .ConfigureAwait(false);
                if (!ok)
                {
                    Debug.WriteLine(
                        $"[DingTalkNotify] 通知推送发送失败（senderId={senderId}, title={noticeTitle}）：{error}");
                }
            }
            finally
            {
                _sendGate.Release();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(
                $"[DingTalkNotify] 通知推送异常（senderId={senderId}, title={noticeTitle}）：{ex}");
        }
    }

    // ------------------------------------------------------------------ 文案（纯）

    /// <summary>项目详情页链接：baseUrl 空白返回 null（退化为纯文本），否则去尾斜杠拼 /projects/{id}。</summary>
    public static string? BuildProjectUrl(int projectId, string? baseUrl)
    {
        var normalized = NormalizeBaseUrl(baseUrl);
        return normalized is null ? null : $"{normalized}/projects/{projectId}";
    }

    private static string? NormalizeBaseUrl(string? baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl)) return null;
        var trimmed = baseUrl.Trim().TrimEnd('/');
        return trimmed.Length == 0 ? null : trimmed;
    }

    /// <summary>项目名 markdown 链接文本；url 为 null 时原样返回项目名（纯文本退化）。</summary>
    public static string ProjectNameMarkdown(string projectName, string? projectUrl)
        => projectUrl is null ? projectName
           : $"[{EscapeMarkdownLinkText(projectName)}]({projectUrl})";

    /// <summary>对链接文本里的 markdown 特殊字符（\ [ ]）加反斜杠转义，防止项目名破坏链接渲染。</summary>
    public static string EscapeMarkdownLinkText(string text)
        => (text ?? string.Empty)
            .Replace("\\", "\\\\")
            .Replace("[", "\\[")
            .Replace("]", "\\]");

    /// <summary>sampleMarkdown 的 title（通知栏预览/卡片标题）。</summary>
    public static string BuildTitle(string projectName) => $"QQCPA·{projectName}";

    public static string BuildTextMessage(
        string projectName, string senderName, string content, string? projectUrl = null)
        => $"【QQCPA·{ProjectNameMarkdown(projectName, projectUrl)}】{senderName}：{content ?? string.Empty}";

    /// <summary>
    /// 单文件：`上传了文件 a.pdf（域）`；2~3 个全列；&gt;3 个列前 3 + ` 等 N 个文件`。
    /// </summary>
    public static string BuildUploadMessage(
        string projectName, string senderName, IReadOnlyList<string> fileNames,
        UploadTaskDomain domain, string? projectUrl = null)
    {
        var names = (fileNames ?? Array.Empty<string>())
            .Select(n => n ?? string.Empty)
            .ToList();

        var listed = names.Count <= MaxListedFiles
            ? string.Join("、", names)
            : string.Join("、", names.Take(MaxListedFiles)) + $" 等 {names.Count} 个文件";

        return $"【QQCPA·{ProjectNameMarkdown(projectName, projectUrl)}】{senderName} 上传了文件 {listed}（{DomainLabel(domain)}）";
    }

    public static string BuildFolderMessage(
        string projectName, string senderName, string folderName, int fileCount,
        UploadTaskDomain domain, string? projectUrl = null)
        => $"【QQCPA·{ProjectNameMarkdown(projectName, projectUrl)}】{senderName} 上传了文件夹 {folderName}" +
           $"（{fileCount} 个文件）（{DomainLabel(domain)}）";

    public static string DomainLabel(UploadTaskDomain domain) => domain switch
    {
        UploadTaskDomain.Chat => "群聊",
        UploadTaskDomain.ProjectFiles => "文件管理",
        _ => "未知",
    };

    /// <summary>Sys_Information.ToUser（逗号分隔 UserId 名单，库内真实格式如 "211,290,308"）→ UserId 列表。
    /// 分隔符兼容逗号/分号；Trim 后 int.TryParse 过滤垃圾项；Distinct 保序。空/全非数字 → 空表。</summary>
    public static List<int> ParseToUserIds(string? toUser)
    {
        if (string.IsNullOrWhiteSpace(toUser)) return new List<int>();
        return toUser
            .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Trim())
            .Where(part => part.Length > 0)
            .Select(part => int.TryParse(part, out var id) ? (int?)id : null)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();
    }

    /// <summary>通知推送的 sampleMarkdown 文案（设计 2026-12-16 §2：发布人 + 标题 + 正文）。</summary>
    public static string BuildInformationMessage(string senderName, string noticeTitle, string noticeContent)
        => $"【QQCPA·通知】{senderName}：{noticeTitle}\n{noticeContent ?? string.Empty}";

    /// <summary>通知推送的 sampleMarkdown title（通知栏预览/卡片标题）。</summary>
    public static string BuildInformationTitle(string noticeTitle) => $"QQCPA·{noticeTitle}";

    /// <summary>排除发送者、排除非在职、按 UserId 去重（保持首次出现顺序）。</summary>
    public static List<int> SelectRecipients(
        IReadOnlyList<(int UserId, short Status)> members, int senderId)
    {
        var list = members ?? Array.Empty<(int UserId, short Status)>();
        return list
            .Where(m => m.UserId != senderId && DingTalkUserMatcher.IsActive(m.Status))
            .Select(m => m.UserId)
            .Distinct()
            .ToList();
    }

    // ------------------------------------------------------------------ 发送流程

    private async Task NotifyCoreAsync(
        int projectId, int senderId, Func<string, string?, string, string> buildMessage)
    {
        try
        {
            // 共享实例 + 非线程安全 DbContext：同一时刻只允许一条通知在跑。
            await _sendGate.WaitAsync().ConfigureAwait(false);
            try
            {
                var members = await LoadMembersAsync(projectId).ConfigureAwait(false);
                var recipients = SelectRecipients(members, senderId);
                if (recipients.Count == 0) return;

                var dingTalkUserIds = await LoadDingTalkUserIdsAsync(recipients).ConfigureAwait(false);
                if (dingTalkUserIds.Count == 0) return;

                var projectName = await LoadProjectNameAsync(projectId).ConfigureAwait(false);
                var senderName = await LoadSenderNameAsync(senderId).ConfigureAwait(false);
                var projectUrl = BuildProjectUrl(projectId, _serverPublicUrl);
                var message = buildMessage(projectName, projectUrl, senderName);
                var title = BuildTitle(projectName);

                var (ok, error) = await _dingtalk
                    .SendRobotMessageAsync(dingTalkUserIds, message, title)
                    .ConfigureAwait(false);
                if (!ok)
                {
                    Debug.WriteLine(
                        $"[DingTalkNotify] 机器人提醒发送失败（projectId={projectId}, " +
                        $"senderId={senderId}）：{error}");
                }
            }
            finally
            {
                _sendGate.Release();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(
                $"[DingTalkNotify] 机器人提醒异常（projectId={projectId}, " +
                $"senderId={senderId}）：{ex}");
        }
    }

    /// <summary>项目成员 → (UserId, Status)。Proj_GroupMembers 本身没有状态列，状态从 Sys_User 关联取。</summary>
    private async Task<List<(int UserId, short Status)>> LoadMembersAsync(int projectId)
    {
        var memberIds = await _db.ProjGroupMembers.AsNoTracking()
            .Where(m => m.ProjectId == projectId && m.UserId != null)
            .Select(m => m.UserId!.Value)
            .Distinct()
            .ToListAsync()
            .ConfigureAwait(false);
        if (memberIds.Count == 0) return new List<(int, short)>();

        var rows = await _db.SysUsers.AsNoTracking()
            .Where(u => memberIds.Contains(u.UserId))
            .Select(u => new { u.UserId, u.Status })
            .ToListAsync()
            .ConfigureAwait(false);
        return rows.Select(r => (r.UserId, r.Status)).ToList();
    }

    /// <summary>收件人 UserId → 钉钉 userid（单条 IN 查询；MatchType 不限，auto/manual 都发）。</summary>
    private async Task<List<string>> LoadDingTalkUserIdsAsync(IReadOnlyList<int> recipients)
    {
        var ids = await _db.SysUserDingTalks.AsNoTracking()
            .Where(m => recipients.Contains(m.UserId))
            .Select(m => m.DingTalkUserId)
            .ToListAsync()
            .ConfigureAwait(false);

        return ids.Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct()
            .ToList();
    }

    private async Task<string> LoadProjectNameAsync(int projectId)
    {
        var name = await _db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ProjectId == projectId)
            .Select(p => p.Name)
            .FirstOrDefaultAsync()
            .ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(name) ? UnknownProjectName : name;
    }

    private async Task<string> LoadSenderNameAsync(int senderId)
    {
        var name = await _db.SysUsers.AsNoTracking()
            .Where(u => u.UserId == senderId)
            .Select(u => u.Name)
            .FirstOrDefaultAsync()
            .ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(name) ? UnknownSenderName : name;
    }
}
