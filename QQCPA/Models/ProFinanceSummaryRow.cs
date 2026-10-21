using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

/// <summary>
/// 项目财务总表查询 DTO（Keyless，配合 FromSqlRaw）。
/// 四个明细表的金额在 SQL 层预聚合成派生表再 LEFT JOIN，每个表只扫一次；
/// 避免原先「每行 4 个相关子查询」在判定式无法改写成集合操作时退化为逐行扫描。
/// </summary>
[Keyless]
public class ProFinanceSummaryRow
{
    [Column("ProjectID")]
    public int ProjectId { get; set; }

    public string Name { get; set; }

    public string ProjectNumber { get; set; }

    /// <summary>应收金额（Contract_Receiveable 合计）</summary>
    [Column(TypeName = "money")]
    public decimal AccountReceiveable { get; set; }

    /// <summary>已收金额（Fina_HasReceived 合计）</summary>
    [Column(TypeName = "money")]
    public decimal HasAmount { get; set; }

    /// <summary>应付金额（Contract_Payable 合计）</summary>
    [Column(TypeName = "money")]
    public decimal Payable { get; set; }

    /// <summary>已付金额（Fina_HasPayable 合计）</summary>
    [Column(TypeName = "money")]
    public decimal HasPayable { get; set; }

    public bool IsPerformance { get; set; }
}
