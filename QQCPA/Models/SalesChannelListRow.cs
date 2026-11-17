using System;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

/// <summary>
/// 销售渠道列表查询 DTO（Keyless 模型，配合 FromSqlRaw 使用）。
/// 在 SQL 层完成字典翻译，匹配老系统 spGetCust_ChannelByCondition_Result 结构。
/// </summary>
[Keyless]
public class SalesChannelListRow
{
    [Column("ChannelID")]
    public int ChannelId { get; set; }
    public string Name { get; set; }

    /// <summary>状态名称（字典翻译）</summary>
    public string StatusName { get; set; }

    /// <summary>组织形式名称（字典翻译）</summary>
    public string OrganizationTypeName { get; set; }

    /// <summary>来源名称（字典翻译）</summary>
    public string SourceName { get; set; }

    /// <summary>业务人员名称（Cust_Channel.Sales 存逗号分隔 UserID，SQL 层翻译成姓名）</summary>
    public string SalesName { get; set; }

    public string Des { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? FoundTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [Column("EditorID")]
    public string EditorId { get; set; }

    [Column("ReaderID")]
    public string ReaderId { get; set; }
}
