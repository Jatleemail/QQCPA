using Microsoft.EntityFrameworkCore;
using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Models;

/// <summary>
/// 实付列表行 DTO，配合 FromSqlRaw 使用
/// </summary>
[Keyless]
public class RealPayableListRow
{
    [Column("RealPayableID")]
    public int RealPayableId { get; set; }

    public string Title { get; set; }

    [Column(TypeName = "money")]
    public decimal? Amount { get; set; }

    public short? RealPayableWay { get; set; }
    public string RealPayableWayName { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? PayableTime { get; set; }

    public string InstitutionName { get; set; }
    public string AccountInfo { get; set; }
    public string SerialNumber { get; set; }
    public string PayableTarget { get; set; }
    public string Description { get; set; }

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
