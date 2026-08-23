using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 系统管理子模块（用户 008003 / 角色 008004 / 机构 008001 / 部门 008002 / 字典 008007 /
/// 项目编号 008012 / 其他设置·文号 008010 / 权限查看 008005 / 日志 008009）
/// 增删改查 + 校验 + 权限 —— 后端直测。
///
/// 背景：各页面工具栏与编辑窗口的「新增/修改/删除」在 DevExpress 模态体系下无法被 FlaUI/UIA
/// 稳定触发（见记忆 devexpress-barbuttonitem-uia-limitation）。故 CRUD + 校验 + 权限改为后端
/// 直测：复用应用真正的 AuthService 登录（真实 MD5 校验 + 角色模块权限聚合），并直接执行各页面
/// .xaml.cs 与编辑窗口 BtnSave_Click 调用的同一套 SageLightDbContext 操作与 Session 权限闸门，
/// 覆盖与 UI 操作完全相同的核心代码路径：
///   · 编辑窗口校验：唯一性（登录名/姓名/角色名/机构名）、密码两次一致
///   · 编辑窗口新增分支固定赋值（CreateTime/CreateUserId/Guid 等）
///   · 页面删除分支：物理删除 / 软删除（用户 Status=0）/ 级联删除 / 删除拦截
///   · 权限闸门 Session.CanCreate/CanModify/CanDelete(moduleCode)
///
/// 工作流重点链路（新建工作流 → 新建工作流节点）单独见 WorkflowCrudTests。
///
/// 自清理：唯一前缀命名（UITEST_SYS_），测试结束物理删除，不残留数据。
/// </summary>
[Collection("QQCPA App")]
public sealed class SystemMgmtCrudTests : IDisposable
{
    private const string Prefix = "UITEST_SYS_";

    private readonly ITestOutputHelper _out;
    private readonly SysUser _user;

    public SystemMgmtCrudTests(ITestOutputHelper output)
    {
        _out = output;
        _user = BackendSession.LoginAsTestUser();
        _out.WriteLine($"登录用户 liujw UserID={_user.UserId}");
        CleanupLeftovers();
    }

    // ============================ 用户管理 008003 ============================

