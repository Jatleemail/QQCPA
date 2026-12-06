#nullable disable
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Server.Data.Entities;

/// <summary>项目群组聊天已读时间（列名与 WPF QQCPA/Models/ProjMessageReadStatus 一致，不映射导航）。</summary>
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
}
