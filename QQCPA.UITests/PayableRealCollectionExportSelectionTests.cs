using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using OfficeOpenXml;
using QQCPA.Models;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 实付列表 / 实收列表 EPPlus 双 sheet 导出（Task 8）：各 sheet 的列由硬编码改为
/// 字段元数据 + 独立字段勾选（两个 sheet 各自一套 Key/Header/取值委托）。
///
/// 页面内的列元数据与 Build*SheetHeaders 都是 private static（本仓无 InternalsVisibleTo，
/// 导出实现刻意不扩大到公开 API），故沿用 <see cref="ProjectListExportFieldSelectionTests"/>
/// 的反射断言方式。
///
/// 顺序基准 = 改造前 ExportToWorkbook 中两处硬编码表头/单元格下标
/// （PayableListPage.xaml.cs 原 452-489、RealCollectionListPage.xaml.cs 原 512-545）。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class PayableRealCollectionExportSelectionTests
{
    private const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;

    // ============================ 原硬编码列序基准 ============================

    private static readonly (string Key, string Header)[] PayableExpected =
    {
        ("Title", "实付内容"),
        ("Amount", "实付金额"),
        ("PayableTime", "付款日期"),
        ("PayableWay", "付款方式"),
        ("Institution", "付款机构"),
        ("Account", "付款账户"),
        ("SerialNumber", "流水号"),
        ("PayableTarget", "收款对象")
    };

    private static readonly (string Key, string Header)[] HasPayableExpected =
    {
        ("HasPayableNumber", "编号"),
        ("Title", "已付内容"),
        ("Amount", "金额"),
        ("Contract", "合同"),
        ("Project", "项目"),
        ("PayType", "付款类型"),
        ("Description", "说明"),
        ("RealPayableTitle", "实付内容"),
        ("RealPayableAmount", "实付金额"),
        ("PayableTime", "付款日期"),
        ("PayableWay", "付款方式"),
        ("Institution", "付款机构"),
        ("Account", "付款账户"),
        ("SerialNumber", "流水号"),
        ("PayableTarget", "收款对象")
    };

    private static readonly (string Key, string Header)[] RealExpected =
    {
        ("Title", "实收内容"),
        ("Amount", "实收金额"),
        ("CollectionTime", "收款日期"),
        ("Institution", "收款机构"),
        ("Account", "收款账户"),
        ("SerialNumber", "流水号")
    };

    private static readonly (string Key, string Header)[] ReceivedExpected =
    {
        ("HasReceivedNumber", "编号"),
        ("Title", "已收内容"),
        ("Amount", "已收金额"),
        ("Contract", "合同"),
        ("Project", "项目"),
        ("BeginTime", "开始时间"),
        ("EndTime", "结束时间"),
        ("Description", "说明"),
        ("RealCollectionTitle", "实收内容"),
        ("RealCollectionAmount", "实收金额"),
        ("CollectionTime", "收款日期"),
        ("Institution", "收款机构"),
        ("Account", "收款账户"),
        ("SerialNumber", "流水号")
    };

    // ============================ 元数据键齐全 + 顺序 ============================

    [Fact(DisplayName = "TC-PAYRCEXPFLD-01 实付页「实付列表」元数据 8 键齐全且顺序 = 原硬编码列序")]
    public void PayableMetadata_HasEightKeysInOriginalColumnOrder()
    {
        AssertMetadata(typeof(PayableListPage), "PayableSheetColumns", PayableExpected);
    }

    [Fact(DisplayName = "TC-PAYRCEXPFLD-02 实付页「已付列表」元数据 15 键齐全且顺序 = 原硬编码列序")]
    public void HasPayableMetadata_HasFifteenKeysInOriginalColumnOrder()
    {
        AssertMetadata(typeof(PayableListPage), "HasPayableSheetColumns", HasPayableExpected);
    }

    [Fact(DisplayName = "TC-PAYRCEXPFLD-03 实收页「实收信息」元数据 6 键齐全且顺序 = 原硬编码列序")]
    public void RealMetadata_HasSixKeysInOriginalColumnOrder()
    {
        AssertMetadata(typeof(RealCollectionListPage), "RealSheetColumns", RealExpected);
    }

    [Fact(DisplayName = "TC-PAYRCEXPFLD-04 实收页「已收信息」元数据 14 键齐全且顺序 = 原硬编码列序")]
    public void ReceivedMetadata_HasFourteenKeysInOriginalColumnOrder()
    {
        AssertMetadata(typeof(RealCollectionListPage), "ReceivedSheetColumns", ReceivedExpected);
    }

    // ============================ 勾选子集：表头只含勾选列且按元数据顺序 ============================

    [Fact(DisplayName = "TC-PAYRCEXPFLD-05 实付 sheet 子集表头：忽略传入顺序，按元数据列序")]
    public void PayableSubsetHeaders_FollowMetadataOrder()
    {
        var headers = BuildHeaders(typeof(PayableListPage), "BuildSheetHeaders",
            new[] { "PayableTarget", "Amount", "SerialNumber" });

        Assert.Equal(new[] { "实付金额", "流水号", "收款对象" }, headers);
    }

    [Fact(DisplayName = "TC-PAYRCEXPFLD-06 已付 sheet 子集表头：独立于实付 sheet 的勾选")]
    public void HasPayableSubsetHeaders_FollowMetadataOrder()
    {
        var headers = BuildHeaders(typeof(PayableListPage), "BuildHasPayableSheetHeaders",
            new[] { "PayableTarget", "Amount", "HasPayableNumber" });

        Assert.Equal(new[] { "编号", "金额", "收款对象" }, headers);
    }

    [Fact(DisplayName = "TC-PAYRCEXPFLD-07 实收 sheet 子集表头：忽略传入顺序，按元数据列序")]
    public void RealSubsetHeaders_FollowMetadataOrder()
    {
        var headers = BuildHeaders(typeof(RealCollectionListPage), "BuildSheetHeaders",
            new[] { "SerialNumber", "Amount", "Title" });

        Assert.Equal(new[] { "实收内容", "实收金额", "流水号" }, headers);
    }

    [Fact(DisplayName = "TC-PAYRCEXPFLD-08 已收 sheet 子集表头：独立于实收 sheet 的勾选")]
    public void ReceivedSubsetHeaders_FollowMetadataOrder()
    {
        var headers = BuildHeaders(typeof(RealCollectionListPage), "BuildReceivedSheetHeaders",
            new[] { "EndTime", "HasReceivedNumber", "Amount" });

        Assert.Equal(new[] { "编号", "已收金额", "结束时间" }, headers);
    }

    // ============================ 全选 = 原列序 / 未知与重复键 ============================

    [Fact(DisplayName = "TC-PAYRCEXPFLD-09 四个 sheet 的 key 全选 → 表头 = 原硬编码列序")]
    public void AllKeys_ReturnOriginalHeaders()
    {
        Assert.Equal(PayableExpected.Select(c => c.Header).ToArray(),
            BuildHeaders(typeof(PayableListPage), "BuildSheetHeaders",
                PayableExpected.Select(c => c.Key).ToList()));
        Assert.Equal(HasPayableExpected.Select(c => c.Header).ToArray(),
            BuildHeaders(typeof(PayableListPage), "BuildHasPayableSheetHeaders",
                HasPayableExpected.Select(c => c.Key).ToList()));
        Assert.Equal(RealExpected.Select(c => c.Header).ToArray(),
            BuildHeaders(typeof(RealCollectionListPage), "BuildSheetHeaders",
                RealExpected.Select(c => c.Key).ToList()));
        Assert.Equal(ReceivedExpected.Select(c => c.Header).ToArray(),
            BuildHeaders(typeof(RealCollectionListPage), "BuildReceivedSheetHeaders",
                ReceivedExpected.Select(c => c.Key).ToList()));
    }

    [Fact(DisplayName = "TC-PAYRCEXPFLD-10 未知键忽略、重复键不重复出列、全未知 → 空表头")]
    public void UnknownAndDuplicateKeys_AreIgnored()
    {
        Assert.Equal(new[] { "实付内容", "付款日期" },
            BuildHeaders(typeof(PayableListPage), "BuildSheetHeaders",
                new[] { "NoSuchField", "Title", "Title", "PayableTime" }));
        Assert.Equal(new[] { "已付内容", "合同" },
            BuildHeaders(typeof(PayableListPage), "BuildHasPayableSheetHeaders",
                new[] { "NoSuchField", "Title", "Title", "Contract" }));
        Assert.Equal(new[] { "实收内容", "收款日期" },
            BuildHeaders(typeof(RealCollectionListPage), "BuildSheetHeaders",
                new[] { "NoSuchField", "Title", "Title", "CollectionTime" }));
        Assert.Equal(new[] { "已收内容", "项目" },
            BuildHeaders(typeof(RealCollectionListPage), "BuildReceivedSheetHeaders",
                new[] { "NoSuchField", "Title", "Title", "Project" }));

        Assert.Empty(BuildHeaders(typeof(PayableListPage), "BuildSheetHeaders", new[] { "NoSuchField" }));
        Assert.Empty(BuildHeaders(typeof(RealCollectionListPage), "BuildReceivedSheetHeaders", new[] { "NoSuchField" }));
    }

    // ============================ xlsx 回读：子集列与表头对齐（可选路径） ============================

    [Fact(DisplayName = "TC-PAYRCEXPFLD-11 实付页导出子集：两 sheet 表头/取值按各自勾选对齐")]
    public void PayableWorkbook_SubsetColumnsAlignWithValues()
    {
        var path = TempPath();
        try
        {
            PayableListPage.ExportToWorkbook(
                path,
                new[]
                {
                    new RealPayableListRow
                    {
                        RealPayableId = 1,
                        Title = "实付A",
                        Amount = 1234.5m,
                        PayableTime = new DateTime(2026, 3, 4),
                        PayableTarget = "对象A",
                        SerialNumber = "SN001"
                    }
                },
                new[]
                {
                    new PayableListPage.HasPayableMergedRow
                    {
                        HasPayableId = 10,
                        RealPayableId = 1,
                        HasPayableNumber = "HP001",
                        Amount = 100.5m,
                        PayableTarget = "对象A"
                    }
                },
                new[] { "SerialNumber", "PayableTarget", "Amount" },
                new[] { "PayableTarget", "Amount", "HasPayableNumber" });

            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var pkg = new ExcelPackage(new FileInfo(path));
            Assert.Equal(new[] { "实付列表", "已付列表" },
                pkg.Workbook.Worksheets.Select(s => s.Name).ToArray());

            var payable = pkg.Workbook.Worksheets["实付列表"];
            Assert.Equal(new[] { "实付金额", "流水号", "收款对象" }, ReadHeaders(payable, 3));
            Assert.Equal(1234.5m, Convert.ToDecimal(payable.Cells[2, 1].Value));
            Assert.Equal("SN001", payable.Cells[2, 2].Text);
            Assert.Equal("对象A", payable.Cells[2, 3].Text);

            var hasPayable = pkg.Workbook.Worksheets["已付列表"];
            Assert.Equal(new[] { "编号", "金额", "收款对象" }, ReadHeaders(hasPayable, 3));
            Assert.Equal("HP001", hasPayable.Cells[2, 1].Text);
            Assert.Equal(100.5m, Convert.ToDecimal(hasPayable.Cells[2, 2].Value));
            Assert.Equal("对象A", hasPayable.Cells[2, 3].Text);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-PAYRCEXPFLD-12 实收页导出子集：两 sheet 表头/取值按各自勾选对齐")]
    public void RealCollectionWorkbook_SubsetColumnsAlignWithValues()
    {
        var path = TempPath();
        try
        {
            RealCollectionListPage.ExportToWorkbook(
                path,
                new[]
                {
                    new RealCollectionListRow
                    {
                        RealCollectionId = 1,
                        Title = "实收A",
                        Amount = 1234.5m,
                        SerialNumber = "SN001"
                    }
                },
                new[]
                {
                    new RealCollectionListPage.HasReceivedMergedRow
                    {
                        HasReceivedId = 10,
                        RealCollectionId = 1,
                        HasReceivedNumber = "HR001",
                        Amount = 100.5m,
                        EndTime = new DateTime(2026, 6, 30)
                    }
                },
                new[] { "SerialNumber", "Amount", "Title" },
                new[] { "EndTime", "HasReceivedNumber", "Amount" });

            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var pkg = new ExcelPackage(new FileInfo(path));
            Assert.Equal(new[] { "实收信息", "已收信息" },
                pkg.Workbook.Worksheets.Select(s => s.Name).ToArray());

            var real = pkg.Workbook.Worksheets["实收信息"];
            Assert.Equal(new[] { "实收内容", "实收金额", "流水号" }, ReadHeaders(real, 3));
            Assert.Equal("实收A", real.Cells[2, 1].Text);
            Assert.Equal(1234.5m, Convert.ToDecimal(real.Cells[2, 2].Value));
            Assert.Equal("SN001", real.Cells[2, 3].Text);

            var received = pkg.Workbook.Worksheets["已收信息"];
            Assert.Equal(new[] { "编号", "已收金额", "结束时间" }, ReadHeaders(received, 3));
            Assert.Equal("HR001", received.Cells[2, 1].Text);
            Assert.Equal(100.5m, Convert.ToDecimal(received.Cells[2, 2].Value));
            Assert.Equal("2026-06-30", received.Cells[2, 3].Text);
        }
        finally { File.Delete(path); }
    }

    // ============================ 测试脚手架 ============================

    private sealed record ColumnInfo(string Key, string Header, object Instance);

    private static void AssertMetadata(
        Type pageType, string fieldName, (string Key, string Header)[] expected)
    {
        var columns = ReadColumns(pageType, fieldName);

        Assert.Equal(expected.Length, columns.Count);
        Assert.Equal(expected, columns.Select(c => (c.Key, c.Header)).ToArray());
        Assert.Equal(expected.Length, columns.Select(c => c.Key).Distinct().Count());
        Assert.All(columns, c => Assert.False(string.IsNullOrWhiteSpace(c.Key)));
        Assert.All(columns, c => Assert.False(string.IsNullOrWhiteSpace(c.Header)));
    }

    private static List<ColumnInfo> ReadColumns(Type pageType, string fieldName)
    {
        var field = pageType.GetField(fieldName, PrivateStatic);
        Assert.NotNull(field);
        var items = (IEnumerable)field!.GetValue(null)!;

        var result = new List<ColumnInfo>();
        foreach (var item in items)
        {
            var type = item.GetType();
            result.Add(new ColumnInfo(
                (string)type.GetProperty("Key")!.GetValue(item)!,
                (string)type.GetProperty("Header")!.GetValue(item)!,
                item));
        }
        return result;
    }

    private static string[] BuildHeaders(
        Type pageType, string methodName, IReadOnlyList<string> selectedKeys)
    {
        var method = pageType.GetMethod(methodName, PrivateStatic);
        Assert.NotNull(method);
        return (string[])method!.Invoke(null, new object[] { selectedKeys })!;
    }

    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), $"qqcpa_payrc_export_{Guid.NewGuid():N}.xlsx");

    private static string[] ReadHeaders(ExcelWorksheet sheet, int count) =>
        Enumerable.Range(1, count).Select(c => sheet.Cells[1, c].Text).ToArray();
}
