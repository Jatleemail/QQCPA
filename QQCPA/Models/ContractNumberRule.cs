using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Keyless]
[Table("Contract_NumberRule")]
public partial class ContractNumberRule
{
    /// <summary>
    /// 编号
    /// </summary>
    [Column("NumberRoleID")]
    public int NumberRoleId { get; set; }

    /// <summary>
    /// 机构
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

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }
}
