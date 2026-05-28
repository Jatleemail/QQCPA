using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

/// <summary>
/// 项目群组聊天已读时间
/// </summary>
[Table("Proj_MessageReadStatus")]
public partial class ProjMessageReadStatus
{
    [Key]
    [Column("MessageReadStatusID")]
    public int MessageReadStatusId { get; set; }

    [Column("MessageID")]
    public int? MessageId { get; set; }

    public int? GroupId { get; set; }

    public int? UserId { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? ReadAtTime { get; set; }

    [ForeignKey("GroupId")]
    [InverseProperty("ProjMessageReadStatuses")]
    public virtual ProjBaseInfo Group { get; set; }

    [ForeignKey("MessageId")]
    [InverseProperty("ProjMessageReadStatuses")]
    public virtual ProjChatMessage Message { get; set; }

    [ForeignKey("UserId")]
    [InverseProperty("ProjMessageReadStatuses")]
    public virtual SysUser User { get; set; }
}
