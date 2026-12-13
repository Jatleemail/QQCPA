#nullable disable
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Server.Data.Entities;

/// <summary>银行/现金账户（实收/实付主单的收款账户下拉）。</summary>
[Table("BankAccount")]
public partial class BankAccount
{
    [Key]
    [Column("AccountID")]
    public int AccountId { get; set; }

    [Column("InstitutionID")]
    public int InstitutionId { get; set; }

    [StringLength(40)]
    public string AccountNumber { get; set; }

    [StringLength(100)]
    public string AccountName { get; set; }

    [StringLength(700)]
    public string AccountOpenBank { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUser")]
    public int? CreateUser { get; set; }

    public int? Status { get; set; }
}
