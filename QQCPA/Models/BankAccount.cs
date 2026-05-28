using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("BankAccount")]
public partial class BankAccount
{
    [Key]
    [Column("AccountID")]
    public int AccountId { get; set; }

    /// <summary>
    /// 机构
    /// </summary>
    [Column("InstitutionID")]
    public int InstitutionId { get; set; }

    /// <summary>
    /// 账户
    /// </summary>
    [Required]
    [StringLength(20)]
    public string AccountNumber { get; set; }

    /// <summary>
    /// 开户人
    /// </summary>
    [Required]
    [StringLength(50)]
    public string AccountName { get; set; }

    /// <summary>
    /// 开户行
    /// </summary>
    [Required]
    [StringLength(350)]
    public string AccountOpenBank { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    [Column(TypeName = "datetime")]
    public DateTime? CreateTime { get; set; }

    /// <summary>
    /// 创建者
    /// </summary>
    public int? CreateUser { get; set; }

    /// <summary>
    /// 账户状态
    /// </summary>
    public int? Status { get; set; }
}
