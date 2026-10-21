using System;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

/// <summary>
/// 合同列表查询 DTO（Keyless 模型，配合 FromSqlRaw 使用）。
/// 在 SQL 层完成字典翻译和关联查询，匹配老系统 spGetContract_BaseInfoByCondition_Result 结构。
/// </summary>
[Keyless]
public class ContractListRow
{
    [Column("ContractID")]
    public int ContractId { get; set; }
    public string Name { get; set; }
    public string ContractNumber { get; set; }

    /// <summary>合同编号列显示值：已分配时为编号；未分配时为「客户[年度][未分配]」。</summary>
    public string DisplayNumber { get; set; }

    /// <summary>名称+编号复合（对齐老系统 NameWithNumber）。</summary>
    public string NameWithNumber { get; set; }

    /// <summary>是否归档（对齐老系统 IsReturn 列）。</summary>
    public bool IsReturn { get; set; }

    /// <summary>机构名称</summary>
    public string InstitutionName { get; set; }

    /// <summary>客户名称（逗号分隔）</summary>
    public string CustName { get; set; }

    /// <summary>服务单位名称（逗号分隔）</summary>
    public string ServiceName { get; set; }

    /// <summary>销售渠道名称</summary>
    public string ChannelName { get; set; }

    /// <summary>业务人员名称（逗号分隔）</summary>
    public string SalesName { get; set; }

    /// <summary>状态名称（字典翻译）</summary>
    public string StatusName { get; set; }

    /// <summary>状态值（用于删除判断：只有潜在状态可删除）</summary>
    public short Status { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? BeginDate { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? EndDate { get; set; }

    /// <summary>是否可编辑（1=可编辑）</summary>
    public int IsEditor { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [Column("EditorID")]
    public string EditorId { get; set; }

    [Column("ReaderID")]
    public string ReaderId { get; set; }
}
