using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Flow_BaseInfo")]
public partial class FlowBaseInfo
{
    [Key]
    [Column("FlowID")]
    public int FlowId { get; set; }

    [Column("FormTypeID")]
    public int FormTypeId { get; set; }

    [Required]
    [StringLength(30)]
    public string FlowName { get; set; }

    public short? Version { get; set; }

    public bool? Flag { get; set; }

    [StringLength(250)]
    public string Description { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [InverseProperty("Flow")]
    public virtual ICollection<FlowDealTransation> FlowDealTransations { get; set; } = new List<FlowDealTransation>();

    [InverseProperty("Flow")]
    public virtual ICollection<FlowNode> FlowNodes { get; set; } = new List<FlowNode>();

    [ForeignKey("FormTypeId")]
    [InverseProperty("FlowBaseInfos")]
    public virtual FlowFormType FormType { get; set; }
}
