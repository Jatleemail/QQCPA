using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Proj_SignReport")]
public partial class ProjSignReport
{
    [Key]
    [Column("SignReportID")]
    public int SignReportId { get; set; }

    [Column("ReportID")]
    public int ReportId { get; set; }

    /// <summary>
    /// 修改名称
    /// </summary>
    [Required]
    [StringLength(50)]
    public string Title { get; set; }

    /// <summary>
    /// 修改意见
    /// </summary>
    [StringLength(500)]
    public string Opinion { get; set; }

    /// <summary>
    /// 签字时间
    /// </summary>
    [Column(TypeName = "datetime")]
    public DateTime? SignTime { get; set; }

    public short? Status { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [Column("isReceiveReport")]
    public bool? IsReceiveReport { get; set; }

    [Column("TransationGUID")]
    [StringLength(50)]
    [Unicode(false)]
    public string TransationGuid { get; set; }

    /// <summary>修改编号：报告编号 + "-修NN"。</summary>
    [StringLength(300)]
    public string ModifyNumber { get; set; }

    /// <summary>FileServer 上的修改文件夹名（不含“历史文件/”）。历史数据为旧名。</summary>
    [StringLength(300)]
    public string ModifyFolderName { get; set; }

    [ForeignKey("ReportId")]
    [InverseProperty("ProjSignReports")]
    public virtual ProjReportInfo Report { get; set; }
}
