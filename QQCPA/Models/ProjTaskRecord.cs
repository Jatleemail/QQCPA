using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Proj_TaskRecord")]
public partial class ProjTaskRecord
{
    /// <summary>
    /// 主键
    /// </summary>
    [Key]
    [Column("TaskRecordID")]
    public int TaskRecordId { get; set; }

    /// <summary>
    /// 所属项目ID
    /// </summary>
    [Column("ProjectID")]
    public int? ProjectId { get; set; }

    /// <summary>
    /// 任务类型ID
    /// </summary>
    [Column("TaskTypeID")]
    public int? TaskTypeId { get; set; }

    /// <summary>
    /// 任务名称ID
    /// </summary>
    [Column("TaskInfoID")]
    public int? TaskInfoId { get; set; }

    /// <summary>
    /// 任务描述
    /// </summary>
    [StringLength(500)]
    public string Description { get; set; }

    /// <summary>
    /// 执行者
    /// </summary>
    public int? Executor { get; set; }

    /// <summary>
    /// 单个任务创建的时间(创建项目时产生的任务时间在项目表体现)
    /// </summary>
    [Column(TypeName = "datetime")]
    public DateTime? CreateTime { get; set; }

    /// <summary>
    /// 任务结束时间
    /// </summary>
    [Column(TypeName = "datetime")]
    public DateTime? EndTime { get; set; }

    /// <summary>
    /// 修改记录的用户ID(创建用户在项目表体现)
    /// </summary>
    [Column("UpdateUserID")]
    public int? UpdateUserId { get; set; }

    /// <summary>
    /// 任务执行状态(未进行，进行中，已完成)
    /// </summary>
    public int? State { get; set; }
}
