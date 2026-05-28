using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Keyless]
[Table("tempPay")]
public partial class TempPay
{
    [Column("projectnumber")]
    [StringLength(100)]
    public string Projectnumber { get; set; }

    [Column("projectname")]
    [StringLength(100)]
    public string Projectname { get; set; }

    [Column("amount")]
    public double? Amount { get; set; }

    [Column("type")]
    [StringLength(50)]
    public string Type { get; set; }

    [Column("des")]
    [StringLength(50)]
    public string Des { get; set; }

    [Column("id")]
    public int Id { get; set; }

    [Column("relationid")]
    [StringLength(50)]
    public string Relationid { get; set; }
}
