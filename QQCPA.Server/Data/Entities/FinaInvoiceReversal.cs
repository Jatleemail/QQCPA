#nullable disable
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Server.Data.Entities;

/// <summary>发票冲销台账（列名与库表 Fina_InvoiceReversal 一致）。</summary>
[Table("Fina_InvoiceReversal")]
public partial class FinaInvoiceReversal
{
    [Key]
    [Column("ReversalID")]
    public int ReversalId { get; set; }

    /// <summary>冲销事由</summary>
    [StringLength(400)]
    public string Title { get; set; }

    [Column("OriginalInvoiceID")]
    public int OriginalInvoiceId { get; set; }

    [Column("ContractID")]
    public int? ContractId { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal Amount { get; set; }

    /// <summary>冲销原因</summary>
    [StringLength(1000)]
    public string Reason { get; set; }

    [StringLength(100)]
    public string RedInvoiceNumber { get; set; }

    [Column(TypeName = "date")]
    public DateTime? RedInvoiceDate { get; set; }

    [Column("TransationGUID")]
    [StringLength(50)]
    [Unicode(false)]
    public string TransationGuid { get; set; }

    public short Status { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }
}
