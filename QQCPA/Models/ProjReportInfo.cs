using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Proj_ReportInfo")]
public partial class ProjReportInfo
{
    [Key]
    [Column("ReportID")]
    public int ReportId { get; set; }

    [StringLength(500)]
    [Unicode(false)]
    public string SunReportNumber { get; set; }

    [Column("ProjectID")]
    public int ProjectId { get; set; }

    [Column("ServiceCampanyID")]
    public int? ServiceCampanyId { get; set; }

    [Column("SunServiceTypeID")]
    public int? SunServiceTypeId { get; set; }

    /// <summary>报告名称：项目名称 + "-" + 服务子类名称。</summary>
    [StringLength(200)]
    public string ReportName { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? BeginTime { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? EndTime { get; set; }

    [StringLength(20)]
    public string Opinion { get; set; }

    public short? Service { get; set; }

    [StringLength(50)]
    public string ServiceContent { get; set; }

    [StringLength(20)]
    public string PreventMark { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? ReportTime { get; set; }

    public short? ReportType { get; set; }

    public int? ReportNum { get; set; }

    [StringLength(50)]
    [Unicode(false)]
    public string AccountantLeader { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? SignTime { get; set; }

    [StringLength(20)]
    public string Leader { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? SignTime2 { get; set; }

    public short? TakenType { get; set; }

    [StringLength(20)]
    public string TakenPerson { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? TakenTime { get; set; }

    public short? Status { get; set; }

    /// <summary>
    /// 报告修改流程GUID
    /// </summary>
    [Column("TransationGUID")]
    [StringLength(50)]
    [Unicode(false)]
    public string TransationGuid { get; set; }

    /// <summary>报告唯一编号：项目名称 + 服务子类 + 四位序号。生成后不可变。</summary>
    [StringLength(300)]
    public string ReportNumber { get; set; }

    /// <summary>FileServer 上的报告文件夹名（不含“历史文件/”）。历史数据为旧名。</summary>
    [StringLength(300)]
    public string ReportFolderName { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [InverseProperty("Report")]
    public virtual ICollection<ProjSignReport> ProjSignReports { get; set; } = new List<ProjSignReport>();

    [ForeignKey("ProjectId")]
    [InverseProperty("ProjReportInfos")]
    public virtual ProjBaseInfo Project { get; set; }
}
