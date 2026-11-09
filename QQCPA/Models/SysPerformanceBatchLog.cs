using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Models;

[Table("Sys_PerformanceBatchLog")]
public partial class SysPerformanceBatchLog
{
    [Key]
    [Column("BatchID")]
    public int BatchId { get; set; }

    public DateTime CreateTime { get; set; }

    [Column("UserID")]
    public int? UserId { get; set; }

    [StringLength(50)]
    public string UserName { get; set; }

    [StringLength(260)]
    public string FileName { get; set; }

    public int TotalCount { get; set; }

    public int SuccessCount { get; set; }

    public int FailCount { get; set; }
}
