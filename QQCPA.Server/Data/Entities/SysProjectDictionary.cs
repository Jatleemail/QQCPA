#nullable disable
﻿using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Server.Data.Entities;

[Table("Sys_ProjectDictionary")]
public partial class SysProjectDictionary
{
    [Key]
    [Column("ProjectDictionaryID")]
    public short ProjectDictionaryId { get; set; }

    [Required]
    [StringLength(20)]
    public string ProjectDictionary { get; set; }

    public short? Service { get; set; }

    [StringLength(50)]
    public string Name { get; set; }

    public short? Sort { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }
}
