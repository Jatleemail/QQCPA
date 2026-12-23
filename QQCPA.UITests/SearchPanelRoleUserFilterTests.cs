using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 搜索面板人员下拉：按角色（项目经理 44 / 业务人员 45 / 项目助理 46）取 Sys_UserRole 授权用户，
/// 口径同 AuthorityPage 的 LstAssigned；以及 ProjectListPage 项目助理筛选的 ID 边界匹配。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class SearchPanelRoleUserFilterTests
{
    private const byte TestInstitutionId = 1;
    private const short TestReferenceId = 1;
    private const string TestAnnual = "2022";

    public SearchPanelRoleUserFilterTests() => TestConfigBootstrap.Ensure();

    [Theory(DisplayName = "TC-ROLEUSER-01 角色用户集合与 Sys_UserRole 授权一致且按姓名排序")]
    [InlineData(RoleUserService.PmRoleId)]
    [InlineData(RoleUserService.BusinessRoleId)]
    [InlineData(RoleUserService.AssistantRoleId)]
    public void GetUsersInRole_MatchesAssignedUsers(short roleId)
    {
        using var db = new SageLightDbContext();
        var expected = db.SysUserRoles.AsNoTracking()
            .Where(ur => ur.RoleId == roleId)
            .Join(db.SysUsers.AsNoTracking(), ur => ur.UserId, u => u.UserId, (ur, u) => new { u.UserId, u.Name })
            .ToList()
            .OrderBy(x => x.Name, StringComparer.CurrentCulture)
            .Select(x => x.UserId)
            .ToList();

        var actual = RoleUserService.GetUsersInRole(db, roleId);

        Assert.Equal(expected, actual.Select(u => u.UserId).ToList());
        Assert.True(actual.Count < db.SysUsers.Count(), "角色用户应少于全量用户");
    }

    [Fact(DisplayName = "TC-ROLEUSER-02 项目助理筛选按 ID token 边界匹配，不误中前缀相近 ID")]
    public void WhereAssistant_MatchesExactIdTokenOnly()
    {
        using var seedDb = new SageLightDbContext();
        var prefix = "UITEST_助理筛选_" + Guid.NewGuid().ToString("N").Substring(0, 8) + "_";
        var pExact = NewProject(prefix + "exact", "101");
        var pMulti = NewProject(prefix + "multi", "5,101,7");
        var pLonger = NewProject(prefix + "longer", "1011");
        var pContains = NewProject(prefix + "contains", "1101");
        var pNull = NewProject(prefix + "null", null);
        seedDb.ProjBaseInfos.AddRange(pExact, pMulti, pLonger, pContains, pNull);
        seedDb.SaveChanges();
        var ids = new[] { pExact.ProjectId, pMulti.ProjectId, pLonger.ProjectId, pContains.ProjectId, pNull.ProjectId };

        try
        {
            using var db = new SageLightDbContext();
            var matched = ProjectAssistantFilter
                .WhereAssistant(db.ProjBaseInfos.AsNoTracking().Where(p => ids.Contains(p.ProjectId)), 101)
                .Select(p => p.ProjectId)
                .ToList();

            Assert.Equal(new[] { pExact.ProjectId, pMulti.ProjectId }.OrderBy(x => x),
                matched.OrderBy(x => x));
        }
        finally
        {
            using var cleanup = new SageLightDbContext();
            var rows = cleanup.ProjBaseInfos.Where(p => ids.Contains(p.ProjectId)).ToList();
            cleanup.ProjBaseInfos.RemoveRange(rows);
            cleanup.SaveChanges();
        }
    }

    private static ProjBaseInfo NewProject(string name, string? assistantIds) => new()
    {
        Name = name,
        InstitutionId = TestInstitutionId,
        ReferenceId = TestReferenceId,
        Annual = TestAnnual,
        ServiceTypeId = 5,
        TransationGuid = Guid.NewGuid().ToString().ToUpper(),
        CreateTime = DateTime.Now,
        BeginTime = DateTime.Now,
        Status = 0,
        AssistantUserIds = assistantIds,
    };
}
