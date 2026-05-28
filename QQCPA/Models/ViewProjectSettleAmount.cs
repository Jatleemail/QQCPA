using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Keyless]
public partial class ViewProjectSettleAmount
{
    [Column("ID")]
    public Guid? Id { get; set; }

    [Column("ContractID")]
    public int? ContractId { get; set; }

    [Column("ProjectID")]
    public int? ProjectId { get; set; }

    [Column("RealPayableID")]
    public int? RealPayableId { get; set; }

    [StringLength(200)]
    public string ProjectNumber { get; set; }

    [Column(TypeName = "money")]
    public decimal? HasPaying { get; set; }

    [Column(TypeName = "money")]
    public decimal? BalanceAccount { get; set; }

    [Column(TypeName = "money")]
    public decimal? Paying { get; set; }

    [Column(TypeName = "money")]
    public decimal? NoPaying { get; set; }
}
