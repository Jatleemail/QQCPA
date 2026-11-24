#nullable disable
﻿using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Server.Data.Entities;

[Table("Sys_Institution")]
public partial class SysInstitution
{
    [Key]
    [Column("InstitutionID")]
    public byte InstitutionId { get; set; }

    [Required]
    [StringLength(100)]
    public string Name { get; set; }

    [Required]
    [StringLength(20)]
    public string ShortName { get; set; }

    [StringLength(20)]
    public string LegalPerson { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateInstitutionTime { get; set; }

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

    [StringLength(500)]
    public string Info { get; set; }

    public byte? Sort { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }
}
