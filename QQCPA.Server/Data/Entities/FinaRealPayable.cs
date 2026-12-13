#nullable disable
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Server.Data.Entities;

/// <summary>实付款主单（列名与库表 Fina_RealPayable 一致）。</summary>
[Table("Fina_RealPayable")]
public partial class FinaRealPayable
{
    [Key]
    [Column("RealPayableID")]
    public int RealPayableId { get; set; }

    [StringLength(200)]
    public string Title { get; set; }

    [Column(TypeName = "money")]
    public decimal? Amount { get; set; }

    /// <summary>付款方式（字典 Fina_RealPayable/RealPayableWay）</summary>
    public short? RealPayableWay { get; set; }

    [StringLength(200)]
    public string PayableTarget { get; set; }

    [Column("InstitutionID")]
    public byte? InstitutionId { get; set; }

    [Column("AccountID")]
    public int? AccountId { get; set; }

    [StringLength(100)]
    public string SerialNumber { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? PayableTime { get; set; }

    [StringLength(400)]
    public string Description { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [Column("ReaderID")]
    public string ReaderId { get; set; }

    [Column("EditorID")]
    public string EditorId { get; set; }

    [Column("RelationID")]
    [StringLength(50)]
    [Unicode(false)]
    public string RelationId { get; set; }
}
