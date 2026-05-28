using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Keyless]
public partial class ViewTest
{
    [Column("ProjectID")]
    public int ProjectId { get; set; }

    [StringLength(200)]
    public string ProjectNumber { get; set; }

    [StringLength(100)]
    public string ProjectName { get; set; }

    [Column("TransationGUID")]
    [StringLength(50)]
    [Unicode(false)]
    public string TransationGuid { get; set; }

    [StringLength(50)]
    public string ProjectStatus { get; set; }

    public short Status { get; set; }

    [StringLength(200)]
    public string ToDoUser { get; set; }

    [Column("ContractID")]
    public int ContractId { get; set; }

    [Column("HasPayableID")]
    public int HasPayableId { get; set; }

    [Column("RealPayableID")]
    public int? RealPayableId { get; set; }

    [StringLength(100)]
    public string Title { get; set; }

    public int? Expr1 { get; set; }

    public int? Expr2 { get; set; }

    public short? HasPayableType { get; set; }

    public short? HasPayableTargetType { get; set; }

    public int? HasPayableTarget { get; set; }

    [StringLength(200)]
    public string HasPayableTargetAnother { get; set; }

    [Column(TypeName = "money")]
    public decimal? Amount { get; set; }

    [Column(TypeName = "money")]
    public decimal? BalanceAmount { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? HasPayableDate { get; set; }

    [StringLength(200)]
    public string Description { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [Column("ReaderID")]
    [Unicode(false)]
    public string ReaderId { get; set; }

    [Column("EditorID")]
    [Unicode(false)]
    public string EditorId { get; set; }
}
