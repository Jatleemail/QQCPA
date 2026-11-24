#nullable disable
﻿using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Server.Data.Entities;

[Table("Sys_FileDictionary")]
public partial class SysFileDictionary
{
    [Key]
    [Column("FileDictionaryID")]
    public int FileDictionaryId { get; set; }

    [StringLength(20)]
    public string FileType { get; set; }

    [Required]
    [StringLength(50)]
    public string Name { get; set; }

    [Column("ParentID")]
    public int? ParentId { get; set; }

    public byte? Level { get; set; }

    [Column("isHaveSun")]
    public bool? IsHaveSun { get; set; }

    [StringLength(250)]
    public string Path { get; set; }

    public short? Sort { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }
}
