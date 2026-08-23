using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Cust_Organization")]
public partial class CustOrganization
{
    /// <summary>
    /// 自增客户ID 
    /// </summary>
    [Key]
    [Column("CustID")]
    public int CustId { get; set; }

    /// <summary>
    /// 名称
    /// </summary>
    [Required]
    [StringLength(100)]
    public string Name { get; set; }

    public short? CustomerCategory { get; set; }

    /// <summary>
    /// 销售渠道
    /// </summary>
    public int? Channel { get; set; }

    /// <summary>
    /// 开发人员ID
    /// </summary>
    [StringLength(500)]
    public string Sales { get; set; }

    [StringLength(800)]
    [NotMapped]
    public string SalesName { get; set; }

    /// <summary>
    /// 状态
    /// </summary>
    public short? Status { get; set; }

    /// <summary>
    /// 组织形式
    /// </summary>
    public short? OrganizationType { get; set; }

    /// <summary>
    /// 所属行业
    /// </summary>
    public short? Trade { get; set; }

    /// <summary>
    /// 地址
    /// </summary>
    [StringLength(250)]
    public string Address { get; set; }

    /// <summary>
    /// 邮编
    /// </summary>
    [StringLength(20)]
    public string Zipcode { get; set; }

    /// <summary>
    /// 经营内容
    /// </summary>
    [StringLength(500)]
    public string BusinessDescription { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? EstablishTime { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    /// <summary>
    /// 客户单位i，或者是服务单位
    /// </summary>
    public short? CustomerType { get; set; }

    [Column("OrganizationID")]
    [StringLength(30)]
    public string OrganizationId { get; set; }

    [StringLength(300)]
    public string Description { get; set; }

    [Column("ReaderID")]
    public string ReaderId { get; set; }

    [Column("EditorID")]
    public string EditorId { get; set; }

    [ForeignKey("Channel")]
    [InverseProperty("CustOrganizations")]
    public virtual CustChannel ChannelNavigation { get; set; }

    [InverseProperty("Cust")]
    public virtual ICollection<CustConnectionPerson> CustConnectionPeople { get; set; } = new List<CustConnectionPerson>();
}
