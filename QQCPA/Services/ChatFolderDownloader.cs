using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace QQCPA.Services;

/// <summary>文件夹下载进度快照。</summary>
public sealed record FolderDownloadProgress(int DoneFiles, int TotalFiles, long DoneBytes, long TotalBytes)
{
    /// <summary>百分比。总字节为 0（空文件夹或零字节文件）时退化为按文件数计，两者皆零则为 100。</summary>
    public int Percent => TotalBytes > 0
        ? (int)(DoneBytes * 100 / TotalBytes)
        : (TotalFiles == 0 ? 100 : DoneFiles * 100 / TotalFiles);
}

/// <summary>文件夹下载结果汇总。FailedPaths 为服务端相对路径，含清单里被拒绝的非法路径。</summary>
public sealed record FolderDownloadResult(
    int TotalFiles, int Downloaded, int Skipped, long TotalBytes, IReadOnlyList<string> FailedPaths);

/// <summary>
/// 把服务端一个文件夹（按前缀标识）整体下载到本地目录，支持断点续传。
///
/// 「哪些文件已完成」不落库、不累加，每轮从目标目录派生：长度与清单一致的文件直接跳过，
/// 半截文件走 <c>.part</c> + Range 续传。因此取消、断网、关掉应用之后再点一次下载，
/// 选同一个目标目录即自动续上——与上传侧的「派生而非累加」是同一套哲学。
///
/// 目标目录下要么没有该文件、要么是完整文件：半截内容只存在于 <c>.part</c>，
/// 校验长度无误后才原子改名就位。
/// </summary>
public class ChatFolderDownloader
{
    /// <summary>半截文件的临时后缀。与最终文件区分开，使「存在即可信」成立。</summary>
    public const string PartSuffix = ".part";

    private readonly ChatFileService _file;

    public ChatFolderDownloader(ChatFileService file) => _file = file;

    /// <summary>正在下载的 (目标目录, 前缀) 集合。面板每次导航都会重建，同一目标目录
    /// 可能被先后两个面板各点一次；两个 run 同时写同一个 .part 会写出坏文件，
    /// 故这个不变式由下载器而非面板守住。</summary>
    private static readonly ConcurrentDictionary<string, byte> InFlight = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>下载整个文件夹。targetRoot 为最终容器目录（前缀会被剥掉），
    /// 例如 targetRoot=D:\下载\Photos、清单路径=Photos/a/b.png → D:\下载\Photos\a\b.png。</summary>
    public async Task<FolderDownloadResult> RunAsync(int projectId, string prefix, string targetRoot,
        IProgress<FolderDownloadProgress>? progress = null, CancellationToken ct = default)
    {
        var key = InFlightKey(targetRoot, prefix);
        if (!InFlight.TryAdd(key, 0))
            throw new InvalidOperationException($"该文件夹已在下载到「{targetRoot}」，请等它结束或先取消");

        try
        {
            return await RunCoreAsync(projectId, prefix, targetRoot, progress, ct);
        }
        finally
        {
            InFlight.TryRemove(key, out _);
        }
    }

    private static string InFlightKey(string targetRoot, string prefix)
    {
        string root;
        try { root = Path.GetFullPath(targetRoot); }
        catch (Exception) { root = targetRoot ?? ""; }
        return root + "|" + (prefix ?? "");
    }

    private async Task<FolderDownloadResult> RunCoreAsync(int projectId, string prefix, string targetRoot,
        IProgress<FolderDownloadProgress>? progress, CancellationToken ct)
    {
        var listing = await _file.ListFolderFilesAsync(projectId, prefix, ct);
        var totalFiles = listing.Files.Count;
        var totalBytes = listing.Files.Sum(f => f.Size);

        var failed = new List<string>();
        var downloaded = 0;
        var skipped = 0;
        var doneBytes = 0L;
        var doneFiles = 0;

        progress?.Report(new FolderDownloadProgress(0, totalFiles, 0, totalBytes));

        foreach (var f in listing.Files)
        {
            ct.ThrowIfCancellationRequested();

            var local = ResolveLocalPath(targetRoot, prefix, f.Path);
            if (local is null) { failed.Add(f.Path); continue; }

            try
            {
                // 「已完成」由目标目录派生：长度与清单一致即跳过，不发一个字节的请求
                if (File.Exists(local) && new FileInfo(local).Length == f.Size)
                {
                    skipped++;
                    doneFiles++;
                    doneBytes += f.Size;
                    progress?.Report(new FolderDownloadProgress(doneFiles, totalFiles, doneBytes, totalBytes));
                    continue;
                }

                var dir = Path.GetDirectoryName(local);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                var part = local + PartSuffix;
                var n = await _file.DownloadToFileAsync(projectId, f.Path, part, null, ct);

                if (n != f.Size)
                {
                    // 长度对不上（清单生成后服务端文件被换过）——别把错的推上位，
                    // 删掉半截图让下次从头来，否则会永远卡在这个不匹配上
                    TryDelete(part);
                    failed.Add(f.Path);
                    continue;
                }

                File.Move(part, local, overwrite: true);
                downloaded++;
                doneFiles++;
                doneBytes += f.Size;
                progress?.Report(new FolderDownloadProgress(doneFiles, totalFiles, doneBytes, totalBytes));
            }
            catch (OperationCanceledException)
            {
                throw; // 取消要能立刻中断，不能被 fail-forward 吞掉
            }
            catch (Exception)
            {
                // fail-forward：一个坏文件不卡死整个文件夹（与上传侧同策略）
                failed.Add(f.Path);
            }
        }

        return new FolderDownloadResult(totalFiles, downloaded, skipped, totalBytes, failed);
    }

    /// <summary>把服务端相对路径解析为 targetRoot 下的本地绝对路径，非法或越界返回 null。
    /// 清单已由服务端 sanitize 过，但本机落盘不能把安全托付给对端，这里独立再判一次。</summary>
    public static string? ResolveLocalPath(string targetRoot, string prefix, string relPath)
    {
        if (string.IsNullOrWhiteSpace(targetRoot) || string.IsNullOrWhiteSpace(relPath)) return null;

        var norm = relPath.Replace('\\', '/');
        var pref = (prefix ?? "").Replace('\\', '/').Trim('/');
        if (pref.Length > 0)
        {
            if (!norm.StartsWith(pref + "/", StringComparison.OrdinalIgnoreCase)) return null;
            norm = norm.Substring(pref.Length + 1);
        }

        var parts = norm.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;

        foreach (var p in parts)
        {
            if (p is "." or "..") return null;
            if (p.Contains('\0')) return null;
            // 首段以盘符开头时 Path.Combine 会丢弃根前缀，直接造成越界写
            if (p.Length >= 2 && char.IsAsciiLetter(p[0]) && p[1] == ':') return null;
        }

        try
        {
            var root = Path.GetFullPath(targetRoot);
            var full = Path.GetFullPath(Path.Combine(new[] { root }.Concat(parts).ToArray()));
            var rootWithSep = root.EndsWith(Path.DirectorySeparatorChar) || root.EndsWith(Path.AltDirectorySeparatorChar)
                ? root
                : root + Path.DirectorySeparatorChar;

            // 兜底：解析结果必须仍在 targetRoot 之下
            return full.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase) ? full : null;
        }
        catch (Exception)
        {
            return null; // 非法字符等一律拒绝，不外泄异常
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { }
    }
}
