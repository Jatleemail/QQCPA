namespace QQCPA.CosMigrator;

/// <summary>老库对账来源表名（CSV 的 DbRef 列取值）。</summary>
public static class DbRecordTypes
{
    public const string FileManagement = "File_Management";
    public const string MessageBoard = "Sys_MessageBoard";
    public const string ModifyReportLog = "Proj_ModifyReportLog";
}

/// <summary>源键 → 老库引用类型集合的纯内存索引（逐对象 CSV 的 DbRef 列）。
/// 只在加载阶段写入，之后并发只读。</summary>
public sealed class DbReferenceIndex
{
    public const string None = "none";

    private readonly Dictionary<string, SortedSet<string>> _refs = new(StringComparer.Ordinal);

    public int KeyCount => _refs.Count;

    public void Add(string? sourceKey, string recordType)
    {
        if (string.IsNullOrEmpty(sourceKey) || string.IsNullOrEmpty(recordType)) return;
        if (!_refs.TryGetValue(sourceKey, out var types))
            _refs[sourceKey] = types = new SortedSet<string>(StringComparer.Ordinal);
        types.Add(recordType);
    }

    /// <summary>返回用 '+' 连接的记录类型（稳定排序）；未被任何记录引用返回 "none"。</summary>
    public string Describe(string? sourceKey)
    {
        if (string.IsNullOrEmpty(sourceKey) || !_refs.TryGetValue(sourceKey, out var types))
            return None;
        return string.Join('+', types);
    }
}

/// <summary>老库路径 → COS 相对键的纯归一化规则（对账与 DbRef 索引共用同一套）。</summary>
public static class DbPathRules
{
    /// <summary>去首尾空白/斜杠，并把重复斜杠折叠为单个（已知 FileID 300 的 Path 含 //）。</summary>
    public static string Normalize(string? raw)
    {
        var rel = (raw ?? string.Empty).Trim().Trim('/');
        while (rel.Contains("//", StringComparison.Ordinal))
            rel = rel.Replace("//", "/", StringComparison.Ordinal);
        return rel;
    }

    /// <summary>File_Management 的期望相对路径：优先 Path + "/" + Name，Path 为空时用 FullPath。
    /// 两者都空返回 null（unmappable）。</summary>
    public static string? FileManagementRelativePath(string? path, string? fullPath, string? name)
    {
        var dir = Normalize(path);
        var fileName = (name ?? string.Empty).Trim();

        if (dir.Length > 0)
            return Normalize(fileName.Length == 0 ? dir : $"{dir}/{fileName}");

        var fallback = Normalize(fullPath);
        return fallback.Length == 0 ? null : fallback;
    }

    /// <summary>
    /// DB 路径在新系统运行期的逻辑键（相对 `QQCPA/`，不含前缀）。
    /// 新系统自建记录（/MyFiles、/Customer 等）按运行期根原样；老消息/系统分支仍在 Legacy。
    /// 返回 null 表示没有独立的运行期键（调用方只查导入映射键，如 Project/Project）。
    /// </summary>
    public static string? RuntimeLogicalKey(string? relativePath)
    {
        var rel = Normalize(relativePath);
        if (rel.Length == 0) return null;

        if (StartsWith(rel, "Knowledge/") || StartsWith(rel, "MyFiles/") ||
            StartsWith(rel, "Customer/") || StartsWith(rel, "Finance/") ||
            StartsWith(rel, "Personnel/"))
            return rel;

        if (StartsWith(rel, "BBS/") || StartsWith(rel, "Personal/") ||
            StartsWith(rel, "PersonalManagement/") || StartsWith(rel, "System/") ||
            StartsWith(rel, "ImportExcel/"))
            return "Legacy/" + rel;

        return null;
    }

    private static bool StartsWith(string value, string prefix)
        => value.StartsWith(prefix, StringComparison.Ordinal);
}
