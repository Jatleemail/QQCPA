using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

/// <summary>文件管理面板根层的一行「聊天行」（spec 2026-09-19 §7）。</summary>
public sealed record ChatFileRowItem(
    string Name, bool IsFolder, long? Size, int? FileCount,
    DateTime? Time, string SenderName, string RelativePath);

/// <summary>Proj_ChatMessage → 面板根层聊天行（纯函数，ProjectHistoricalFiles 的同构体）。
/// 聊天根与管理根物理隔离，故聊天行只在面板根层出现；下钻由 ChatFileService(routePrefix:"chat")
/// 按前缀派生，与既有 FolderLevelBuilder 同一套哲学。SenderName 为空串表示「组内发送人不唯一」。</summary>
public static class ProjectChatFiles
{
    public static IReadOnlyList<ChatFileRowItem> LoadRootRows(IReadOnlyList<ProjChatMessage> messages)
    {
        var norm = new List<(ProjChatMessage Msg, string Path)>();
        foreach (var m in messages)
        {
            if (m.MessageType is not (1 or 2)) continue;   // 0=文本，不参与
            var p = Normalize(m.FilePath);
            if (string.IsNullOrWhiteSpace(p)) continue;    // 空/纯空白（含仅斜杠）路径跳过，不抛
            norm.Add((m, p));
        }

        var rows = new List<ChatFileRowItem>();
        foreach (var group in norm.GroupBy(x => FirstSegment(x.Path), StringComparer.OrdinalIgnoreCase))
        {
            var seg = group.Key;
            var list = group.ToList();

            // ① 该前缀本身就是一条文件夹消息（判重键保证同前缀至多一条）
            var folderMsg = list
                .Where(x => x.Msg.MessageType == 2 &&
                            string.Equals(x.Path, seg, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Msg.MessageId)
                .Select(x => x.Msg)
                .FirstOrDefault();
            if (folderMsg is not null)
            {
                rows.Add(new ChatFileRowItem(seg, true, folderMsg.FileSize, folderMsg.FileCount,
                    folderMsg.DateTime, folderMsg.SenderName ?? "", seg));
                continue;
            }

            // ② 组内有多段路径 → 由路径蕴含的文件夹行（大小/文件数留给下钻后的服务端清单）
            if (list.Any(x => x.Path.Contains('/')))
            {
                var latest = list.OrderByDescending(x => x.Msg.DateTime)
                                 .ThenByDescending(x => x.Msg.MessageId).First();
                var senders = list.Select(x => x.Msg.SenderName ?? "").Distinct().ToList();
                rows.Add(new ChatFileRowItem(seg, true, null, null, latest.Msg.DateTime,
                    senders.Count == 1 ? senders[0] : "", seg));
                continue;
            }

            // ③ 单段路径的文件消息 → 文件行（同 FilePath 取 MessageId 最大）
            var fileMsg = list.OrderByDescending(x => x.Msg.MessageId).First();
            rows.Add(new ChatFileRowItem(seg, false, fileMsg.Msg.FileSize, null,
                fileMsg.Msg.DateTime, fileMsg.Msg.SenderName ?? "", fileMsg.Path));
        }

        // 文件夹在前、名称忽略大小写升序（与 FolderLevelBuilder 同规则，Explorer 默认）
        return rows.OrderBy(r => r.IsFolder ? 0 : 1)
                   .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                   .ToList();
    }

    /// <summary>来源列文案（spec §7.1）：根层带发送人；空值表示不唯一或无记录 → 退化为「群聊」。</summary>
    public static string SourceLabel(string senderName) =>
        string.IsNullOrWhiteSpace(senderName) ? "群聊" : "群聊·" + senderName;

    // 只归一化分隔符与首尾斜杠，绝不裁空白：服务端 SanitizeRelativePath 同样保留段内/首尾空白，
    // 裁掉会让下钻前缀与下载路径指向不存在的服务端前缀（TC-PCFILE-09）。
    private static string Normalize(string? path) => (path ?? "").Replace('\\', '/').Trim('/');

    private static string FirstSegment(string path)
    {
        var i = path.IndexOf('/');
        return i < 0 ? path : path.Substring(0, i);
    }
}
