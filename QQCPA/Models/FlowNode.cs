using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Flow_Node")]
public partial class FlowNode
{
    /// <summary>
    /// 节点编号
    /// </summary>
    [Key]
    [Column("NodeID")]
    public int NodeId { get; set; }

    /// <summary>
    /// 节点名称
    /// </summary>
    [Required]
    [StringLength(50)]
    public string NodeName { get; set; }

    /// <summary>
    /// 流程编号
    /// </summary>
    [Column("FlowID")]
    public int FlowId { get; set; }

    [Column("isStartNode")]
    public bool IsStartNode { get; set; }

    /// <summary>
    /// 流转方法：默认或选择
    /// </summary>
    public short? CirculationMethod { get; set; }

    /// <summary>
    /// 流转规则：单人或多人
    /// </summary>
    public short? CirculationRule { get; set; }

    /// <summary>
    /// 处理角色，多个角色用逗号分隔
    /// </summary>
    [StringLength(200)]
    public string Roles { get; set; }

    /// <summary>
    /// 处理用户，多个用户用逗号分隔
    /// </summary>
    [StringLength(200)]
    public string Users { get; set; }

    /// <summary>
    /// 是否生成编号
    /// </summary>
    [Column("isCreateNumber")]
    public bool? IsCreateNumber { get; set; }

    /// <summary>
    /// 状态
    /// </summary>
    public short? Status { get; set; }

    /// <summary>
    /// 下一步节点编号，多个编号用逗号分隔
    /// </summary>
    [StringLength(100)]
    public string NextNode { get; set; }

    /// <summary>
    /// 是否发送短信
    /// </summary>
    [Column("SendSMS")]
    public bool? SendSms { get; set; }

    /// <summary>
    /// 是否发送邮件
    /// </summary>
    public bool? SendEmail { get; set; }

    /// <summary>
    /// 排序号
    /// </summary>
    public int? Sort { get; set; }

    /// <summary>
    /// 说明
    /// </summary>
    [StringLength(1000)]
    public string Description { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    /// <summary>
    /// 创建用户
    /// </summary>
    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [ForeignKey("FlowId")]
    [InverseProperty("FlowNodes")]
    public virtual FlowBaseInfo Flow { get; set; }

    [InverseProperty("Node")]
    public virtual ICollection<FlowDealTransation> FlowDealTransations { get; set; } = new List<FlowDealTransation>();
}
