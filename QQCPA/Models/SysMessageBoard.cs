using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Sys_MessageBoard")]
public partial class SysMessageBoard
{
    [Key]
    [Column("ID")]
    public int Id { get; set; }

    [Column("ModuleID")]
    public int? ModuleId { get; set; }

    [Column("ModuleItemID")]
    public int? ModuleItemId { get; set; }

    [StringLength(50)]
    public string Creator { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? CreateTime { get; set; }

    [Column(TypeName = "xml")]
    public string Content { get; set; }

    [Column("ParentID")]
    public int? ParentId { get; set; }

    [StringLength(200)]
    public string FilePath { get; set; }
}
