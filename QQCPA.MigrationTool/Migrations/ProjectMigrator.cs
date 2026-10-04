namespace QQCPA.MigrationTool;

/// <summary>Upload\Project\Project\{分类}\{id}\ → ProjectFiles\{项目ID}\历史文件\{中文分类}\
/// （解析失败 → ProjectFiles\_orphan\{分类}\{id}\，spec 2026-10-04 §3）。</summary>
public static class ProjectMigrator
{
    public static CopyOutcome Run(string uploadRoot, string projectRoot, ProjectLookup lookup, TextWriter log)
    {
        var outcome = new CopyOutcome();
        var branch = Path.Combine(uploadRoot, "Project", "Project");
        if (!Directory.Exists(branch))
        {
            outcome.Failed++;
            outcome.Failures.Add($"项目分支不存在: {branch}");
            return outcome;
        }

        foreach (var categoryDir in Directory.GetDirectories(branch))
        {
            var category = Path.GetFileName(categoryDir);
            foreach (var idDir in Directory.GetDirectories(categoryDir))
            {
                var dirName = Path.GetFileName(idDir);
                if (!int.TryParse(dirName, out var id))
                {
                    log?.WriteLine($"ORPHAN\t{idDir}\t目录名非数字");
                    outcome.Merge(IdempotentCopier.CopyTree(idDir,
                        Path.Combine(projectRoot, "_orphan", category, dirName), log));
                    continue;
                }

                var target = ProjectPathResolver.Resolve(category, id,
                    lookup.ProjectExists, lookup.ReportToProject, lookup.SignReportToReport);
                string dest;
                if (target is null)
                {
                    dest = Path.Combine(projectRoot, "_orphan", category, dirName);
                    log?.WriteLine($"ORPHAN\t{idDir}\tID 解析失败");
                }
                else
                {
                    dest = Path.Combine(projectRoot, target.RelativePath);
                    log?.WriteLine($"RESOLVE\t{category}\\{id}\t项目 {target.ProjectId} → {target.RelativePath}");
                }
                outcome.Merge(IdempotentCopier.CopyTree(idDir, dest, log));
            }
        }
        return outcome;
    }
}
