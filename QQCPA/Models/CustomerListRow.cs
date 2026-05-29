using System;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

/// <summary>
/// 客户列表行 DTO，通过 FromSqlRaw 内联 SQL 查询获得。
/// 所有字典字段在 SQL 层通过 LEFT JOIN Sys_Dictionary 翻译为中文名称，
/// 联系人通过 STRING_AGG 聚合为逗号分隔字符串。
/// 无需创建 SQL VIEW 数据库对象，SQL 直接写在 C# 代码中。
/// </summary>
[Keyless]
public class CustomerListRow
{
    [Column("CustID")]
    public int CustId { get; set; }

    public string Name { get; set; }

    public string CustomerTypeName { get; set; }

    public string ChannelName { get; set; }

    public string SalesName { get; set; }

    public string ConnectionPersonNames { get; set; }

    public string OrganizationTypeName { get; set; }

    public string TradeName { get; set; }

    public string StatusName { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }
}
