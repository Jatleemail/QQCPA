using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Proj_ModifyReportLog")]
public partial class ProjModifyReportLog
{
    [Key]
    [Column("ReportLogID")]
    public int ReportLogId { get; set; }

    [Column("ReportID")]
    public int ReportId { get; set; }

    [Column("AlterUserID")]
    [StringLength(20)]
    public string AlterUserId { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? AlterTime { get; set; }

    [StringLength(100)]
    public string Reason { get; set; }

    [Column("XDLJ")]
    [StringLength(100)]
    public string Xdlj { get; set; }

    [StringLength(20)]
    public string ReturnInfo { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [StringLength(10)]
    public string DocPath { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }
}
