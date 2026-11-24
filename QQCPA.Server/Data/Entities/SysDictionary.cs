#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Server.Data.Entities;

[Table("Sys_Dictionary")]
public partial class SysDictionary
{
    [Key]
    [Column("DictionaryID")]
    public short DictionaryId { get; set; }

    [StringLength(50)]
    public string TableName { get; set; }

    [Required]
    [StringLength(20)]
    public string Type { get; set; }

    [Required]
    [StringLength(50)]
    public string Name { get; set; }

    public int? Sort { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [NotMapped]
    public int? DicValue { get; set; }

    [StringLength(100)]
    [NotMapped]
    public string Des { get; set; }
}
