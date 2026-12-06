#nullable disable
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Server.Data.Entities;

/// <summary>应付款数据表（列名与 WPF QQCPA/Models/ContractPayable 一致）。</summary>
[Table("Contract_Payable")]
public partial class ContractPayable
{
    [Key]
    [Column("PayableID")]
    public int PayableId { get; set; }

    /// <summary>应付编号（创建时自动生成，格式 YF001，生成后不变）</summary>
    [Column("PayableNumber")]
    [StringLength(20)]
    public string PayableNumber { get; set; }

    /// <summary>应付款项</summary>
    [StringLength(200)]
    public string Title { get; set; }

    [Column("ContractID")]
    public int? ContractId { get; set; }

    [Column("ProjectID")]
    public int? ProjectId { get; set; }

    /// <summary>付款类型（渠道费、回扣）</summary>
    public short? AccountPayableType { get; set; }

    /// <summary>付款方式（银行转账、现金、结算）</summary>
    public short? AccountPayableWay { get; set; }

    /// <summary>付款机构</summary>
    [Column("InstitutionID")]
    public byte? InstitutionId { get; set; }

    [Column(TypeName = "money")]
    public decimal? Amount { get; set; }

    [StringLength(200)]
    public string Description { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [Column("ReaderID")]
    [Unicode(false)]
    public string ReaderId { get; set; }

    [Column("EditorID")]
    [Unicode(false)]
    public string EditorId { get; set; }
}
