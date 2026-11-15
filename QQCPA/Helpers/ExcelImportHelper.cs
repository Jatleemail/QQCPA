using System;
using System.Globalization;
using System.IO;
using System.Linq;
using OfficeOpenXml;

namespace QQCPA.Helpers;

/// <summary>
/// 批量导入共用的 Excel 单元格解析与模板样式助手。
/// 与业务无关：只负责按表头找列、读取金额/日期/ID、写表头与示例行样式。
/// </summary>
public static class ExcelImportHelper
{
    /// <summary>按工作表名定位（忽略空格与全角空格）；缺表或空表抛格式错误。</summary>
    public static ExcelWorksheet GetSheet(ExcelPackage pkg, string name)
    {
        var sheet = pkg.Workbook.Worksheets
            .FirstOrDefault(s => Normalize(s.Name) == name);
        if (sheet == null)
            throw new InvalidDataException($"Excel 中缺少工作表「{name}」");
        if (sheet.Dimension == null)
            throw new InvalidDataException($"工作表「{name}」为空");
        return sheet;
    }

    public static string Normalize(string? text)
        => (text ?? "").Replace(" ", "").Replace("　", "").Trim();

    public static int FindColumn(ExcelWorksheet sheet, string header)
    {
        var target = Normalize(header);
        for (var c = 1; c <= sheet.Dimension!.End.Column; c++)
        {
            if (Normalize(sheet.Cells[1, c].Text) == target) return c;
        }
        return 0;
    }

    public static int RequireColumn(ExcelWorksheet sheet, string header)
    {
        var col = FindColumn(sheet, header);
        if (col == 0)
            throw new InvalidDataException($"工作表「{sheet.Name}」缺少必需列「{header}」");
        return col;
    }

    public static bool IsRowEmpty(ExcelWorksheet sheet, int row)
    {
        for (var c = 1; c <= sheet.Dimension!.End.Column; c++)
        {
            if (!IsBlank(sheet.Cells[row, c])) return false;
        }
        return true;
    }

    public static bool IsBlank(ExcelRange cell)
        => string.IsNullOrWhiteSpace(cell.Text) && cell.Value == null;

    public static bool TryReadDecimal(ExcelRange cell, out decimal value)
    {
        switch (cell.Value)
        {
            case decimal d: value = RoundMoney(d); return true;
            case double dbl: value = RoundMoney((decimal)dbl); return true;
            case int i: value = i; return true;
            case long l: value = l; return true;
            case float f: value = RoundMoney((decimal)f); return true;
        }

        var text = (cell.Text ?? "").Trim()
            .Replace("￥", "").Replace("¥", "").Replace(",", "");
        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value)
            || decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out value))
        {
            value = RoundMoney(value);
            return true;
        }
        value = 0;
        return false;
    }

    private static decimal RoundMoney(decimal value)
        => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    public static bool TryReadDate(ExcelRange cell, out DateTime value)
    {
        if (cell.Value is DateTime dt)
        {
            value = dt.Date;
            return true;
        }

        // EPPlus 只在单元格带日期格式时把数字还原成 DateTime；
        // 未设格式的日期会以 Excel OADate 序列号（double）读回。
        if (cell.Value is double serial && serial is >= 1 and <= 2958465)
        {
            value = DateTime.FromOADate(serial).Date;
            return true;
        }

        var text = (cell.Text ?? "").Trim();
        var formats = new[]
        {
            "yyyy-MM-dd", "yyyy/M/d", "yyyy-MM-dd HH:mm:ss",
            "yyyy/M/d H:mm:ss", "yyyy年M月d日"
        };
        if (DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out dt)
            || DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.None, out dt))
        {
            value = dt.Date;
            return true;
        }
        value = default;
        return false;
    }

    public static bool TryReadInt(ExcelRange cell, out int value)
    {
        if (cell.Value is double d && d == Math.Floor(d)) { value = (int)d; return true; }
        if (cell.Value is int i) { value = i; return true; }
        if (cell.Value is long l && l is >= int.MinValue and <= int.MaxValue)
        {
            value = (int)l;
            return true;
        }
        return int.TryParse((cell.Text ?? "").Trim(), out value);
    }

    public static bool TryReadByte(ExcelRange cell, out byte value)
    {
        if (TryReadInt(cell, out var i) && i is >= byte.MinValue and <= byte.MaxValue)
        {
            value = (byte)i;
            return true;
        }
        value = 0;
        return false;
    }

    public static void WriteHeaders(ExcelWorksheet sheet, string[] headers)
    {
        for (var i = 0; i < headers.Length; i++)
        {
            var cell = sheet.Cells[1, i + 1];
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
            cell.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.LightGray);
        }
    }

    public static void StyleExampleRow(ExcelWorksheet sheet, int row, int columns)
    {
        var range = sheet.Cells[row, 1, row, columns];
        range.Style.Font.Italic = true;
        range.Style.Font.Color.SetColor(System.Drawing.Color.Gray);
    }

    public static string Truncate(string? value, int max)
        => string.IsNullOrEmpty(value) || value.Length <= max ? value ?? "" : value[..max];
}
