using System;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

/// <summary>当前层的一个条目：子文件夹（子树聚合）或文件（spec 2026-09-16 §8）。</summary>
public sealed record FolderLevelEntry(
    string Name, bool IsFolder, long Size, int FileCount, DateTime? Mtime, string RelativePath);

/// <summary>把服务端的「递归文件清单」折叠成「当前层」的文件夹 + 文件（资源管理器式下钻的核心）。
/// 空文件夹因此不可见：递归清单不含目录项，与聊天侧同一取舍（spec §12.3）。</summary>
public static class FolderLevelBuilder
{
    public static IReadOnlyList<FolderLevelEntry> Build(IReadOnlyList<ChatFolderFileItem> files, string prefix)
    {
        var pref = (prefix ?? "").Replace('\\', '/').Trim('/');
        var prefixLen = pref.Length == 0 ? 0 : pref.Length + 1;

        var folders = new Dictionary<string, (long Size, int Count, DateTime? Mtime)>(StringComparer.OrdinalIgnoreCase);
        var levelFiles = new List<FolderLevelEntry>();

        foreach (var f in files)
        {
            var p = f.Path.Replace('\\', '/');
            if (pref.Length > 0 && !p.StartsWith(pref + "/", StringComparison.OrdinalIgnoreCase))
                continue;   // 界外路径（服务端已按前缀过滤，防御性再判一次）
            var rest = p.Substring(prefixLen);
            var slash = rest.IndexOf('/');
            if (slash < 0)
            {
                levelFiles.Add(new FolderLevelEntry(rest, false, f.Size, 1, f.Mtime, p));
                continue;
            }
            var seg = rest.Substring(0, slash);
            folders.TryGetValue(seg, out var agg);
            folders[seg] = (agg.Size + f.Size, agg.Count + 1, Max(agg.Mtime, f.Mtime));
        }

        var foldersOut = folders.Select(kv => new FolderLevelEntry(
            kv.Key, true, kv.Value.Size, kv.Value.Count, kv.Value.Mtime,
            pref.Length == 0 ? kv.Key : pref + "/" + kv.Key));

        // 文件夹在前、名称忽略大小写升序（Explorer 默认）
        return foldersOut.Concat(levelFiles)
            .OrderBy(e => e.IsFolder ? 0 : 1)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>上传落点的相对路径拼接：根层 = 文件名；子层 = 前缀/文件名（spec §4 上传落当前目录）。</summary>
    public static string CombineRelative(string prefix, string name) =>
        string.IsNullOrEmpty(prefix) ? name : prefix + "/" + name;

    private static DateTime? Max(DateTime? a, DateTime? b) =>
        a is null ? b : b is null || a >= b ? a : b;
}
