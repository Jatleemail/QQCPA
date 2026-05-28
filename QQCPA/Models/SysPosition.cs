using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Sys_Position")]
public partial class SysPosition
{
    /// <summary>
    /// 职位编号
    /// </summary>
    [Key]
    [Column("PositionID")]
    public short PositionId { get; set; }

    /// <summary>
    /// 职位名称
    /// </summary>
    [StringLength(20)]
    public string Name { get; set; }

    /// <summary>
    /// 所属部门
    /// </summary>
    [Column("DepartmentID")]
    [StringLength(30)]
    public string DepartmentId { get; set; }

    /// <summary>
    /// 说明
    /// </summary>
    [StringLength(200)]
    public string Description { get; set; }

    /// <summary>
    /// 排序号
    /// </summary>
    public short? Sort { get; set; }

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

    [InverseProperty("Position")]
    public virtual ICollection<PersPositionChange> PersPositionChanges { get; set; } = new List<PersPositionChange>();
}
