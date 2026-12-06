#nullable disable
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Server.Data.Entities;

/// <summary>已收记录表（列名与 WPF QQCPA/Models/FinaHasReceived 一致，不映射实收单导航）。</summary>
[Table("Fina_HasReceived")]
public partial class FinaHasReceived
{
    [Key]
    [Column("HasReceivedID")]
    public int HasReceivedId { get; set; }

    /// <summary>已收编号（创建时自动生成，格式 SK001，生成后不变）</summary>
    [Column("HasReceivedNumber")]
    [StringLength(20)]
    public string HasReceivedNumber { get; set; }

    /// <summary>开始时间（项目服务类型为「财务服务」时必填）</summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? BeginTime { get; set; }

    /// <summary>结束时间（项目服务类型为「财务服务」时必填）</summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? EndTime { get; set; }

    /// <summary>实收款项（编号）</summary>
    [Column("RealCollectionID")]
    public int? RealCollectionId { get; set; }

    /// <summary>已收款项</summary>
    [StringLength(100)]
    public string Title { get; set; }

    [Column("ContractID")]
    public int? ContractId { get; set; }

    [Column("ProjectID")]
    public int? ProjectId { get; set; }

    [Column(TypeName = "money")]
    public decimal? Amount { get; set; }

    [Column(TypeName = "money")]
    public decimal? BalanceAmount { get; set; }

    /// <summary>收款日期</summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? PaymentsReceivedDate { get; set; }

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

    [Column("RelationID")]
    [StringLength(50)]
    [Unicode(false)]
    public string RelationId { get; set; }
}
