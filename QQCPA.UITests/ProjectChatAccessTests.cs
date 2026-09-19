using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19 §3.1/§10.1：权限规则提取到 ProjectChatAccess 后，
/// 行为必须与改前的 ChatService 一致（同数据集断言）。</summary>
[Collection("QQCPA Backend")]
public class ProjectChatAccessTests
{
    public ProjectChatAccessTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-PCACC-01 admin 直通：不看权限、不看成员表")]
    public void CanAccess_AdminBypass()
    {
        var saved = Session.CurrentUser;
        try
        {
            Session.CurrentUser = new SysUser { UserId = -1, LoginName = "admin" };
            using var db = new SageLightDbContext();
            Assert.True(ProjectChatAccess.CanAccess(db, -999));   // 连不存在的项目都直通
        }
        finally { Session.CurrentUser = saved; }
    }

    [Fact(DisplayName = "TC-PCACC-02 无模块 003 权限 → false（成员在案也不放行）")]
    public void CanAccess_WithoutModulePermission_False()
    {
        // 本用例必须让 HasPermission("003") 成为因果链上真正起作用的一环：探针项目 + 探针成员行
        // 保证「是成员」恒为真，唯一被抽掉的变量是模块 003（spec §3.1 第二重校验）。
        // 注意：BackendSession.EnterRestrictedScope() 清的是 Session.RolePermissions，而
        // HasPermission 读的是 Session.ModulePermissions（Session.cs:20/28-29），
        // 对本规则是空转的杠杆，故此处不用它。
        var savedUser = Session.CurrentUser;
        var savedModules = Session.ModulePermissions;
        var user = BackendSession.LoginAsTestUser();
        // 字段集同 TC-PCACC-03（DB 中 Annual 等为 NOT NULL）
        var probe = new ProjBaseInfo
        {
            Name = "pcacc-" + Guid.NewGuid().ToString("N").Substring(0, 8),
            InstitutionId = 1,
            ServiceTypeId = 5,
            ReferenceId = 1,
            Annual = "2022",
            Description = "测试项目",
            SalesUserId = user.UserId,
            TransationGuid = Guid.NewGuid().ToString().ToUpper(),
            CreateTime = DateTime.Now,
            BeginTime = DateTime.Now,
            Status = 0,
            CreateUserId = user.UserId,
        };
        try
        {
            using (var db = new SageLightDbContext())
            {
                db.ProjBaseInfos.Add(probe);
                db.SaveChanges();
                // 显式插入成员行：测试用户确实是该探针项目的成员
                db.ProjGroupMembers.Add(new ProjGroupMember
                {
                    ProjectId = probe.ProjectId,
                    UserId = user.UserId,
                    IsRead = true,
                    IsEdit = false
                });
                db.SaveChanges();
            }

            using (var db = new SageLightDbContext())
            {
                Session.CurrentUser = user;
                // 基线：是成员 且 拥有模块 003 → 放行
                Assert.True(Session.HasPermission("003"), "前置：liujw 应拥有模块 003，否则本用例无从验证闸门");
                Assert.True(ProjectChatAccess.CanAccess(db, probe.ProjectId));

                Session.ModulePermissions = new();
                // 前置断言：闸门确实已生效——环境漂移时本用例必须红，而不是退化成空转
                Assert.False(Session.HasPermission("003"));
                // 成员关系原封不动，唯一变量是模块权限 → 必须拒绝
                Assert.False(ProjectChatAccess.CanAccess(db, probe.ProjectId));
            }
        }
        finally
        {
            Session.ModulePermissions = savedModules;
            Session.CurrentUser = savedUser;
            using var db = new SageLightDbContext();
            db.ProjGroupMembers.Where(m => m.ProjectId == probe.ProjectId).ExecuteDelete();
            db.ProjBaseInfos.Where(p => p.ProjectId == probe.ProjectId).ExecuteDelete();
        }
    }

    [Fact(DisplayName = "TC-PCACC-03 EnsureMembersAsync 补齐成员表后 CanAccess 为 true")]
    public async Task EnsureMembers_ThenCanAccess_True()
    {
        var user = BackendSession.LoginAsTestUser();
        // 字段集取自 ProjectCrudTests 的可用插入集（DB 中 Annual 等为 NOT NULL，
        // 只填 Name/SalesUserId 会被 SQL 拒绝），并额外带上 SalesUserId 作为成员来源。
        var probe = new ProjBaseInfo
        {
            Name = "pcacc-" + Guid.NewGuid().ToString("N").Substring(0, 8),
            InstitutionId = 1,
            ServiceTypeId = 5,
            ReferenceId = 1,
            Annual = "2022",
            Description = "测试项目",
            SalesUserId = user.UserId,
            TransationGuid = Guid.NewGuid().ToString().ToUpper(),
            CreateTime = DateTime.Now,
            BeginTime = DateTime.Now,
            Status = 0,
            CreateUserId = user.UserId,
        };
        try
        {
            using (var db = new SageLightDbContext())
            {
                db.ProjBaseInfos.Add(probe);
                db.SaveChanges();
            }

            using (var db = new SageLightDbContext())
            {
                // 清掉可能残留的成员行，确保是 EnsureMembersAsync 补进去的
                db.ProjGroupMembers.Where(m => m.ProjectId == probe.ProjectId).ExecuteDelete();
                Assert.False(ProjectChatAccess.CanAccess(db, probe.ProjectId));

                await ProjectChatAccess.EnsureMembersAsync(db, probe.ProjectId);
                Assert.True(ProjectChatAccess.CanAccess(db, probe.ProjectId));
            }
        }
        finally
        {
            using var db = new SageLightDbContext();
            db.ProjGroupMembers.Where(m => m.ProjectId == probe.ProjectId).ExecuteDelete();
            db.ProjBaseInfos.Where(p => p.ProjectId == probe.ProjectId).ExecuteDelete();
        }
    }

    [Fact(DisplayName = "TC-PCACC-04 ChatService 委托后与静态规则在同一数据集上一致")]
    public async Task ChatService_DelegatesToStaticRule()
    {
        BackendSession.LoginAsTestUser();
        using var db = new SageLightDbContext();
        var svc = new ChatService();           // 构造只建 HubConnection，不连接
        await svc.EnsureMembersAsync(52987);
        Assert.Equal(ProjectChatAccess.CanAccess(db, 52987), svc.CanAccessProjectChat(52987));
        Assert.Equal(ProjectChatAccess.CanAccess(db, -999), svc.CanAccessProjectChat(-999));
    }

    [Fact(DisplayName = "TC-PCACC-05 不存在的项目：EnsureMembersAsync 静默返回不抛")]
    public async Task EnsureMembers_MissingProject_NoThrow()
    {
        using var db = new SageLightDbContext();
        await ProjectChatAccess.EnsureMembersAsync(db, -999);
    }
}
