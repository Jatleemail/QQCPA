namespace QQCPA.Helpers;

/// <summary>字节数 → 人类可读文本。进度区（5.7/23.1 MB）与气泡文件大小（5.7 MB）共用。</summary>
public static class SizeText
{
    public static string Format(long? bytes)
    {
        if (bytes is not long b) return "";
        if (b < 1024) return $"{b} B";
        if (b < 1024 * 1024) return $"{b / 1024.0:F1} KB";
        if (b < 1024L * 1024 * 1024) return $"{b / (1024.0 * 1024):F1} MB";
        return $"{b / (1024.0 * 1024 * 1024):F1} GB";
    }
}
