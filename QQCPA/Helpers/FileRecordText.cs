using System.IO;

namespace QQCPA.Helpers;

/// <summary>File_Management 两个「由文件名派生」的短列的取值规则：FileType=扩展名（不含点）、
/// Keyword=去扩展名的文件名。
///
/// 两列都比现实中的文件名窄，写入前必须过这里，否则 SQL Server 抛 8152「字符串或二进制数据
/// 将被截断」，整批上传在写记录那一步中断：
///   * FileType nvarchar(10)（sys.columns.max_length=20 是**字节**数，别当字符数读）；
///   * Keyword  nvarchar(50)（max_length=100）。
/// 实测用户上传的 AnimeProductionStudio 文件夹：.dockerignore 与两个 .editorconfig 的扩展名是
/// 12 字符，AnimeProductionStudio.MvcApplicationPartsAssemblyInfo.{cache,cs} 去扩展名后是 53
/// 字符——5 个文件各自都会炸，只是 .dockerignore 排在最前面先炸而已。
///
/// 截断只影响记录里的「类型」列与按关键字搜索；图标映射（FileIconHelper）直接读文件名，
/// 不受影响。若要保真，正路是把这两列加宽（见交付说明），本类作为边界护栏保留。</summary>
public static class FileRecordText
{
    /// <summary>File_Management.FileType 的列容量（字符数）。</summary>
    public const int FileTypeMaxLength = 10;

    /// <summary>File_Management.Keyword 的列容量（字符数）。</summary>
    public const int KeywordMaxLength = 50;

    /// <summary>文件名 → 扩展名（不含点），超列容量截断。无扩展名返回空串。</summary>
    public static string FileTypeOf(string fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return string.Empty;
        var ext = (Path.GetExtension(fileName) ?? string.Empty).TrimStart('.');
        return Clamp(ext, FileTypeMaxLength);
    }

    /// <summary>文件名 → 去扩展名的文件名（关键字），超列容量截断。</summary>
    public static string KeywordOf(string fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return string.Empty;
        return Clamp(Path.GetFileNameWithoutExtension(fileName) ?? string.Empty, KeywordMaxLength);
    }

    /// <summary>把任意用户输入/派生文本收敛到指定列容量内。</summary>
    public static string Clamp(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        return value.Length > maxLength ? value[..maxLength] : value;
    }
}
