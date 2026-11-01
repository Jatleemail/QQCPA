using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QQCPA.Controls;
using QQCPA.Helpers;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// Ctrl+V 粘贴上传：剪贴板解析 + 两个面板的接管判定。
///
/// 不依赖 FileServer / 后端会话：面板未加载项目时 UploadPathsAsync 本来就早退，
/// 这里钉的是「读不读剪贴板、接不接管这次粘贴、临时图片怎么落盘与清理」。
/// 真实的焦点路由（PreviewKeyDown 从子控件隧道到面板）无法在本机合成按键，与拖拽上传同一处境。
/// </summary>
public sealed class ClipboardUploadPasteTests
{
    [Fact(DisplayName = "TC-PASTE-01 剪贴板只有文本：不接管，留给输入框正常粘贴")]
    public void TextOnly_NotHandled()
    {
        var (handled, pathCount, tempCount) = RunOnSta(() =>
        {
            SetClipboard(() => Clipboard.SetText("一段纯文本"));
            var ok = ClipboardUploadHelper.TryReadClipboard(out var paths, out var temps);
            return (ok, paths.Count, temps.Count);
        });

        Assert.False(handled);
        Assert.Equal(0, pathCount);
        Assert.Equal(0, tempCount);
    }

    [Fact(DisplayName = "TC-PASTE-02 剪贴板是资源管理器文件：原样返回路径，不产生临时文件")]
    public void FileDrop_ReturnsPaths()
    {
        var file = Path.Combine(Path.GetTempPath(), "paste-probe-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(file, "probe");
        try
        {
            var (handled, paths, temps) = RunOnSta(() =>
            {
                SetClipboard(() => Clipboard.SetFileDropList(new StringCollection { file }));
                var ok = ClipboardUploadHelper.TryReadClipboard(out var p, out var t);
                return (ok, p, t);
            });

            Assert.True(handled);
            Assert.Equal(new[] { file }, paths);
            Assert.Empty(temps);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact(DisplayName = "TC-PASTE-03 剪贴板是图片：落成临时 PNG，上传后可清理")]
    public void Image_SavesPngTemp()
    {
        var (handled, temps, signature, existedBeforeCleanup, existedAfterCleanup) = RunOnSta(() =>
        {
            SetClipboard(() => Clipboard.SetImage(MakeBitmap()));
            var ok = ClipboardUploadHelper.TryReadClipboard(out _, out var t);
            var sig = t.Count == 1 ? ReadSignature(t[0]) : Array.Empty<byte>();
            var before = t.Count == 1 && File.Exists(t[0]);
            ClipboardUploadHelper.DeleteTemps(t);
            var after = t.Count == 1 && File.Exists(t[0]);
            return (ok, t, sig, before, after);
        });

        Assert.True(handled);
        Assert.Single(temps);
        Assert.EndsWith(".png", temps[0], StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("粘贴图片_", Path.GetFileName(temps[0]));
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, signature);   // PNG 魔数
        Assert.True(existedBeforeCleanup, "临时图片应真实落盘后再上传");
        Assert.False(existedAfterCleanup, "上传结束（成功或失败）都要删掉临时图片");
    }

    [Fact(DisplayName = "TC-PASTE-04 文件管理面板：文本不接管、文件/图片接管")]
    public void FilePanel_PasteDecision()
    {
        var (textHandled, dropHandled, imageHandled, imageTempGone) = RunOnSta(() =>
        {
            var panel = new ProjectFilePanel();

            SetClipboard(() => Clipboard.SetText("纯文本"));
            var text = panel.PasteFromClipboardForTestAsync().GetAwaiter().GetResult();

            var file = Path.Combine(Path.GetTempPath(), "paste-probe-" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(file, "probe");
            try
            {
                SetClipboard(() => Clipboard.SetFileDropList(new StringCollection { file }));
                var drop = panel.PasteFromClipboardForTestAsync().GetAwaiter().GetResult();

                // 粘贴图片时顺带记录临时文件：面板返回后应已清理（未加载项目 → 上传早退，仍走 finally）
                var tempDir = Path.Combine(Path.GetTempPath(), "QQCPA", "paste");
                var before = Directory.Exists(tempDir)
                    ? new HashSet<string>(Directory.GetFiles(tempDir))
                    : new HashSet<string>();
                SetClipboard(() => Clipboard.SetImage(MakeBitmap()));
                var image = panel.PasteFromClipboardForTestAsync().GetAwaiter().GetResult();
                var after = Directory.Exists(tempDir)
                    ? Directory.GetFiles(tempDir)
                    : Array.Empty<string>();
                var leaked = new List<string>();
                foreach (var f in after)
                    if (!before.Contains(f)) leaked.Add(f);

                return (text, drop, image, leaked.Count == 0);
            }
            finally
            {
                File.Delete(file);
            }
        });

        Assert.False(textHandled, "纯文本必须留给系统默认粘贴（群聊输入框里 Ctrl+V 打字）");
        Assert.True(dropHandled);
        Assert.True(imageHandled);
        Assert.True(imageTempGone, "面板处理完粘贴图片后不应把临时 PNG 留在临时目录");
    }

    [Fact(DisplayName = "TC-PASTE-05 群聊面板：文本不接管、文件/图片接管")]
    public void ChatPanel_PasteDecision()
    {
        var (textHandled, dropHandled, imageHandled) = RunOnSta(() =>
        {
            var panel = new ProjectChatPanel();

            SetClipboard(() => Clipboard.SetText("纯文本"));
            var text = panel.PasteFromClipboardForTestAsync().GetAwaiter().GetResult();

            var file = Path.Combine(Path.GetTempPath(), "paste-probe-" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(file, "probe");
            try
            {
                SetClipboard(() => Clipboard.SetFileDropList(new StringCollection { file }));
                var drop = panel.PasteFromClipboardForTestAsync().GetAwaiter().GetResult();

                SetClipboard(() => Clipboard.SetImage(MakeBitmap()));
                var image = panel.PasteFromClipboardForTestAsync().GetAwaiter().GetResult();
                return (text, drop, image);
            }
            finally
            {
                File.Delete(file);
            }
        });

        Assert.False(textHandled);
        Assert.True(dropHandled);
        Assert.True(imageHandled);
    }

    // ---------- helpers ----------

    private static BitmapSource MakeBitmap()
    {
        var pixels = new byte[] { 0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255, 255, 255, 255, 255 };
        return BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, pixels, 8);
    }

    private static byte[] ReadSignature(string path)
    {
        using var fs = File.OpenRead(path);
        var buf = new byte[4];
        return fs.Read(buf, 0, 4) == 4 ? buf : Array.Empty<byte>();
    }

    /// <summary>剪贴板被其他进程短暂占用时重试，避免用例随机红。</summary>
    private static void SetClipboard(Action set)
    {
        for (var i = 0; ; i++)
        {
            try { set(); return; }
            catch when (i < 9) { Thread.Sleep(50); }
        }
    }

    private static T RunOnSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { result = action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(TimeSpan.FromSeconds(60));
        if (error != null)
            throw new InvalidOperationException("STA 线程执行失败：" + error.Message, error);
        return result;
    }
}
