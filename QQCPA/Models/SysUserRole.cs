using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[PrimaryKey("UserId", "RoleId")]
[Table("Sys_UserRole")]
public partial class SysUserRole
{
    [Key]
    [Column("UserID")]
    public int UserId { get; set; }

    [Key]
    [Column("RoleID")]
    public short RoleId { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [ForeignKey("RoleId")]
    [InverseProperty("SysUserRoles")]
    public virtual SysRole Role { get; set; }

    [ForeignKey("UserId")]
    [InverseProperty("SysUserRoles")]
    public virtual SysUser User { get; set; }
}
