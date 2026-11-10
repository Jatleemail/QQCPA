using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Models;

/// <summary>实收批量导入批次明细（每张实收单一行）。</summary>
[Table("Sys_RealCollectionImportBatchDetail")]
public partial class SysRealCollectionImportBatchDetail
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

    [Column("RealCollectionID")]
    public int? RealCollectionId { get; set; }

    public bool IsSuccess { get; set; }

    [StringLength(1000)]
    public string Message { get; set; }

    [NotMapped]
    public string ResultText => IsSuccess ? "成功" : "失败";
}
