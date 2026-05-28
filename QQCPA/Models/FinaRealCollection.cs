using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

/// <summary>
/// 财务信息-实收表
/// </summary>
[Table("Fina_RealCollection")]
public partial class FinaRealCollection
{
    /// <summary>
    /// 实收（编号）
    /// </summary>
    [Key]
    [Column("RealCollectionID")]
    public int RealCollectionId { get; set; }

    /// <summary>
    /// 实收款项
    /// </summary>
    [StringLength(100)]
    public string Title { get; set; }

    /// <summary>
    /// 金额
    /// </summary>
    [Column(TypeName = "money")]
    public decimal? Amount { get; set; }

    /// <summary>
    /// 收款日期
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? RealCollectionTime { get; set; }

    [Column("InstitutionID")]
    public byte? InstitutionId { get; set; }

    [Column("AccountID")]
    public int? AccountId { get; set; }

    [StringLength(50)]
    public string SerialNumber { get; set; }

    /// <summary>
    /// 说明
    /// </summary>
    [StringLength(200)]
    public string Description { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    /// <summary>
    /// 创建用户
    /// </summary>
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

    [InverseProperty("RealCollection")]
    public virtual ICollection<FinaHasReceived> FinaHasReceiveds { get; set; } = new List<FinaHasReceived>();
}
