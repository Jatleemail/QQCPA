using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

/// <summary>
/// 应付款数据表
/// </summary>
[Table("Contract_Payable")]
public partial class ContractPayable
{
    /// <summary>
    /// 应付(编号)
    /// </summary>
    [Key]
    [Column("PayableID")]
    public int PayableId { get; set; }

    /// <summary>
    /// 应付编号（创建时自动生成，格式 YF001，生成后不变）
    /// </summary>
    [Column("PayableNumber")]
    [StringLength(20)]
    public string PayableNumber { get; set; }

    /// <summary>
    /// 应付款项
    /// </summary>
    [StringLength(200)]
    public string Title { get; set; }

    /// <summary>
    /// 合同（编号）
    /// </summary>
    [Column("ContractID")]
    public int? ContractId { get; set; }

    /// <summary>
    /// 项目（编号）
    /// </summary>
    [Column("ProjectID")]
    public int? ProjectId { get; set; }

    /// <summary>
    /// 付款类型（渠道费、回扣）
    /// </summary>
    public short? AccountPayableType { get; set; }

    /// <summary>
    /// 付款方式（银行转账、现金、结算）
    /// </summary>
    public short? AccountPayableWay { get; set; }

    /// <summary>
    /// 付款机构
    /// </summary>
    [Column("InstitutionID")]
    public byte? InstitutionId { get; set; }

    /// <summary>
    /// 金额
    /// </summary>
    [Column(TypeName = "money")]
    public decimal? Amount { get; set; }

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
    /// 创建用户
    /// </summary>
    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [Column("ReaderID")]
    [Unicode(false)]
    public string ReaderId { get; set; }

    [Column("EditorID")]
    [Unicode(false)]
    public string EditorId { get; set; }

    [ForeignKey("ContractId")]
    [InverseProperty("ContractPayables")]
    public virtual ContractBaseInfo Contract { get; set; }
}
