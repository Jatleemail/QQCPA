using QQCPA.Helpers;
using QQCPA.Models;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace QQCPA.Controls;

/// <summary>群聊气泡视图模型。文件夹气泡的展开态需要通知 UI，故实现 INotifyPropertyChanged。</summary>
public class ChatMessageVm : INotifyPropertyChanged
{
    public int MessageId { get; set; }
    public bool IsMine { get; set; }
    public string SenderName { get; set; } = "";
    public string Avatar { get; set; } = "?";
    public string TimeText { get; set; } = "";
    public int MessageType { get; set; }     // 0=文本, 1=文件（历史）, 2=文件夹
    public string Content { get; set; } = "";
    public string FileName { get; set; } = "";
    public string FileRelativePath { get; set; } = "";
    public long? FileSize { get; set; }
    public string FileSizeText { get; set; } = "";
    public int? FileCount { get; set; }

    /// <summary>文件夹清单（首次展开时按需拉取，一次取回）。</summary>
    public ObservableCollection<ChatFileItemVm> FolderFiles { get; } = new();

    public bool IsFolder => MessageType == 2;

    /// <summary>MessageType=3：系统生成的项目文件夹通知（指向项目文件管理域，不是聊天文件夹）。</summary>
    public bool IsProjectFolder => MessageType == 3;

    /// <summary>文件夹气泡副标题：N 个文件 · 5.7 MB</summary>
    public string FolderSummaryText => $"{FileCount ?? 0} 个文件 · {FileSizeText}";

    private bool _isFolderExpanded;
    public bool IsFolderExpanded
    {
        get => _isFolderExpanded;
        set
        {
            if (_isFolderExpanded == value) return;
            _isFolderExpanded = value;
            Raise(nameof(IsFolderExpanded));
            Raise(nameof(FolderToggleText));
        }
    }

    public string FolderToggleText => _isFolderExpanded ? "收起文件" : "查看文件";

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Raise([CallerMemberName] string name = "") =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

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
            FileSizeText = SizeText.Format(m.FileSize),
            FileCount = m.FileCount
        };
    }
}
