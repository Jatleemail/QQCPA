namespace QQCPA.CosMigrator;

/// <summary>一条 DB 文件记录：导入落点键 + 可能的运行期键。</summary>
public sealed record DbRecordRef(
    string RecordType,
    string SourceKey,
    string ImportDestKey,
    string? RuntimeKey,
    string DisplayId);

public sealed record ReconcileSummary(
    int Checked,
    int Verified,
    int KnownGap,
    int Missing,
    int Unmappable);

/// <summary>
/// 双候选键对账：老文件按 import 映射落点检查；新系统自建记录（/MyFiles、/Customer 等）
/// 在运行期的键与 import 映射不同，两个候选键任一存在即通过，避免 sync 后误报缺失。
/// knownGaps 中的 SourceKey 直接记为 known-gap，不查存储、不计入缺失。
/// </summary>
public sealed class Reconciler
{
    private readonly Func<string, Task<bool>> _exists;

    public Reconciler(Func<string, Task<bool>> exists) => _exists = exists;

    public async Task<ReconcileSummary> RunAsync(
        IReadOnlyList<DbRecordRef> records,
        IReadOnlySet<string> knownGaps,
        TextWriter report,
        CancellationToken ct)
    {
        report.WriteLine("DisplayId,SourceKey,ImportDestKey,RuntimeKey,RecordType,Status");

        int checkedCount = 0, verified = 0, knownGap = 0, missing = 0;
        foreach (var record in records)
        {
            ct.ThrowIfCancellationRequested();

            if (knownGaps.Contains(record.SourceKey))
            {
                knownGap++;
                Write(report, record, "known-gap");
                continue;
            }

            checkedCount++;
            var runtimeMatched = false;
            var exists = await _exists(record.ImportDestKey);
            if (!exists && record.RuntimeKey is not null)
            {
                var runtimeKey = record.RuntimeKey.StartsWith("QQCPA/", StringComparison.Ordinal)
                    ? record.RuntimeKey
                    : "QQCPA/" + record.RuntimeKey;
                exists = await _exists(runtimeKey);
                runtimeMatched = exists;
            }

            if (exists)
            {
                verified++;
                Write(report, record, runtimeMatched ? "verified-runtime" : "verified-import");
            }
            else
            {
                missing++;
                Write(report, record, "verify-miss");
            }
        }

        return new ReconcileSummary(checkedCount, verified, knownGap, missing, 0);
    }

    private static void Write(TextWriter report, DbRecordRef record, string status)
        => report.WriteLine(string.Join(',',
            Csv(record.DisplayId), Csv(record.SourceKey), Csv(record.ImportDestKey),
            Csv(record.RuntimeKey), Csv(record.RecordType), Csv(status)));

    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        if (value.IndexOfAny([',', '"', '\r', '\n']) < 0) return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
