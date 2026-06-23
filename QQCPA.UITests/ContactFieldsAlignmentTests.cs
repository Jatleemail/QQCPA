using System;
using System.Linq;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// S8 联系人字段对齐：验证 CustConnectionPerson 表能持久化老 CPTab 的全部 13 字段
/// （姓名/性别/办公电话/Email + 英文名/生日/部门/职务/手机/QQ/MSN/地址/说明）。
/// 新系统已将联系人提升为独立子模块（ContactListPage + ContactWindow），
/// 此测试只验证后端字段完整性。
/// </summary>
[Collection("QQCPA App")]
public sealed class ContactFieldsAlignmentTests : IDisposable
{
    private const string Prefix = "UITEST_CP_";
    private readonly int _custId;
    private readonly int _cpId;

    public ContactFieldsAlignmentTests()
    {
        TestConfigBootstrap.Ensure();
        BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.CustomerModuleId;
        using var db = new SageLightDbContext();
        var cust = new CustOrganization
        {
            Name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8),
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser!.UserId
        };
        db.CustOrganizations.Add(cust);
        db.SaveChanges();
        _custId = cust.CustId;

        var cp = new CustConnectionPerson
        {
            CustId = _custId,
            Name = "测试联系人",
            EnglishName = "Test Contact",
            Sex = "男",
            OfficePhone = "010-12345678",
            Cellphone = "13800000000",
            Email = "test@example.com",
            Qq = "12345678",
            Msn = "test@msn.com",
            Department = "测试部",
            Post = "测试岗位",
            Birthday = new DateTime(1990, 1, 1),
            Address = "测试地址",
            Des = "测试说明",
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser.UserId
        };
        db.CustConnectionPeople.Add(cp);
        db.SaveChanges();
        _cpId = cp.Id;
    }

    [Fact(DisplayName = "TC-CP-FIELDS-01 联系人 13 字段全部持久化")]
    public void TC_CP_FIELDS_01_AllFieldsPersisted()
    {
        using var db = new SageLightDbContext();
        var cp = db.CustConnectionPeople.Find(_cpId)!;
        Assert.Equal("测试联系人", cp.Name);
        Assert.Equal("Test Contact", cp.EnglishName);
        Assert.Equal("男", cp.Sex);
        Assert.Equal("010-12345678", cp.OfficePhone);
        Assert.Equal("13800000000", cp.Cellphone);
        Assert.Equal("test@example.com", cp.Email);
        Assert.Equal("12345678", cp.Qq);
        Assert.Equal("test@msn.com", cp.Msn);
        Assert.Equal("测试部", cp.Department);
        Assert.Equal("测试岗位", cp.Post);
        Assert.Equal(new DateTime(1990, 1, 1), cp.Birthday);
        Assert.Equal("测试地址", cp.Address);
        Assert.Equal("测试说明", cp.Des);
        Assert.Equal(_custId, cp.CustId);
    }

    public void Dispose()
    {
        using var db = new SageLightDbContext();
        var cp = db.CustConnectionPeople.Find(_cpId);
        if (cp != null) db.CustConnectionPeople.Remove(cp);
        var c = db.CustOrganizations.Find(_custId);
        if (c != null) db.CustOrganizations.Remove(c);
        db.SaveChanges();
    }
}
