#nullable disable
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Server.Data.Entities;

/// <summary>项目聊天记录（列名与 WPF QQCPA/Models/ProjChatMessage 一致，不映射导航）。</summary>
[Table("Proj_ChatMessage")]
public partial class ProjChatMessage
{
    [Key]
    [Column("MessageID")]
    public int MessageId { get; set; }

    public int? SenderId { get; set; }

    /// <summary>发送者名字</summary>
    [StringLength(50)]
    public string SenderName { get; set; }

    public int? ReceiverId { get; set; }

    public string MessageContent { get; set; }

    /// <summary>0 文本；1 文件；2 文件夹；3 系统项目文件夹通知</summary>
    public int? MessageType { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? DateTime { get; set; }

    [StringLength(500)]
    public string FileName { get; set; }

    [StringLength(500)]
    public string FilePath { get; set; }

    /// <summary>文件消息大小（字节），文本消息为 null</summary>
    public long? FileSize { get; set; }

    /// <summary>MessageType=2 文件夹消息：文件数量；其它类型为 null</summary>
    public int? FileCount { get; set; }

    /// <summary>是否已读</summary>
    public bool? IsRead { get; set; }

    /// <summary>是否投送</summary>
    public bool? IsDelivered { get; set; }

    /// <summary>群（项目）编号，与 Proj_BaseInfo.ProjectID 相同</summary>
    public int? GroupId { get; set; }
}
