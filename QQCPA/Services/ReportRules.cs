using System;
using System.Linq;

namespace QQCPA.Services;

/// <summary>报告业务规则（纯函数，便于单测）。</summary>
public static class ReportRules
{
    /// <summary>项目列表“报告修改”列：0 次留空，其余显示修改N次（匹配老系统）。</summary>
    public static string FormatReportChange(int count) => count > 0 ? $"修改{count}次" : "";

    /// <summary>老库没有“主报告”结构化字段，按子编号文本识别；忽略空白，兼容“主 报告”。</summary>
    public static bool IsMainReport(string? sunReportNumber)
    {
        if (string.IsNullOrWhiteSpace(sunReportNumber)) return false;
        var normalized = string.Concat(sunReportNumber.Where(c => !char.IsWhiteSpace(c)));
        return normalized.Contains("主报告", StringComparison.Ordinal);
    }
}
