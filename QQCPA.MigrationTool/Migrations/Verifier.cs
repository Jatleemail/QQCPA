namespace QQCPA.MigrationTool;

/// <summary>迁移后校验：按 migrator 同款映射逐 idDir 比对源/目标（文件数 + 总字节），
/// 目标多出的文件（迁移后用户新上传）不算失败。返回失败分支数。</summary>
public static class Verifier
{
    public static int Run(string uploadRoot, string projectRoot, string knowledgeRoot,
        string legacyRoot, ProjectLookup lookup, TextWriter log)
    {
        var bad = 0;

        // 项目分支
        var branch = Path.Combine(uploadRoot, "Project", "Project");
        if (Directory.Exists(branch))
        {
            foreach (var categoryDir in Directory.GetDirectories(branch))
            {
                var category = Path.GetFileName(categoryDir);
                foreach (var idDir in Directory.GetDirectories(categoryDir))
                {
                    // orphan 目标一律用原始目录名（与 ProjectMigrator 的 dirName 一致，
                    // 前导零等非规范数字目录名不能换成 id.ToString()，否则迁移落点与校验路径不一致）
                    var dirName = Path.GetFileName(idDir);
                    if (!int.TryParse(dirName, out var id)) { bad += Compare(idDir, Path.Combine(projectRoot, "_orphan", category, dirName), log) ? 0 : 1; continue; }
                    var target = ProjectPathResolver.Resolve(category, id,
                        lookup.ProjectExists, lookup.ReportToProject, lookup.SignReportToReport);
                    var dest = target is null
                        ? Path.Combine(projectRoot, "_orphan", category, dirName)
                        : Path.Combine(projectRoot, target.RelativePath);
                    if (!Compare(idDir, dest, log)) bad++;
                }
            }
        }

        // 知识库分支
        var kSrc = Path.Combine(uploadRoot, "Knowledge");
        if (Directory.Exists(kSrc) && !Compare(kSrc, Path.Combine(knowledgeRoot, "Knowledge"), log))
            bad++;

        // legacy 分支（与 LegacyMigrator 排除规则一致：Project/Knowledge 之外的顶层分支）
        if (Directory.Exists(uploadRoot))
        {
            foreach (var dir in Directory.GetDirectories(uploadRoot))
            {
                var name = Path.GetFileName(dir);
                if (name.Equals("Project", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("Knowledge", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!Compare(dir, Path.Combine(legacyRoot, name), log)) bad++;
            }
        }

        return bad;
    }

    /// <summary>源每个文件都必须在目标存在且等长；目标允许有源没有的文件。</summary>
    private static bool Compare(string src, string dst, TextWriter log)
    {
        foreach (var f in Directory.EnumerateFiles(src, "*", new EnumerationOptions
                 {
                     RecurseSubdirectories = true, IgnoreInaccessible = false, AttributesToSkip = FileAttributes.None
                 }))
        {
            var target = Path.Combine(dst, Path.GetRelativePath(src, f));
            if (!File.Exists(target) || new FileInfo(target).Length != new FileInfo(f).Length)
            {
                log?.WriteLine($"VERIFY-FAIL\t{f}\t{target}");
                return false;
            }
        }
        return true;
    }
}
