using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("File_Management")]
public partial class FileManagement
{
    [Key]
    [Column("FileID")]
    public int FileId { get; set; }

    [Required]
    [StringLength(100)]
    public string Name { get; set; }

    public short Profession { get; set; }

    public short ServiceType { get; set; }

    [StringLength(300)]
    public string Path { get; set; }

    [StringLength(350)]
    public string FullPath { get; set; }

    public int? FileSize { get; set; }

    [StringLength(10)]
    public string FileType { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime CreateTime { get; set; }

    [Column("CreateUserID")]
    public int CreateUserId { get; set; }

    [StringLength(50)]
    public string Keyword { get; set; }
}
