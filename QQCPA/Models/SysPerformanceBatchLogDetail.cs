using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Models;

[Table("Sys_PerformanceBatchLogDetail")]
public partial class SysPerformanceBatchLogDetail
{
    [Key]
    [Column("DetailID")]
    public long DetailId { get; set; }

    [Column("BatchID")]
    public int BatchId { get; set; }

    public int RowNo { get; set; }

    [Column("ProjectID")]
    public int? ProjectId { get; set; }

    [StringLength(100)]
    public string ProjectNumber { get; set; }

    [StringLength(200)]
    public string ProjectName { get; set; }

    public bool? OldValue { get; set; }

    public bool? NewValue { get; set; }

    public bool IsSuccess { get; set; }

    [StringLength(200)]
    public string Message { get; set; }

    [NotMapped]
    public string OldText => OldValue is null ? "" : OldValue.Value ? "是" : "否";

    [NotMapped]
    public string NewText => NewValue is null ? "" : NewValue.Value ? "是" : "否";

    [NotMapped]
    public string ResultText => IsSuccess ? "成功" : "失败";
}
