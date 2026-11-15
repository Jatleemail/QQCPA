using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Models;

/// <summary>实付批量导入批次明细（每张实付单一行）。</summary>
[Table("Sys_RealPayableImportBatchDetail")]
public partial class SysRealPayableImportBatchDetail
{
    [Key]
    [Column("DetailID")]
    public long DetailId { get; set; }

    [Column("BatchID")]
    public int BatchId { get; set; }

    [StringLength(50)]
    public string Identifier { get; set; }

    [StringLength(100)]
    public string Title { get; set; }

    [Column(TypeName = "money")]
    public decimal? Amount { get; set; }

    public int DetailCount { get; set; }

    [Column(TypeName = "money")]
    public decimal? DetailAmount { get; set; }

    [Column("RealPayableID")]
    public int? RealPayableId { get; set; }

    public bool IsSuccess { get; set; }

    [StringLength(1000)]
    public string Message { get; set; }

    [NotMapped]
    public string ResultText => IsSuccess ? "成功" : "失败";
}
