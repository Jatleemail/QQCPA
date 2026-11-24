#nullable disable
﻿using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Server.Data.Entities;

[Table("Sys_Organization")]
public partial class SysOrganization
{
    [Key]
    [Column("OrganizationID")]
    [StringLength(30)]
    public string OrganizationId { get; set; }

    [Required]
    [StringLength(100)]
    public string Name { get; set; }

    [Column("InstitutionID")]
    public byte? InstitutionId { get; set; }

    [StringLength(20)]
    public string ShortName { get; set; }

    [StringLength(20)]
    public string Type { get; set; }

    [StringLength(50)]
    public string Leader { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateOrganizationTime { get; set; }

    [StringLength(20)]
    public string ConnetPerson { get; set; }

    [StringLength(30)]
    public string Phone { get; set; }

    [StringLength(30)]
    public string Fax { get; set; }

    [StringLength(250)]
    public string Address { get; set; }

    [StringLength(20)]
    public string ZipCode { get; set; }

    [Column("ParentOrganizationID")]
    [StringLength(30)]
    public string ParentOrganizationId { get; set; }

    [StringLength(500)]
    public string Description { get; set; }

    public short? Sort { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }
}
