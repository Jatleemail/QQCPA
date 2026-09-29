using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Proj_BaseInfo")]
[Index("Name", Name = "NonClusteredIndex-20150306-152644")]
[Index("ProjectNumber", Name = "NonClusteredIndex-20150306-152730")]
public partial class ProjBaseInfo
{
    /// <summary>
    /// 项目编号
    /// </summary>
    [Key]
    [Column("ProjectID")]
    public int ProjectId { get; set; }

    /// <summary>
    /// 项目名称
    /// </summary>
    [StringLength(100)]
    public string Name { get; set; }

    /// <summary>
    /// 合同编号
    /// </summary>
    [Column("ContractID")]
    public int ContractId { get; set; }

    /// <summary>
    /// 地域
    /// </summary>
    [Column("ReferenceID")]
    public short ReferenceId { get; set; }

    /// <summary>
    /// 机构编号
    /// </summary>
    [Column("InstitutionID")]
    public byte InstitutionId { get; set; }

    /// <summary>
    /// 服务类型编号
    /// </summary>
    [Column("ServiceTypeID")]
    public int ServiceTypeId { get; set; }

    /// <summary>
    /// 子服务类型编号（Sys_FileDictionary Level 3，ParentID = ServiceTypeID 的那些节点）。
    /// 可空：本列 2026-09-28 才加，老项目一律为 NULL。
    /// </summary>
    [Column("SubServiceTypeID")]
    public int? SubServiceTypeId { get; set; }

    /// <summary>
    /// 年度
    /// </summary>
    [Required]
    [StringLength(4)]
    public string Annual { get; set; }

    /// <summary>
    /// 顺序号
    /// </summary>
    [StringLength(10)]
    public string SequenceNumber { get; set; }

    /// <summary>
    /// 状态
    /// </summary>
    public short Status { get; set; }

    /// <summary>
    /// 组织编号
    /// </summary>
    [Column("OrganizationID")]
    [StringLength(30)]
    public string OrganizationId { get; set; }

    /// <summary>
    /// 销售渠道
    /// </summary>
    [Column("ChannelID")]
    public int? ChannelId { get; set; }

    /// <summary>
    /// 销售/开发人员
    /// </summary>
    [Column("SalesUserID")]
    public int? SalesUserId { get; set; }

    /// <summary>
    /// 客户编号
    /// </summary>
    [Column("CustomerIDs")]
    [StringLength(100)]
    public string CustomerIds { get; set; }

    /// <summary>
    /// 服务对象
    /// </summary>
    [Column("ServiceTargetIDs")]
    [StringLength(100)]
    public string ServiceTargetIds { get; set; }

    /// <summary>
    /// 开始时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? BeginTime { get; set; }

    /// <summary>
    /// 完成时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? CompleteTime { get; set; }

    /// <summary>
    /// 结束时间
    /// </summary>
    [Column(TypeName = "smalldatetime")]
    public DateTime? FinishTime { get; set; }

    /// <summary>
    /// 工作方式
    /// </summary>
    public short? WorkMethod { get; set; }

    [Column("PMUserID")]
    public int? PmuserId { get; set; }

    /// <summary>
    /// 项目助理
    /// </summary>
    [Column("AssistantUserIDs")]
    [StringLength(200)]
    public string AssistantUserIds { get; set; }

    /// <summary>
    /// 项目流程编号
    /// </summary>
    [Column("TransationGUID")]
    [StringLength(50)]
    [Unicode(false)]
    public string TransationGuid { get; set; }

    /// <summary>
    /// 说明
    /// </summary>
    [StringLength(300)]
    public string Description { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    /// <summary>
    /// 论坛编号
    /// </summary>
    [Column("BBSFormID")]
    public int? BbsformId { get; set; }

    /// <summary>
    /// 读者
    /// </summary>
    [Column("ReaderID")]
    [Unicode(false)]
    public string ReaderId { get; set; }

    /// <summary>
    /// 编辑
    /// </summary>
    [Column("EditorID")]
    [Unicode(false)]
    public string EditorId { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? OutBeginDate { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? OutEndDate { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? WorkEndDate { get; set; }

    public bool? IsPerformance { get; set; }

    [StringLength(500)]
    public string ProjectNumber { get; set; }

    /// <summary>
    /// 新增，冗余项目助理名字
    /// </summary>
    [StringLength(100)]
    [NotMapped]
    public string AssistantUserName { get; set; }

    [InverseProperty("Group")]
    public virtual ICollection<ProjChatMessage> ProjChatMessages { get; set; } = new List<ProjChatMessage>();

    [InverseProperty("Project")]
    public virtual ICollection<ProjGroupMember> ProjGroupMembers { get; set; } = new List<ProjGroupMember>();

    [InverseProperty("Group")]
    public virtual ICollection<ProjMessageReadStatus> ProjMessageReadStatuses { get; set; } = new List<ProjMessageReadStatus>();

    [InverseProperty("Project")]
    public virtual ICollection<ProjReportInfo> ProjReportInfos { get; set; } = new List<ProjReportInfo>();
}
