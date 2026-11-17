using System;
using System.Collections.Generic;
using System.Linq;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 客户新增向导落库服务后端直测（真实库）。
///
/// 覆盖 CustomerCreateService.Create 的完整契约：重名校验（含 CI_AS 排序规则下的
/// 大小写/首尾空格变体）、空名拦截、客户+联系人单次 SaveChanges 原子落库、
/// 联系人 CustId 回填（孤儿检查）、失败回滚不残留。
/// 自清理：UITEST_CREATE_ 前缀，Dispose 物理删除。
/// </summary>
[Collection("QQCPA App")]
public sealed class CustomerCreateServiceTests : IDisposable
{
    private const string Prefix = "UITEST_CREATE_";
    private readonly ITestOutputHelper _out;
    private readonly int _userId;

    public CustomerCreateServiceTests(ITestOutputHelper output)
    {
        _out = output;
        var user = BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.CustomerModuleId;
        _userId = user.UserId;
        CleanupLeftovers();
    }

    [Fact(DisplayName = "TC-CCS-01 成功创建：客户+2联系人原子落库且CustId回填")]
    public void TC_CCS_01_CreateWithContacts()
    {
        var name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        var cust = new CustOrganization
        {
            Name = name,
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        var contacts = new List<CustConnectionPerson>
        {
            new() { Name = "张三", CreateTime = DateTime.Now, CreateUserId = _userId },
            new() { Name = "李四", CreateTime = DateTime.Now, CreateUserId = _userId }
        };

        int custId;
        using (var db = new SageLightDbContext())
        {
            var result = CustomerCreateService.Create(db, cust, contacts);
            Assert.True(result.Success, $"创建应成功，实际 Error={result.Error}");
            custId = result.CustId;
            Assert.True(custId > 0, "应返回自增 CustId");
        }

        using (var db = new SageLightDbContext())
        {
            var found = db.CustOrganizations.Find(custId);
            Assert.NotNull(found);
            Assert.Equal(name, found!.Name);
            Assert.Equal(_userId, found.CreateUserId);
            var savedContacts = db.CustConnectionPeople.Where(c => c.CustId == custId).ToList();
            Assert.Equal(2, savedContacts.Count);
            Assert.All(savedContacts, c => Assert.Equal(custId, c.CustId));
        }
        _out.WriteLine($"创建客户 CustID={custId}，联系人 2 条，CustId 均已回填");
    }

    [Fact(DisplayName = "TC-CCS-02 重名拦截：含大小写与首尾空格变体")]
    public void TC_CCS_02_DuplicateNameRejected()
    {
        var name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        using (var db = new SageLightDbContext())
        {
            db.CustOrganizations.Add(new CustOrganization
            { Name = name, CreateTime = DateTime.Now, CreateUserId = _userId });
            db.SaveChanges();

            foreach (var variant in new[] { name, name.ToLower(), "  " + name + "  " })
            {
                var result = CustomerCreateService.Create(db, new CustOrganization
                {
                    Name = variant,
                    CreateTime = DateTime.Now,
                    CreateUserId = _userId
                }, new List<CustConnectionPerson>());
                Assert.False(result.Success, $"变体「{variant}」应被重名拦截");
                Assert.Equal("客户名称已存在", result.Error);
                Assert.Equal(0, result.CustId);
            }

            var count = db.CustOrganizations.Count(c => c.Name == name);
            Assert.Equal(1, count);
        }
    }

    [Fact(DisplayName = "TC-CCS-03 空名拦截")]
    public void TC_CCS_03_EmptyNameRejected()
    {
        using var db = new SageLightDbContext();
        var result = CustomerCreateService.Create(db, new CustOrganization
        { Name = "", CreateTime = DateTime.Now, CreateUserId = _userId },
            new List<CustConnectionPerson>());
        Assert.False(result.Success);
        Assert.Equal("名称不能为空", result.Error);
    }

    [Fact(DisplayName = "TC-CCS-04 联系人可为空")]
    public void TC_CCS_04_EmptyContactsOk()
    {
        var name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        using var db = new SageLightDbContext();
        var result = CustomerCreateService.Create(db, new CustOrganization
        { Name = name, CreateTime = DateTime.Now, CreateUserId = _userId },
            new List<CustConnectionPerson>());
        Assert.True(result.Success, result.Error);
        Assert.Equal(0, db.CustConnectionPeople.Count(c => c.CustId == result.CustId));
    }

    [Fact(DisplayName = "TC-CCS-05 原子回滚：联系人写失败则客户也不落库")]
    public void TC_CCS_05_AtomicRollback()
    {
        var name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        using (var db = new SageLightDbContext())
        {
            var bad = new CustConnectionPerson
            { Name = new string('长', 500), CreateTime = DateTime.Now, CreateUserId = _userId };
            var result = CustomerCreateService.Create(db, new CustOrganization
            { Name = name, CreateTime = DateTime.Now, CreateUserId = _userId },
                new List<CustConnectionPerson> { bad });
            Assert.False(result.Success, "超长联系人应触发失败");
            _out.WriteLine($"失败信息：{result.Error}");
        }

        using (var db = new SageLightDbContext())
        {
            Assert.Equal(0, db.CustOrganizations.Count(c => c.Name == name));
        }
    }

    [Fact(DisplayName = "TC-CCS-06 IsDuplicateName：排除自身ID")]
    public void TC_CCS_06_IsDuplicateName()
    {
        var name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        int custId;
        using (var db = new SageLightDbContext())
        {
            var cust = new CustOrganization
            { Name = name, CreateTime = DateTime.Now, CreateUserId = _userId };
            db.CustOrganizations.Add(cust);
            db.SaveChanges();
            custId = cust.CustId;
        }

        using (var db = new SageLightDbContext())
        {
            Assert.True(CustomerCreateService.IsDuplicateName(db, name));
            Assert.False(CustomerCreateService.IsDuplicateName(db, name, custId), "排除自身后不应算重名");
            Assert.False(CustomerCreateService.IsDuplicateName(db, Prefix + "不存在_" + name));
        }
    }

    [Fact(DisplayName = "TC-CCS-07 失败后重试：残留 Added 实体不得导致重复落库")]
    public void TC_CCS_07_FailedThenRetryNoDuplicate()
    {
        var name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        var bad = new CustConnectionPerson
        { Name = new string('长', 500), CreateTime = DateTime.Now, CreateUserId = _userId };

        using (var db = new SageLightDbContext())
        {
            // 第一次：超长联系人 → 失败（客户已 Add 进同一上下文）
            var r1 = CustomerCreateService.Create(db, new CustOrganization
            { Name = name, CreateTime = DateTime.Now, CreateUserId = _userId },
                new List<CustConnectionPerson> { bad });
            Assert.False(r1.Success);

            // 第二次：修正后同数据重试
            var r2 = CustomerCreateService.Create(db, new CustOrganization
            { Name = name, CreateTime = DateTime.Now, CreateUserId = _userId },
                new List<CustConnectionPerson>
                {
                    new() { Name = "正常联系人", CreateTime = DateTime.Now, CreateUserId = _userId }
                });
            Assert.True(r2.Success, $"重试应成功，实际 Error={r2.Error}");
        }

        using (var db = new SageLightDbContext())
        {
            Assert.Equal(1, db.CustOrganizations.Count(c => c.Name == name));
        }
    }

    [Fact(DisplayName = "TC-CCS-08 新建客户状态固定为活动")]
    public void TC_CCS_08_CreatedCustomerStatusIsActive()
    {
        var name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        using var db = new SageLightDbContext();
        var expected = QQCPA.Config.DataConfigModel.Instance.CustomerStatus["Activity"];

        Assert.Equal((short?)expected, CustomerCreateService.ResolveActiveStatusId(db));

        var result = CustomerCreateService.Create(db, new CustOrganization
        {
            Name = name,
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        }, new List<CustConnectionPerson>());

        Assert.True(result.Success, result.Error);
        var saved = db.CustOrganizations.Find(result.CustId);
        Assert.Equal((short?)expected, saved!.Status);
    }

    [Fact(DisplayName = "TC-CCS-09 字典回退：活动状态可从 Cust_Organization/Status 查到")]
    public void TC_CCS_09_ActiveStatusDictionaryFallback()
    {
        using var db = new SageLightDbContext();
        var expected = QQCPA.Config.DataConfigModel.Instance.CustomerStatus["Activity"];

        Assert.Equal((short?)expected,
            CustomerCreateService.ResolveActiveStatusIdFromDictionary(db));
    }

    private void CleanupLeftovers()
    {
        using var db = new SageLightDbContext();
        var leftover = db.CustOrganizations
            .Where(c => c.Name.StartsWith(Prefix))
            .ToList();
        foreach (var c in leftover)
        {
            db.CustConnectionPeople.RemoveRange(
                db.CustConnectionPeople.Where(p => p.CustId == c.CustId));
            db.CustOrganizations.Remove(c);
        }
        db.SaveChanges();
    }

    public void Dispose() => CleanupLeftovers();
}
