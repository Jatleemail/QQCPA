using Microsoft.EntityFrameworkCore;
using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Models;

/// <summary>
/// 发票列表行 DTO，配合 FromSqlRaw 使用
/// </summary>
[Keyless]
public class InvoiceListRow
{
    [Column("InvoiceID")]
    public int InvoiceId { get; set; }

    public string Title { get; set; }
    public string InvoiceCode { get; set; }
    public string InvoiceNumber { get; set; }

    [Column(TypeName = "money")]
    public decimal? Amount { get; set; }

    public short? Type { get; set; }
    public string TypeName { get; set; }
    public short Status { get; set; }
    public string StatusName { get; set; }
    public string InstitutionName { get; set; }
    public string CustomerName { get; set; }
    public string ContractName { get; set; }
    public string InvoicingUserName { get; set; }
    public string CompanyName { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? InvoiceDate { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [Column("EditorID")]
    public string EditorId { get; set; }

    [Column("ReaderID")]
    public string ReaderId { get; set; }

    public int IsEditor { get; set; }
}
