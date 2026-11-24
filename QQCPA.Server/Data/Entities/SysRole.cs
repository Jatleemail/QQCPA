#nullable disable
﻿using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Server.Data.Entities;

[Table("Sys_Role")]
public partial class SysRole
{
    [Key]
    [Column("RoleID")]
    public short RoleId { get; set; }

    [StringLength(20)]
    public string Name { get; set; }

    [StringLength(10)]
    public string Category { get; set; }

    [StringLength(500)]
    public string Description { get; set; }

    public short? Sort { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }


}
