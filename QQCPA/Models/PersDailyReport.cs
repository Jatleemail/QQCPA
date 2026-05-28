using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Pers_DailyReport")]
public partial class PersDailyReport
{
    /// <summary>
    /// 日报编号
    /// </summary>
    [Key]
    [Column("DailyReportID")]
    public int DailyReportId { get; set; }

    /// <summary>
    /// 用户编号
    /// </summary>
    [Column("UserID")]
    public int UserId { get; set; }

    /// <summary>
    /// 报告类型
    /// </summary>
    [StringLength(50)]
    public string ReportType { get; set; }

    /// <summary>
    /// 报告内容
    /// </summary>
    [StringLength(200)]
    public string ReportContent { get; set; }

    /// <summary>
    /// 所在部门编号
    /// </summary>
    [Column("DepartmentID")]
    [StringLength(30)]
    public string DepartmentId { get; set; }

    /// <summary>
    /// 报告日期
    /// </summary>
    public DateOnly? ReportDate { get; set; }

    /// <summary>
    /// 开始时间
    /// </summary>
    public TimeOnly? StartTime { get; set; }

    /// <summary>
    /// 结束时间
    /// </summary>
    public TimeOnly? EndTime { get; set; }

    /// <summary>
    /// 审阅用户编号
    /// </summary>
    [Column("ReviewUserID")]
    [StringLength(10)]
    public string ReviewUserId { get; set; }

    /// <summary>
    /// 审阅时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? ReviewDateTime { get; set; }

    /// <summary>
    /// 审阅标志
    /// </summary>
    public bool? ReviewFlag { get; set; }

    /// <summary>
    /// 反馈内容
    /// </summary>
    [StringLength(200)]
    public string Feedback { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateDateTime { get; set; }

    [ForeignKey("UserId")]
    [InverseProperty("PersDailyReports")]
    public virtual SysUser User { get; set; }
}
