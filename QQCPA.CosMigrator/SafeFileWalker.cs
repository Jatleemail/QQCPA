namespace QQCPA.CosMigrator;

/// <summary>
/// 逐目录递归枚举：每个目录的列目录单独 try/catch，某个目录不可访问时
/// 通过 onError 报告并继续，不会像一次性 RecurseSubdirectories 那样中断整批。
/// 跳过子目录的 reparse point（junction/符号链接）以避免环。
/// </summary>
public static class SafeFileWalker
{
    public static IEnumerable<(string FullPath, string RelativePath)> Enumerate(
        string root, Action<string, Exception>? onError = null)
    {
        var fullRoot = Path.GetFullPath(root);
        if (!Directory.Exists(fullRoot))
        {
            onError?.Invoke(fullRoot, new DirectoryNotFoundException($"源目录不存在: {fullRoot}"));
            yield break;
        }

        var stack = new Stack<string>();
        stack.Push(fullRoot);
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            string[] files;
            string[] dirs;
            try
            {
                if (!string.Equals(dir, fullRoot, StringComparison.OrdinalIgnoreCase) &&
                    (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
                    continue;

                files = Directory.GetFiles(dir);
                dirs = Directory.GetDirectories(dir);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                onError?.Invoke(dir, ex);
                continue;
            }

            foreach (var file in files)
                yield return (file, Path.GetRelativePath(fullRoot, file).Replace('\\', '/'));

            foreach (var sub in dirs)
                stack.Push(sub);
        }
    }
}
