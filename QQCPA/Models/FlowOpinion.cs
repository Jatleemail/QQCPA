using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Flow_Opinion")]
public partial class FlowOpinion
{
    /// <summary>
    /// 意见编号
    /// </summary>
    [Key]
    [Column("OpinionID")]
    public int OpinionId { get; set; }

    /// <summary>
    /// 意见内容
    /// </summary>
    [StringLength(3000)]
    public string Opinion { get; set; }

    /// <summary>
    /// 用户编号
    /// </summary>
    [Column("UserID")]
    public int? UserId { get; set; }

    /// <summary>
    /// 处理流程编号
    /// </summary>
    [Column("TransationID")]
    public int? TransationId { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    [Column(TypeName = "datetime")]
    public DateTime? CreateTime { get; set; }

    [ForeignKey("TransationId")]
    [InverseProperty("FlowOpinions")]
    public virtual FlowDealTransation Transation { get; set; }
}
