using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

/// <summary>
/// 记录用户和项目的关系，标记用户是否可读、可编辑项目已经该用户在项目的作用，此表也起到了项目群聊的关联用户，projectid于GroupId相同
/// </summary>
[Table("Proj_GroupMembers")]
public partial class ProjGroupMember
{
    [Key]
    [Column("GroupMemberID")]
    public int GroupMemberId { get; set; }

    /// <summary>
    /// ProjectID其实就是GroupId
    /// </summary>
    [Column("ProjectID")]
    public int? ProjectId { get; set; }

    public int? UserId { get; set; }

    public bool? IsEdit { get; set; }

    public bool? IsRead { get; set; }

    public int? RoleId { get; set; }

    [ForeignKey("ProjectId")]
    [InverseProperty("ProjGroupMembers")]
    public virtual ProjBaseInfo Project { get; set; }

    [ForeignKey("UserId")]
    [InverseProperty("ProjGroupMembers")]
    public virtual SysUser User { get; set; }
}
