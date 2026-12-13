using System.Globalization;
using QQCPA.FileServer;

namespace QQCPA.CosMigrator;

public sealed record LegacyImportRequest(
    string SourceRoot,
    bool IncludeRoot,
    bool DryRun,
    bool Move,
    int Concurrency);

public sealed record LegacyImportSummary(
    int Total,
    int Copied,
    int Skipped,
    int Failed,
    int ReportOnly,
    long TotalBytes);

/// <summary>
/// 老 Upload 目录 → 目标后端（通过 IBlobSink）的幂等导入。
/// 映射规则完全复用 KeyMapper：Project/Project 命中项目 → 历史文件；Knowledge → 知识库；
/// 其余分支 → Legacy；根下散置文件（IncludeRoot）→ Legacy/_root。
/// 源前缀用合成字符串 "Upload"，只用于 KeyMapper 剥离，不是磁盘路径。
/// </summary>
public sealed class LegacyImporter
{
    private const string SourcePrefix = "Upload";
    private const string DestPrefix = "QQCPA";

    private readonly IBlobSink _sink;
    private readonly Func<int, bool> _projectExists;
    private readonly Func<int, int?> _reportToProject;
    private readonly Func<int, int?> _signReportToReport;
    private readonly TextWriter _report;
    private readonly Func<string, string>? _describeDbRef;
    private readonly object _reportLock = new();

    public LegacyImporter(
        IBlobSink sink,
        Func<int, bool> projectExists,
        Func<int, int?> reportToProject,
        Func<int, int?> signReportToReport,
        TextWriter report,
        Func<string, string>? describeDbRef = null)
    {
        _sink = sink;
        _projectExists = projectExists;
        _reportToProject = reportToProject;
        _signReportToReport = signReportToReport;
        _report = report;
        _describeDbRef = describeDbRef;
    }

    public async Task<LegacyImportSummary> RunAsync(LegacyImportRequest request, CancellationToken ct)
    {
        lock (_reportLock)
            _report.WriteLine("SourcePath,DestKey,Size,Status,DbRef,Error");

        var counters = new Counters();

        var files = SafeFileWalker.Enumerate(request.SourceRoot, (path, ex) =>
        {
            Interlocked.Increment(ref counters.Total);
            Interlocked.Increment(ref counters.Failed);
            WriteRow(path, null, null, "failed", "none", OneLine(ex.Message));
        });

        await Parallel.ForEachAsync(
            files,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = Math.Max(1, request.Concurrency),
                CancellationToken = ct,
            },
            async (file, token) => await ProcessOneAsync(file, request, counters, token));

        return new LegacyImportSummary(
            Volatile.Read(ref counters.Total),
            Volatile.Read(ref counters.Copied),
            Volatile.Read(ref counters.Skipped),
            Volatile.Read(ref counters.Failed),
            Volatile.Read(ref counters.ReportOnly),
            Interlocked.Read(ref counters.TotalBytes));
    }

    private async Task ProcessOneAsync(
        (string FullPath, string RelativePath) file,
        LegacyImportRequest request,
        Counters counters,
        CancellationToken ct)
    {
        var sourceKey = $"{SourcePrefix}/{file.RelativePath}";
        var dbRef = _describeDbRef?.Invoke(sourceKey) ?? "none";
        long size;

        try
        {
            size = new FileInfo(file.FullPath).Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Interlocked.Increment(ref counters.Total);
            Interlocked.Increment(ref counters.Failed);
            WriteRow(sourceKey, null, null, "failed", dbRef, OneLine(ex.Message));
            return;
        }

        Interlocked.Increment(ref counters.Total);
        Interlocked.Add(ref counters.TotalBytes, size);

        MigrationTarget? target;
        try
        {
            target = KeyMapper.Map(SourcePrefix, DestPrefix, sourceKey,
                _projectExists, _reportToProject, _signReportToReport, request.IncludeRoot);
        }
        catch (Exception ex)
        {
            Interlocked.Increment(ref counters.Failed);
            WriteRow(sourceKey, null, size, "failed", dbRef, OneLine(ex.Message));
            return;
        }

        if (target?.DestKey is null)
        {
            Interlocked.Increment(ref counters.ReportOnly);
            WriteRow(sourceKey, null, size, "report-only", dbRef, null);
            return;
        }

        // 同一目标键（本地大小写不敏感、或不同源映射到同一路径）不能静默覆盖。
        if (!_sink.TryClaim(target.DestKey, out var existingKey))
        {
            Interlocked.Increment(ref counters.Failed);
            WriteRow(sourceKey, target.DestKey, size, "collision", dbRef,
                $"目标键已被 {existingKey ?? "其它源文件"} 认领");
            return;
        }

        if (request.DryRun)
        {
            Interlocked.Increment(ref counters.Copied);
            WriteRow(sourceKey, target.DestKey, size, target.Status, dbRef, null);
            return;
        }

        try
        {
            if (await _sink.ExistsEqualAsync(target.DestKey, size, ct))
            {
                Interlocked.Increment(ref counters.Skipped);
                WriteRow(sourceKey, target.DestKey, size, "skipped", dbRef, null);
                return;
            }

            if (request.Move && _sink.SupportsMove)
                await _sink.MoveFileAsync(target.DestKey, file.FullPath, ct);
            else
                await _sink.PutFileAsync(target.DestKey, file.FullPath, ct);

            Interlocked.Increment(ref counters.Copied);
            WriteRow(sourceKey, target.DestKey, size, "copied", dbRef, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Interlocked.Increment(ref counters.Failed);
            WriteRow(sourceKey, target.DestKey, size, "failed", dbRef, OneLine(ex.Message));
        }
    }

    private void WriteRow(string? source, string? dest, long? size, string status,
        string dbRef, string? error)
    {
        var line = string.Join(',',
            Csv(source), Csv(dest),
            size?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            Csv(status), Csv(dbRef), Csv(error));
        lock (_reportLock)
            _report.WriteLine(line);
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
        public int ReportOnly;
        public long TotalBytes;
    }
}
