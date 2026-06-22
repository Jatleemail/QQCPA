using System;
using System.Collections.Generic;

namespace QQCPA.Helpers;

/// <summary>
/// 客户列表页筛选条件收集器，对应老系统 CustomerListPage.GetFilters()。
/// 把 UI 控件选中值转成老格式 "字段:值" 条件列表，供 CombinationFilter.BuildWhere 拼接。
/// </summary>
public sealed class CustomerFilter
{
    /// <summary>允许出现在条件中的列名白名单（防 SQL 注入）。</summary>
    public static readonly HashSet<string> AllowedFields = new()
    {
        "Name", "Channel", "CustomerType", "CustomerCategory",
        "OrganizationType", "Trade", "Sales", "CreateTime"
    };

    public string NameSearch { get; set; }
    public int? ChannelId { get; set; }
    public short? ServiceTypeId { get; set; }        // → CustomerType (Sys_Dictionary.DictionaryId 为 short)
    public short? CustomerCategoryId { get; set; }   // → CustomerCategory
    public short? OrganizationTypeId { get; set; }   // → OrganizationType
    public short? TradeId { get; set; }              // → Trade
    public int? SalesUserId { get; set; }            // → Sales
    public DateTime? DateBegin { get; set; }
    public DateTime? DateEnd { get; set; }

    public List<string> BuildFilters()
    {
        var filters = new List<string>();
        if (!string.IsNullOrWhiteSpace(NameSearch))
            filters.Add($"Name:{NameSearch}");
        if (ChannelId.HasValue && ChannelId.Value != 0)
            filters.Add($"Channel:{ChannelId.Value}");
        if (ServiceTypeId.HasValue && ServiceTypeId.Value != -1)
            filters.Add($"CustomerType:{ServiceTypeId.Value}");
        if (CustomerCategoryId.HasValue && CustomerCategoryId.Value != -1)
            filters.Add($"CustomerCategory:{CustomerCategoryId.Value}");
        if (OrganizationTypeId.HasValue)
            filters.Add($"OrganizationType:{OrganizationTypeId.Value}");
        if (TradeId.HasValue)
            filters.Add($"Trade:{TradeId.Value}");
        if (SalesUserId.HasValue)
            filters.Add($"Sales:{SalesUserId.Value}");
        if (DateBegin.HasValue && DateEnd.HasValue)
            filters.Add($"CreateTime|DateArea:{DateBegin:yyyy-MM-dd},{DateEnd:yyyy-MM-dd}");
        return filters;
    }
}
