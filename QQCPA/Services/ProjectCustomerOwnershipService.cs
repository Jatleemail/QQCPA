using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;

namespace QQCPA.Services;

/// <summary>
/// 业务人员新建项目时的客户归属判定（ProjectWindow.SaveProject 保存前调用）。
///
/// 规则：拥有"业务人员"角色（<c>Sys_Role.RoleID = 45</c>）的用户，只能为"属于自己的客户"
/// 新建项目。客户归属自己 = <c>Cust_Organization.CreateUserID == 当前用户ID</c>，
/// 或 <c>Cust_Organization.Sales</c>（逗号分隔 ID 串）解析出的整数 ID 含当前用户ID。
/// 老数据里 Sales 混存的姓名等非整数 token 忽略（与 CustomerWindow.LoadSales 行为一致）。
/// 客户 ID 在库里查不到（已删除）不算违规，直接跳过。
/// </summary>
public static class ProjectCustomerOwnershipService
{
    /// <summary>业务人员角色 ID（Sys_Role.RoleID）。</summary>
    public const short BusinessRoleId = 45;

    /// <summary>该用户是否拥有"业务人员"角色。</summary>
    public static bool HasBusinessRole(SageLightDbContext db, int userId)
        => db.SysUserRoles.AsNoTracking().Any(u => u.UserId == userId && u.RoleId == BusinessRoleId);

    /// <summary>
    /// 返回客户ID列表中"不属于 <paramref name="userId"/> "的客户名称（按输入顺序）。
    /// 归属判定：CreateUserID 是自己，或 Sales（逗号分隔 ID 串）解析出的 ID 含自己。
    /// 查不到的客户 ID（已删除）跳过，不视为违规。
    /// </summary>
    public static List<string> FindForeignCustomerNames(
        SageLightDbContext db, int userId, string? customerIds)
    {
        var ids = ParseIds(customerIds);
        if (ids.Count == 0) return new List<string>();

        var customers = db.CustOrganizations.AsNoTracking()
            .Where(c => ids.Contains(c.CustId))
            .ToList();

        var byId = customers.ToDictionary(c => c.CustId);
        var foreign = new List<string>();
        foreach (var id in ids)
        {
            if (!byId.TryGetValue(id, out var cust)) continue; // 已删除的客户：跳过
            if (cust.CreateUserId == userId) continue;         // 自己创建
            if (ParseSalesIds(cust.Sales).Contains(userId)) continue; // 自己是业务人员
            foreign.Add(cust.Name);
        }
        return foreign;
    }

    /// <summary>把 CustomerIDs（"1,2;3" 逗号/分号混存）解析成有序去重的 id 列表。</summary>
    private static List<int> ParseIds(string? ids)
    {
        var list = new List<int>();
        var set = new HashSet<int>();
        if (string.IsNullOrEmpty(ids)) return list;
        foreach (var part in ids.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(part.Trim(), out var id) && set.Add(id))
                list.Add(id);
        }
        return list;
    }

    /// <summary>
    /// 把 Sales（逗号分隔 ID 串，老数据混存姓名）解析成 id 集合。
    /// 与 CustomerWindow.LoadSales 一致：仅按逗号切分，非整数 token 忽略。
    /// </summary>
    private static HashSet<int> ParseSalesIds(string? sales)
    {
        var set = new HashSet<int>();
        if (string.IsNullOrEmpty(sales)) return set;
        foreach (var part in sales.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(part, out var id))
                set.Add(id);
        }
        return set;
    }
}
