using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

/// <summary>
/// 系统消息
/// </summary>
[Table("Sys_Message")]
public partial class SysMessage
{
    /// <summary>
    /// 消息编号
    /// </summary>
    [Key]
    [Column("MessageID")]
    public int MessageId { get; set; }

    /// <summary>
    /// 名称
    /// </summary>
    [StringLength(100)]
    public string Title { get; set; }

    /// <summary>
    /// 模块编号
    /// </summary>
    [Column("ModuleID")]
    [StringLength(15)]
    public string ModuleId { get; set; }

    /// <summary>
    /// 分类
    /// </summary>
    [StringLength(10)]
    public string Category { get; set; }

    /// <summary>
    /// 通知用户
    /// </summary>
    [Column("UserID")]
    public int? UserId { get; set; }

    /// <summary>
    /// 模块地址链接
    /// </summary>
    [StringLength(500)]
    public string LinkUrl { get; set; }

    /// <summary>
    /// 是否显示
    /// </summary>
    public bool? ShowFlag { get; set; }

    /// <summary>
    /// 是否阅读
    /// </summary>
    public bool? ReadFlag { get; set; }

    /// <summary>
    /// 创建用户
    /// </summary>
    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }
}
