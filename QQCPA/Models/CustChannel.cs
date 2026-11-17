using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Cust_Channel")]
public partial class CustChannel
{
    /// <summary>
    /// 自增渠道ID
    /// </summary>
    [Key]
    [Column("ChannelID")]
    public int ChannelId { get; set; }

    /// <summary>
    /// 名称
    /// </summary>
    [Required]
    [StringLength(50)]
    public string Name { get; set; }

    /// <summary>
    /// 组织形式，机构，个人
    /// </summary>
    public short? OrganizationType { get; set; }

    /// <summary>
    /// 来源，比如，直接，开发，中介
    /// </summary>
    public short? Source { get; set; }

    public short? Status { get; set; }

    /// <summary>
    /// 用户ID，来自sys_user, 用逗号分隔
    /// </summary>
    [NotMapped]
    [Column("SaleID")]
    [StringLength(500)]
    [Unicode(false)]
    public string SaleId { get; set; }

    /// <summary>
    /// 开发人员：Sys_User.UserID 的逗号分隔串（与老系统一致）。
    /// 数据库中并无 SaleID 列，故 SaleId 标记为 NotMapped，持久化只写本字段；
    /// 姓名只在展示时翻译（列表由 SQL 的 OUTER APPLY + STRING_AGG 完成）。
    /// </summary>
    [StringLength(500)]
    public string Sales { get; set; }

    /// <summary>
    /// 渠道创建时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? FoundTime { get; set; }

    public short? Role { get; set; }

    /// <summary>
    /// 描述
    /// </summary>
    [StringLength(250)]
    public string Des { get; set; }

    /// <summary>
    /// 记录创建时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [Column("ReaderID")]
    [Unicode(false)]
    public string ReaderId { get; set; }

    [Column("EditorID")]
    [Unicode(false)]
    public string EditorId { get; set; }

    [InverseProperty("ChannelNavigation")]
    public virtual ICollection<CustOrganization> CustOrganizations { get; set; } = new List<CustOrganization>();
}
