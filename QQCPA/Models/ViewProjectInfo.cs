using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Keyless]
public partial class ViewProjectInfo
{
    [Column("ProjectID")]
    public int ProjectId { get; set; }

    [StringLength(500)]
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

    [Column("ContractID")]
    public int ContractId { get; set; }
}
