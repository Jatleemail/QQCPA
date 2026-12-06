#nullable disable
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Server.Data.Entities;

/// <summary>流程处理意见（列名与 WPF QQCPA/Models/FlowOpinion 一致，不映射导航）。</summary>
[Table("Flow_Opinion")]
public partial class FlowOpinion
{
    /// <summary>意见编号</summary>
    [Key]
    [Column("OpinionID")]
    public int OpinionId { get; set; }

    /// <summary>意见内容</summary>
    [StringLength(3000)]
    public string Opinion { get; set; }

    /// <summary>用户编号</summary>
    [Column("UserID")]
    public int? UserId { get; set; }

    /// <summary>处理流程编号</summary>
    [Column("TransationID")]
    public int? TransationId { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? CreateTime { get; set; }
}
