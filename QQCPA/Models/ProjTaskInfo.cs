using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Proj_TaskInfo")]
public partial class ProjTaskInfo
{
    /// <summary>
    /// 主键ID
    /// </summary>
    [Key]
    [Column("TaskInfoID")]
    public int TaskInfoId { get; set; }

    /// <summary>
    /// 任务名称
    /// </summary>
    [StringLength(200)]
    public string Name { get; set; }

    /// <summary>
    /// 描述
    /// </summary>
    [StringLength(500)]
    public string Description { get; set; }

    /// <summary>
    /// 创建者
    /// </summary>
    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }
}
