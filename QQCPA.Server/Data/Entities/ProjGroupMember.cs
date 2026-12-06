#nullable disable
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Server.Data.Entities;

/// <summary>项目群成员（列名与 WPF QQCPA/Models/ProjGroupMember 一致，不映射导航）。</summary>
[Table("Proj_GroupMembers")]
public partial class ProjGroupMember
{
    [Key]
    [Column("GroupMemberID")]
    public int GroupMemberId { get; set; }

    /// <summary>ProjectID 其实就是 GroupId</summary>
    [Column("ProjectID")]
    public int? ProjectId { get; set; }

    public int? UserId { get; set; }

    public bool? IsEdit { get; set; }

    public bool? IsRead { get; set; }

    public int? RoleId { get; set; }
}
