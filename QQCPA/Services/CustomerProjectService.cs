using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;

namespace QQCPA.Services;

/// <summary>
/// 客户窗口「项目」Tab 的数据来源：按 Proj_BaseInfo.CustomerIDs 找出与客户相关的项目。
///
/// CustomerIDs 是逗号/分号混存的文本，SQL 的 LIKE 只能做粗筛（客户 123 会命中 1230），
/// 因此先让数据库按包含关系取候选，再在内存里拆 ID 做精确匹配。
/// </summary>
public static class CustomerProjectService
{
    /// <summary>
    /// 返回 CustomerIDs 精确包含 <paramref name="custId"/> 的项目，按 CreateTime 降序。
    /// custId &lt;= 0 时返回空列表。
    /// </summary>
    public static List<ProjBaseInfo> FindForCustomer(SageLightDbContext db, int custId)
    {
        if (custId <= 0) return new List<ProjBaseInfo>();

        var token = custId.ToString();
        var candidates = db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.CustomerIds != null && p.CustomerIds.Contains(token))
            .OrderByDescending(p => p.CreateTime)
            .ToList();

        return candidates
            .Where(p => ParseIds(p.CustomerIds).Contains(custId))
            .ToList();
    }

    /// <summary>把 CustomerIDs（"1,2;3" 逗号/分号混存）解析成 id 集合。</summary>
    private static HashSet<int> ParseIds(string? ids)
    {
        var set = new HashSet<int>();
        if (string.IsNullOrEmpty(ids)) return set;

        foreach (var part in ids.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(part.Trim(), out var id))
                set.Add(id);
        }
        return set;
    }
}
