using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Pers_PositionChange")]
public partial class PersPositionChange
{
    /// <summary>
    /// 职位变更编号
    /// </summary>
    [Key]
    [Column("PositionChangeID")]
    public short PositionChangeId { get; set; }

    /// <summary>
    /// 用户编号
    /// </summary>
    [Column("UserID")]
    public int UserId { get; set; }

    /// <summary>
    /// 职位编号
    /// </summary>
    [Column("PositionID")]
    public short? PositionId { get; set; }

    /// <summary>
    /// 部门编号
    /// </summary>
    [Column("DepartmentID")]
    [StringLength(30)]
    public string DepartmentId { get; set; }

    /// <summary>
    /// 说明
    /// </summary>
    [StringLength(300)]
    public string Description { get; set; }

    /// <summary>
    /// 审批人
    /// </summary>
    [Column("ReviewUserID")]
    public int? ReviewUserId { get; set; }

    /// <summary>
    /// 审批时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? ReviewTime { get; set; }

    /// <summary>
    /// 审批标志
    /// </summary>
    public bool? ReviewFlag { get; set; }

    /// <summary>
    /// 评估结果
    /// </summary>
    [StringLength(200)]
    public string ReviewDesc { get; set; }

    /// <summary>
    /// 创建用户
    /// </summary>
    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [ForeignKey("PositionId")]
    [InverseProperty("PersPositionChanges")]
    public virtual SysPosition Position { get; set; }

    [ForeignKey("UserId")]
    [InverseProperty("PersPositionChanges")]
    public virtual SysUser User { get; set; }
}
