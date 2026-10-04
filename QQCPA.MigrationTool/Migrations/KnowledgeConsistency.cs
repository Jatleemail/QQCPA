using Microsoft.Data.SqlClient;

namespace QQCPA.MigrationTool;

public sealed record KnowledgeConsistencyReport(
    int RecordsMissingFile, int FilesMissingRecord,
    IReadOnlyList<string> MissingFiles, IReadOnlyList<string> UnrecordedFiles);

/// <summary>知识库 File_Management 记录 ↔ 物理文件 的双向一致性（spec 2026-10-04 §4）。
/// 归一化：分隔符统一 /、目录与文件名忽略大小写；目录尾 / 去除。</summary>
public static class KnowledgeConsistency
{
    public static List<(string Name, string Path)> FetchRecords(string connString)
    {
        var result = new List<(string, string)>();
        using var conn = new SqlConnection(connString);
        conn.Open();
        using var cmd = new SqlCommand(
            "SELECT Name, Path FROM File_Management WHERE Path IS NOT NULL AND Path <> ''", conn);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var path = (reader.GetString(1) ?? "");
            if (!path.StartsWith("/Knowledge", StringComparison.OrdinalIgnoreCase) &&
                !path.StartsWith("\\Knowledge", StringComparison.OrdinalIgnoreCase))
                continue;
            result.Add((reader.GetString(0) ?? "", path));
        }
        return result;
    }

    public static KnowledgeConsistencyReport Check(IEnumerable<(string Name, string Path)> records, string knowledgeRoot)
    {
        var recorded = new HashSet<(string Dir, string Name)>();
        foreach (var (name, path) in records)
        {
            var dir = path.Replace('\\', '/').TrimEnd('/').TrimStart('/').ToLowerInvariant();
            recorded.Add((dir, (name ?? "").ToLowerInvariant()));
        }

        var missingFiles = new List<string>();
        foreach (var (name, path) in records)
        {
            var dir = path.Replace('\\', '/').TrimEnd('/').TrimStart('/');
            var full = Path.Combine(knowledgeRoot, dir.Replace('/', Path.DirectorySeparatorChar), name);
            if (!File.Exists(full))
                missingFiles.Add(name);   // 测试规格 TC-KC-01：MissingFiles 存记录名（目录可由 DB 记录反查）
        }

        var unrecorded = new List<string>();
        var knowledgeDir = Path.Combine(knowledgeRoot, "Knowledge");
        if (Directory.Exists(knowledgeDir))
        {
            foreach (var f in Directory.EnumerateFiles(knowledgeDir, "*", new EnumerationOptions
                     {
                         RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.None
                     }))
            {
                var rel = Path.GetRelativePath(knowledgeRoot, f).Replace('\\', '/').TrimStart('/');
                var lastSlash = rel.LastIndexOf('/');
                var dir = lastSlash < 0 ? "" : rel[..lastSlash];
                var name = lastSlash < 0 ? rel : rel[(lastSlash + 1)..];
                if (!recorded.Contains((dir.ToLowerInvariant(), name.ToLowerInvariant())))
                    unrecorded.Add(rel);
            }
        }

        return new KnowledgeConsistencyReport(missingFiles.Count, unrecorded.Count, missingFiles, unrecorded);
    }
}
