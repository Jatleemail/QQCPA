#nullable disable
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Server.Data.Entities;

/// <summary>
/// 钉钉用户 ↔ 系统用户映射。
/// UNIQUE(UserID)/UNIQUE(DingTalkUserID) 保证一对一：一个系统用户最多绑一个钉钉账号，反之亦然。
/// MatchType 取 "auto"（同步按同名自动匹配）或 "manual"（人工绑定，同步不得覆盖/删除）。
/// </summary>
[Table("sys_user_dingtalk")]
public partial class SysUserDingTalk
{
    [Key]
    [Column("DingTalkMapID")]
    public int DingTalkMapId { get; set; }

    /// <summary>对应 Sys_User.UserID</summary>
    [Column("UserID")]
    public int UserId { get; set; }

    /// <summary>钉钉通讯录 userid</summary>
    [Required]
    [Column("DingTalkUserID")]
    [StringLength(64)]
    public string DingTalkUserId { get; set; }

    /// <summary>钉钉姓名快照（可为空）</summary>
    [Column("DingTalkName")]
    [StringLength(50)]
    public string DingTalkName { get; set; }

    /// <summary>钉钉部门路径快照（可为空）</summary>
    [Column("DingTalkDept")]
    [StringLength(200)]
    public string DingTalkDept { get; set; }

    /// <summary>auto=同步自动匹配 manual=人工绑定</summary>
    [Required]
    [StringLength(10)]
    public string MatchType { get; set; }

    /// <summary>最近一次同步/绑定时间</summary>
    [Column(TypeName = "datetime")]
    public DateTime SyncTime { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime CreateTime { get; set; }
}
