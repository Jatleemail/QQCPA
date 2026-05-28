using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

/// <summary>
/// 发票明细表
/// </summary>
[Table("Fina_InvoiceDetail")]
public partial class FinaInvoiceDetail
{
    /// <summary>
    /// 发票明细编号
    /// </summary>
    [Key]
    [Column("InvoiceDetailID")]
    public int InvoiceDetailId { get; set; }

    [Column("InvoiceID")]
    public int? InvoiceId { get; set; }

    /// <summary>
    /// 合同编号
    /// </summary>
    [Column("ContractID")]
    public int? ContractId { get; set; }

    /// <summary>
    /// 金额
    /// </summary>
    [Column(TypeName = "money")]
    public decimal? Amount { get; set; }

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

    [ForeignKey("InvoiceId")]
    [InverseProperty("FinaInvoiceDetails")]
    public virtual FinaInvoice Invoice { get; set; }
}
