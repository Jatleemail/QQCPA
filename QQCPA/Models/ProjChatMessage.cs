using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

/// <summary>
/// 记录项目聊天记录
/// </summary>
[Table("Proj_ChatMessage")]
public partial class ProjChatMessage
{
    [Key]
    [Column("MessageID")]
    public int MessageId { get; set; }

    public int? SenderId { get; set; }

    /// <summary>
    /// 发送者名字
    /// </summary>
    [StringLength(50)]
    public string SenderName { get; set; }

    public int? ReceiverId { get; set; }

    public string MessageContent { get; set; }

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

    /// <summary>
    /// 是否已读
    /// </summary>
    public bool? IsRead { get; set; }

    /// <summary>
    /// 是否投送
    /// </summary>
    public bool? IsDelivered { get; set; }

    public int? GroupId { get; set; }

    [ForeignKey("GroupId")]
    [InverseProperty("ProjChatMessages")]
    public virtual ProjBaseInfo Group { get; set; }

    [InverseProperty("Message")]
    public virtual ICollection<ProjMessageReadStatus> ProjMessageReadStatuses { get; set; } = new List<ProjMessageReadStatus>();

    [ForeignKey("ReceiverId")]
    [InverseProperty("ProjChatMessageReceivers")]
    public virtual SysUser Receiver { get; set; }

    [ForeignKey("SenderId")]
    [InverseProperty("ProjChatMessageSenders")]
    public virtual SysUser Sender { get; set; }
}
