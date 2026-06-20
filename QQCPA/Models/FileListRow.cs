using System;

namespace QQCPA.Models;

/// <summary>
/// 文件列表展示用 DTO（内存投影，非 EF 映射）。
/// 在加载时 join Sys_User 取上传人姓名，并格式化大小/时间供 GridControl 直接绑定。
/// </summary>
public class FileListRow
{
    public int FileId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string FileType { get; set; } = string.Empty;
    public int? FileSize { get; set; }
    public string FileSizeText { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
    public string UploaderName { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public string Keyword { get; set; } = string.Empty;

    public static string FormatSize(int? bytes)
    {
        if (bytes == null || bytes <= 0) return "0 KB";
        double b = bytes.Value;
        if (b < 1024) return $"{b:0} B";
        if (b < 1024 * 1024) return $"{b / 1024:0.#} KB";
        return $"{b / (1024 * 1024):0.##} MB";
    }
}
