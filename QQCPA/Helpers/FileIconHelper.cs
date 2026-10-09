using System;
using System.Collections.Concurrent;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QQCPA.Helpers;

/// <summary>文件/文件夹图标：按扩展名取 QQCPA/Assets/Icons/FileIcon/ 下的 PNG。
///
/// 映射 1:1 搬自老系统 IconPathConverter.GetFileIconSource()（SageLightApplication.Lib/
/// Converters/IconPathConverter.cs），图标文件也是同一套 30 个 PNG——老系统是 Silverlight，
/// 用 ImageList/资源路径拼的；这里改为 pack URI + 缓存，视觉效果不变。
///
/// 有意不改的两处：老系统 "txt" 不在表内（只有 "text"），也不收录 cs/json/xml 等，
/// 一律回退 file.png。既然要求"与老系统一致"，就不顺手加料。</summary>
public static class FileIconHelper
{
    /// <summary>文件夹图标（老系统用扩展名 "folder" 标记文件夹行）。</summary>
    public const string FolderIconFile = "folder.png";

    /// <summary>未知扩展名的回退图标。</summary>
    public const string DefaultIconFile = "file.png";

    private static readonly ConcurrentDictionary<string, ImageSource> Cache = new();

    /// <summary>扩展名 → 图标文件名。扩展名可带点、大小写不限；空/未知回退 file.png。</summary>
    public static string IconFileOfExtension(string? extension)
    {
        var ext = (extension ?? string.Empty).Trim().TrimStart('.').ToLowerInvariant();
        return ext switch
        {
            "" => DefaultIconFile,
            "folder" => FolderIconFile,
            // Office
            "doc" or "docx" => "docx.png",
            "xls" or "xlsx" => "xlsx.png",
            "ppt" or "pptx" => "pptx.png",
            "mdb" or "mdbx" => "accdb.png",
            "pub" => "pub.png",
            "vsd" => "vsd.png",
            "pst" => "pst.png",
            "eml" => "eml.png",
            // 视频
            "avi" => "avi.png",
            "mov" => "mov.png",
            "mpeg" => "mpeg.png",
            "wmv" => "wmv.png",
            // 音频
            "midi" => "midi.png",
            "mp3" => "mp3.png",
            "wav" => "wav.png",
            "wma" => "wma.png",
            // 图片
            "bmp" => "bmp.png",
            "gif" => "gif.png",
            "jpeg" or "jpg" => "jpeg.png",
            "png" => "png.png",
            "psd" => "psd.png",
            "tiff" => "tiff.png",
            // 其他
            "fla" or "swf" => "fla.png",
            "html" or "htm" => "html.png",
            "pdf" => "pdf.png",
            "rar" => "rar.png",
            "zip" => "zip.png",
            "text" => "text.png",
            _ => DefaultIconFile,
        };
    }

    /// <summary>文件名 → 图标文件名（按扩展名）。</summary>
    public static string IconFileOf(string? fileName) =>
        IconFileOfExtension(Path.GetExtension(fileName ?? string.Empty));

    /// <summary>文件名 → 图标（带缓存，图标按 16px 显示即冻结可跨线程复用）。</summary>
    public static ImageSource IconOf(string? fileName) => Load(IconFileOf(fileName));

    /// <summary>文件夹图标。</summary>
    public static ImageSource FolderIcon() => Load(FolderIconFile);

    private static ImageSource Load(string iconFile) => Cache.GetOrAdd(iconFile, file =>
    {
        // 资源在 csproj 里是 <Resource Include="Assets\Icons\**\*.png" />，故用 pack URI
        var image = new BitmapImage(new Uri(
            $"pack://application:,,,/QQCPA;component/Assets/Icons/FileIcon/{file}", UriKind.Absolute));
        image.Freeze();
        return image;
    });
}
