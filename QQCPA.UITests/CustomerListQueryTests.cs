using System;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Views.CustomerManagement;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 客户列表筛选查询后端直测：验证 CombinationFilter + CustomerListSql WHERE 注入
/// 真实命中数据库行。自清理：测试新建的唯一名称客户在结束时删除。
/// </summary>
[Collection("QQCPA App")]
public sealed class CustomerListQueryTests : IDisposable
{
    private const string Prefix = "UITEST_FLT_";
    private readonly ITestOutputHelper _out;
    private readonly int _custId;
    private readonly string _name;

    public CustomerListQueryTests(ITestOutputHelper output)
    {
        _out = output;
        BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.CustomerModuleId;
        _name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        using var db = new SageLightDbContext();
        var cust = new CustOrganization
        {
            Name = _name,
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser!.UserId
        };
        db.CustOrganizations.Add(cust);
        db.SaveChanges();
        _custId = cust.CustId;
        _out.WriteLine($"前置：新增客户 CustID={_custId} Name={_name}");
    }

    [Fact(DisplayName = "TC-CUSTFLT-01 名称筛选命中唯一客户")]
    public void TC_CUSTFLT_01_NameFilter_Hits()
    {
        var filter = new CustomerFilter { NameSearch = _name };
        var where = CombinationFilter.BuildWhere(filter.BuildFilters());
        Assert.NotEmpty(where);

        using var db = new SageLightDbContext();
        var sql = CustomerListPage.BuildListSql(where);
        var rows = db.CustomerListRows.FromSqlRaw(sql).ToList();
        var hit = rows.SingleOrDefault(r => r.CustId == _custId);
        Assert.NotNull(hit);
        Assert.Equal(_name, hit!.Name);
    }

    [Fact(DisplayName = "TC-CUSTFLT-02 无筛选返回全部含目标")]
    public void TC_CUSTFLT_02_NoFilter_ReturnsAll()
    {
        using var db = new SageLightDbContext();
        var sql = CustomerListPage.BuildListSql(string.Empty);
        var rows = db.CustomerListRows.FromSqlRaw(sql).ToList();
        Assert.Contains(rows, r => r.CustId == _custId);
    }

    [Fact(DisplayName = "TC-CUSTFLT-03 记录数 = 同条件 COUNT 且命中唯一")]
    public void TC_CUSTFLT_03_RecordCount_MatchesCount()
    {
        var filter = new CustomerFilter { NameSearch = _name };
        var where = CombinationFilter.BuildWhere(filter.BuildFilters());

        using var db = new SageLightDbContext();
        var expected = db.CustomerListRows
            .FromSqlRaw(CustomerListPage.BuildListSql(where))
            .Count();

        var actual = CustomerListPage.CountRows(where);
        Assert.Equal(expected, actual);
        Assert.Equal(1, actual);
    }

    [Fact(DisplayName = "TC-CUSTEXP-01 导出 xlsx 文件存在且含目标行")]
    public void TC_CUSTEXP_01_Export_Exists()
    {
        var filter = new CustomerFilter { NameSearch = _name };
        var where = CombinationFilter.BuildWhere(filter.BuildFilters());
        var path = ExcelExporter.ExportCustomers(
            where, ExcelExporter.CustomerColumns.Select(c => c.Key).ToList());
        Assert.True(File.Exists(path), $"导出文件应存在: {path}");
        Assert.True(new FileInfo(path).Length > 0, "文件不应为空");

        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        using var pkg = new ExcelPackage(new FileInfo(path));
        var sheet = pkg.Workbook.Worksheets.First();
        Assert.True(sheet.Dimension.End.Column >= 9, "导出应至少 9 列");
        // 第 2 行起为数据，目标客户名称应出现在首列
        var found = false;
        for (var row = 2; row <= sheet.Dimension.End.Row; row++)
        {
            if (sheet.Cells[row, 1].Text == _name) { found = true; break; }
        }
        Assert.True(found, "导出内容应包含目标客户名称");
        File.Delete(path);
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
