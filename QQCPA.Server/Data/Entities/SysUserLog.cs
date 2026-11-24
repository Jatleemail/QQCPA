#nullable disable
﻿using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Server.Data.Entities;

[Table("Sys_UserLog")]
public partial class SysUserLog
{
    [Key]
    [Column("UserLogID")]
    public int UserLogId { get; set; }

    [Column("UserID")]
    public int UserId { get; set; }

    [Column("OrganizationID")]
    public int? OrganizationId { get; set; }

    [StringLength(50)]
    public string WorkType { get; set; }

    [StringLength(50)]
    public string ModuleName { get; set; }

    [StringLength(500)]
    public string WorkContent { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? BeginTime { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? EndTime { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }
}
