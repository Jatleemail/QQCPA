using Microsoft.EntityFrameworkCore;
using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Models;

/// <summary>
/// 合同财务汇总列表行 DTO，配合 FromSqlRaw 使用 spGetFinanceListByCondition
/// </summary>
[Keyless]
public class ContractFinanceListRow
{
    [Column("ContractID")]
    public int ContractId { get; set; }

    public string Name { get; set; }

    public string ContractNumber { get; set; }

    /// <summary>合同应收金额</summary>
    [Column(TypeName = "money")]
    public decimal? AccountReceiveable { get; set; }

    /// <summary>已收金额</summary>
    [Column(TypeName = "money")]
    public decimal? HasAmount { get; set; }

    /// <summary>未收金额</summary>
    [Column(TypeName = "money")]
    public decimal? NotHasAmount { get; set; }

    /// <summary>收款结算</summary>
    [Column(TypeName = "money")]
    public decimal? RecivedBalanceAmount { get; set; }

    /// <summary>应付金额</summary>
    [Column(TypeName = "money")]
    public decimal? Payable { get; set; }

    /// <summary>已付金额</summary>
    [Column(TypeName = "money")]
    public decimal? HasPayable { get; set; }

    /// <summary>未付金额</summary>
    [Column(TypeName = "money")]
    public decimal? NotPayable { get; set; }

    /// <summary>付款结算</summary>
    [Column(TypeName = "money")]
    public decimal? PayableBalanceAmount { get; set; }

    /// <summary>利润</summary>
    [Column(TypeName = "money")]
    public decimal? Profit { get; set; }

    /// <summary>开票金额</summary>
    [Column(TypeName = "money")]
    public decimal? InvoiceAmount { get; set; }

    /// <summary>是否结算</summary>
    public bool? IsSettlement { get; set; }

    public string Customers { get; set; }

    /// <summary>业务人员 ID 串(逗号分隔)。名字在客户端映射——SQL 端逐行调
    /// F_SplitValueToName 是合同财务总表加载慢的主因之一(约 8 秒/19827 行)。</summary>
    [Column("SalesUserID")]
    public string SalesUserId { get; set; }

    public string ChannelName { get; set; }
    public string Annual { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [Column("EditorID")]
    public string EditorId { get; set; }

    [Column("ReaderID")]
    public string ReaderId { get; set; }

    public int IsEditor { get; set; }
}
