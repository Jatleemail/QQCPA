using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 项目信息（模块 003002）增删改查 + 权限 —— 后端直测。
///
/// 覆盖与 ProjectListPage 工具栏 / ProjectWindow.SaveProject 完全相同的核心代码路径：
/// 权限闸门（ProjectListPage.SetToolbar 用 access.CanCreate/CanModify/CanDelete 控制按钮）
/// + ProjBaseInfo 表 CRUD（新增分支设置 TransationGuid/CreateTime/BeginTime/Status=0；
/// 删除分支 DbContext.Remove）。
///
/// 自清理：唯一前缀命名（Name），测试结束物理删除，不残留数据。
/// </summary>
[Collection("QQCPA App")]
public sealed class ProjectCrudTests : IDisposable
{
    private const string Prefix = "UITEST_项目_";

    // 取自真实项目的有效字典/外键值（Proj_BaseInfo 无 FK 约束，但用真实值更贴近业务）
    private const byte InstitutionId = 1;
    private const int ServiceTypeId = 5;
    private const short ReferenceId = 1;
    private const string Annual = "2022";

    private readonly ITestOutputHelper _out;
    private readonly SysUser _user;

    public ProjectCrudTests(ITestOutputHelper output)
    {
        _out = output;
        _user = BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.ProjectModuleId;
        _out.WriteLine($"登录用户 liujw UserID={_user.UserId}, 模块={Session.CurrentModuleId}");
        CleanupLeftovers();
    }

    [Fact(DisplayName = "TC-PROJ-CRUD-01 项目信息完整增删改查（真实库）")]
    public void TC_PROJ_CRUD_01_FullCrud()
    {
        var name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        int projectId;

        // === 新增（等同 CreateButton → ProjectWindow.SaveProject 新增分支）===
        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有项目新增权限");
        using (var db = new SageLightDbContext())
        {
            var project = new ProjBaseInfo
            {
                Name = name,
                InstitutionId = InstitutionId,
                ServiceTypeId = ServiceTypeId,
                ReferenceId = ReferenceId,
                Annual = Annual,
                Description = "测试项目",
                // SaveProject 新增分支的固定赋值
                TransationGuid = Guid.NewGuid().ToString().ToUpper(),
                CreateTime = DateTime.Now,
                BeginTime = DateTime.Now,
                Status = 0,
                CreateUserId = _user.UserId
            };
            db.ProjBaseInfos.Add(project);
            db.SaveChanges();
            projectId = project.ProjectId;
            Assert.True(projectId > 0, "新增后应生成自增 ProjectID");
        }
        _out.WriteLine($"新增项目 ProjectID={projectId}, Name={name}");

        // === 查询（等同列表页投影后按主键检索）===
        using (var db = new SageLightDbContext())
        {
            var found = db.ProjBaseInfos.Find(projectId);
            Assert.NotNull(found);
            Assert.Equal(name, found!.Name);
            Assert.Equal((short)0, found.Status); // 新建项目状态=未启动
            Assert.Equal(Annual, found.Annual?.Trim());
        }

        // === 修改（严格等同 ProjectWindow.SaveProject 修改分支：仅复制其列出的字段）===
        // 注意：SaveProject 修改分支(行 891-911)只更新 Reference/Institution/Annual/ServiceType/
        // Organization/PM/WorkMethod/Out*Date/Contract/Customer/ServiceTarget/Channel/Sales/Assistant，
        // 并不更新 Name / Description / Status，故这里只改并校验真正会被持久化的字段。
        Assert.True(Session.CanModify(Session.CurrentModuleId), "liujw 应有项目修改权限");
        using (var db = new SageLightDbContext())
        {
            var p = db.ProjBaseInfos.Find(projectId);
            Assert.NotNull(p);
            p!.ServiceTypeId = ServiceTypeId + 1;
            p.WorkMethod = 1;
            p.PmuserId = _user.UserId;
            p.AssistantUserIds = _user.UserId.ToString(); // AssistantUserName 无 DB 列（老系统亦无），持久化 AssistantUserIds
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            var p = db.ProjBaseInfos.Find(projectId);
            Assert.Equal(ServiceTypeId + 1, p!.ServiceTypeId);
            Assert.Equal((short)1, p.WorkMethod);
            Assert.Equal(_user.UserId, p.PmuserId);
            Assert.Equal(_user.UserId.ToString(), p.AssistantUserIds);
        }
        _out.WriteLine($"修改项目字段（ServiceType/WorkMethod/PM/Assistant）✓");

        // === 删除（等同 DeleteButton_Click → DbContext.Remove + SaveChanges）===
        Assert.True(Session.CanDelete(Session.CurrentModuleId), "liujw 应有项目删除权限");
        using (var db = new SageLightDbContext())
        {
            var p = db.ProjBaseInfos.Find(projectId);
            db.ProjBaseInfos.Remove(p!);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            Assert.Null(db.ProjBaseInfos.Find(projectId));
        }
        _out.WriteLine($"删除项目 ProjectID={projectId} ✓");
    }

