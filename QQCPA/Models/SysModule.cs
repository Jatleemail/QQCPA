using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Sys_Module")]
public partial class SysModule
{
    [Key]
    [Column("ModuleID")]
    [StringLength(15)]
    public string ModuleId { get; set; }

    [Required]
    [StringLength(50)]
    public string ModuleName { get; set; }

    [StringLength(100)]
    public string IconUri { get; set; }

    [Column("ParentModuleID")]
    [StringLength(15)]
    public string ParentModuleId { get; set; }

    /// <summary>
    /// 对应系统页面名称
    /// </summary>
    [StringLength(100)]
    public string NavigateUri { get; set; }

    [StringLength(150)]
    public string FilePath { get; set; }

    /// <summary>
    /// 该模块是否所有人均可访问
    /// </summary>
    [Column("isPublic")]
    public bool? IsPublic { get; set; }

    /// <summary>
    /// 是否显示到系统菜单树中
    /// </summary>
    [Column("isListMenu")]
    public bool? IsListMenu { get; set; }

    [Column("isRemoteOpen")]
    public bool? IsRemoteOpen { get; set; }

    public short? Sort { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [StringLength(100)]
    [NotMapped]
    public string NavBarItemName { get; set; }

    [InverseProperty("Module")]
    public virtual ICollection<SysRoleModule> SysRoleModules { get; set; } = new List<SysRoleModule>();
}
