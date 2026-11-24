#nullable disable
﻿using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Server.Data.Entities;

/// <summary>
/// 地域字典表
/// </summary>
[Table("Sys_ReferenceNumber")]
public partial class SysReferenceNumber
{
    /// <summary>
    /// 文号编号
    /// </summary>
    [Key]
    [Column("ReferenceID")]
    public short ReferenceId { get; set; }

    /// <summary>
    /// 文号名称
    /// </summary>
    [Required]
    [StringLength(30)]
    public string Name { get; set; }

    /// <summary>
    /// 文号简称
    /// </summary>
    [Required]
    [StringLength(10)]
    public string ShortName { get; set; }

    /// <summary>
    /// 父文号
    /// </summary>
    [Column("ParentID")]
    public short? ParentId { get; set; }

    /// <summary>
    /// 说明
    /// </summary>
    [StringLength(500)]
    public string Description { get; set; }

    /// <summary>
    /// 创建用户
    /// </summary>
    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }
}
