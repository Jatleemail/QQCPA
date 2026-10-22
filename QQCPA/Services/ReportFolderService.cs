using QQCPA.Models;
using System;
using System.Threading.Tasks;

namespace QQCPA.Services;

/// <summary>报告/修改文件夹创建结果。Notified 表示本次是否新写了群聊通知。</summary>
public sealed record FolderEnsureResult(bool Notified);

/// <summary>报告/修改文件夹：建目录 + 群聊类型3通知（幂等）。
/// 目录复用迁移落点：历史文件/报告信息 # {ReportID}、历史文件/报告修改 # {SignReportID}。
/// 通知只发给主报告/修改记录；子报告只按需建目录，不发通知。</summary>
public class ReportFolderService
{
    // 共享 HttpClient / HubConnection：本服务每次保存都可能 new 一次，
    // 若每次自建 ChatService 会留下长期存活的 SignalR 连接。
    private static readonly Lazy<ChatFileService> SharedFiles =
        new(() => new ChatFileService(null, "projectfiles"));
    private static readonly Lazy<ChatService> SharedChat = new(() => new ChatService());

    private readonly ChatFileService _files;
    private readonly ChatService _chat;

    public ReportFolderService(ChatFileService? files = null, ChatService? chat = null)
    {
        _files = files ?? SharedFiles.Value;
        _chat = chat ?? SharedChat.Value;
    }

    /// <summary>确保报告目录存在；notifyIfMain 且子编号含“主报告”时，补一条类型3通知（判重）。</summary>
    public async Task<FolderEnsureResult> EnsureReportFolderAsync(ProjReportInfo report, bool notifyIfMain)
    {
        if (report == null) throw new ArgumentNullException(nameof(report));

        var relative = ProjectFileLayout.ReportFolder(report.ReportId);
        await _files.CreateProjectDirectoryAsync(report.ProjectId, relative);

        if (!notifyIfMain || !ReportRules.IsMainReport(report.SunReportNumber))
            return new FolderEnsureResult(false);
        if (_chat.ProjectFolderMessageExists(report.ProjectId, relative))
            return new FolderEnsureResult(false);

        var folderName = $"{ProjectFileLayout.ReportCategoryPrefix}{report.ReportId}";
        var description =
            $"已为报告「{report.SunReportNumber}」创建主报告文件夹，群组成员可在文件管理中上传报告文件。";
        var msg = await _chat.AddSystemProjectFolderMessageAsync(
            report.ProjectId, folderName, relative, description);
        await NotifyAsync(report.ProjectId, msg.MessageId);
        return new FolderEnsureResult(true);
    }

    /// <summary>确保修改记录目录存在，并补一条类型3通知（判重）。修改记录保存后调用。</summary>
    public async Task EnsureModificationFolderAsync(ProjReportInfo report, ProjSignReport sign)
    {
        if (report == null) throw new ArgumentNullException(nameof(report));
        if (sign == null) throw new ArgumentNullException(nameof(sign));

        var relative = ProjectFileLayout.ReportModFolder(sign.SignReportId);
        await _files.CreateProjectDirectoryAsync(report.ProjectId, relative);

        if (_chat.ProjectFolderMessageExists(report.ProjectId, relative))
            return;

        var folderName = $"{ProjectFileLayout.ReportModCategoryPrefix}{sign.SignReportId}";
        var description =
            $"已为报告「{report.SunReportNumber}」创建修改文件夹「{sign.Title}」，群组成员可在文件管理中上传修改材料。";
        var msg = await _chat.AddSystemProjectFolderMessageAsync(
            report.ProjectId, folderName, relative, description);
        await NotifyAsync(report.ProjectId, msg.MessageId);
    }

    private async Task NotifyAsync(int projectId, int messageId)
    {
        // 离线时 ConnectAsync/Notify 都会自己吞掉异常；消息已落库，打开群聊仍可见。
        await _chat.ConnectAsync();
        await _chat.NotifyNewMessageAsync(projectId, messageId);
    }
}
