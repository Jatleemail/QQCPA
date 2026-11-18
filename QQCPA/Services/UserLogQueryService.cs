using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;

namespace QQCPA.Services;

/// <summary>用户日志查询条件。null / 空白字段表示不筛选。</summary>
public sealed class UserLogFilter
{
    public int? UserId { get; set; }
    public string ModuleName { get; set; }
    public string WorkType { get; set; }
    public string Keyword { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
}

/// <summary>
/// 用户日志只读查询。存量数据（老系统）用 <c>Login</c> / <c>Logout</c> 且无模块名，
/// 查询时按中文 <c>登录</c> / <c>退出</c> 与 <c>系统登录</c> 兼容匹配；
/// 展示层可调用 <see cref="NormalizeWorkType"/> / <see cref="NormalizeModuleName"/> 归一化。
/// </summary>
public static class UserLogQueryService
{
    /// <summary>
    /// 按条件加载日志（只读）。日期 <see cref="UserLogFilter.To"/> 含当天整天；
    /// 排序为 <c>CreateTime DESC, UserLogID DESC</c>，默认最多 <paramref name="take"/> 条。
    /// </summary>
    public static List<SysUserLog> Load(SageLightDbContext db, UserLogFilter filter, int take = 2000)
    {
        var q = db.SysUserLogs.AsNoTracking().AsQueryable();
        if (filter.UserId is int uid) q = q.Where(l => l.UserId == uid);
        if (!string.IsNullOrWhiteSpace(filter.ModuleName))
        {
            var m = filter.ModuleName.Trim();
            q = m == "系统登录"
                ? q.Where(l => l.ModuleName == "系统登录" ||
                               (string.IsNullOrEmpty(l.ModuleName) && (l.WorkType == "Login" || l.WorkType == "Logout")))
                : q.Where(l => l.ModuleName == m);
        }
        if (!string.IsNullOrWhiteSpace(filter.WorkType))
        {
            var wt = filter.WorkType.Trim();
            q = wt switch
            {
                "登录" => q.Where(l => l.WorkType == "登录" || l.WorkType == "Login"),
                "退出" => q.Where(l => l.WorkType == "退出" || l.WorkType == "Logout"),
                _ => q.Where(l => l.WorkType == wt)
            };
        }
        if (!string.IsNullOrWhiteSpace(filter.Keyword))
        {
            var kw = filter.Keyword.Trim();
            q = q.Where(l => l.WorkContent != null && l.WorkContent.Contains(kw));
        }
        if (filter.From is DateTime from) q = q.Where(l => l.CreateTime >= from);
        if (filter.To is DateTime to) q = q.Where(l => l.CreateTime < to.AddDays(1));

        return q.OrderByDescending(l => l.CreateTime)
                .ThenByDescending(l => l.UserLogId)
                .Take(take)
                .ToList();
    }

    public static string NormalizeWorkType(string workType) => workType switch
    {
        "Login" => "登录",
        "Logout" => "退出",
        _ => workType
    };

    public static string NormalizeModuleName(string moduleName, string workType) =>
        string.IsNullOrEmpty(moduleName) && (workType == "Login" || workType == "Logout" || workType == "登录" || workType == "退出")
            ? "系统登录"
            : moduleName;
}
