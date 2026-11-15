using System;
using System.IO;
using OfficeOpenXml;
using QQCPA.Helpers;
using Xunit;

namespace QQCPA.UITests;

public sealed class ExcelImportHelperTests
{
    public ExcelImportHelperTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-EXCEL-HELPER-01 金额文本带货币符号与千分位")]
    public void TryReadDecimal_TextWithCurrencyAndThousands()
    {
        using var pkg = new ExcelPackage();
        var sheet = pkg.Workbook.Worksheets.Add("s");
        sheet.Cells[1, 1].Value = "￥1,234.56";

        Assert.True(ExcelImportHelper.TryReadDecimal(sheet.Cells[1, 1], out var value));
        Assert.Equal(1234.56m, value);
    }

    [Fact(DisplayName = "TC-EXCEL-HELPER-02 未设格式的日期按 OADate 解析")]
    public void TryReadDate_OADateSerial()
    {
        using var pkg = new ExcelPackage();
        var sheet = pkg.Workbook.Worksheets.Add("s");
        var expected = new DateTime(2026, 11, 15);
        sheet.Cells[1, 1].Value = expected.ToOADate();

        Assert.True(ExcelImportHelper.TryReadDate(sheet.Cells[1, 1], out var value));
        Assert.Equal(expected, value);
    }

    [Fact(DisplayName = "TC-EXCEL-HELPER-03 缺少必需列抛格式错误")]
    public void RequireColumn_Missing_Throws()
    {
        using var pkg = new ExcelPackage();
        var sheet = pkg.Workbook.Worksheets.Add("实付信息");
        sheet.Cells[1, 1].Value = "实付内容";

        var ex = Assert.Throws<InvalidDataException>(() =>
            ExcelImportHelper.RequireColumn(sheet, "实付金额"));
        Assert.Contains("缺少必需列", ex.Message);
        Assert.Contains("实付金额", ex.Message);
    }

    [Fact(DisplayName = "TC-EXCEL-HELPER-04 空行与 byte 越界")]
    public void IsRowEmpty_And_TryReadByte()
    {
        using var pkg = new ExcelPackage();
        var sheet = pkg.Workbook.Worksheets.Add("s");
        sheet.Cells[1, 1].Value = "表头";
        Assert.True(ExcelImportHelper.IsRowEmpty(sheet, 2));

        sheet.Cells[1, 1].Value = 300;
        Assert.False(ExcelImportHelper.TryReadByte(sheet.Cells[1, 1], out _));
    }
}
