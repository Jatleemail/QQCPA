using QQCPA.Helpers;
using System;
using System.Windows.Media;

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
    /// <summary>可空：文件夹行来自 Sys_FileDictionary，库里有 12 行 CreateTime 为空
    /// （非空的话网格会把它们画成 0001/1/1）。文件行总是有值。</summary>
    public DateTime? CreateTime { get; set; }
    public string UploaderName { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public string Keyword { get; set; } = string.Empty;

    /// <summary>这一行是文件夹（来自 Sys_FileDictionary 的子节点）而不是文件。默认 false，
    /// 所以搜索页/文件管理页那些只喂文件行的用法不受影响。</summary>
    public bool IsFolder { get; set; }

    /// <summary>文件夹行对应的字典节点 ID；文件行为 0。</summary>
    public int FolderId { get; set; }

    /// <summary>列表图标：文件夹给 folder.png，文件按扩展名（映射与图标文件同老系统，见 FileIconHelper）。</summary>
    public ImageSource IconSource =>
        IsFolder ? FileIconHelper.FolderIcon() : FileIconHelper.IconOf(Name);

    public static string FormatSize(int? bytes)
    {
        if (bytes == null || bytes <= 0) return "0 KB";
        double b = bytes.Value;
        if (b < 1024) return $"{b:0} B";
        if (b < 1024 * 1024) return $"{b / 1024:0.#} KB";
        return $"{b / (1024 * 1024):0.##} MB";
    }
}
