using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

/// <summary>
/// 财务信息-合同应收表
/// </summary>
[Table("Fina_ContractAccountReceiveable")]
public partial class FinaContractAccountReceiveable
{
    /// <summary>
    /// 应收编号
    /// </summary>
    [Key]
    [Column("ReceiveableID")]
    public int ReceiveableId { get; set; }

    /// <summary>
    /// 合同编号
    /// </summary>
    [Column("ContractID")]
    public int? ContractId { get; set; }

    /// <summary>
    /// 合同收款金额
    /// </summary>
    [Column(TypeName = "money")]
    public decimal? Amount { get; set; }

    /// <summary>
    /// 描述
    /// </summary>
    [StringLength(200)]
    public string Description { get; set; }

    /// <summary>
    /// 记录创建时间
    /// </summary>
    [Column(TypeName = "datetime")]
    public DateTime? CreateTime { get; set; }

    /// <summary>
    /// 记录创建用户
    /// </summary>
    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }
}
