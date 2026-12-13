namespace QQCPA.FileServer;

/// <summary>四个本机数据根（与 FileServer 的 storage.json 配置一一对应）。</summary>
public sealed record StorageRoots(
    string ChatRoot,
    string ProjectFilesRoot,
    string KnowledgeRoot,
    string LegacyRoot);

/// <summary>
/// 逻辑键（COS 风格，含 `QQCPA/` 前缀）→ 本机绝对路径的唯一映射。
/// 与 FileServer 的读取布局严格一致：ProjectFiles/Chat/Legacy 去掉域段，
/// Knowledge/MyFiles/Customer/Finance/Personnel 去掉 `QQCPA/` 后落在知识库根。
/// </summary>
public static class StoragePaths
{
    public const string Prefix = "QQCPA";

    private static readonly HashSet<string> KnowledgeDomains = new(StringComparer.Ordinal)
    {
        "Knowledge", "MyFiles", "Customer", "Finance", "Personnel"
    };

    public static bool TryToLocalPath(string logicalKey, StorageRoots roots, out string path)
    {
        path = string.Empty;
        if (string.IsNullOrWhiteSpace(logicalKey)) return false;

        var raw = logicalKey.Replace('\\', '/');
        if (raw.Contains('\0')) return false;

        var parts = raw.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return false;
        if (!string.Equals(parts[0], Prefix, StringComparison.Ordinal)) return false;
        if (parts.Any(p => p is "." or "..")) return false;
        // 盘符/ADS：Path.Combine 会把 "C:" 当绝对段而丢弃根前缀。
        if (parts.Any(p => p.Contains(':'))) return false;

        var domain = parts[1];
        string root;
        string[] rest;
        if (string.Equals(domain, "ProjectFiles", StringComparison.Ordinal))
        {
            root = roots.ProjectFilesRoot;
            rest = parts[2..];
        }
        else if (string.Equals(domain, "Chat", StringComparison.Ordinal))
        {
            root = roots.ChatRoot;
            rest = parts[2..];
        }
        else if (string.Equals(domain, "Legacy", StringComparison.Ordinal))
        {
            root = roots.LegacyRoot;
            rest = parts[2..];
        }
        else if (KnowledgeDomains.Contains(domain))
        {
            root = roots.KnowledgeRoot;
            rest = parts[1..];
        }
        else
        {
            return false;
        }

        if (rest.Length == 0) return false;

        var fullRoot = Path.GetFullPath(root);
        var candidate = Path.GetFullPath(Path.Combine(new[] { fullRoot }.Concat(rest).ToArray()));
        if (!candidate.Equals(fullRoot, StringComparison.OrdinalIgnoreCase) &&
            !candidate.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return false;

        path = candidate;
        return true;
    }

    public static string ToLocalPath(string logicalKey, StorageRoots roots)
        => TryToLocalPath(logicalKey, roots, out var path)
            ? path
            : throw new ArgumentException($"无法映射逻辑键到本地根: {logicalKey}", nameof(logicalKey));
}
