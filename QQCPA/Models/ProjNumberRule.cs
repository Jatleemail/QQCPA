using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Proj_NumberRule")]
public partial class ProjNumberRule
{
    /// <summary>
    /// 编号
    /// </summary>
    [Key]
    [Column("NumberRoleID")]
    public int NumberRoleId { get; set; }

    /// <summary>
    /// 文号
    /// </summary>
    [Column("ReferenceID")]
    public short ReferenceId { get; set; }

    /// <summary>
    /// 机构代码
    /// </summary>
    [Column("InstitutionID")]
    public byte InstitutionId { get; set; }

    /// <summary>
    /// 年度
    /// </summary>
    [Required]
    [StringLength(10)]
    public string Annual { get; set; }

    /// <summary>
    /// 服务类型代码
    /// </summary>
    [Column("ServiceTypeID")]
    public int ServiceTypeId { get; set; }

    /// <summary>
    /// 字号
    /// </summary>
    [Required]
    [StringLength(10)]
    public string MarkName { get; set; }

    /// <summary>
    /// 顺序号的位数，默认为4位
    /// </summary>
    public byte DigitCapacity { get; set; }

    /// <summary>
    /// 初始编号
    /// </summary>
    public int InitialNumber { get; set; }

    /// <summary>
    /// 顺序号
    /// </summary>
    public int? SequenceNumber { get; set; }

    /// <summary>
    /// 保留编号
    /// </summary>
    public string ReserveNumber { get; set; }

    /// <summary>
    /// 表达式，用于设置客户的编号显示样式
    /// </summary>
    [StringLength(100)]
    public string Expression { get; set; }

    /// <summary>
    /// 排序号
    /// </summary>
    public int? Sort { get; set; }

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
}
