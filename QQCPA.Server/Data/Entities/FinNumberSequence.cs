#nullable disable
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Server.Data.Entities;

/// <summary>财务编号序列（YS/SK/YF/FK），由 MERGE + HOLDLOCK 原子取号。</summary>
[Table("Fin_NumberSequence")]
public partial class FinNumberSequence
{
    [Key]
    [Column("SeqType")]
    [StringLength(2)]
    [Unicode(false)]
    public string SeqType { get; set; }

    public int LastValue { get; set; }
}
