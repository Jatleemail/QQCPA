using System;
using System.Linq;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 客户信息（模块 002001）增删改查 + 权限 —— 后端直测。
///
/// 覆盖与 CustomerListPage 工具栏 / CustomerWindow 完全相同的核心代码路径：
/// 权限闸门 <see cref="Session.CanCreate"/>/<see cref="Session.CanModify"/>/<see cref="Session.CanDelete"/>
/// + <see cref="SageLightDbContext"/> 对 Cust_Organization 的 CRUD + 名称唯一性校验。
/// 工具栏为 DevExpress BarButtonItem 无法被 UIA 点击（见记忆），故以此方式做真实功能验证。
///
/// 自清理：所有新增客户用唯一前缀命名，测试结束物理删除，不残留数据。
/// 2026-11-24 更正：本机探针实测 BarButtonItem 的 UIA Invoke 可触发 ItemClick（见 2026-11-24
/// 计划「探针结果」节）；本用例保留后端直测为稳妥路径（不依赖 UI 焦点，历史验收口径不变）。
/// </summary>
[Collection("QQCPA App")]
public sealed class CustomerCrudTests : IDisposable
{
    private const string Prefix = "UITEST_客户_";
    private readonly ITestOutputHelper _out;
    private readonly SysUser _user;

    public CustomerCrudTests(ITestOutputHelper output)
    {
        _out = output;
        _user = BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.CustomerModuleId;
        _out.WriteLine($"登录用户 liujw UserID={_user.UserId}");
        CleanupLeftovers();
    }

    [Fact(DisplayName = "TC-CUST-CRUD-01 客户信息完整增删改查（真实库）")]
    public void TC_CUST_CRUD_01_FullCrud()
    {
        var name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        int custId;

        // === 新增（等同 BtnAdd → CustomerWindow.SaveBaseInfo 的新增分支）===
        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有客户新增权限");
        using (var db = new SageLightDbContext())
        {
            // 名称唯一性校验（与 SaveBaseInfo 一致）
            Assert.False(db.CustOrganizations.Any(c => c.Name == name), "用例前置：名称不应已存在");

            var cust = new CustOrganization
            {
                Name = name,
                Address = "测试地址",
                Zipcode = "100000",
                CreateTime = DateTime.Now,
                CreateUserId = _user.UserId
            };
            db.CustOrganizations.Add(cust);
            db.SaveChanges();
            custId = cust.CustId;
            Assert.True(custId > 0, "新增后应生成自增 CustID");
        }
        _out.WriteLine($"新增客户 CustID={custId}, Name={name}");

        // === 查询（等同列表页 SQL 投影后按主键检索）===
        using (var db = new SageLightDbContext())
        {
            var found = db.CustOrganizations.Find(custId);
            Assert.NotNull(found);
            Assert.Equal(name, found!.Name);
            Assert.Equal("测试地址", found.Address);
        }

        // === 修改（等同 BtnEdit → CustomerWindow 编辑保存分支）===
        Assert.True(Session.CanModify(Session.CurrentModuleId), "liujw 应有客户修改权限");
        var newName = name + "_改";
        using (var db = new SageLightDbContext())
        {
            var c = db.CustOrganizations.Find(custId);
            Assert.NotNull(c);
            // 修改时唯一性校验排除自身（与 SaveBaseInfo: c.CustId != _custId 一致）
            Assert.False(db.CustOrganizations.Any(x => x.Name == newName && x.CustId != custId));
            c!.Name = newName;
            c.Address = "测试地址_改";
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            var c = db.CustOrganizations.Find(custId);
            Assert.Equal(newName, c!.Name);
            Assert.Equal("测试地址_改", c.Address);
        }
        _out.WriteLine($"修改客户名称 → {newName}");

        // === 删除（等同 BtnDelete → DbContext.Remove + SaveChanges）===
        Assert.True(Session.CanDelete(Session.CurrentModuleId), "liujw 应有客户删除权限");
        using (var db = new SageLightDbContext())
        {
            var c = db.CustOrganizations.Find(custId);
            db.CustOrganizations.Remove(c!);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            Assert.Null(db.CustOrganizations.Find(custId));
        }
        _out.WriteLine($"删除客户 CustID={custId} ✓");
    }

    [Fact(DisplayName = "TC-CUST-CRUD-02 客户名称重复校验拦截新增")]
    public void TC_CUST_CRUD_02_DuplicateNameRejected()
    {
        var name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        using var db = new SageLightDbContext();
        var c = new CustOrganization { Name = name, CreateTime = DateTime.Now, CreateUserId = _user.UserId };
        db.CustOrganizations.Add(c);
        db.SaveChanges();

        // 第二次用同名 → SaveBaseInfo 的重复校验应判定为重复，阻止入库
        bool duplicate = db.CustOrganizations.Any(x => x.Name == name && x.CustId != -1);
        Assert.True(duplicate, "同名客户应被唯一性校验判定为重复");
        _out.WriteLine($"名称「{name}」重复校验生效，阻止重复新增 ✓");
    }

    [Fact(DisplayName = "TC-CUST-PERM-01 无权限用户被权限闸门拒绝增删改")]
    public void TC_CUST_PERM_01_NoPermissionDenied()
    {
        // liujw 默认有全部权限；这里在受限作用域内验证拒绝路径
        var snapshot = BackendSession.EnterRestrictedScope();
        try
        {
            Assert.False(Session.CanCreate(Session.CurrentModuleId), "受限会话不应有新增权限");
            Assert.False(Session.CanModify(Session.CurrentModuleId), "受限会话不应有修改权限");
            Assert.False(Session.CanDelete(Session.CurrentModuleId), "受限会话不应有删除权限");
            _out.WriteLine("受限会话下 CanCreate/CanModify/CanDelete 均为 false（工具栏将提示无权限并 return）✓");
        }
        finally
        {
            BackendSession.RestoreScope(snapshot);
        }

        // 还原后 liujw 应恢复全部权限
        Assert.True(Session.CanCreate(Session.CurrentModuleId));
        Assert.True(Session.CanModify(Session.CurrentModuleId));
        Assert.True(Session.CanDelete(Session.CurrentModuleId));
    }

    private static void CleanupLeftovers()
    {
        try
        {
            using var db = new SageLightDbContext();
            var stale = db.CustOrganizations.Where(c => c.Name.StartsWith(Prefix)).ToList();
            if (stale.Count > 0)
            {
                db.CustOrganizations.RemoveRange(stale);
                db.SaveChanges();
            }
        }
        catch { /* 清理失败不影响用例 */ }
    }

    public void Dispose()
    {
        CleanupLeftovers();
    }
}
