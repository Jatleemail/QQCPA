using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Sys_InformationDetail")]
public partial class SysInformationDetail
{
    /// <summary>
    /// 主键
    /// </summary>
    [Key]
    [Column("DetailID")]
    public int DetailId { get; set; }

    /// <summary>
    /// 接收者ID
    /// </summary>
    [Column("ToUserID")]
    public int? ToUserId { get; set; }

    /// <summary>
    /// 消息状态:1,已发送；2，已接收；3，已读取；
    /// </summary>
    public int? Status { get; set; }

    /// <summary>
    /// [外键]主表-通知通告表的主键
    /// </summary>
    [Column("InformationID")]
    public int InformationId { get; set; }

    /// <summary>
    /// 接收时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? ReceiveDateTime { get; set; }

    /// <summary>
    /// 读取时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? ViewDateTime { get; set; }

    [ForeignKey("InformationId")]
    [InverseProperty("SysInformationDetails")]
    public virtual SysInformation Information { get; set; }
}
