#nullable disable
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Server.Data.Entities;

/// <summary>合同应收款表（列名与 WPF QQCPA/Models/ContractReceiveable 一致）。</summary>
[Table("Contract_Receiveable")]
public partial class ContractReceiveable
{
    [Key]
    [Column("ReceiveableID")]
    public int ReceiveableId { get; set; }

    /// <summary>应收编号（创建时自动生成，格式 YS001，生成后不变）</summary>
    [Column("ReceiveableNumber")]
    [StringLength(20)]
    public string ReceiveableNumber { get; set; }

    [Column("ContractID")]
    public int ContractId { get; set; }

    [Column("ProjectID")]
    public int? ProjectId { get; set; }

    /// <summary>应收款项</summary>
    [StringLength(100)]
    public string Title { get; set; }

    /// <summary>收款机构（编号）</summary>
    [Column("InstitutionID")]
    public byte? InstitutionId { get; set; }

    /// <summary>收款类型（合同金额，垫付金额）</summary>
    public short? ReceiveableType { get; set; }

    [Column(TypeName = "money")]
    public decimal? Amount { get; set; }

    [StringLength(500)]
    public string Description { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? CreateTime { get; set; }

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
}
