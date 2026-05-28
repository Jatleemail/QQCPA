using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Proj_TaskType")]
public partial class ProjTaskType
{
    /// <summary>
    /// 主键ID
    /// </summary>
    [Key]
    [Column("TaskTypeID", TypeName = "money")]
    public decimal TaskTypeId { get; set; }

    /// <summary>
    /// 任务类型名称
    /// </summary>
    [StringLength(100)]
    public string Name { get; set; }

    /// <summary>
    /// 描述
    /// </summary>
    [StringLength(500)]
    public string Description { get; set; }

    /// <summary>
    /// 任务列表(用逗号分开)
    /// </summary>
    [Column("TaskInfoIDList")]
    [StringLength(100)]
    public string TaskInfoIdlist { get; set; }

    /// <summary>
    /// 创建者ID
    /// </summary>
    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }
}
