using QQCPA.Models;
using System;

namespace QQCPA.Controls;

/// <summary>群聊气泡视图模型。</summary>
public class ChatMessageVm
{
    public int MessageId { get; set; }
    public bool IsMine { get; set; }
    public string SenderName { get; set; } = "";
    public string Avatar { get; set; } = "?";
    public string TimeText { get; set; } = "";
    public int MessageType { get; set; }     // 0=文本, 1=文件
    public string Content { get; set; } = "";
    public string FileName { get; set; } = "";
    public string FileRelativePath { get; set; } = "";
    public long? FileSize { get; set; }
    public string FileSizeText { get; set; } = "";

    public static ChatMessageVm From(ProjChatMessage m, int? currentUserId)
    {
        var senderName = m.SenderName ?? "";
        return new ChatMessageVm
        {
            MessageId = m.MessageId,
            IsMine = currentUserId.HasValue && m.SenderId == currentUserId,
            SenderName = senderName,
            Avatar = senderName.Length > 0 ? senderName.Substring(0, 1) : "?",
            TimeText = m.DateTime?.ToString("MM-dd HH:mm") ?? "",
            MessageType = m.MessageType ?? 0,
            Content = m.MessageContent ?? "",
            FileName = m.FileName ?? "",
            FileRelativePath = m.FilePath ?? "",
            FileSize = m.FileSize,
            FileSizeText = FormatSize(m.FileSize)
        };
    }

    private static string FormatSize(long? bytes)
    {
        if (bytes is not long b) return "";
        if (b < 1024) return $"{b} B";
        if (b < 1024 * 1024) return $"{b / 1024.0:F1} KB";
        if (b < 1024L * 1024 * 1024) return $"{b / (1024.0 * 1024):F1} MB";
        return $"{b / (1024.0 * 1024 * 1024):F1} GB";
    }
}
