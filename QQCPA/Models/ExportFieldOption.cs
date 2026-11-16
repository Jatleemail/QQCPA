using System;

namespace QQCPA.Models;

/// <summary>
/// 通用导出字段选项。Key 为调用方使用的稳定字段标识（导出时按它取列/取值），
/// Header 为勾选对话框中显示的标题；IsRequired 表示锁定必选（置灰不可取消，
/// 例如绩效批次回导格式要求必须存在的列）。
/// </summary>
public sealed class ExportFieldOption
{
    /// <summary>字段标识（调用方据此映射导出列/取值委托）</summary>
    public string Key { get; set; }

    /// <summary>界面显示标题</summary>
    public string Header { get; set; }

    /// <summary>是否锁定必选（默认 false）</summary>
    public bool IsRequired { get; set; }

    public ExportFieldOption()
    {
        Key = string.Empty;
        Header = string.Empty;
    }

    public ExportFieldOption(string key, string header, bool isRequired = false)
    {
        Key = key ?? throw new ArgumentNullException(nameof(key));
        Header = header ?? string.Empty;
        IsRequired = isRequired;
    }
}
