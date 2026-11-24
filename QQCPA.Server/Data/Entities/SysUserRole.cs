#nullable disable
﻿using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Server.Data.Entities;

[PrimaryKey("UserId", "RoleId")]
[Table("Sys_UserRole")]
public partial class SysUserRole
{
    [Key]
    [Column("UserID")]
    public int UserId { get; set; }

    [Column("RoleID")]
    public short RoleId { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    public virtual SysRole Role { get; set; }

    public virtual SysUser User { get; set; }
}
