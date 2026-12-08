using System;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Helpers;

/// <summary>
/// 合同列表页筛选条件收集器，对应老系统 ContractListPage 的 7 筛选字段
/// （关键字/渠道/客户/机构/年度/开始日期范围/结束日期范围）。
/// 关键字走 Name+ContractNumber OR like；其余走 CombinationFilter charindex。
/// </summary>
public sealed class ContractFilter
{
    /// <summary>关键字：匹配合同名称或合同编号。</summary>
    public string Keyword { get; set; }
    public int? ChannelId { get; set; }
    public int? CustomerId { get; set; }      // Customers 字段逗号分隔多 ID，用 charindex
    public string InstitutionId { get; set; } // string
    /// <summary>年度多选，如 ["2023","2024"]；空列表表示不筛选。</summary>
    public List<string> Annuals { get; set; } = new();
    public DateTime? BeginDateFrom { get; set; }
    public DateTime? BeginDateTo { get; set; }
    public DateTime? EndDateFrom { get; set; }
    public DateTime? EndDateTo { get; set; }

    public List<string> BuildFilters()
    {
        var filters = new List<string>();
        // 关键字不进 CombinationFilter：老系统用 NameFunc 走 F_GetContracttNumber(逐行调标量函数，
        // 每搜一次全表 7 秒)。新系统由 BuildKeywordWhere 直接 like 存储列 ContractNumber。
        if (ChannelId.HasValue && ChannelId.Value != 0)
            filters.Add($"ChannelID:{ChannelId.Value}");
        if (CustomerId.HasValue && CustomerId.Value != 0)
            filters.Add($"Customers:{CustomerId.Value}");
        if (!string.IsNullOrEmpty(InstitutionId) && InstitutionId != "-1")
            filters.Add($"InstitutionID:{InstitutionId}");
        // 年度多选：用 |or 分支拼成 OR 精确匹配（CombinationFilter 的 charindex 形式）
        var annuals = Annuals?.Where(a => !string.IsNullOrWhiteSpace(a)).ToList();
        if (annuals is { Count: > 0 })
            filters.Add("Annual|or:" + string.Join(",", annuals));
        if (BeginDateFrom.HasValue && BeginDateTo.HasValue)
            filters.Add($"BeginDate|DateArea:{BeginDateFrom:yyyy-MM-dd},{BeginDateTo:yyyy-MM-dd}");
        if (EndDateFrom.HasValue && EndDateTo.HasValue)
            filters.Add($"EndDate|DateArea:{EndDateFrom:yyyy-MM-dd},{EndDateTo:yyyy-MM-dd}");
        return filters;
    }

    /// <summary>
    /// 关键字 WHERE 片段：(c.Name like '%kw%' OR c.ContractNumber like '%kw%')。
    /// 编号直接读 Contract_BaseInfo.ContractNumber 存储列——
    /// 老系统在 WHERE 里逐行调 F_GetContracttNumber，19827 行每搜一次约 7 秒。
    /// 单引号转义防注入。无关键字返回空串。
    /// </summary>
    public string BuildKeywordWhere()
    {
        if (string.IsNullOrWhiteSpace(Keyword))
            return string.Empty;
        var kw = Keyword.Replace("'", "''");
        return $" AND (c.Name like '%{kw}%' OR c.ContractNumber like '%{kw}%')";
    }
}
