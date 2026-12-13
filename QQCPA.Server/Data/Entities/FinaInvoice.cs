#nullable disable
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Server.Data.Entities;

/// <summary>发票数据表（列名与 WPF QQCPA/Models/FinaInvoice 一致，只映射列表所需字段）。</summary>
[Table("Fina_Invoice")]
public partial class FinaInvoice
{
    [Key]
    [Column("InvoiceID")]
    public int InvoiceId { get; set; }

    /// <summary>发票项目</summary>
    [StringLength(100)]
    public string Title { get; set; }

    [Column(TypeName = "money")]
    public decimal? Amount { get; set; }

    public short? Type { get; set; }

    /// <summary>付款单位（客户编号）</summary>
    [Column("CustomerID")]
    public int CustomerId { get; set; }

    /// <summary>收款机构</summary>
    [Column("InstitutionID")]
    public byte? InstitutionId { get; set; }

    /// <summary>发票代码</summary>
    [StringLength(100)]
    public string InvoiceCode { get; set; }

    /// <summary>发票号码</summary>
    [StringLength(100)]
    public string InvoiceNumber { get; set; }

    /// <summary>开票人</summary>
    public int? InvoicingUser { get; set; }

    /// <summary>发票关联的合同编号</summary>
    [Column("ContractID")]
    public int? ContractId { get; set; }

    /// <summary>开票状态（提交，审核，完成）</summary>
    public short Status { get; set; }

    [StringLength(400)]
    public string Description { get; set; }

    /// <summary>流程（编号）</summary>
    [Column("TransationGUID")]
    [StringLength(50)]
    [Unicode(false)]
    public string TransationGuid { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [StringLength(1000)]
    public string CompanyName { get; set; }

    /// <summary>税号</summary>
    [StringLength(1000)]
    public string PayTaxesNumber { get; set; }

    /// <summary>地址</summary>
    [StringLength(1000)]
    public string Address { get; set; }

    /// <summary>电话</summary>
    [StringLength(200)]
    public string PhoneNumber { get; set; }

    /// <summary>开户行</summary>
    [StringLength(100)]
    [Unicode(false)]
    public string BankNumber { get; set; }

    /// <summary>银行账号</summary>
    [StringLength(100)]
    [Unicode(false)]
    public string AccountNumber { get; set; }

    /// <summary>账户号/开户行名称</summary>
    [StringLength(100)]
    [Unicode(false)]
    public string OpenBank { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? InvoiceDate { get; set; }
}
