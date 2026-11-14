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
/// 业务人员（Sys_Role.RoleID=45）新建项目时的客户归属判定 —— 后端直测。
///
/// 规则：客户归属 = <c>Cust_Organization.CreateUserID == 当前用户ID</c>
/// 或 <c>Cust_Organization.Sales</c>（逗号分隔 ID 串，老数据混存姓名）解析出的整数 ID 含当前用户。
/// 非整数 token 忽略（与 CustomerWindow.LoadSales 一致）；查不到的客户 ID 跳过不算违规。
///
/// 自清理：客户由自增 CustID 生成（CustID 是 IDENTITY 列，不能显式指定 ID），
/// 名称统一加 UITEST_ 前缀，测试结束按 ID/前缀物理删除；
/// 测试用户 liujw 的 RoleID=45 行在构造时先清残留，测试结束再删一次。
/// </summary>
[Collection("QQCPA App")]
public sealed class ProjectCustomerOwnershipTests : IDisposable
{
    private const string Prefix = "UITEST_归属_";

    private readonly ITestOutputHelper _out;
    private readonly int _me;
    private readonly int _otherUserId;
    private readonly List<int> _insertedCustIds = new();

    public ProjectCustomerOwnershipTests(ITestOutputHelper output)
    {
        _out = output;
        BackendSession.LoginAsTestUser();
        _me = Session.CurrentUser!.UserId;
        _otherUserId = _me + 1;
        DeleteBusinessRoleRow(_me); // 清理现场：测试用户可能本来就有 RoleID=45 的残留行
        CleanupLeftoverCustomers();
    }

    [Fact(DisplayName = "TC-OWNER-01 CreateUserID 是自己 → 归属自己，不命中")]
    public void TC_OWNER_01_CreatedBySelfIsOwned()
    {
        using var db = new SageLightDbContext();
        var cust = InsertCustomer(db, createUserId: _me, sales: null);
        _out.WriteLine($"客户 CustID={cust.CustId} CreateUserID={_me}");

        var foreign = ProjectCustomerOwnershipService.FindForeignCustomerNames(db, _me, cust.CustId.ToString());

        Assert.Empty(foreign);
    }

    [Fact(DisplayName = "TC-OWNER-02 CreateUserID 是自己且 Sales 也含自己 → 重复归属不误报")]
    public void TC_OWNER_02_SelfInBothIsOwned()
    {
        using var db = new SageLightDbContext();
        var cust = InsertCustomer(db, createUserId: _me, sales: $"{_me},{_me}");

        var foreign = ProjectCustomerOwnershipService.FindForeignCustomerNames(db, _me, cust.CustId.ToString());

        Assert.Empty(foreign);
    }

    [Fact(DisplayName = "TC-OWNER-03 Sales 含自己（混存姓名等非整数 token）→ 归属自己，不命中")]
    public void TC_OWNER_03_SalesWithMixedTokensIsOwned()
    {
        using var db = new SageLightDbContext();
        // CreateUserID 不是自己，只有 Sales 能证明归属；"张三" 与 "123" 都不能干扰解析。
        var cust = InsertCustomer(db, createUserId: _otherUserId, sales: $"张三,123,{_me}");

        var foreign = ProjectCustomerOwnershipService.FindForeignCustomerNames(db, _me, cust.CustId.ToString());

        Assert.Empty(foreign);
    }

    [Fact(DisplayName = "TC-OWNER-04 别人创建且 Sales 不含自己 → 命中，返回客户名")]
    public void TC_OWNER_04_ForeignCustomerIsReported()
    {
        using var db = new SageLightDbContext();
        var cust = InsertCustomer(db, createUserId: _otherUserId, sales: "123");

        var foreign = ProjectCustomerOwnershipService.FindForeignCustomerNames(db, _me, cust.CustId.ToString());

        Assert.Equal(new[] { cust.Name }, foreign);
        _out.WriteLine($"命中非本人客户：{string.Join("、", foreign)}");
    }

