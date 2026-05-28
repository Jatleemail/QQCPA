using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Flow_FormType")]
public partial class FlowFormType
{
    /// <summary>
    /// 表单类型编号
    /// </summary>
    [Key]
    [Column("FormTypeID")]
    public int FormTypeId { get; set; }

    /// <summary>
    /// 表单类型名称
    /// </summary>
    [Required]
    [StringLength(20)]
    public string FormTypeName { get; set; }

    /// <summary>
    /// 模块编号
    /// </summary>
    [Required]
    [Column("ModuleID")]
    [StringLength(30)]
    public string ModuleId { get; set; }

    /// <summary>
    /// 服务类型编号
    /// </summary>
    [Column("ServiceTypeID")]
    public int? ServiceTypeId { get; set; }

    /// <summary>
    /// 说明
    /// </summary>
    [StringLength(50)]
    public string Description { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    /// <summary>
    /// 创建用户编号
    /// </summary>
    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [InverseProperty("FormType")]
    public virtual ICollection<FlowBaseInfo> FlowBaseInfos { get; set; } = new List<FlowBaseInfo>();
}
