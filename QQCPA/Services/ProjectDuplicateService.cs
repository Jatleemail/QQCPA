using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;

namespace QQCPA.Services;

/// <summary>
/// 项目查重（ProjectWindow 新建/保存前调用）。
///
/// 规则：同一年度 + 同一服务类型 + 同一服务子类 + 客户有交集（CustomerIds 是逗号分隔
/// 的多客户列表，任一客户相同即视为"同一个客户"）→ 重复项目，不允许保存。
///
/// 子类为 NULL 视为相等：SubServiceTypeID 列 2026-09-28 才加，老项目一律 NULL，
/// 两个 NULL 不能因 SQL 的三值逻辑互相"不相等"。
/// </summary>
public static class ProjectDuplicateService
{
    /// <summary>
    /// 在库里查找与 <paramref name="candidate"/> 重复的项目。
    /// 返回命中的那条（含名称，供提示展示）；无重复返回 null。
    /// 排除 candidate 自身（ProjectId 相同，编辑场景再保存自己不算重复）。
    /// 客户或年度为空时不参与查重（无从判定"同一个客户"）。
    /// </summary>
    public static ProjBaseInfo? FindDuplicate(SageLightDbContext db, ProjBaseInfo candidate)
    {
        var custIds = ParseIds(candidate.CustomerIds);
        if (custIds.Count == 0 || string.IsNullOrEmpty(candidate.Annual))
            return null;

        var sameScope = db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.Annual == candidate.Annual
                     && p.ServiceTypeId == candidate.ServiceTypeId)
            .ToList();

        foreach (var p in sameScope)
        {
            if (p.ProjectId == candidate.ProjectId) continue;
            if (!ParseIds(p.CustomerIds).Overlaps(custIds)) continue;
            if ((p.SubServiceTypeId ?? 0) == (candidate.SubServiceTypeId ?? 0))
                return p;
        }

        return null;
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
