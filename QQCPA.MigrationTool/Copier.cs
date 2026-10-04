namespace QQCPA.MigrationTool;

/// <summary>拷贝汇总。</summary>
public sealed class CopyOutcome
{
    public int Copied { get; set; }
    public int Skipped { get; set; }
    public int Failed { get; set; }
    public List<string> Failures { get; } = new();
    public bool Ok => Failed == 0;

    public void Merge(CopyOutcome other)
    {
        Copied += other.Copied;
        Skipped += other.Skipped;
        Failed += other.Failed;
        Failures.AddRange(other.Failures);
    }
}

/// <summary>幂等递归拷贝（robocopy 语义）：目标已存在且等长跳过；单文件失败记录后继续。
/// spec 2026-10-04 §4——默认拷贝不删源，重跑只补缺。</summary>
public static class IdempotentCopier
{
    public static CopyOutcome CopyTree(string sourceDir, string targetDir, TextWriter? log = null)
    {
        var outcome = new CopyOutcome();
        if (!Directory.Exists(sourceDir))
        {
            outcome.Failed++;
            outcome.Failures.Add($"源目录不存在: {sourceDir}");
            log?.WriteLine($"FAIL\t{sourceDir}\t源目录不存在");
            return outcome;
        }

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = false,
            AttributesToSkip = FileAttributes.None,   // 隐藏/系统文件也迁（与 FileServer 清单口径一致）
            MatchType = MatchType.Simple
        };
        foreach (var src in Directory.EnumerateFiles(sourceDir, "*", options))
        {
            var rel = Path.GetRelativePath(sourceDir, src);
            var dst = Path.Combine(targetDir, rel);
            try
            {
                if (File.Exists(dst) && new FileInfo(dst).Length == new FileInfo(src).Length)
                {
                    outcome.Skipped++;
                    log?.WriteLine($"SKIP\t{dst}");
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Copy(src, dst, overwrite: true);
                outcome.Copied++;
                log?.WriteLine($"COPY\t{src}\t{dst}");
            }
            catch (Exception ex)
            {
                outcome.Failed++;
                outcome.Failures.Add($"{src}: {ex.Message}");
                log?.WriteLine($"FAIL\t{src}\t{ex.Message}");
            }
        }
        return outcome;
    }
}
