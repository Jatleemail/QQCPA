using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace QQCPA.Helpers;

/// <summary>
/// Ctrl+V 粘贴上传的剪贴板读取（文件管理 / 群聊两个面板共用）。
///
/// 只认两类内容：资源管理器复制的文件/文件夹（FileDrop）与图片。纯文本**不接管**——
/// 群聊输入框里的 Ctrl+V 必须保持系统默认粘贴。图片无法直接上传，先落成临时 PNG，
/// 由调用方在上传结束（成功或失败）后 <see cref="DeleteTemps"/>。
/// </summary>
public static class ClipboardUploadHelper
{
    /// <summary>粘贴图片的临时目录。落在这里而不是系统临时根，便于清理时一眼认出。</summary>
    public static string TempDirectory => Path.Combine(Path.GetTempPath(), "QQCPA", "paste");

    /// <summary>读取可上传的剪贴板内容。
    /// 返回 false 表示这次粘贴不归上传逻辑管（文本、空剪贴板、剪贴板被占用等）。</summary>
    public static bool TryReadClipboard(out List<string> paths, out List<string> tempFiles)
    {
        paths = new List<string>();
        tempFiles = new List<string>();
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                foreach (var p in Clipboard.GetFileDropList())
                    if (!string.IsNullOrWhiteSpace(p))
                        paths.Add(p);
                if (paths.Count > 0) return true;
            }

            if (Clipboard.ContainsImage())
            {
                var image = Clipboard.GetImage();
                if (image != null)
                {
                    var file = SavePng(image);
                    paths.Add(file);
                    tempFiles.Add(file);
                    return true;
                }
            }
        }
        catch (Exception)
        {
            // 剪贴板被其他进程锁住 / 图片解码失败：不接管，退回系统默认粘贴。
            paths.Clear();
            tempFiles.Clear();
        }
        return false;
    }

    /// <summary>删除粘贴时落盘的临时文件；失败静默（临时目录本就是可丢的）。</summary>
    public static void DeleteTemps(IEnumerable<string> tempFiles)
    {
        foreach (var file in tempFiles)
        {
            try { if (File.Exists(file)) File.Delete(file); }
            catch (Exception) { }
        }
    }

    private static string SavePng(BitmapSource image)
    {
        Directory.CreateDirectory(TempDirectory);
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
        var path = Path.Combine(TempDirectory, $"粘贴图片_{stamp}.png");
        for (var i = 1; File.Exists(path); i++)
            path = Path.Combine(TempDirectory, $"粘贴图片_{stamp}_{i}.png");

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }
}
