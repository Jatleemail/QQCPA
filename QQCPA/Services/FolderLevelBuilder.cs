using System;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

/// <summary>当前层的一个条目：子文件夹（子树聚合）或文件（spec 2026-09-16 §8）。</summary>
public sealed record FolderLevelEntry(
    string Name, bool IsFolder, long Size, int FileCount, DateTime? Mtime, string RelativePath);

/// <summary>把服务端的「递归文件清单」折叠成「当前层」的文件夹 + 文件（资源管理器式下钻的核心）。
/// 2026-10-21 起项目文件域同时返回目录项：空文件夹也能显示（报告/修改文件夹先建目录、后上传）。
/// 无目录项的旧调用（聊天/知识库）行为不变。</summary>
public static class FolderLevelBuilder
{
    public static IReadOnlyList<FolderLevelEntry> Build(IReadOnlyList<ChatFolderFileItem> files, string prefix) =>
        Build(files, Array.Empty<ChatFolderDirItem>(), prefix);

    /// <summary>带目录项的版本：服务端把空目录也放进清单后，当前层要能显示它们。
    /// 目录项与文件推导出的文件夹按首段合并，不重复；目录自身的 mtime 只作为空文件夹的时间。</summary>
    public static IReadOnlyList<FolderLevelEntry> Build(
        IReadOnlyList<ChatFolderFileItem> files,
        IReadOnlyList<ChatFolderDirItem> directories,
        string prefix)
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

        foreach (var d in directories ?? Array.Empty<ChatFolderDirItem>())
        {
            var p = (d.Path ?? "").Replace('\\', '/');
            if (pref.Length > 0 && !p.StartsWith(pref + "/", StringComparison.OrdinalIgnoreCase))
                continue;
            if (p.Length < prefixLen) continue;
            var rest = p.Substring(prefixLen).Trim('/');
            if (rest.Length == 0) continue;
            var slash = rest.IndexOf('/');
            var seg = slash < 0 ? rest : rest.Substring(0, slash);
            if (seg.Length == 0) continue;

            if (!folders.TryGetValue(seg, out var agg))
                folders[seg] = (0, 0, d.Mtime);   // 空目录：0 个文件，时间取目录自身
            else if (agg.Mtime is null && d.Mtime is not null)
                folders[seg] = (agg.Size, agg.Count, d.Mtime);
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