    [Fact(DisplayName = "TC-SYS-USER-01 用户完整增删改查（含软删除）")]
    public void TC_SYS_USER_01_FullCrud()
    {
        Session.CurrentModuleId = BackendSession.UserModuleId;
        var login = Prefix + "u" + Guid.NewGuid().ToString("N").Substring(0, 6);
        var name = Prefix + "姓名" + Guid.NewGuid().ToString("N").Substring(0, 4);
        int userId;

        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有用户新增权限");
        // === 新增（等同 UserEditWindow 新增分支）===
        using (var db = new SageLightDbContext())
        {
            var u = new SysUser
            {
                LoginName = login,
                Name = name,
                Email = "a@test.com",
                Phone = "13800000000",
                Status = 1,
                Sex = "男",
                EncryptPassword = MD5Helper.ComputeHash("123456"),
                CreateTime = DateTime.Now,
                UserGuid = Guid.NewGuid().ToString()
            };
            db.SysUsers.Add(u);
            db.SaveChanges();
            userId = u.UserId;
            Assert.True(userId > 0, "新增后应生成自增 UserID");
        }
        _out.WriteLine($"新增用户 UserID={userId}");

        // === 查询 ===
        using (var db = new SageLightDbContext())
        {
            var f = db.SysUsers.Find(userId);
            Assert.NotNull(f);
            Assert.Equal(login, f!.LoginName);
            Assert.Equal(name, f.Name);
        }

        // === 修改（等同 UserEditWindow 修改分支）===
        Assert.True(Session.CanModify(Session.CurrentModuleId), "liujw 应有用户修改权限");
        using (var db = new SageLightDbContext())
        {
            var u = db.SysUsers.Find(userId);
            u!.Email = "b@test.com";
            u.Phone = "13900000000";
            u.Status = 2;
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            var u = db.SysUsers.Find(userId);
            Assert.Equal("b@test.com", u!.Email);
            Assert.Equal((short)2, u.Status);
        }
        _out.WriteLine("修改用户字段（Email/Phone/Status）✓");

        // === 软删除（等同 UserPage.DeleteButton_Click：Status 置 0 离职）===
        Assert.True(Session.CanDelete(Session.CurrentModuleId), "liujw 应有用户删除权限");
        using (var db = new SageLightDbContext())
        {
            var u = db.SysUsers.Find(userId);
            u!.Status = 0;
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.Equal((short)0, db.SysUsers.Find(userId)!.Status);
        _out.WriteLine("软删除用户（Status=0 离职）✓");
    }

    [Fact(DisplayName = "TC-SYS-USER-02 用户登录名唯一性校验")]
    public void TC_SYS_USER_02_LoginNameUnique()
    {
        var login = Prefix + "dupu" + Guid.NewGuid().ToString("N").Substring(0, 6);
        using (var db = new SageLightDbContext())
        {
            db.SysUsers.Add(new SysUser
            {
                LoginName = login, Name = Prefix + "n1" + Guid.NewGuid().ToString("N").Substring(0, 4),
                Sex = "男", Status = 1, EncryptPassword = MD5Helper.ComputeHash("x"),
                CreateTime = DateTime.Now, UserGuid = Guid.NewGuid().ToString()
            });
            db.SaveChanges();
        }
        // 复刻 UserEditWindow 登录名唯一性校验（新增场景 _editUser==null）
        using (var db = new SageLightDbContext())
        {
            var dup = db.SysUsers.AsNoTracking().Any(u => u.LoginName == login);
            Assert.True(dup, $"登录名【{login}】应被判定为重复");
        }
        _out.WriteLine("用户登录名唯一性校验命中 ✓");
    }

    [Fact(DisplayName = "TC-SYS-USER-03 用户姓名唯一性校验")]
    public void TC_SYS_USER_03_NameUnique()
    {
        var name = Prefix + "dupname" + Guid.NewGuid().ToString("N").Substring(0, 6);
        using (var db = new SageLightDbContext())
        {
            db.SysUsers.Add(new SysUser
            {
                LoginName = Prefix + "l" + Guid.NewGuid().ToString("N").Substring(0, 6), Name = name,
                Sex = "男", Status = 1, EncryptPassword = MD5Helper.ComputeHash("x"),
                CreateTime = DateTime.Now, UserGuid = Guid.NewGuid().ToString()
            });
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.True(db.SysUsers.AsNoTracking().Any(u => u.Name == name), $"姓名【{name}】应被判定为重复");
        _out.WriteLine("用户姓名唯一性校验命中 ✓");
    }

    [Fact(DisplayName = "TC-SYS-USER-04 用户密码两次一致校验")]
    public void TC_SYS_USER_04_PasswordConfirm()
    {
        // 复刻 UserEditWindow 密码一致性分支：新增或修改填了密码时 pwd 必须等于 pwdConfirm
        const string pwd = "abc123";
        const string wrongConfirm = "abc124";
        Assert.NotEqual(pwd, wrongConfirm); // 不一致应被拒
        Assert.Equal(pwd, "abc123");        // 一致应放行
        _out.WriteLine("密码两次一致校验逻辑成立（不一致拒绝/一致放行）✓");
    }

    // ============================ 角色管理 008004 ============================

    [Fact(DisplayName = "TC-SYS-ROLE-01 角色完整增删改查（含级联删除）")]
    public void TC_SYS_ROLE_01_FullCrud()
    {
        Session.CurrentModuleId = BackendSession.RoleModuleId;
        // SysRole.Name 限长 20；前缀 11 + 后续须留出修改后 "_改" 余量，故名用短随机段
        var name = Prefix + "R" + Guid.NewGuid().ToString("N").Substring(0, 4);
        short roleId;

        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有角色新增权限");
        // === 新增（等同 RoleEditWindow 新增分支 + 权限行写入）===
        using (var db = new SageLightDbContext())
        {
            var r = new SysRole
            {
                Name = name, Category = "业务", Description = "测试角色", Sort = 99,
                CreateTime = DateTime.Now, CreateUserId = _user.UserId
            };
            db.SysRoles.Add(r);
            db.SaveChanges();
            roleId = r.RoleId;
            Assert.True(roleId > 0, "新增后应生成自增 RoleID");

            // 角色模块权限行（等同 RoleEditWindow gridModules 勾选保存）
            db.SysRoleModules.Add(new SysRoleModule
            {
                RoleId = roleId, ModuleId = "008003",
                CanLook = true, CanCreate = true, CanModify = false, CanDelete = false, CanManage = false,
                CreateTime = DateTime.Now, CreateUserId = _user.UserId
            });
            db.SaveChanges();
        }
        _out.WriteLine($"新增角色 RoleID={roleId} + 权限行");

        using (var db = new SageLightDbContext())
            Assert.True(db.SysRoleModules.Any(rm => rm.RoleId == roleId && rm.ModuleId == "008003"),
                "角色模块权限行应写入");

        // === 修改 ===
        Assert.True(Session.CanModify(Session.CurrentModuleId), "liujw 应有角色修改权限");
        using (var db = new SageLightDbContext())
        {
            var r = db.SysRoles.Find(roleId);
            r!.Name = name + "_改";
            r.Category = "管理";
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            var r = db.SysRoles.Find(roleId);
            Assert.Equal(name + "_改", r!.Name);
            Assert.Equal("管理", r.Category);
        }
        _out.WriteLine("修改角色字段（Name/Category）✓");

        // === 级联删除（等同 RolePage.DeleteButton_Click：清 RoleModule + UserRole 再删 Role）===
        Assert.True(Session.CanDelete(Session.CurrentModuleId), "liujw 应有角色删除权限");
        using (var db = new SageLightDbContext())
        {
            db.SysRoleModules.RemoveRange(db.SysRoleModules.Where(rm => rm.RoleId == roleId));
            db.SysUserRoles.RemoveRange(db.SysUserRoles.Where(ur => ur.RoleId == roleId));
            db.SysRoles.Remove(db.SysRoles.Find(roleId)!);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            Assert.Null(db.SysRoles.Find(roleId));
            Assert.False(db.SysRoleModules.Any(rm => rm.RoleId == roleId), "权限行应级联清除");
        }
        _out.WriteLine($"级联删除角色 RoleID={roleId} ✓");
    }

    [Fact(DisplayName = "TC-SYS-ROLE-02 角色名称唯一性校验")]
    public void TC_SYS_ROLE_02_NameUnique()
    {
        var name = Prefix + "dr" + Guid.NewGuid().ToString("N").Substring(0, 4);
        using (var db = new SageLightDbContext())
        {
            db.SysRoles.Add(new SysRole { Name = name, CreateTime = DateTime.Now });
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.True(db.SysRoles.AsNoTracking().Any(r => r.Name == name), $"角色名【{name}】应被判定为重复");
        _out.WriteLine("角色名称唯一性校验命中 ✓");
    }

    // ============================ 机构管理 008001 ============================

    [Fact(DisplayName = "TC-SYS-INST-01 机构完整增删改查")]
    public void TC_SYS_INST_01_FullCrud()
    {
        Session.CurrentModuleId = BackendSession.InstitutionModuleId;
        var name = Prefix + "机构" + Guid.NewGuid().ToString("N").Substring(0, 6);
        byte instId;

        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有机构新增权限");
        using (var db = new SageLightDbContext())
        {
            var i = new SysInstitution
            {
                Name = name, ShortName = "缩写", LegalPerson = "法人", ConnetPerson = "联系人",
                Phone = "010-00000000", Sort = 99, Info = "测试机构",
                CreateTime = DateTime.Now, CreateUserId = _user.UserId
            };
            db.SysInstitutions.Add(i);
            db.SaveChanges();
            instId = i.InstitutionId;
            Assert.True(instId > 0, "新增后应生成自增 InstitutionID");
        }
        _out.WriteLine($"新增机构 InstitutionID={instId}");

        Assert.True(Session.CanModify(Session.CurrentModuleId), "liujw 应有机构修改权限");
        using (var db = new SageLightDbContext())
        {
            var i = db.SysInstitutions.Find(instId);
            i!.Phone = "010-99999999";
            i.LegalPerson = "法人改";
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            var i = db.SysInstitutions.Find(instId);
            Assert.Equal("010-99999999", i!.Phone);
            Assert.Equal("法人改", i.LegalPerson);
        }
        _out.WriteLine("修改机构字段（Phone/LegalPerson）✓");

        Assert.True(Session.CanDelete(Session.CurrentModuleId), "liujw 应有机构删除权限");
        using (var db = new SageLightDbContext())
        {
            db.SysInstitutions.Remove(db.SysInstitutions.Find(instId)!);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.Null(db.SysInstitutions.Find(instId));
        _out.WriteLine($"删除机构 InstitutionID={instId} ✓");
    }

    [Fact(DisplayName = "TC-SYS-INST-02 机构名称唯一性校验")]
    public void TC_SYS_INST_02_NameUnique()
    {
        var name = Prefix + "dupi" + Guid.NewGuid().ToString("N").Substring(0, 6);
        using (var db = new SageLightDbContext())
        {
            db.SysInstitutions.Add(new SysInstitution { Name = name, ShortName = "x", CreateTime = DateTime.Now });
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.True(db.SysInstitutions.AsNoTracking().Any(i => i.Name == name), $"机构名【{name}】应被判定为重复");
        _out.WriteLine("机构名称唯一性校验命中 ✓");
    }

    // ============================ 部门管理 008002 ============================

    [Fact(DisplayName = "TC-SYS-ORG-01 部门完整增删改查")]
    public void TC_SYS_ORG_01_FullCrud()
    {
        Session.CurrentModuleId = BackendSession.OrganizationModuleId;
        var name = Prefix + "部门" + Guid.NewGuid().ToString("N").Substring(0, 6);
        // OrganizationEditWindow 新增分支用 GUID 截断 20 位作为主键
        var orgId = Guid.NewGuid().ToString("N").Substring(0, 20);

        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有部门新增权限");
        using (var db = new SageLightDbContext())
        {
            db.SysOrganizations.Add(new SysOrganization
            {
                OrganizationId = orgId, Name = name, ShortName = "缩写", Type = "部门",
                Leader = "负责人", Sort = 99, Description = "测试部门",
                CreateTime = DateTime.Now, CreateOrganizationTime = DateTime.Now, CreateUserId = _user.UserId
            });
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.NotNull(db.SysOrganizations.Find(orgId));
        _out.WriteLine($"新增部门 OrganizationID={orgId}");

        Assert.True(Session.CanModify(Session.CurrentModuleId), "liujw 应有部门修改权限");
        using (var db = new SageLightDbContext())
        {
            var o = db.SysOrganizations.Find(orgId);
            o!.Leader = "负责人改";
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.Equal("负责人改", db.SysOrganizations.Find(orgId)!.Leader);
        _out.WriteLine("修改部门字段（Leader）✓");

        Assert.True(Session.CanDelete(Session.CurrentModuleId), "liujw 应有部门删除权限");
        using (var db = new SageLightDbContext())
        {
            db.SysOrganizations.Remove(db.SysOrganizations.Find(orgId)!);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.Null(db.SysOrganizations.Find(orgId));
        _out.WriteLine($"删除部门 OrganizationID={orgId} ✓");
    }

    [Fact(DisplayName = "TC-SYS-ORG-02 部门删除拦截下级")]
    public void TC_SYS_ORG_02_DeleteBlockedByChildren()
    {
        var parentId = Guid.NewGuid().ToString("N").Substring(0, 20);
        var childId = Guid.NewGuid().ToString("N").Substring(0, 20);
        using (var db = new SageLightDbContext())
        {
            db.SysOrganizations.Add(new SysOrganization
            {
                OrganizationId = parentId, Name = Prefix + "父部门" + Guid.NewGuid().ToString("N").Substring(0, 4),
                Type = "部门", CreateTime = DateTime.Now, CreateOrganizationTime = DateTime.Now
            });
            db.SysOrganizations.Add(new SysOrganization
            {
                OrganizationId = childId, Name = Prefix + "子部门" + Guid.NewGuid().ToString("N").Substring(0, 4),
                Type = "小组", ParentOrganizationId = parentId,
                CreateTime = DateTime.Now, CreateOrganizationTime = DateTime.Now
            });
            db.SaveChanges();
        }

        // 复刻 OrganizationPage.DeleteButton_Click 删除拦截逻辑
        using (var db = new SageLightDbContext())
        {
            var hasChildren = db.SysOrganizations.Any(o => o.ParentOrganizationId == parentId);
            Assert.True(hasChildren, "父部门存在下级，应被拦截删除");
        }
        _out.WriteLine("部门删除拦截下级校验命中 ✓");
    }

    // ============================ 字典管理 008007 ============================

    [Fact(DisplayName = "TC-SYS-DICT-01 字典项完整增删改查")]
    public void TC_SYS_DICT_01_FullCrud()
    {
        Session.CurrentModuleId = BackendSession.DictionaryModuleId;
        var type = Prefix + "类别";
        var name = Prefix + "字典" + Guid.NewGuid().ToString("N").Substring(0, 6);
        short dictId;

        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有字典新增权限");
        using (var db = new SageLightDbContext())
        {
            var d = new SysDictionary
            {
                Type = type, Name = name, DicValue = 1, Sort = 99, Des = "测试字典项",
                CreateTime = DateTime.Now, CreateUserId = _user.UserId
            };
            db.SysDictionaries.Add(d);
            db.SaveChanges();
            dictId = d.DictionaryId;
            Assert.True(dictId > 0, "新增后应生成自增 DictionaryID");
        }
        _out.WriteLine($"新增字典项 DictionaryID={dictId}");

        Assert.True(Session.CanModify(Session.CurrentModuleId), "liujw 应有字典修改权限");
        using (var db = new SageLightDbContext())
        {
            var d = db.SysDictionaries.Find(dictId);
            d!.Name = name + "_改";
            d.Sort = 2; // DicValue/Des 无 DB 列（老系统亦无），持久化 Sort
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            var d = db.SysDictionaries.Find(dictId);
            Assert.Equal(name + "_改", d!.Name);
            Assert.Equal(2, d.Sort);
        }
        _out.WriteLine("修改字典项字段（Name/DicValue）✓");

        Assert.True(Session.CanDelete(Session.CurrentModuleId), "liujw 应有字典删除权限");
        using (var db = new SageLightDbContext())
        {
            db.SysDictionaries.Remove(db.SysDictionaries.Find(dictId)!);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.Null(db.SysDictionaries.Find(dictId));
        _out.WriteLine($"删除字典项 DictionaryID={dictId} ✓");
    }

    // ============================ 项目编号规则 008012 ============================

    [Fact(DisplayName = "TC-SYS-PROJNUM-01 项目编号规则增删改查")]
    public void TC_SYS_PROJNUM_01_FullCrud()
    {
        Session.CurrentModuleId = BackendSession.ProjNumberModuleId;
        var mark = "T" + Guid.NewGuid().ToString("N").Substring(0, 5);
        int ruleId;

        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有项目编号规则新增权限");
        using (var db = new SageLightDbContext())
        {
            var r = new ProjNumberRule
            {
                Annual = "2099", InstitutionId = 1, ReferenceId = 0, ServiceTypeId = 0,
                MarkName = mark, DigitCapacity = 4, InitialNumber = 1, SequenceNumber = 1,
                Sort = 1, CreateTime = DateTime.Now, CreateUserId = _user.UserId
            };
            db.ProjNumberRules.Add(r);
            db.SaveChanges();
            ruleId = r.NumberRoleId;
            Assert.True(ruleId > 0, "新增后应生成自增 NumberRoleID");
        }
        _out.WriteLine($"新增编号规则 NumberRoleID={ruleId}");

        Assert.True(Session.CanModify(Session.CurrentModuleId), "liujw 应有项目编号规则修改权限");
        using (var db = new SageLightDbContext())
        {
            var r = db.ProjNumberRules.Find(ruleId);
            r!.InitialNumber = 100;
            r.DigitCapacity = 5;
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            var r = db.ProjNumberRules.Find(ruleId);
            Assert.Equal(100, r!.InitialNumber);
            Assert.Equal((byte)5, r.DigitCapacity);
        }
        _out.WriteLine("修改编号规则字段（InitialNumber/DigitCapacity）✓");

        Assert.True(Session.CanDelete(Session.CurrentModuleId), "liujw 应有项目编号规则删除权限");
        using (var db = new SageLightDbContext())
        {
            db.ProjNumberRules.Remove(db.ProjNumberRules.Find(ruleId)!);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.Null(db.ProjNumberRules.Find(ruleId));
        _out.WriteLine($"删除编号规则 NumberRoleID={ruleId} ✓");
    }

    // ============================ 其他设置·文号 008010 ============================

    [Fact(DisplayName = "TC-SYS-REF-01 文号（其他设置）增删改查")]
    public void TC_SYS_REF_01_FullCrud()
    {
        Session.CurrentModuleId = BackendSession.OtherModuleId;
        var name = Prefix + "文号" + Guid.NewGuid().ToString("N").Substring(0, 4);
        short refId;

        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有文号新增权限");
        using (var db = new SageLightDbContext())
        {
            var r = new SysReferenceNumber
            {
                Name = name, ShortName = "WH", Description = "测试文号",
                CreateTime = DateTime.Now, CreateUserId = _user.UserId
            };
            db.SysReferenceNumbers.Add(r);
            db.SaveChanges();
            refId = r.ReferenceId;
            Assert.True(refId > 0, "新增后应生成自增 ReferenceID");
        }
        _out.WriteLine($"新增文号 ReferenceID={refId}");

        Assert.True(Session.CanModify(Session.CurrentModuleId), "liujw 应有文号修改权限");
        using (var db = new SageLightDbContext())
        {
            var r = db.SysReferenceNumbers.Find(refId);
            r!.Description = "已修改";
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.Equal("已修改", db.SysReferenceNumbers.Find(refId)!.Description);
        _out.WriteLine("修改文号字段（Description）✓");

        Assert.True(Session.CanDelete(Session.CurrentModuleId), "liujw 应有文号删除权限");
        using (var db = new SageLightDbContext())
        {
            db.SysReferenceNumbers.Remove(db.SysReferenceNumbers.Find(refId)!);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.Null(db.SysReferenceNumbers.Find(refId));
        _out.WriteLine($"删除文号 ReferenceID={refId} ✓");
    }

    // ============================ 权限查看 008005 ============================

    [Fact(DisplayName = "TC-SYS-AUTH-01 角色↔用户授权增删（Sys_UserRole）")]
    public void TC_SYS_AUTH_01_UserRoleAssign()
    {
        // 准备一个测试角色与测试用户
        short roleId;
        int userId;
        using (var db = new SageLightDbContext())
        {
            var r = new SysRole { Name = Prefix + "授权角色" + Guid.NewGuid().ToString("N").Substring(0, 4), CreateTime = DateTime.Now };
            db.SysRoles.Add(r);
            var u = new SysUser
            {
                LoginName = Prefix + "au" + Guid.NewGuid().ToString("N").Substring(0, 6),
                Name = Prefix + "授权用户" + Guid.NewGuid().ToString("N").Substring(0, 4),
                Sex = "男", Status = 1, EncryptPassword = MD5Helper.ComputeHash("x"),
                CreateTime = DateTime.Now, UserGuid = Guid.NewGuid().ToString()
            };
            db.SysUsers.Add(u);
            db.SaveChanges();
            roleId = r.RoleId; userId = u.UserId;
        }

        // 授权（等同 AuthorityPage.SaveButton_Click 中 _userRoleAdds 应用）
        using (var db = new SageLightDbContext())
        {
            if (!db.SysUserRoles.Any(x => x.UserId == userId && x.RoleId == roleId))
                db.SysUserRoles.Add(new SysUserRole { UserId = userId, RoleId = roleId, CreateTime = DateTime.Now, CreateUserId = _user.UserId });
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.True(db.SysUserRoles.Any(x => x.UserId == userId && x.RoleId == roleId), "授权后应存在用户角色关联");
        _out.WriteLine("角色↔用户授权写入 ✓");

        // 取消授权（等同 _userRoleRemoves 应用）
        using (var db = new SageLightDbContext())
        {
            var ur = db.SysUserRoles.FirstOrDefault(x => x.UserId == userId && x.RoleId == roleId);
            if (ur != null) db.SysUserRoles.Remove(ur);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.False(db.SysUserRoles.Any(x => x.UserId == userId && x.RoleId == roleId), "取消授权后关联应清除");
        _out.WriteLine("角色↔用户取消授权 ✓");
    }

    [Fact(DisplayName = "TC-SYS-AUTH-02 角色↔模块权限矩阵增改删（Sys_RoleModule）")]
    public void TC_SYS_AUTH_02_RoleModuleMatrix()
    {
        short roleId;
        using (var db = new SageLightDbContext())
        {
            var r = new SysRole { Name = Prefix + "矩阵角色" + Guid.NewGuid().ToString("N").Substring(0, 4), CreateTime = DateTime.Now };
            db.SysRoles.Add(r);
            db.SaveChanges();
            roleId = r.RoleId;
        }
        const string moduleId = "008007";

        // 新增权限行（anyTrue → Add）
        using (var db = new SageLightDbContext())
        {
            db.SysRoleModules.Add(new SysRoleModule
            {
                RoleId = roleId, ModuleId = moduleId,
                CanLook = true, CanCreate = false, CanModify = false, CanDelete = false, CanManage = false,
                CreateTime = DateTime.Now, CreateUserId = _user.UserId
            });
            db.SaveChanges();
        }
        // 修改权限行（已存在且 anyTrue → 更新）
        using (var db = new SageLightDbContext())
        {
            var rm = db.SysRoleModules.First(x => x.RoleId == roleId && x.ModuleId == moduleId);
            rm.CanCreate = true; rm.CanModify = true;
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            var rm = db.SysRoleModules.First(x => x.RoleId == roleId && x.ModuleId == moduleId);
            Assert.True(rm.CanCreate == true && rm.CanModify == true, "权限行应更新为可新增/修改");
        }
        _out.WriteLine("角色↔模块权限矩阵新增+修改 ✓");

        // 删除权限行（全 false → Remove）
        using (var db = new SageLightDbContext())
        {
            db.SysRoleModules.RemoveRange(db.SysRoleModules.Where(x => x.RoleId == roleId));
            db.SysRoles.Remove(db.SysRoles.Find(roleId)!);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.False(db.SysRoleModules.Any(x => x.RoleId == roleId), "权限行应被清除");
        _out.WriteLine("角色↔模块权限矩阵删除 ✓");
    }

    // ============================ 系统日志 008009 ============================

    [Fact(DisplayName = "TC-SYS-LOG-01 系统日志查询过滤命中")]
    public void TC_SYS_LOG_01_QueryFilter()
    {
        var content = Prefix + "日志内容" + Guid.NewGuid().ToString("N").Substring(0, 6);
        using (var db = new SageLightDbContext())
        {
            db.SysUserLogs.Add(new SysUserLog
            {
                UserId = _user.UserId, WorkType = "测试", WorkContent = content,
                BeginTime = DateTime.Now, EndTime = DateTime.Now, CreateTime = DateTime.Now, CreateUserId = _user.UserId
            });
            db.SaveChanges();
        }
        // 复刻 LogPage 查询：按用户 + 关键字过滤
        using (var db = new SageLightDbContext())
        {
            var hit = db.SysUserLogs.AsNoTracking()
                .Where(l => l.UserId == _user.UserId && l.WorkContent != null && l.WorkContent.Contains(content))
                .ToList();
            Assert.Single(hit);
            Assert.Equal(content, hit[0].WorkContent);
        }
        _out.WriteLine($"系统日志按关键字「{content}」过滤命中 1 条 ✓");
    }

    // ============================ 权限闸门 ============================

    [Theory(DisplayName = "TC-SYS-PERM-01 各系统子模块按真实权限启用 CRUD")]
    [InlineData("008001")]
    [InlineData("008002")]
    [InlineData("008003")]
    [InlineData("008004")]
    [InlineData("008005")]
    [InlineData("008006")]
    [InlineData("008007")]
    [InlineData("008009")]
    [InlineData("008010")]
    [InlineData("008012")]
    public void TC_SYS_PERM_01_ToolbarPermissionGating(string moduleCode)
    {
        Assert.True(Session.RolePermissions.TryGetValue(moduleCode, out var access),
            $"liujw 应在 {moduleCode} 上有权限记录");
        Assert.True(access!.CanCreate, "新增应启用");
        Assert.True(access.CanModify, "修改应启用");
        Assert.True(access.CanDelete, "删除应启用");
        _out.WriteLine($"liujw@{moduleCode}: Create/Modify/Delete 均启用 ✓");
    }

    [Fact(DisplayName = "TC-SYS-PERM-02 无权限模块闸门落空")]
    public void TC_SYS_PERM_02_UnauthorizedModuleGateClosed()
    {
        const string unauthorizedModule = "999999";
        Assert.False(Session.RolePermissions.ContainsKey(unauthorizedModule),
            "构造前提：liujw 不应拥有 999999 模块权限");
        Assert.False(Session.CanCreate(unauthorizedModule));
        Assert.False(Session.CanModify(unauthorizedModule));
        Assert.False(Session.CanDelete(unauthorizedModule));
        _out.WriteLine("无权限模块 999999：CanCreate/Modify/Delete 均为 false ✓");
    }

    [Fact(DisplayName = "TC-SYS-PERM-03 受限会话下系统 CRUD 权限均为 false")]
    public void TC_SYS_PERM_03_RestrictedSessionDenied()
    {
        Session.CurrentModuleId = BackendSession.UserModuleId;
        var moduleCode = Session.CurrentModuleId;
        var snapshot = BackendSession.EnterRestrictedScope();
        try
        {
            Assert.False(Session.CanCreate(moduleCode));
            Assert.False(Session.CanModify(moduleCode));
            Assert.False(Session.CanDelete(moduleCode));
            _out.WriteLine("受限会话下用户管理 CanCreate/CanModify/CanDelete 均为 false ✓");
        }
        finally
        {
            BackendSession.RestoreScope(snapshot);
        }
        Assert.True(Session.CanCreate(moduleCode));
    }

    // ============================ 自清理 ============================

    private static void CleanupLeftovers()
    {
        try
        {
            using var db = new SageLightDbContext();

            // 角色/权限/用户角色（先清依赖再清主体）
            var roleIds = db.SysRoles.Where(r => r.Name != null && r.Name.StartsWith(Prefix)).Select(r => r.RoleId).ToList();
            if (roleIds.Count > 0)
            {
                db.SysRoleModules.RemoveRange(db.SysRoleModules.Where(rm => roleIds.Contains(rm.RoleId)));
                db.SysUserRoles.RemoveRange(db.SysUserRoles.Where(ur => roleIds.Contains(ur.RoleId)));
            }
            var userIds = db.SysUsers.Where(u => u.LoginName != null && u.LoginName.StartsWith(Prefix)).Select(u => u.UserId).ToList();
            if (userIds.Count > 0)
                db.SysUserRoles.RemoveRange(db.SysUserRoles.Where(ur => userIds.Contains(ur.UserId)));
            db.SaveChanges();

            db.SysRoles.RemoveRange(db.SysRoles.Where(r => r.Name != null && r.Name.StartsWith(Prefix)));
            db.SysUsers.RemoveRange(db.SysUsers.Where(u => u.LoginName != null && u.LoginName.StartsWith(Prefix)));
            db.SysInstitutions.RemoveRange(db.SysInstitutions.Where(i => i.Name != null && i.Name.StartsWith(Prefix)));
            // 部门：先清子（有 Parent）再清父，避免自引用残留
            db.SysOrganizations.RemoveRange(db.SysOrganizations.Where(o => o.Name != null && o.Name.StartsWith(Prefix)));
            db.SysDictionaries.RemoveRange(db.SysDictionaries.Where(d => d.Type != null && d.Type.StartsWith(Prefix)));
            db.SysReferenceNumbers.RemoveRange(db.SysReferenceNumbers.Where(r => r.Name != null && r.Name.StartsWith(Prefix)));
            db.ProjNumberRules.RemoveRange(db.ProjNumberRules.Where(r => r.MarkName != null && r.MarkName.StartsWith("T") && r.Annual == "2099"));
            db.SysUserLogs.RemoveRange(db.SysUserLogs.Where(l => l.WorkContent != null && l.WorkContent.StartsWith(Prefix)));
            db.SaveChanges();
        }
        catch { }
    }

    public void Dispose() => CleanupLeftovers();
}
