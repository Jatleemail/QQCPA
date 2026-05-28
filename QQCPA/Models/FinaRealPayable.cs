using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

/// <summary>
/// 实付款数据表
/// </summary>
[Table("Fina_RealPayable")]
public partial class FinaRealPayable
{
    /// <summary>
    /// 实付（编号 ) 
    /// </summary>
    [Key]
    [Column("RealPayableID")]
    public int RealPayableId { get; set; }

    /// <summary>
    /// 实付款项
    /// </summary>
    [StringLength(100)]
    public string Title { get; set; }

    /// <summary>
    /// 金额
    /// </summary>
    [Column(TypeName = "money")]
    public decimal? Amount { get; set; }

    /// <summary>
    /// 付款方式（银行转账、现金、支票）
    /// </summary>
    public short? RealPayableWay { get; set; }

    /// <summary>
    /// 收款对象
    /// </summary>
    [StringLength(100)]
    public string PayableTarget { get; set; }

    /// <summary>
    /// 付款机构
    /// </summary>
    [Column("InstitutionID")]
    public byte? InstitutionId { get; set; }

    [Column("AccountID")]
    public int? AccountId { get; set; }

    [StringLength(50)]
    public string SerialNumber { get; set; }

    /// <summary>
    /// 付款日期
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? PayableTime { get; set; }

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
    public int CreateUserId { get; set; }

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

    [InverseProperty("RealPayable")]
    public virtual ICollection<FinaHasPayable> FinaHasPayables { get; set; } = new List<FinaHasPayable>();
}
