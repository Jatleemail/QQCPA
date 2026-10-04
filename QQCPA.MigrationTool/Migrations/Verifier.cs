namespace QQCPA.MigrationTool;

/// <summary>迁移后校验：按 migrator 同款映射逐 idDir 比对源/目标（文件数 + 总字节），
/// 目标多出的文件（迁移后用户新上传）不算失败。返回失败分支数。</summary>
public static class Verifier
{
    public static int Run(string uploadRoot, string projectRoot, string knowledgeRoot,
        ProjectLookup lookup, TextWriter log)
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
                    if (!int.TryParse(Path.GetFileName(idDir), out var id)) { bad += Compare(idDir, Path.Combine(projectRoot, "_orphan", category, Path.GetFileName(idDir)), log) ? 0 : 1; continue; }
                    var target = ProjectPathResolver.Resolve(category, id,
                        lookup.ProjectExists, lookup.ReportToProject, lookup.SignReportToReport);
                    var dest = target is null
                        ? Path.Combine(projectRoot, "_orphan", category, id.ToString())
                        : Path.Combine(projectRoot, target.RelativePath);
                    if (!Compare(idDir, dest, log)) bad++;
                }
            }
        }

        // 知识库分支
        var kSrc = Path.Combine(uploadRoot, "Knowledge");
        if (Directory.Exists(kSrc) && !Compare(kSrc, Path.Combine(knowledgeRoot, "Knowledge"), log))
            bad++;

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
