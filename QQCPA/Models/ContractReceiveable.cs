using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

/// <summary>
/// 合同应收款表
/// </summary>
[Table("Contract_Receiveable")]
public partial class ContractReceiveable
{
    /// <summary>
    /// 应收款编号
    /// </summary>
    [Key]
    [Column("ReceiveableID")]
    public int ReceiveableId { get; set; }

    /// <summary>
    /// 应收编号（创建时自动生成，格式 YS001，生成后不变）
    /// </summary>
    [Column("ReceiveableNumber")]
    [StringLength(20)]
    public string ReceiveableNumber { get; set; }

    /// <summary>
    /// 合同（编号）
    /// </summary>
    [Column("ContractID")]
    public int ContractId { get; set; }

    /// <summary>
    /// 项目（编号）
    /// </summary>
    [Column("ProjectID")]
    public int? ProjectId { get; set; }

    /// <summary>
    /// 应收款项
    /// </summary>
    [StringLength(100)]
    public string Title { get; set; }

    /// <summary>
    /// 收款机构（编号）
    /// </summary>
    [Column("InstitutionID")]
    public byte? InstitutionId { get; set; }

    /// <summary>
    /// 收款类型（合同金额，垫付金额）
    /// </summary>
    public short? ReceiveableType { get; set; }

    /// <summary>
    /// 金额
    /// </summary>
    [Column(TypeName = "money")]
    public decimal? Amount { get; set; }

    /// <summary>
    /// 说明
    /// </summary>
    [StringLength(500)]
    public string Description { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    [Column(TypeName = "datetime")]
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

    [Column(TypeName = "smalldatetime")]
    public DateTime? BeginTime { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? EndTime { get; set; }

    [Column("ChangeUserID")]
    public int? ChangeUserId { get; set; }

    [ForeignKey("ContractId")]
    [InverseProperty("ContractReceiveables")]
    public virtual ContractBaseInfo Contract { get; set; }
}
