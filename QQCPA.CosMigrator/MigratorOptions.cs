using System.Globalization;

namespace QQCPA.CosMigrator;

public abstract record MigratorCommand;

public sealed record ImportCommand(
    string FileServerDir,
    string SourceRoot,
    string Dest,
    string Source,
    bool IncludeRoot,
    bool DryRun,
    bool Move,
    string Verify,
    string KnownGaps,
    string Report,
    int Concurrency,
    string Conn) : MigratorCommand;

public sealed record SyncCommand(
    string FileServerDir,
    string From,
    string To,
    string Report,
    string? Conn,
    string KnownGaps) : MigratorCommand;

public sealed record LegacyCosCopyCommand(
    string Conn,
    string SourcePrefix,
    string DestPrefix,
    string Report,
    bool DryRun,
    bool IncludeRoot,
    int Concurrency) : MigratorCommand;

/// <summary>
/// 三组命令的解析：import（老 Upload → 目标后端）、sync（Local ↔ COS）、
/// 以及无子命令的旧 COS→COS 调用（向后兼容）。
/// </summary>
public static class MigratorOptions
{
    public const string DefaultLegacySourcePrefix = "Oldsagelight/全企新系统/Upload";
    public const string DefaultDestPrefix = "QQCPA";

    public static MigratorCommand Parse(string[] args)
    {
        if (args.Length == 0)
            throw new ArgumentException("缺少子命令（import/sync）或旧 COS->COS 参数");

        return args[0] switch
        {
            "import" => ParseImport(args),
            "sync" => ParseSync(args),
            _ => ParseLegacy(args),
        };
    }

    private static ImportCommand ParseImport(string[] args)
    {
        string? sourceRoot = null, conn = null;
        var fileServerDir = Environment.CurrentDirectory;
        var dest = "auto";
        var source = "local";
        var verify = "length";
        var knownGaps = string.Empty;
        var report = "file-migration-report.csv";
        var includeRoot = true;
        var dryRun = false;
        var move = false;
        var concurrency = 8;

        for (var i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--fileserver-dir": fileServerDir = RequireValue(args, ref i, "--fileserver-dir"); break;
                case "--source-root": sourceRoot = RequireValue(args, ref i, "--source-root"); break;
                case "--dest": dest = RequireValue(args, ref i, "--dest"); break;
                case "--source": source = RequireValue(args, ref i, "--source"); break;
                case "--include-root": includeRoot = true; break;
                case "--no-include-root": includeRoot = false; break;
                case "--dry-run": dryRun = true; break;
                case "--move": move = true; break;
                case "--verify": verify = RequireValue(args, ref i, "--verify"); break;
                case "--known-gaps": knownGaps = RequireValue(args, ref i, "--known-gaps"); break;
                case "--report": report = RequireValue(args, ref i, "--report"); break;
                case "--concurrency": concurrency = ParseConcurrency(RequireValue(args, ref i, "--concurrency")); break;
                case "--conn": conn = RequireValue(args, ref i, "--conn"); break;
                case "--help" or "-h" or "/?": throw new ArgumentException(Usage);
                default: throw new ArgumentException($"未知参数 {args[i]}");
            }
        }

        if (string.IsNullOrWhiteSpace(sourceRoot)) throw new ArgumentException("缺少 --source-root（老 Upload 目录）");
        if (string.IsNullOrWhiteSpace(conn)) throw new ArgumentException("缺少 --conn（新库连接串）");
        dest = dest.ToLowerInvariant();
        source = source.ToLowerInvariant();
        verify = verify.ToLowerInvariant();
        if (dest is not ("auto" or "cos" or "local")) throw new ArgumentException($"--dest 必须是 auto/cos/local，实际 {dest}");
        if (source is not ("local" or "cos")) throw new ArgumentException($"--source 必须是 local/cos，实际 {source}");
        if (verify is not ("length" or "hash")) throw new ArgumentException($"--verify 必须是 length/hash，实际 {verify}");
        if (verify == "hash")
            throw new ArgumentException("--verify hash 暂未实现；请使用 --verify length（默认）");

