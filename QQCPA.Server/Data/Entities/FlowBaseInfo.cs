#nullable disable
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Server.Data.Entities;

/// <summary>流程模板表（列名与 WPF QQCPA/Models/FlowBaseInfo 一致，不映射导航）。</summary>
[Table("Flow_BaseInfo")]
public partial class FlowBaseInfo
{
    [Key]
    [Column("FlowID")]
    public int FlowId { get; set; }

    [Column("FormTypeID")]
    public int FormTypeId { get; set; }

    [Required]
    [StringLength(30)]
    public string FlowName { get; set; }

    public short? Version { get; set; }

    public bool? Flag { get; set; }

    [StringLength(250)]
    public string Description { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }
}
