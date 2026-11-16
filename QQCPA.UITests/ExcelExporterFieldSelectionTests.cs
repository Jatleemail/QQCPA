using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Views.CustomerManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 客户列表 EPPlus 导出（Task 6）：9 列硬编码 → 字段元数据 + 按勾选过滤。
/// 真实库 + 唯一测试客户（自清理），断言元数据顺序、勾选子集的表头顺序与数据列对齐、
/// 零勾选防御返回 null。
/// </summary>
[Collection("QQCPA App")]
public sealed class ExcelExporterFieldSelectionTests : IDisposable
{
    private const string Prefix = "UITEST_EXPFLD_";
    private const string FixedCreateDate = "2020-01-02";
    private readonly int _custId;
    private readonly string _name;

    public ExcelExporterFieldSelectionTests()
    {
        BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.CustomerModuleId;
        _name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);

        using var db = new SageLightDbContext();
        var cust = new CustOrganization
        {
            Name = _name,
            // smalldatetime 精度到分钟；固定日期让导出文本断言不受运行时刻影响。
            CreateTime = new DateTime(2020, 1, 2, 3, 4, 0),
            CreateUserId = Session.CurrentUser!.UserId
        };
        db.CustOrganizations.Add(cust);
        db.SaveChanges();
        _custId = cust.CustId;
    }

    private static readonly string[] ExpectedHeaders =
    {
        "名称", "服务类型", "销售渠道", "业务人员", "联系人",
        "组织形式", "所属行业", "状态", "创建日期"
    };

    [Fact(DisplayName = "TC-CUSTEXPFLD-01 字段元数据 9 键齐全且顺序 = 现有列序")]
    public void Metadata_HasNineKeysInColumnOrder()
    {
        Assert.Equal(9, ExcelExporter.CustomerColumns.Count);
        Assert.Equal(ExpectedHeaders,
            ExcelExporter.CustomerColumns.Select(c => c.Header).ToArray());
        Assert.Equal(9, ExcelExporter.CustomerColumns.Select(c => c.Key).Distinct().Count());
        Assert.All(ExcelExporter.CustomerColumns,
            c => Assert.False(string.IsNullOrWhiteSpace(c.Key)));
        Assert.All(ExcelExporter.CustomerColumns,
            c => Assert.NotNull(c.ValueSelector));
    }

    [Fact(DisplayName = "TC-CUSTEXPFLD-02 勾选子集：标题只含勾选列且按元数据顺序，数据列对齐")]
    public void SubsetExport_HeadersFollowMetadataOrder_AndDataAligns()
    {
        var filter = new CustomerFilter { NameSearch = _name };
        var where = CombinationFilter.BuildWhere(filter.BuildFilters());

        // 故意按元数据逆序传入：输出顺序应仍以元数据为准（名称在前、创建日期在后）。
        var selectedKeys = new List<string> { "CreateTime", "Name" };
        var path = ExcelExporter.ExportCustomers(where, selectedKeys);

        Assert.NotNull(path);
        try
        {
            Assert.True(File.Exists(path), $"导出文件应存在: {path}");

            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var pkg = new ExcelPackage(new FileInfo(path!));
            var sheet = pkg.Workbook.Worksheets.First();

            Assert.Equal(2, sheet.Dimension.End.Column);
            Assert.Equal(2, sheet.Dimension.End.Row); // 表头 + 唯一目标客户
            Assert.Equal("名称", sheet.Cells[1, 1].Text);
            Assert.Equal("创建日期", sheet.Cells[1, 2].Text);

            Assert.Equal(_name, sheet.Cells[2, 1].Text);
            Assert.Equal(FixedCreateDate, sheet.Cells[2, 2].Text);
        }
        finally
        {
            File.Delete(path!);
        }
    }

    [Fact(DisplayName = "TC-CUSTEXPFLD-03 空/null/未知勾选键：返回 null 不写文件")]
    public void EmptyOrNullSelection_ReturnsNull()
    {
        var filter = new CustomerFilter { NameSearch = _name };
        var where = CombinationFilter.BuildWhere(filter.BuildFilters());

        Assert.Null(ExcelExporter.ExportCustomers(where, Array.Empty<string>()));
        Assert.Null(ExcelExporter.ExportCustomers(where, null!));
        Assert.Null(ExcelExporter.ExportCustomers(where, new[] { "NoSuchField" }));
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
