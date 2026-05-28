using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Flow_DealTransation")]
public partial class FlowDealTransation
{
    /// <summary>
    /// 处理编号
    /// </summary>
    [Key]
    [Column("TransationID")]
    public int TransationId { get; set; }

    /// <summary>
    /// 流程处理的UGID，与各模块的基本信息关联
    /// </summary>
    [Column("TransationGUID")]
    [StringLength(50)]
    [Unicode(false)]
    public string TransationGuid { get; set; }

    /// <summary>
    /// 流程编号
    /// </summary>
    [Column("FlowID")]
    public int? FlowId { get; set; }

    /// <summary>
    /// 流程节点
    /// </summary>
    [Column("NodeID")]
    public int? NodeId { get; set; }

    [Column("PreviousTransationID")]
    public int? PreviousTransationId { get; set; }

    /// <summary>
    /// 完成时间
    /// </summary>
    [Column(TypeName = "datetime")]
    public DateTime? CompleteTime { get; set; }

    /// <summary>
    /// 读者，允许查阅模块信息
    /// </summary>
    public string Reader { get; set; }

    /// <summary>
    /// 待处理用户
    /// </summary>
    [StringLength(200)]
    public string ToDoUser { get; set; }

    /// <summary>
    /// 是否是当前处理记录
    /// </summary>
    [Column("isCurrentDeal")]
    public bool IsCurrentDeal { get; set; }

    /// <summary>
    /// 已处理标识，如1,2,3,4,5，表示多少个人已经处理
    /// </summary>
    public short DealFlag { get; set; }

    /// <summary>
    /// 已经处理的用户
    /// </summary>
    [StringLength(500)]
    public string DealUser { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    /// <summary>
    /// 创建用户编号
    /// </summary>
    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [ForeignKey("FlowId")]
    [InverseProperty("FlowDealTransations")]
    public virtual FlowBaseInfo Flow { get; set; }

    [InverseProperty("Transation")]
    public virtual ICollection<FlowOpinion> FlowOpinions { get; set; } = new List<FlowOpinion>();

    [ForeignKey("NodeId")]
    [InverseProperty("FlowDealTransations")]
    public virtual FlowNode Node { get; set; }
}
