using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Pers_EmployInfo")]
public partial class PersEmployInfo
{
    /// <summary>
    /// 雇佣编号
    /// </summary>
    [Key]
    [Column("EmployID")]
    public int EmployId { get; set; }

    /// <summary>
    /// 用户编号
    /// </summary>
    [Column("UserID")]
    public int? UserId { get; set; }

    /// <summary>
    /// 雇佣时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? HireTime { get; set; }

    /// <summary>
    /// 开始时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? StartTime { get; set; }

    /// <summary>
    /// 结束时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? EndTime { get; set; }

    /// <summary>
    /// 部门编号
    /// </summary>
    [Column("DepartmentID")]
    [StringLength(30)]
    public string DepartmentId { get; set; }

    [StringLength(300)]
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

    [ForeignKey("UserId")]
    [InverseProperty("PersEmployInfos")]
    public virtual SysUser User { get; set; }
}
