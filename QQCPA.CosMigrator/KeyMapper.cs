using System.Globalization;
using QQCPA.MigrationTool;

namespace QQCPA.CosMigrator;

/// <summary>迁移落点：目标键 + 分类。DestKey 为 null 表示不拷贝（report-only）。</summary>
public sealed record MigrationTarget(string? DestKey, string Status);

/// <summary>
/// 老 COS 键 → 新 COS 键的纯映射规则（不触网、不查库；DB 查询以委托注入）。
///
/// 源键去掉 sourcePrefix 后的相对路径 rel：
/// <list type="bullet">
/// <item>rel 为空（前缀本身/目录标记）或不含 '/' → 散置根对象：默认 report-only，includeRoot 时 → Legacy/_root/{name}</item>
/// <item>Project/Project/{category}/{id}/...：id 非数字或解析器未命中 → ProjectFiles/_orphan/{category}/{原始目录名}/...；
///       命中 → ProjectFiles/{项目ID}/历史文件/{中文分类}/...</item>
/// <item>Knowledge/... → destPrefix/{rel}</item>
/// <item>其余 → destPrefix/Legacy/{rel}</item>
/// </list>
/// </summary>
public static class KeyMapper
{
    public const string CopiedTarget = "copied-target";
    public const string OrphanTarget = "orphan-target";
    public const string LegacyTarget = "legacy-target";
    public const string ReportOnly = "report-only";

    public const string ProjectFilesRoot = "ProjectFiles";
    public const string OrphanFolder = "_orphan";
    public const string RootFolder = "_root";
    public const string ProjectBranch = "Project/Project/";
    public const string KnowledgeBranch = "Knowledge/";

    public static MigrationTarget? Map(string sourcePrefix, string destPrefix, string sourceKey,
        Func<int, bool> projectExists,
        Func<int, int?> reportToProject,
        Func<int, int?> signReportToReport,
        bool includeRoot = false)
    {
        var prefix = (sourcePrefix ?? string.Empty).TrimEnd('/');
        var dest = (destPrefix ?? string.Empty).TrimEnd('/');

        // 前缀本身 / 前缀标记对象（.../Upload/）/ 空键：无可拷贝内容
        if (string.IsNullOrEmpty(sourceKey) || prefix.Length == 0) return Report();

        string rel;
        if (string.Equals(sourceKey, prefix, StringComparison.Ordinal))
            rel = string.Empty;
        else if (sourceKey.StartsWith(prefix + "/", StringComparison.Ordinal))
            rel = sourceKey[(prefix.Length + 1)..];
        else
            return Report(); // 前缀之外（防御）

        if (rel.Length == 0) return Report();

        // 散置根对象：rel 不含 '/'（含 Upload/ 下的直接文件）
        if (!rel.Contains('/'))
            return includeRoot
                ? new MigrationTarget($"{dest}/Legacy/{RootFolder}/{rel}", LegacyTarget)
                : Report();

        if (rel.StartsWith(ProjectBranch, StringComparison.Ordinal))
        {
            var rest = rel[ProjectBranch.Length..];
            var parts = rest.Split('/');
            // 至少要有 {category}/{id} 两段；否则按普通 Legacy 兜底
            if (parts.Length >= 2 && parts[0].Length > 0 && parts[1].Length > 0)
            {
                var category = parts[0];
                var rawId = parts[1];
                var tail = parts.Length > 2 ? string.Join('/', parts[2..]) : string.Empty;
                var projectFiles = $"{dest}/{ProjectFilesRoot}";

                if (!int.TryParse(rawId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                    return new MigrationTarget(Join(projectFiles, OrphanFolder, category, rawId, tail), OrphanTarget);

                var target = ProjectPathResolver.Resolve(category, id,
                    projectExists, reportToProject, signReportToReport);

                // orphan 落点保留原始目录名（与 QQCPA.MigrationTool 的 Verifier 一致，前导零不归一化）
                return target is null
                    ? new MigrationTarget(Join(projectFiles, OrphanFolder, category, rawId, tail), OrphanTarget)
                    : new MigrationTarget(Join(projectFiles, target.RelativePath, tail), CopiedTarget);
            }
        }

        if (rel.StartsWith(KnowledgeBranch, StringComparison.Ordinal))
            return new MigrationTarget($"{dest}/{rel}", CopiedTarget);

        return new MigrationTarget($"{dest}/Legacy/{rel}", LegacyTarget);
    }

    private static MigrationTarget Report() => new(null, ReportOnly);

    /// <summary>拼接非空段，避免出现双斜杠；tail 为空时不追加尾部斜杠。</summary>
    private static string Join(params string[] segments)
        => string.Join('/', segments.Where(s => !string.IsNullOrEmpty(s)));
}