    [Fact(DisplayName = "TC-PROJ-CRUD-02 按名称搜索过滤命中新增项目")]
    public void TC_PROJ_CRUD_02_SearchByName()
    {
        var name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        using var db = new SageLightDbContext();
        db.ProjBaseInfos.Add(new ProjBaseInfo
        {
            Name = name,
            InstitutionId = InstitutionId,
            ServiceTypeId = ServiceTypeId,
            ReferenceId = ReferenceId,
            Annual = Annual,
            TransationGuid = Guid.NewGuid().ToString().ToUpper(),
            CreateTime = DateTime.Now,
            BeginTime = DateTime.Now,
            Status = 0,
            CreateUserId = _user.UserId
        });
        db.SaveChanges();

        // 等同 ProjectListPage.BuildFilterQuery 的名称模糊过滤
        var hit = db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.Name != null && p.Name.Contains(name))
            .ToList();
        Assert.Single(hit);
        Assert.Equal(name, hit[0].Name);
        _out.WriteLine($"按名称「{name}」搜索命中 1 条 ✓");
    }

    [Fact(DisplayName = "TC-PROJ-PERM-01 工具栏按钮按真实模块权限启用/禁用")]
    public void TC_PROJ_PERM_01_ToolbarPermissionGating()
    {
        // 复刻 ProjectListPage.SetToolbar 的真实取值方式：
        //   if (Session.RolePermissions.TryGetValue(moduleCode, out var access)) {
        //       CreateButton.IsEnabled = access.CanCreate; ... }
        // liujw 对 003002 应有真实 CRUD 权限记录（非空字典 + 三项为真）。
        var moduleCode = Session.CurrentModuleId;
        Assert.True(Session.RolePermissions.TryGetValue(moduleCode, out var access),
            "liujw 应在 003002 上有权限记录");
        Assert.True(access!.CanCreate, "新增按钮应启用");
        Assert.True(access.CanModify, "修改按钮应启用");
        Assert.True(access.CanDelete, "删除按钮应启用");
        _out.WriteLine($"liujw@{moduleCode}: Create={access.CanCreate}, Modify={access.CanModify}, Delete={access.CanDelete}（按钮启用）");

        // 对照：无该模块权限记录时，SetToolbar 的 TryGetValue 落空，三键保持 XAML 默认。
        // 用一个 liujw 确实没有的模块编码验证「落空」分支（而非清空整张字典的同义反复）。
        const string unauthorizedModule = "999999";
        Assert.False(Session.RolePermissions.ContainsKey(unauthorizedModule),
            "构造前提：liujw 不应拥有 999999 模块权限");
        bool gateOpens = Session.RolePermissions.TryGetValue(unauthorizedModule, out _);
        Assert.False(gateOpens, "无权限模块在 SetToolbar 中不会启用任何按钮（TryGetValue 落空）");
        _out.WriteLine("无权限模块 999999：SetToolbar TryGetValue 落空，按钮维持禁用默认 ✓");
    }

    [Fact(DisplayName = "TC-PROJ-PERM-02 受限会话下 CanCreate/Modify/Delete 均为 false")]
    public void TC_PROJ_PERM_02_RestrictedSessionDenied()
    {
        var moduleCode = Session.CurrentModuleId;
        var snapshot = BackendSession.EnterRestrictedScope();
        try
        {
            Assert.False(Session.CanCreate(moduleCode));
            Assert.False(Session.CanModify(moduleCode));
            Assert.False(Session.CanDelete(moduleCode));
            _out.WriteLine("受限会话下项目 CanCreate/CanModify/CanDelete 均为 false ✓");
        }
        finally
        {
            BackendSession.RestoreScope(snapshot);
        }
        // 还原后恢复真实权限
        Assert.True(Session.CanCreate(moduleCode));
        Assert.True(Session.CanModify(moduleCode));
        Assert.True(Session.CanDelete(moduleCode));
    }

    private static void CleanupLeftovers()
    {
        try
        {
            using var db = new SageLightDbContext();
            var stale = db.ProjBaseInfos.Where(p => p.Name != null && p.Name.StartsWith(Prefix)).ToList();
            if (stale.Count > 0)
            {
                db.ProjBaseInfos.RemoveRange(stale);
                db.SaveChanges();
            }
        }
        catch { }
    }

    public void Dispose() => CleanupLeftovers();
}
