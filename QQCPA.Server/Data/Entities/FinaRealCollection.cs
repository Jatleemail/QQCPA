#nullable disable
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Server.Data.Entities;

/// <summary>实收款主单（列名与库表 Fina_RealCollection 一致）。</summary>
[Table("Fina_RealCollection")]
public partial class FinaRealCollection
{
    [Key]
    [Column("RealCollectionID")]
    public int RealCollectionId { get; set; }

    [StringLength(200)]
    public string Title { get; set; }

    [Column(TypeName = "money")]
    public decimal? Amount { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? RealCollectionTime { get; set; }

    [Column("InstitutionID")]
    public byte? InstitutionId { get; set; }

    [Column("AccountID")]
    public int? AccountId { get; set; }

    [StringLength(100)]
    public string SerialNumber { get; set; }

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
