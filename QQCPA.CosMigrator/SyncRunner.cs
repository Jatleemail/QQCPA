using QQCPA.FileServer;

namespace QQCPA.CosMigrator;

public enum SyncDirection
{
    LocalToCos,
    CosToLocal,
}

public sealed record SyncSummary(int Total, int Copied, int Skipped, int Failed);

/// <summary>
/// 两种存储形态之间的整体搬迁：
/// local → cos 枚举四个本地根并按逻辑键上传；cos → local 列举 `QQCPA/` 前缀落盘。
/// 两个方向都排除 `_temp`、等长跳过；本地空目录在 COS 写成 `key/` 标记对象，反向还原成目录。
/// 运行前必须停 FileServer；同步完成后再改开关。
/// </summary>
public sealed class SyncRunner
{
    private const int Concurrency = 4;

    private readonly StorageRoots _roots;
    private readonly IBlobSink _localSink;
    private readonly IBlobSink _cosSink;
    private readonly ICosStorage _cos;
    private readonly object _reportLock = new();

    public SyncRunner(StorageRoots roots, IBlobSink localSink, IBlobSink cosSink, ICosStorage cos)
    {
        _roots = roots;
        _localSink = localSink;
        _cosSink = cosSink;
        _cos = cos;
    }

    public async Task<SyncSummary> RunLocalToCosAsync(bool includeEmptyDirs, TextWriter report, CancellationToken ct)
    {
        WriteHeader(report);
        var counters = new Counters();

        await SyncRootAsync(_roots.ProjectFilesRoot, "QQCPA/ProjectFiles", includeEmptyDirs, report, counters, ct);
        await SyncRootAsync(_roots.ChatRoot, "QQCPA/Chat", includeEmptyDirs, report, counters, ct);
        await SyncRootAsync(_roots.KnowledgeRoot, "QQCPA", includeEmptyDirs, report, counters, ct);
        await SyncRootAsync(_roots.LegacyRoot, "QQCPA/Legacy", includeEmptyDirs, report, counters, ct);

        return counters.ToSummary();
    }

