using System.Linq;
using QQCPA.Models;

namespace QQCPA.Services;

/// <summary>
/// 项目列表「项目助理」筛选：Proj_BaseInfo.AssistantUserIDs 是逗号分隔的用户 ID 串
/// （如 "2598,113,559"）。按 ID token 边界匹配，避免 259 误中 2598。
/// </summary>
public static class ProjectAssistantFilter
{
    public static IQueryable<ProjBaseInfo> WhereAssistant(IQueryable<ProjBaseInfo> query, int userId)
    {
        var token = "," + userId + ",";
        return query.Where(p => p.AssistantUserIds != null
            && ("," + p.AssistantUserIds + ",").Contains(token));
    }
}
