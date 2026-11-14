using Microsoft.EntityFrameworkCore;
using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Models;

/// <summary>
/// 发票冲销列表行 DTO，配合 FromSqlRaw 使用
/// </summary>
[Keyless]
public class InvoiceReversalListRow
{
    [Column("ReversalID")]
    public int ReversalId { get; set; }

    public string Title { get; set; }
    public string OriginalInvoiceTitle { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal Amount { get; set; }

    [Column("ContractID")]
    public int? ContractId { get; set; }

    public string ContractName { get; set; }
    public string CustomerName { get; set; }
    public short Status { get; set; }
    public string StatusName { get; set; }
    public string RedInvoiceNumber { get; set; }
    public string Reason { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    public string CreateUserName { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }
}