        return new ImportCommand(fileServerDir, sourceRoot, dest, source, includeRoot, dryRun, move,
            verify, knownGaps, report, concurrency, conn);
    }

    private static SyncCommand ParseSync(string[] args)
    {
        var fileServerDir = Environment.CurrentDirectory;
        var report = "sync-report.csv";
        var knownGaps = string.Empty;
        string? from = null, to = null, conn = null;

        for (var i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--fileserver-dir": fileServerDir = RequireValue(args, ref i, "--fileserver-dir"); break;
                case "--from": from = RequireValue(args, ref i, "--from"); break;
                case "--to": to = RequireValue(args, ref i, "--to"); break;
                case "--report": report = RequireValue(args, ref i, "--report"); break;
                case "--conn": conn = RequireValue(args, ref i, "--conn"); break;
                case "--known-gaps": knownGaps = RequireValue(args, ref i, "--known-gaps"); break;
                case "--help" or "-h" or "/?": throw new ArgumentException(Usage);
                default: throw new ArgumentException($"未知参数 {args[i]}");
            }
        }

        if (string.IsNullOrWhiteSpace(from)) throw new ArgumentException("缺少 --from（local/cos）");
        if (string.IsNullOrWhiteSpace(to)) throw new ArgumentException("缺少 --to（local/cos）");
        from = from.ToLowerInvariant();
        to = to.ToLowerInvariant();
        if (from is not ("local" or "cos")) throw new ArgumentException($"--from 必须是 local/cos，实际 {from}");
        if (to is not ("local" or "cos")) throw new ArgumentException($"--to 必须是 local/cos，实际 {to}");
        if (from == to) throw new ArgumentException("--from 与 --to 不能相同");

        return new SyncCommand(fileServerDir, from, to, report, conn, knownGaps);
    }

    private static LegacyCosCopyCommand ParseLegacy(string[] args)
    {
        string? conn = null;
        var sourcePrefix = DefaultLegacySourcePrefix;
        var destPrefix = DefaultDestPrefix;
        var report = "cos-migration-report.csv";
        var dryRun = false;
        var includeRoot = false;
        var concurrency = 12;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--conn": conn = RequireValue(args, ref i, "--conn"); break;
                case "--source-prefix": sourcePrefix = RequireValue(args, ref i, "--source-prefix"); break;
                case "--dest-prefix": destPrefix = RequireValue(args, ref i, "--dest-prefix"); break;
                case "--report": report = RequireValue(args, ref i, "--report"); break;
                case "--dry-run": dryRun = true; break;
                case "--include-root": includeRoot = true; break;
                case "--concurrency": concurrency = ParseConcurrency(RequireValue(args, ref i, "--concurrency")); break;
                case "--help" or "-h" or "/?": throw new ArgumentException(Usage);
                default: throw new ArgumentException($"未知参数 {args[i]}");
            }
        }

        if (string.IsNullOrWhiteSpace(conn)) throw new ArgumentException("缺少 --conn（老库连接串）");
        sourcePrefix = sourcePrefix.Trim().TrimEnd('/');
        destPrefix = destPrefix.Trim().TrimEnd('/');
        if (sourcePrefix.Length == 0) throw new ArgumentException("--source-prefix 不能为空");
        if (destPrefix.Length == 0) throw new ArgumentException("--dest-prefix 不能为空");

        return new LegacyCosCopyCommand(conn, sourcePrefix, destPrefix, report, dryRun, includeRoot, concurrency);
    }

    private static int ParseConcurrency(string value)
    {
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) || n < 1 || n > 64)
            throw new ArgumentException("--concurrency 必须是 1..64 的整数");
        return n;
    }

    private static string RequireValue(string[] args, ref int index, string name)
    {
        if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
            throw new ArgumentException($"{name} 缺少值");
        return args[++index];
    }

    public const string Usage = """
        QQCPA.CosMigrator 文件迁移/同步工具

        用法:
          QQCPA.CosMigrator import --source-root <老Upload目录> --conn "<新库连接串>"
              [--fileserver-dir <FileServer目录>] [--dest auto|cos|local] [--source local]
              [--include-root|--no-include-root] [--move] [--verify length]
              [--known-gaps <csv>] [--report <csv>] [--dry-run] [--concurrency 1..64]

          QQCPA.CosMigrator sync --from local|cos --to local|cos
              [--fileserver-dir <FileServer目录>] [--report <csv>]
              [--conn "<新库连接串>"] [--known-gaps <csv>]

          QQCPA.CosMigrator --conn "<老库连接串>" [--source-prefix <p>] [--dest-prefix <p>]
              [--report <csv>] [--dry-run] [--include-root] [--concurrency 1..64]   # 旧 COS→COS

        配置: --fileserver-dir 读 appsettings.json + appsettings.local.json + storage.json；
              密钥只加载不回显。import 默认 --dest auto（跟随 storage.json 的 Storage:Mode）。
        """;
}