    private async Task SyncRootAsync(string root, string keyPrefix, bool includeEmptyDirs,
        TextWriter report, Counters counters, CancellationToken ct)
    {
        if (!Directory.Exists(root)) return;

        var files = SafeFileWalker.Enumerate(root, (path, ex) =>
        {
            Interlocked.Increment(ref counters.Total);
            Interlocked.Increment(ref counters.Failed);
            Write(report, path, null, null, "failed", OneLine(ex.Message));
        });

        await Parallel.ForEachAsync(files,
            new ParallelOptions { MaxDegreeOfParallelism = Concurrency, CancellationToken = ct },
            async (file, token) =>
            {
                if (IsTempPath(file.RelativePath)) return;
                var key = $"{keyPrefix}/{file.RelativePath}";

                long size;
                try
                {
                    size = new FileInfo(file.FullPath).Length;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Interlocked.Increment(ref counters.Total);
                    Interlocked.Increment(ref counters.Failed);
                    Write(report, file.FullPath, key, null, "failed", OneLine(ex.Message));
                    return;
                }

                Interlocked.Increment(ref counters.Total);
                try
                {
                    if (!_cosSink.TryClaim(key, out var existingKey))
                    {
                        Interlocked.Increment(ref counters.Failed);
                        Write(report, file.FullPath, key, size, "collision",
                            $"目标键已被 {existingKey ?? "其它源文件"} 认领");
                        return;
                    }

                    if (await _cosSink.ExistsEqualAsync(key, size, token))
                    {
                        Interlocked.Increment(ref counters.Skipped);
                        Write(report, file.FullPath, key, size, "skipped", null);
                        return;
                    }

                    await _cosSink.PutFileAsync(key, file.FullPath, token);
                    Interlocked.Increment(ref counters.Copied);
                    Write(report, file.FullPath, key, size, "copied", null);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Interlocked.Increment(ref counters.Failed);
                    Write(report, file.FullPath, key, size, "failed", OneLine(ex.Message));
                }
            });

        if (!includeEmptyDirs) return;

        foreach (var dir in SafeDirectories(root))
        {
            var rel = Path.GetRelativePath(root, dir).Replace('\\', '/');
            if (IsTempPath(rel)) continue;

            try
            {
                if (Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Any()) continue;
            }
            catch (Exception)
            {
                continue;   // 不可访问目录：跳过空目录判定，文件枚举处已报告
            }

            var key = $"{keyPrefix}/{rel}";
            Interlocked.Increment(ref counters.Total);
            try
            {
                await _cosSink.CreateDirectoryAsync(key, ct);
                Interlocked.Increment(ref counters.Copied);
                Write(report, dir, key + "/", 0, "copied", null);
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref counters.Failed);
                Write(report, dir, key + "/", 0, "failed", OneLine(ex.Message));
            }
        }
    }

    public async Task<SyncSummary> RunCosToLocalAsync(TextWriter report, CancellationToken ct)
    {
        WriteHeader(report);
        var counters = new Counters();
        var listing = await _cos.ListAsync("QQCPA/", null, int.MaxValue);

        foreach (var item in listing.Items)
        {
            ct.ThrowIfCancellationRequested();
            if (IsTempKey(item.Key)) continue;

            Interlocked.Increment(ref counters.Total);
            try
            {
                if (item.Key.EndsWith('/'))
                {
                    await _localSink.CreateDirectoryAsync(item.Key.TrimEnd('/'), ct);
                    Interlocked.Increment(ref counters.Copied);
                    Write(report, item.Key, item.Key, 0, "copied", null);
                    continue;
                }

                if (!_localSink.TryClaim(item.Key, out var existingKey))
                {
                    Interlocked.Increment(ref counters.Failed);
                    Write(report, item.Key, item.Key, item.Size, "collision",
                        $"目标路径已被 {existingKey ?? "其它对象"} 认领（大小写不敏感）");
                    continue;
                }

                if (await _localSink.ExistsEqualAsync(item.Key, item.Size, ct))
                {
                    Interlocked.Increment(ref counters.Skipped);
                    Write(report, item.Key, item.Key, item.Size, "skipped", null);
                    continue;
                }

                await using var stream = await _cos.GetObjectAsync(item.Key);
                if (stream is null)
                {
                    Interlocked.Increment(ref counters.Failed);
                    Write(report, item.Key, item.Key, item.Size, "failed", "对象不存在");
                    continue;
                }

                await _localSink.PutStreamAsync(item.Key, stream, ct);
                Interlocked.Increment(ref counters.Copied);
                Write(report, item.Key, item.Key, item.Size, "copied", null);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref counters.Failed);
                Write(report, item.Key, item.Key, item.Size, "failed", OneLine(ex.Message));
            }
        }

        return counters.ToSummary();
    }

    private static IEnumerable<string> SafeDirectories(string root)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            string[] subs;
            try
            {
                subs = Directory.GetDirectories(dir);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                continue;
            }

            foreach (var sub in subs) stack.Push(sub);
            foreach (var sub in subs) yield return sub;
        }
    }

    private static bool IsTempPath(string relativePath)
        => relativePath.Split('/', 2)[0].Equals("_temp", StringComparison.OrdinalIgnoreCase);

    private static bool IsTempKey(string key)
        => key.Equals("QQCPA/_temp", StringComparison.OrdinalIgnoreCase) ||
           key.StartsWith("QQCPA/_temp/", StringComparison.OrdinalIgnoreCase);

    private void WriteHeader(TextWriter report)
    {
        lock (_reportLock)
            report.WriteLine("SourcePath,DestKey,Size,Status,Error");
    }

    private void Write(TextWriter report, string? source, string? dest, long? size,
        string status, string? error)
    {
        var line = string.Join(',',
            Csv(source), Csv(dest),
            size?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
            Csv(status), Csv(error));
        lock (_reportLock)
            report.WriteLine(line);
    }

    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        if (value.IndexOfAny([',', '"', '\r', '\n']) < 0) return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    private static string OneLine(string? value)
        => (value ?? string.Empty).ReplaceLineEndings(" ");

    private sealed class Counters
    {
        public int Total;
        public int Copied;
        public int Skipped;
        public int Failed;

        public SyncSummary ToSummary()
            => new(Volatile.Read(ref Total), Volatile.Read(ref Copied),
                Volatile.Read(ref Skipped), Volatile.Read(ref Failed));
    }
}
