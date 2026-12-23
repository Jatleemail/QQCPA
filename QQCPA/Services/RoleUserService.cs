using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;

namespace QQCPA.Services;

/// <summary>
/// 搜索面板人员下拉的按角色取数：口径同 AuthorityPage 的授权用户列表（LstAssigned），
/// 即 Sys_UserRole 中该角色对应的全部用户（不额外按用户状态过滤），按姓名排序。
/// 角色 ID 与 DataConfig.xml 的 Roles 一致。
/// </summary>
public static class RoleUserService
{
    /// <summary>项目经理（Sys_Role.RoleID）。</summary>
    public const short PmRoleId = 44;

    /// <summary>业务人员（Sys_Role.RoleID，与 ProjectCustomerOwnershipService.BusinessRoleId 同值）。</summary>
    public const short BusinessRoleId = 45;

    /// <summary>项目助理（Sys_Role.RoleID）。</summary>
    public const short AssistantRoleId = 46;

    public static List<SysUser> GetUsersInRole(SageLightDbContext db, short roleId)
        => db.SysUsers.AsNoTracking()
            .Where(u => u.SysUserRoles.Any(ur => ur.RoleId == roleId))
            .OrderBy(u => u.Name)
            .ToList();
}
