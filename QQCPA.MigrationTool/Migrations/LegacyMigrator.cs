namespace QQCPA.MigrationTool;

/// <summary>Project/Knowledge 之外的顶层分支 → Legacy 根原样暂存（spec 2026-10-04 §2：功能分步）。</summary>
public static class LegacyMigrator
{
    public static CopyOutcome Run(string uploadRoot, string legacyRoot, TextWriter log)
    {
        var outcome = new CopyOutcome();
        if (!Directory.Exists(uploadRoot))
        {
            outcome.Failed++;
            outcome.Failures.Add($"Upload 根不存在: {uploadRoot}");
            return outcome;
        }
        foreach (var dir in Directory.GetDirectories(uploadRoot))
        {
            var name = Path.GetFileName(dir);
            if (name.Equals("Project", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Knowledge", StringComparison.OrdinalIgnoreCase))
                continue;
            outcome.Merge(IdempotentCopier.CopyTree(dir, Path.Combine(legacyRoot, name), log));
        }
        return outcome;
    }
}
