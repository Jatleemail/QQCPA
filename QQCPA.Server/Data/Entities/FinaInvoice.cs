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
    [StringLength(50)]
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
    [StringLength(50)]
    public string InvoiceCode { get; set; }

    /// <summary>发票号码</summary>
    [StringLength(50)]
    public string InvoiceNumber { get; set; }

    /// <summary>开票人</summary>
    public int? InvoicingUser { get; set; }

    /// <summary>发票关联的合同编号</summary>
    [Column("ContractID")]
    public int? ContractId { get; set; }

    /// <summary>开票状态（提交，审核，完成）</summary>
    public short Status { get; set; }

    [StringLength(200)]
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

    [StringLength(500)]
    public string CompanyName { get; set; }
}
