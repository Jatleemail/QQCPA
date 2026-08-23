using System;
using System.Linq;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 客户编辑窗业务人员多选后端直测：验证 Cust_Organization.Sales 以逗号分隔多 UserID 存储
/// （对齐老系统 CustomerWindow.ModifySalesButton_Click + MultiSelectWindow，Sales.Split(',')）。
/// </summary>
[Collection("QQCPA App")]
public sealed class CustomerWindowSalesTests : IDisposable
{
    private const string Prefix = "UITEST_SALES_";
    private readonly ITestOutputHelper _out;
    private readonly int _custId;

    public CustomerWindowSalesTests(ITestOutputHelper output)
    {
        _out = output;
        BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.CustomerModuleId;
        var name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        using var db = new SageLightDbContext();
        var cust = new CustOrganization
        {
            Name = name,
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser!.UserId
        };
        db.CustOrganizations.Add(cust);
        db.SaveChanges();
        _custId = cust.CustId;
    }

    [Fact(DisplayName = "TC-CUSTSALES-01 多选业务人员存逗号分隔ID与姓名")]
    public void TC_CUSTSALES_01_MultiSelect_PersistCommaSeparated()
    {
        using (var db = new SageLightDbContext())
        {
            var users = db.SysUsers.Where(u => u.Status != 29).Take(2).ToList();
            Assert.True(users.Count >= 2, "测试库应至少有 2 个有效用户");
            var idStr = string.Join(",", users.Select(u => u.UserId));
            var nameStr = string.Join(",", users.Select(u => u.Name));

            var cust = db.CustOrganizations.Find(_custId)!;
            cust.Sales = idStr;
            cust.SalesName = nameStr;
            db.SaveChanges();
            _out.WriteLine($"写入 Sales={idStr} SalesName={nameStr}");
        }

        using (var db = new SageLightDbContext())
        {
            var cust = db.CustOrganizations.Find(_custId)!;
            Assert.Contains(",", cust.Sales);
            var ids = cust.Sales.Split(',', StringSplitOptions.RemoveEmptyEntries);
            Assert.True(ids.Length >= 2, "多选应存 >=2 个 ID");
            // SalesName 是显示用派生字段（数据库无此列，老系统由 F_SplitValueToName('Sys_User', Sales) 计算），
            // 因此不参与持久化断言；这里验证 Sales 中的每个 ID 都能反查用户姓名。
            foreach (var idText in ids)
            {
                if (int.TryParse(idText, out var uid))
                    Assert.NotNull(db.SysUsers.Find(uid));
            }
        }
    }

    public void Dispose()
    {
        using var db = new SageLightDbContext();
        var cust = db.CustOrganizations.Find(_custId);
        if (cust != null)
        {
            db.CustOrganizations.Remove(cust);
            db.SaveChanges();
        }
    }
}
