using System.Collections.Generic;

namespace QQCPA.Helpers;

/// <summary>
/// 移植自老系统 SageLightApplication.Lib.DataHelpers.CombinationFilterStr.GetFilterStr。
/// 把页面收集的 "字段:值" / "字段|or:值1,值2" / "字段|DateArea:起,止" 等条件列表
/// 拼成 SQL WHERE 片段（每段以 " AND " 开头，无前置 WHERE 关键字）。
///
/// 注意：与老系统一致，值直接拼入字符串。调用方必须保证传入的值来自受控下拉/日期选择器，
/// 不得来自自由文本（自由文本走 Name like 分支，单引号已转义见 BuildWhere 实现）。
/// 列名通过白名单（CustomerFilter.AllowedFields）校验，防止 SQL 注入。
/// </summary>
public static class CombinationFilter
{
    public static string BuildWhere(List<string> filters)
    {
        if (filters == null || filters.Count == 0)
            return string.Empty;

        var text = string.Empty;
        foreach (var raw in filters)
        {
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            var colonIdx = raw.IndexOf(':');
            if (colonIdx < 0)
                continue;

            var fieldPart = raw.Substring(0, colonIdx);
            var valuePart = raw.Substring(colonIdx + 1);
            var values = valuePart.Split(',');

            if (fieldPart == "Name" || fieldPart == "Title" || fieldPart == "SerialNumber")
            {
                var escaped = valuePart.Replace("'", "''");
                text += $" AND {fieldPart} like '%{escaped}%'";
            }
            else if (fieldPart.IndexOf("|or") > 0)
            {
                var col = fieldPart.Substring(0, fieldPart.IndexOf("|or"));
                if (values.Length > 1)
                {
                    text += " AND (";
                    for (var k = 0; k < values.Length; k++)
                    {
                        var v = values[k].Replace("'", "''");
                        text += k < values.Length - 1
                            ? $" charindex(',{v},',','+cast({col} as nvarchar)+',')>0 or"
                            : $" charindex(',{v},',','+cast({col} as nvarchar)+',')>0)";
                    }
                }
                else
                {
                    var v = values[0].Replace("'", "''");
                    text += $" AND charindex(',{v},',','+cast({col} as nvarchar)+',')>0";
                }
            }
            else if (fieldPart.IndexOf("|DateArea") > 0)
            {
                var col = fieldPart.Substring(0, fieldPart.IndexOf("|DateArea"));
                var range = valuePart.Split(',');
                if (range.Length > 1)
                {
                    var b = range[0].Replace("'", "''");
                    var e = range[1].Replace("'", "''");
                    text += $" AND (isnull({col},'2000-1-1')>='{b}' and isnull({col},'2000-1-1')<='{e}')";
                }
            }
            else if (values.Length > 1)
            {
                text += " AND( ";
                for (var n = 0; n < values.Length; n++)
                {
                    var v = values[n].Replace("'", "''");
                    text += n < values.Length - 1
                        ? $" charindex(',{v},',','+cast({fieldPart} as nvarchar)+',')>0 or"
                        : $" charindex(',{v},',','+cast({fieldPart} as nvarchar)+',')>0)";
                }
            }
            else
            {
                var v = values[0].Replace("'", "''");
                text += $" AND charindex(',{v},',','+cast({fieldPart} as nvarchar)+',')>0";
            }
        }
        return text;
    }
}
