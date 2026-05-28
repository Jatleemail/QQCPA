using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[PrimaryKey("RoleId", "ModuleId")]
[Table("Sys_RoleModule")]
public partial class SysRoleModule
{
    [Key]
    [Column("RoleID")]
    public short RoleId { get; set; }

    [Key]
    [Column("ModuleID")]
    [StringLength(15)]
    public string ModuleId { get; set; }

    public bool? CanLook { get; set; }

    public bool? CanCreate { get; set; }

    public bool? CanModify { get; set; }

    public bool? CanDelete { get; set; }

    public bool? CanManage { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [ForeignKey("ModuleId")]
    [InverseProperty("SysRoleModules")]
    public virtual SysModule Module { get; set; }

    [ForeignKey("RoleId")]
    [InverseProperty("SysRoleModules")]
    public virtual SysRole Role { get; set; }
}
