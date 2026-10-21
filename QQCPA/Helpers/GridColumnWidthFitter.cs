using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using DevExpress.Xpf.Grid;

namespace QQCPA.Helpers;

/// <summary>
/// 按列内容计算合适列宽。DevExpress 的 <c>TableView.BestFitColumn</c> 走 AllRows 时
/// 会给每行创建测量元素——2 万行实测 5~15 秒，不能用在汇总页的数据加载路径上。
/// 这里改为对数据本身做 O(n) 字符宽度估算（宽字符≈字号、窄字符≈0.56×字号），
/// 再对估算最宽的少量候选串用 FormattedText 精确测量，毫秒级完成且不会截断长名称。
/// </summary>
public static class GridColumnWidthFitter
{
    private const double NarrowCharRatio = 0.56;
    private const double CellPadding = 28;
    private const double MinWidth = 60;
    private const double MaxWidth = 1200;
    private const int PreciseMeasureCandidates = 32;

    /// <summary>把列宽设为内容所需宽度（含表头与内边距），并限制在 [60, 1200]。</summary>
    public static void Fit(GridColumn column, IEnumerable<string> values, string header,
        double fontSize = 13)
    {
        if (column == null) return;
        column.Width = ComputeWidth(values, header, fontSize);
    }

    /// <summary>计算所需列宽（DIP）。</summary>
    public static double ComputeWidth(IEnumerable<string> values, string header, double fontSize = 13)
    {
        var candidates = new List<(string Text, double Estimate)>();
        foreach (var value in values)
        {
            if (string.IsNullOrEmpty(value)) continue;
            candidates.Add((value, EstimateWidth(value, fontSize)));
        }
        if (!string.IsNullOrEmpty(header))
            candidates.Add((header, EstimateWidth(header, fontSize)));

        if (candidates.Count == 0) return MinWidth;

        var measured = candidates
            .OrderByDescending(c => c.Estimate)
            .Take(PreciseMeasureCandidates)
            .Max(c => Measure(c.Text, fontSize));

        return Math.Min(MaxWidth, Math.Max(MinWidth, Math.Ceiling(measured + CellPadding)));
    }

    private static double EstimateWidth(string text, double fontSize)
    {
        var width = 0d;
        foreach (var ch in text)
            width += IsWide(ch) ? fontSize : fontSize * NarrowCharRatio;
        return width;
    }

    private static double Measure(string text, double fontSize)
    {
        var typeface = new Typeface(
            new FontFamily("Microsoft YaHei"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight, typeface, fontSize, Brushes.Black, 1.0);
        return formatted.WidthIncludingTrailingWhitespace;
    }

    /// <summary>东亚宽字符判定（覆盖 CJK、全角标点、韩文等常见范围）。</summary>
    private static bool IsWide(char c)
        => c >= 0x1100 &&
           (c <= 0x115F || c == 0x2329 || c == 0x232A ||
            (c >= 0x2E80 && c <= 0xA4CF && c != 0x303F) ||
            (c >= 0xAC00 && c <= 0xD7A3) ||
            (c >= 0xF900 && c <= 0xFAFF) ||
            (c >= 0xFE30 && c <= 0xFE6F) ||
            (c >= 0xFF00 && c <= 0xFF60) ||
            (c >= 0xFFE0 && c <= 0xFFE6));
}