    [Fact(DisplayName = "TC-OWNER-05 不存在的 ID 跳过、分号分隔符生效（外客户仍被判定）")]
    public void TC_OWNER_05_MissingCustomerIdIsSkipped()
    {
        using var db = new SageLightDbContext();
        // 分号后面放"别人的客户"：若分号解析失效，整串会变成一个无法解析的 token，
        // 结果为空 → Assert.Empty 会假通过；这里断言必须命中该客户名，才能证明分号生效。
        var foreignCust = InsertCustomer(db, createUserId: _otherUserId, sales: "123");

        // 取一个确定不存在的 ID（从 int 上限往下找，避开真实客户 ID）
        var missingId = int.MaxValue - new Random().Next(100_000);
        while (db.CustOrganizations.Any(c => c.CustId == missingId)) missingId--;
        Assert.False(db.CustOrganizations.Any(c => c.CustId == missingId));

        // 与 ProjectDuplicateService.ParseIds 同一规则：逗号/分号都算分隔符
        var foreign = ProjectCustomerOwnershipService.FindForeignCustomerNames(
            db, _me, $"{missingId};{foreignCust.CustId}");

        Assert.Equal(new[] { foreignCust.Name }, foreign);
    }

    [Fact(DisplayName = "TC-OWNER-06 HasBusinessRole：有 RoleID=45 为真，物理删除后为假")]
    public void TC_OWNER_06_BusinessRoleDetected()
    {
        using var db = new SageLightDbContext();
        db.SysUserRoles.Add(new SysUserRole { UserId = _me, RoleId = ProjectCustomerOwnershipService.BusinessRoleId });
        db.SaveChanges();

        Assert.True(ProjectCustomerOwnershipService.HasBusinessRole(db, _me));

        DeleteBusinessRoleRow(_me);

        Assert.False(ProjectCustomerOwnershipService.HasBusinessRole(db, _me));
    }

    #region 数据构造 / 清理
    /// <summary>
    /// 插入测试客户。CustID 是 IDENTITY 列，不能显式指定，由数据库自增后回填。
    /// </summary>
    private CustOrganization InsertCustomer(SageLightDbContext db,
        int? createUserId, string? sales)
    {
        var cust = new CustOrganization
        {
            Name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8),
            CreateUserId = createUserId,
            Sales = sales,
            CreateTime = DateTime.Now,
            Status = 1
        };
        db.CustOrganizations.Add(cust);
        db.SaveChanges();
        _insertedCustIds.Add(cust.CustId);
        _out.WriteLine($"插入客户 CustID={cust.CustId} Name={cust.Name} CreateUserID={createUserId} Sales={sales}");
        return cust;
    }

    private void DeleteBusinessRoleRow(int userId)
    {
        using var db = new SageLightDbContext();
        var rows = db.SysUserRoles
            .Where(r => r.UserId == userId && r.RoleId == ProjectCustomerOwnershipService.BusinessRoleId)
            .ToList();
        if (rows.Count == 0) return;
        db.SysUserRoles.RemoveRange(rows);
        db.SaveChanges();
        _out.WriteLine($"删除 RoleID=45 行 {rows.Count} 条（UserID={userId}）");
    }

    private void CleanupLeftoverCustomers()
    {
        using var db = new SageLightDbContext();
        var leftovers = db.CustOrganizations
            .Where(c => c.Name.StartsWith(Prefix))
            .ToList();
        if (leftovers.Count == 0) return;
        db.CustOrganizations.RemoveRange(leftovers);
        db.SaveChanges();
        _out.WriteLine($"清理残留客户 {leftovers.Count} 条");
    }

    private void CleanupInsertedCustomers()
    {
        if (_insertedCustIds.Count == 0) return;
        using var db = new SageLightDbContext();
        var customers = db.CustOrganizations
            .Where(c => _insertedCustIds.Contains(c.CustId))
            .ToList();
        if (customers.Count == 0) return;
        db.CustOrganizations.RemoveRange(customers);
        db.SaveChanges();
    }
    #endregion

    public void Dispose()
    {
        CleanupInsertedCustomers();
        CleanupLeftoverCustomers();
        DeleteBusinessRoleRow(_me);
    }
}
