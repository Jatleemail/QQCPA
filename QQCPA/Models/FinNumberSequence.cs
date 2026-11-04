using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

/// <summary>
/// 财务编号发号器（应收/已收/应付/已付各一个计数器）。
/// 取号在数据库端原子完成（UPDATE … OUTPUT），并发保存不会撞号。
/// </summary>
[Table("Fin_NumberSequence")]
public partial class FinNumberSequence
{
    /// <summary>类型前缀：YS=应收，SK=已收，YF=应付，FK=已付。</summary>
    [Key]
    [Column("SeqType")]
    [StringLength(2)]
    [Unicode(false)]
    public string SeqType { get; set; }

    /// <summary>已发出的最大序号。</summary>
    [Column("LastValue")]
    public int LastValue { get; set; }
}
