using QQCPA.MigrationTool;
using System;

namespace QQCPA.UITests;

/// <summary>老系统 COS 源键 → QQCPA/ 目标键的推算规则（spec 2026-11-22 COS 键布局）；
/// 纯函数，项目目录解析复用 <see cref="ProjectPathResolver"/>（DB 查询由调用方以委托注入）。
/// 输入 rel 为源键去掉前缀 "Oldsagelight/全企新系统/Upload/" 后的相对路径。</summary>
public static class MigrationKeyMapping
{
    private const string ProjectFilesRoot = "QQCPA/ProjectFiles/";

    /// <summary>返回期望目标键（QQCPA/ 前缀下）；根散置对象（rel 无目录层级）返回 null（report-only）。</summary>
    public static string? ExpectedDestKey(string rel,
        Func<int, bool> projectExists,          // 老库项目存在性
        Func<int, int?> reportToProject,        // 报告→项目
        Func<int, int?> signReportToReport)     // 签报→报告
    {
        if (string.IsNullOrEmpty(rel)) return null;

        // 散置根对象：没有 "/" 即无目录层级，不可映射（对账时单列 report-only，不算迁移失败）。
        if (rel.IndexOf('/') < 0) return null;

        var parts = rel.Split('/');

        // Project/Project/{category}/{id}/...：沿用 MigrationTool 项目迁移映射。
        // 大小写不敏感对齐旧工具（其在 Windows 文件系统上按目录名枚举）。
        if (parts.Length >= 4
            && parts[0].Equals("Project", StringComparison.OrdinalIgnoreCase)
            && parts[1].Equals("Project", StringComparison.OrdinalIgnoreCase))
        {
            var category = parts[2];
            var idText = parts[3];
            // 保留 id 目录之后的全部层级；源键若以 "/" 结尾（目录标记对象）也保留该尾斜杠。
            var tail = parts.Length > 4 ? string.Join("/", parts, 4, parts.Length - 4) : null;

            // 目录名非数字（旧工具同款判定）与解析失败同样落隔离区，保留原目录名。
            var target = int.TryParse(idText, out var id)
                ? ProjectPathResolver.Resolve(category, id, projectExists, reportToProject, signReportToReport)
                : null;
            var prefix = target is null
                ? $"{ProjectFilesRoot}_orphan/{category}/{idText}"
                : ProjectFilesRoot + target.RelativePath;   // 命中 → 项目目录/历史文件/分类

            return tail is null ? prefix : prefix + "/" + tail;
        }

        // Knowledge 分支 → 知识库根同树（QQCPA/Knowledge/...）。
        if (parts[0].Equals("Knowledge", StringComparison.OrdinalIgnoreCase))
            return "QQCPA/" + rel;

        // 其余顶层分支 → Legacy 原样暂存（QQCPA/Legacy/{rel}）。
        return "QQCPA/Legacy/" + rel;
    }
}
