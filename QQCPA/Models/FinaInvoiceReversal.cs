using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

/// <summary>
/// 发票冲销台账表
/// </summary>
[Table("Fina_InvoiceReversal")]
public partial class FinaInvoiceReversal
{
    /// <summary>
    /// 冲销（编号）
    /// </summary>
    [Key]
    [Column("ReversalID")]
    public int ReversalId { get; set; }

    /// <summary>
    /// 项目
    /// </summary>
    [StringLength(200)]
    public string Title { get; set; }

    /// <summary>
    /// 原发票（编号）
    /// </summary>
    [Column("OriginalInvoiceID")]
    public int OriginalInvoiceId { get; set; }

    /// <summary>
    /// 原发票关联的合同编号
    /// </summary>
    [Column("ContractID")]
    public int? ContractId { get; set; }

    /// <summary>
    /// 冲销金额
    /// </summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal Amount { get; set; }

    /// <summary>
    /// 冲销原因
    /// </summary>
    [StringLength(500)]
    public string Reason { get; set; }

    /// <summary>
    /// 红冲发票号码
    /// </summary>
    [StringLength(50)]
    public string RedInvoiceNumber { get; set; }

    /// <summary>
    /// 红冲发票日期
    /// </summary>
    [Column(TypeName = "date")]
    public DateTime? RedInvoiceDate { get; set; }

    /// <summary>
    /// 流程（编号）
    /// </summary>
    [Column("TransationGUID")]
    [StringLength(50)]
    [Unicode(false)]
    public string TransationGuid { get; set; }

    /// <summary>
    /// 冲销状态
    /// </summary>
    public short Status { get; set; }

    /// <summary>
    /// 创建用户
    /// </summary>
    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }
}
