using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[PrimaryKey("ProjectId", "UserId")]
[Table("Proj_WorkPlan")]
public partial class ProjWorkPlan
{
    [Key]
    [Column("ProjectID")]
    public int ProjectId { get; set; }

    [Key]
    [Column("UserID")]
    public int UserId { get; set; }

    [StringLength(50)]
    public string PlanType { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? BeginTime { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? EndTime { get; set; }

    [StringLength(50)]
    public string Title { get; set; }

    [StringLength(500)]
    public string Des { get; set; }

    [StringLength(100)]
    public string ProjectName { get; set; }
}
