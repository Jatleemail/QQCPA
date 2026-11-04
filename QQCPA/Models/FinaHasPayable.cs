using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

/// <summary>
/// 已付款数据表
/// </summary>
[Table("Fina_HasPayable")]
public partial class FinaHasPayable
{
    /// <summary>
    /// 已付（编号）
    /// </summary>
    [Key]
    [Column("HasPayableID")]
    public int HasPayableId { get; set; }

    /// <summary>
    /// 已付编号（创建时自动生成，格式 FK001，生成后不变）
    /// </summary>
    [Column("HasPayableNumber")]
    [StringLength(20)]
    public string HasPayableNumber { get; set; }

    /// <summary>
    /// 实付（编号）
    /// </summary>
    [Column("RealPayableID")]
    public int? RealPayableId { get; set; }

    /// <summary>
    /// 已付款项
    /// </summary>
    [StringLength(100)]
    public string Title { get; set; }

    /// <summary>
    /// 合同（编号）
    /// </summary>
    [Column("ContractID")]
    public int? ContractId { get; set; }

    /// <summary>
    /// 项目( 编号) 
    /// </summary>
    [Column("ProjectID")]
    public int? ProjectId { get; set; }

    /// <summary>
    /// 付款类型（公关费用、渠道费用、业务提成、项目绩效、其他费用）
    /// </summary>
    public short? HasPayableType { get; set; }

    /// <summary>
    /// 对象类型（渠道，用户、其他）
    /// </summary>
    public short? HasPayableTargetType { get; set; }

    /// <summary>
    /// 支付对象（如果是渠道，则选择渠道编号；如果是客户，则选择客户编号；如果系统用户，则选择用户编号；如果是其他，则填写文本）
    /// </summary>
    public int? HasPayableTarget { get; set; }

    [StringLength(200)]
    public string HasPayableTargetAnother { get; set; }

    /// <summary>
    /// 金额
    /// </summary>
    [Column(TypeName = "money")]
    public decimal? Amount { get; set; }

    [Column(TypeName = "money")]
    public decimal? BalanceAmount { get; set; }

    /// <summary>
    /// 付款日期
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? HasPayableDate { get; set; }

    /// <summary>
    /// 说明
    /// </summary>
    [StringLength(200)]
    public string Description { get; set; }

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

    [Column("ReaderID")]
    [Unicode(false)]
    public string ReaderId { get; set; }

    [Column("EditorID")]
    [Unicode(false)]
    public string EditorId { get; set; }

    [Column("RelationID")]
    [StringLength(50)]
    [Unicode(false)]
    public string RelationId { get; set; }

    [ForeignKey("RealPayableId")]
    [InverseProperty("FinaHasPayables")]
    public virtual FinaRealPayable RealPayable { get; set; }
}
