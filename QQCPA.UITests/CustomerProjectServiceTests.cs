using System;
using System.Linq;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 客户项目查询后端直测：验证只按 Proj_BaseInfo.CustomerIDs 精确匹配当前客户，
/// 子串（客户 123 vs 项目客户 1230）、NULL、分号混存都不能误判。
/// 自清理：唯一前缀命名，结束物理删除。
/// </summary>
[Collection("QQCPA App")]
public sealed class CustomerProjectServiceTests : IDisposable
{
    private const string CustPrefix = "UITEST_CUSTPROJ_";
    private const string ProjPrefix = "UITEST_CUSTPROJ_PROJ_";

    // 与 ProjectCrudTests 相同的最小必填字段（Proj_BaseInfo 无 FK 约束）
    private const byte InstitutionId = 1;
    private const int ServiceTypeId = 5;
    private const short ReferenceId = 1;
    private const string Annual = "2022";

    private readonly SysUser _user;

    public CustomerProjectServiceTests(ITestOutputHelper output)
    {
        _user = BackendSession.LoginAsTestUser();
        CleanupLeftovers();
    }

    [Fact(DisplayName = "TC-CUSTPROJ-01 只按CustomerIDs精确匹配当前客户")]
    public void TC_CUSTPROJ_01_ExactMatch()
    {
        using var db = new SageLightDbContext();
        var cust = new CustOrganization
        {
            Name = CustPrefix + Guid.NewGuid().ToString("N")[..8],
            CreateTime = DateTime.Now,
            CreateUserId = _user.UserId
        };
        db.CustOrganizations.Add(cust);
        db.SaveChanges();
        var id = cust.CustId;

        var p1 = MakeProject(db, $"{id}", DateTime.Now.AddDays(-1));
        var p2 = MakeProject(db, $"999;{id}", DateTime.Now);
        var p3 = MakeProject(db, $"{id}0", DateTime.Now.AddDays(-2)); // 含子串但非精确 ID
        var p4 = MakeProject(db, null, DateTime.Now.AddDays(-3));
        var p5 = MakeProject(db, "", DateTime.Now.AddDays(-4));
        var p6 = MakeProject(db, $" {id} ", DateTime.Now.AddDays(-5)); // 前后空格
        var p7 = MakeProject(db, $"123, 456, {id}", DateTime.Now.AddDays(-6)); // 逗号+空格
        db.SaveChanges();

        var result = CustomerProjectService.FindForCustomer(db, id);

        // CreateTime 降序；p3 子串、p4 NULL、p5 空串均排除；p6/p7 的空白与多值仍精确命中
        Assert.Equal(
            new[] { p2.ProjectId, p1.ProjectId, p6.ProjectId, p7.ProjectId },
            result.Select(r => r.ProjectId));

        // 没有任何项目的客户必须返回空列表（不是 null，也不误命中别人）
        var emptyCust = new CustOrganization
        {
            Name = CustPrefix + Guid.NewGuid().ToString("N")[..8],
            CreateTime = DateTime.Now,
            CreateUserId = _user.UserId
        };
        db.CustOrganizations.Add(emptyCust);
        db.SaveChanges();
        Assert.Empty(CustomerProjectService.FindForCustomer(db, emptyCust.CustId));

        Assert.Empty(CustomerProjectService.FindForCustomer(db, 0));
    }

    private ProjBaseInfo MakeProject(SageLightDbContext db, string? customerIds, DateTime createTime)
    {
        var project = new ProjBaseInfo
        {
            Name = ProjPrefix + Guid.NewGuid().ToString("N")[..8],
            InstitutionId = InstitutionId,
            ServiceTypeId = ServiceTypeId,
            ReferenceId = ReferenceId,
            Annual = Annual,
            Status = 0,
            CustomerIds = customerIds,
            TransationGuid = Guid.NewGuid().ToString().ToUpper(),
            CreateTime = createTime,
            BeginTime = createTime,
            CreateUserId = _user.UserId
        };
        db.ProjBaseInfos.Add(project);
        return project;
    }

    private static void CleanupLeftovers()
    {
        using var db = new SageLightDbContext();
        var projects = db.ProjBaseInfos.Where(p => p.Name.StartsWith(ProjPrefix)).ToList();
        if (projects.Count > 0)
            db.ProjBaseInfos.RemoveRange(projects);

        var customers = db.CustOrganizations.Where(c => c.Name.StartsWith(CustPrefix)).ToList();
        if (customers.Count > 0)
            db.CustOrganizations.RemoveRange(customers);

        db.SaveChanges();
    }

    public void Dispose() => CleanupLeftovers();
}
