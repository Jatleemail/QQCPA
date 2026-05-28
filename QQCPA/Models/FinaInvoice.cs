using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

/// <summary>
/// 发票数据表
/// </summary>
[Table("Fina_Invoice")]
public partial class FinaInvoice
{
    /// <summary>
    /// 发票（编号）
    /// </summary>
    [Key]
    [Column("InvoiceID")]
    public int InvoiceId { get; set; }

    /// <summary>
    /// 项目
    /// </summary>
    [StringLength(50)]
    public string Title { get; set; }

    /// <summary>
    /// 金额
    /// </summary>
    [Column(TypeName = "money")]
    public decimal? Amount { get; set; }

    public short? Type { get; set; }

    /// <summary>
    /// 付款单位（客户编号）
    /// </summary>
    [Column("CustomerID")]
    public int CustomerId { get; set; }

    /// <summary>
    /// 收款机构
    /// </summary>
    [Column("InstitutionID")]
    public byte? InstitutionId { get; set; }

    /// <summary>
    /// 发票代码
    /// </summary>
    [StringLength(50)]
    public string InvoiceCode { get; set; }

    /// <summary>
    /// 发票号码
    /// </summary>
    [StringLength(50)]
    public string InvoiceNumber { get; set; }

    /// <summary>
    /// 开票人
    /// </summary>
    public int? InvoicingUser { get; set; }

    /// <summary>
    /// 发票关联的合同编号
    /// </summary>
    [Column("ContractID")]
    public int? ContractId { get; set; }

    /// <summary>
    /// 开票状态（提交，审核，完成）
    /// </summary>
    public short Status { get; set; }

    /// <summary>
    /// 说明
    /// </summary>
    [StringLength(200)]
    public string Description { get; set; }

    /// <summary>
    /// 流程（编号）
    /// </summary>
    [Column("TransationGUID")]
    [StringLength(50)]
    [Unicode(false)]
    public string TransationGuid { get; set; }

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

    [StringLength(500)]
    public string CompanyName { get; set; }

    [StringLength(500)]
    public string PayTaxesNumber { get; set; }

    [StringLength(500)]
    public string Address { get; set; }

    [StringLength(100)]
    public string PhoneNumber { get; set; }

    [StringLength(100)]
    [Unicode(false)]
    public string BankNumber { get; set; }

    [StringLength(100)]
    [Unicode(false)]
    public string AccountNumber { get; set; }

    [StringLength(100)]
    [Unicode(false)]
    public string OpenBank { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? InvoiceDate { get; set; }

    [InverseProperty("Invoice")]
    public virtual ICollection<FinaInvoiceDetail> FinaInvoiceDetails { get; set; } = new List<FinaInvoiceDetail>();
}
