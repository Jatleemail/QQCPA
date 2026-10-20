using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Contract_BaseInfo")]
public partial class ContractBaseInfo
{
    /// <summary>
    /// 合同ID
    /// </summary>
    [Key]
    [Column("ContractID")]
    public int ContractId { get; set; }

    /// <summary>
    /// 名称
    /// </summary>
    [StringLength(100)]
    public string Name { get; set; }

    /// <summary>
    /// 机构
    /// </summary>
    [Required]
    [Column("InstitutionID")]
    [StringLength(50)]
    public string InstitutionId { get; set; }

    /// <summary>
    /// 状态
    /// </summary>
    public short Status { get; set; }

    /// <summary>
    /// 销售渠道
    /// </summary>
    [Column("ChannelID")]
    public int? ChannelId { get; set; }

    /// <summary>
    /// 业务人员
    /// </summary>
    [Column("SalesUserID")]
    [StringLength(100)]
    public string SalesUserId { get; set; }

    /// <summary>
    /// 客户
    /// </summary>
    [StringLength(100)]
    public string Customers { get; set; }

    /// <summary>
    /// 服务单位
    /// </summary>
    [StringLength(100)]
    public string ServiceOrganization { get; set; }

    [StringLength(4)]
    public string Annual { get; set; }

    [StringLength(10)]
    [Unicode(false)]
    public string SequenceNumber { get; set; }

    /// <summary>
    /// 开始日期
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? BeginDate { get; set; }

    /// <summary>
    /// 结束日期
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? EndDate { get; set; }

    /// <summary>
    /// 签约日期
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? SignDate { get; set; }

    /// <summary>
    /// 说明
    /// </summary>
    [StringLength(300)]
    public string Description { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    /// <summary>
    /// 创建人
    /// </summary>
    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [Column("ReaderID")]
    [Unicode(false)]
    public string ReaderId { get; set; }

    [Column("EditorID")]
    [Unicode(false)]
    public string EditorId { get; set; }

    public bool? IsSettlement { get; set; }

    public bool? IsReturn { get; set; }

    /// <summary>
    /// 完整合同编号（生成后冻结）。历史数据由 database/contract-project-relation.sql 回填。
    /// </summary>
    [StringLength(200)]
    public string ContractNumber { get; set; }

    /// <summary>
    /// 是否由项目自动创建。1 = 系统自动创建，0 = 历史/手工合同。
    /// </summary>
    public bool IsAutoCreated { get; set; }

    /// <summary>
    /// 新增机构名称，多名称用逗号分割
    /// </summary>
    [StringLength(200)]
    [NotMapped]
    public string InstitutionName { get; set; }

    [StringLength(200)]
    [NotMapped]
    public string SalesName { get; set; }

    /// <summary>
    /// 销售渠道名称（非数据库字段，运行时关联填充）
    /// </summary>
    [NotMapped]
    public string ChannelName { get; set; }

    [InverseProperty("Contract")]
    public virtual ICollection<ContractPayable> ContractPayables { get; set; } = new List<ContractPayable>();

    [InverseProperty("Contract")]
    public virtual ICollection<ContractReceiveable> ContractReceiveables { get; set; } = new List<ContractReceiveable>();
}
