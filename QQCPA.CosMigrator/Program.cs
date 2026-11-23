using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using QQCPA.FileServer;
using QQCPA.MigrationTool;

namespace QQCPA.CosMigrator;

/// <summary>
/// 老 COS 文件迁移工具：源前缀全量列举 → KeyMapper 映射 → COS 服务端 CopyObject（幂等）
/// → 老库文件记录逐条核对。--dry-run 只列举/映射/对账，绝不写 COS。
/// </summary>
internal static class Program
{
    private const string DefaultSourcePrefix = "Oldsagelight/全企新系统/Upload";
    private const string DefaultDestPrefix = "QQCPA";
    private const string DefaultReportPath = "cos-migration-report.csv";

    public static async Task<int> Main(string[] args)
    {
        TrySetUtf8Console();

        Options options;
        try
        {
            options = Options.Parse(args);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"参数错误: {ex.Message}");
            PrintUsage();
            return 2;
        }
        if (options.ShowHelp)
        {
            PrintUsage();
            return 0;
        }

        CosSettings cosSettings;
        string reportPath;
        try
        {
            cosSettings = CosSettings.Load();
            reportPath = Path.GetFullPath(options.Report);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"配置错误: {ex.Message}");
            return 2;
        }

        var reportDir = Path.GetDirectoryName(reportPath);
        if (!string.IsNullOrEmpty(reportDir)) Directory.CreateDirectory(reportDir);

        Console.WriteLine("=== QQCPA.CosMigrator ===");
        Console.WriteLine($"模式: {(options.DryRun ? "dry-run（只读，不写 COS）" : "执行（真实拷贝）")}");
        Console.WriteLine($"COS: bucket={cosSettings.Bucket} region={cosSettings.Region}（密钥已加载，不回显）");
        Console.WriteLine($"源前缀: {options.SourcePrefix}/");
        Console.WriteLine($"目标前缀: {options.DestPrefix}/");
        Console.WriteLine($"include-root: {(options.IncludeRoot ? "是" : "否")}");
        Console.WriteLine($"报告: {reportPath}");

        var lookup = new CachedLookup(new ProjectLookup(options.Conn));
        try
        {
            ValidateDatabase(options.Conn);
            // 顺带验证 ProjectLookup 的查询路径可用（表/权限）。
            _ = lookup.ProjectExists(0);
            Console.WriteLine("老库连接与映射表校验通过。");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"老库连接/校验失败: {ex.Message}");
            return 2;
        }

        var cos = new CosStorageService(cosSettings.Bucket, cosSettings.Region,
            cosSettings.SecretId, cosSettings.SecretKey);
        var counters = new Counters();
        var totalWatch = Stopwatch.StartNew();

        try
        {
            using var writer = new StreamWriter(reportPath, append: false, new UTF8Encoding(true));
            writer.WriteLine("SourceKey,DestKey,Size,Status");

            Console.WriteLine("列举源前缀（243k 量级，可能耗时数分钟）...");
            var listWatch = Stopwatch.StartNew();
            var listing = await cos.ListAsync(options.SourcePrefix + "/", null, int.MaxValue);
            Console.WriteLine($"列举完成: {listing.Items.Count:N0} 个对象，用时 {Fmt(listWatch.Elapsed)}。");

            // dry-run 用预期目标键集合做 DB 核对（不发 Head）；执行模式无需该集合。
            HashSet<string>? plannedDest = options.DryRun
                ? new HashSet<string>(StringComparer.Ordinal)
                : null;

            var runWatch = Stopwatch.StartNew();
            var prefixLen = options.SourcePrefix.Length + 1;
            var total = listing.Items.Count;

            foreach (var item in listing.Items)
            {
                counters.TotalObjects++;
                counters.TotalBytes += item.Size;

                var target = KeyMapper.Map(options.SourcePrefix, options.DestPrefix, item.Key,
                    lookup.ProjectExists, lookup.ReportToProject, lookup.SignReportToReport,
                    options.IncludeRoot);

                var rel = item.Key.Length > prefixLen ? item.Key[prefixLen..] : string.Empty;
                var isProjectBranch = rel.StartsWith(KeyMapper.ProjectBranch, StringComparison.Ordinal);

                if (target is null || target.DestKey is null)
                {
                    counters.ReportOnly++;
                    WriteRow(writer, item.Key, null, item.Size, KeyMapper.ReportOnly);
                }
                else if (options.DryRun)
                {
                    counters.Planned++;
                    counters.MapperStatus[target.Status] =
                        counters.MapperStatus.GetValueOrDefault(target.Status) + 1;
                    if (isProjectBranch)
                    {
                        if (target.Status == KeyMapper.OrphanTarget) counters.ProjectOrphan++;
                        else if (target.Status == KeyMapper.CopiedTarget) counters.ProjectResolved++;
                    }
                    if (!plannedDest!.Add(target.DestKey)) counters.DuplicateTargets++;
                    WriteRow(writer, item.Key, target.DestKey, item.Size, target.Status);
                }
                else
                {
                    try
                    {
                        var head = await cos.HeadObjectAsync(target.DestKey);
                        if (head is not null && head.Size == item.Size)
                        {
                            counters.Skipped++;
                            WriteRow(writer, item.Key, target.DestKey, item.Size, "skipped");
                        }
                        else
                        {
                            await cos.CopyObjectAsync(item.Key, target.DestKey);
                            counters.Copied++;
                            WriteRow(writer, item.Key, target.DestKey, item.Size, "copied");
                        }
                    }
                    catch (Exception ex)
                    {
                        // 单对象失败不中断：记 failed，继续下一个；最终以非零退出码收尾。
                        counters.Failed++;
                        WriteRow(writer, item.Key, target.DestKey, item.Size, "failed");
                        Console.Error.WriteLine($"拷贝失败: {item.Key} → {target.DestKey}: {ex.Message}");
                    }
                }

                if (counters.TotalObjects % 5000 == 0)
                {
                    writer.Flush();
                    PrintProgress(counters, total, options.DryRun, runWatch.Elapsed);
                }
            }

            writer.Flush();
            Console.WriteLine($"逐对象处理完成，用时 {Fmt(runWatch.Elapsed)}。");

            var db = await ReconcileDatabaseAsync(options, cos, lookup, writer, plannedDest);
            writer.Flush();

            PrintSummary(options, counters, db, totalWatch.Elapsed, reportPath);
            return counters.Failed > 0 ? 1 : 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"运行失败: {ex.GetType().Name}: {ex.Message}");
            return 2;
        }
    }

    // ---------------------------------------------------------------- 老库核对

    private static async Task<DbCounters> ReconcileDatabaseAsync(Options options, ICosStorage cos,
        CachedLookup lookup, TextWriter writer, HashSet<string>? plannedDest)
    {
        var rc = new DbCounters();
        Console.WriteLine("开始老库核对（File_Management / Sys_MessageBoard / Proj_ModifyReportLog）...");

        await using var conn = new SqlConnection(options.Conn);
        await conn.OpenAsync();

        // File_Management：期望源键 = Path（去首尾斜杠）+ / + Name；Path/FullPath 均空 → unmappable。
        await using (var cmd = new SqlCommand(
                         "SELECT FileID, Name, Path, FullPath FROM File_Management ORDER BY FileID", conn)
                     { CommandTimeout = 120 })
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
            {
                rc.FileMgmtRows++;
                var fileId = r.GetInt32(0);
                var name = r.IsDBNull(1) ? string.Empty : r.GetString(1);
                var path = r.IsDBNull(2) ? null : r.GetString(2);
                var fullPath = r.IsDBNull(3) ? null : r.GetString(3);

                var pathEmpty = string.IsNullOrWhiteSpace(path);
                var fullEmpty = string.IsNullOrWhiteSpace(fullPath);
                if (pathEmpty && fullEmpty)
                {
                    rc.FileMgmtUnmappable++;
                    rc.Unmappable++;
                    WriteRow(writer, $"File_Management:{fileId}/{name}", null, null, "unmappable");
                    continue;
                }

                string rel;
                if (!pathEmpty)
                {
                    var dir = path!.Trim().Trim('/');
                    rel = dir.Length == 0 ? name : $"{dir}/{name}";
                }
                else
                {
                    // 仅在 Path 为空时用 FullPath 兜底（本库 389 行 FullPath 全为 NULL）。
                    rel = fullPath!.Trim().TrimStart('/');
                }

                await CheckOneAsync(options, cos, lookup, writer, plannedDest, rc, rel);
            }
        }

        // Sys_MessageBoard：FilePath 为空的行只计数（本库 3812/3877 行为空，不刷屏）。
        await using (var cmd = new SqlCommand(
                         "SELECT ID, FilePath FROM Sys_MessageBoard ORDER BY ID", conn)
                     { CommandTimeout = 120 })
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
            {
                rc.MessageRows++;
                var filePath = r.IsDBNull(1) ? null : r.GetString(1);
                if (string.IsNullOrWhiteSpace(filePath))
                {
                    rc.MessageNullPath++;
                    continue;
                }
                rc.MessageChecked++;
                await CheckOneAsync(options, cos, lookup, writer, plannedDest, rc,
                    filePath.Trim().TrimStart('/'));
            }
        }

        // Proj_ModifyReportLog：DocPath 为 nchar（尾部空格），Trim 后再映射。
        await using (var cmd = new SqlCommand(
                         "SELECT ReportID, DocPath FROM Proj_ModifyReportLog ORDER BY ReportID", conn)
                     { CommandTimeout = 120 })
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
            {
                rc.ModifyRows++;
                var docPath = r.IsDBNull(1) ? null : r.GetString(1);
                if (string.IsNullOrWhiteSpace(docPath))
                {
                    rc.ModifyNullPath++;
                    continue;
                }
                rc.ModifyChecked++;
                await CheckOneAsync(options, cos, lookup, writer, plannedDest, rc,
                    docPath.Trim().TrimStart('/'));
            }
        }

        return rc;
    }

    private static async Task CheckOneAsync(Options options, ICosStorage cos, CachedLookup lookup,
        TextWriter writer, HashSet<string>? plannedDest, DbCounters rc, string rel)
    {
        // 老库数据瑕疵：FileID 300 的 Path 含 "ServiceSystem//2/77"。
        // 仅对 DB 推导路径折叠重复斜杠（COS 源键本身不折叠，列举结果才是事实源）。
        rel = NormalizeDbRelativePath(rel);
        var sourceKey = $"{options.SourcePrefix}/{rel}";
        var target = KeyMapper.Map(options.SourcePrefix, options.DestPrefix, sourceKey,
            lookup.ProjectExists, lookup.ReportToProject, lookup.SignReportToReport, options.IncludeRoot);

        if (target is null || target.DestKey is null)
        {
            // 记录存在但推不出可迁移目标（如根级散置路径）→ unmappable
            rc.Unmappable++;
            WriteRow(writer, sourceKey, null, null, "unmappable");
            return;
        }

        rc.Checked++;
        bool exists;
        if (options.DryRun)
        {
            // dry-run 绝不发 Head：以源列举得到的预期目标键集合判断。
            exists = plannedDest is not null && plannedDest.Contains(target.DestKey);
        }
        else
        {
            exists = await cos.HeadObjectAsync(target.DestKey) is not null;
        }

        if (exists)
        {
            rc.Verified++;
        }
        else
        {
            rc.Missing++;
            WriteRow(writer, sourceKey, target.DestKey, null, "verify-miss");
        }
    }

    private static string NormalizeDbRelativePath(string raw)
    {
        var rel = raw.Trim().Trim('/');
        while (rel.Contains("//", StringComparison.Ordinal))
            rel = rel.Replace("//", "/", StringComparison.Ordinal);
        return rel;
    }

    // ---------------------------------------------------------------- 输出

    private static void PrintProgress(Counters c, int total, bool dryRun, TimeSpan elapsed)
    {
        var outcome = dryRun
            ? $"planned={c.Planned:N0} dup={c.DuplicateTargets:N0}"
            : $"copied={c.Copied:N0} skipped={c.Skipped:N0} failed={c.Failed:N0}";
        Console.WriteLine(
            $"[{c.TotalObjects:N0}/{total:N0}] report-only={c.ReportOnly:N0} {outcome} 已用 {Fmt(elapsed)}");
    }

    private static void PrintSummary(Options options, Counters c, DbCounters db, TimeSpan elapsed,
        string reportPath)
    {
        Console.WriteLine();
        Console.WriteLine("=== 迁移汇总 ===");
        Console.WriteLine(
            $"对象总数: {c.TotalObjects:N0}，总字节: {c.TotalBytes:N0}（{c.TotalBytes / 1024d / 1024d / 1024d:F2} GB）");

        if (options.DryRun)
        {
            foreach (var kv in c.MapperStatus.OrderBy(k => k.Key, StringComparer.Ordinal))
                Console.WriteLine($"  {kv.Key}: {kv.Value:N0}");
            Console.WriteLine($"Project 分支: 命中 {c.ProjectResolved:N0} / _orphan {c.ProjectOrphan:N0}");
            Console.WriteLine($"report-only: {c.ReportOnly:N0}");
            Console.WriteLine($"目标键重复: {c.DuplicateTargets:N0}");
            Console.WriteLine("dry-run: 未写入任何 COS 对象。");
        }
        else
        {
            Console.WriteLine($"copied: {c.Copied:N0}");
            Console.WriteLine($"skipped: {c.Skipped:N0}");
            Console.WriteLine($"failed: {c.Failed:N0}");
            Console.WriteLine($"report-only: {c.ReportOnly:N0}");
            Console.WriteLine(c.Failed > 0 ? "存在失败对象，退出码 1。" : "全部对象处理成功。");
        }

        Console.WriteLine();
        Console.WriteLine("=== 老库核对 ===");
        Console.WriteLine(
            $"File_Management: {db.FileMgmtRows:N0} 行；Path/FullPath 均空 {db.FileMgmtUnmappable:N0}");
        Console.WriteLine(
            $"Sys_MessageBoard: {db.MessageRows:N0} 行；FilePath 空 {db.MessageNullPath:N0}；核对 {db.MessageChecked:N0}");
        Console.WriteLine(
            $"Proj_ModifyReportLog: {db.ModifyRows:N0} 行；DocPath 空 {db.ModifyNullPath:N0}；核对 {db.ModifyChecked:N0}");
        var mode = options.DryRun ? "（dry-run：按源列举的预期目标键判断）" : string.Empty;
        Console.WriteLine(
            $"核对结果{mode}: 命中 {db.Verified:N0} / 缺失 {db.Missing:N0} / 不可映射 {db.Unmappable:N0}");
        Console.WriteLine();
        Console.WriteLine($"用时: {Fmt(elapsed)}");
        Console.WriteLine($"报告: {reportPath}");
    }

    private static void WriteRow(TextWriter writer, string? sourceKey, string? destKey, long? size,
        string status)
    {
        writer.WriteLine(string.Join(',',
            Csv(sourceKey), Csv(destKey),
            size?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            Csv(status)));
    }

    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        if (value.IndexOfAny([',', '"', '\r', '\n']) < 0) return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    private static string Fmt(TimeSpan t)
        => $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";

    private static void TrySetUtf8Console()
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { /* 重定向环境忽略 */ }
    }

    // ---------------------------------------------------------------- 配置/校验

    private static void ValidateDatabase(string connString)
    {
        using var conn = new SqlConnection(connString);
        conn.Open();
        using var cmd = new SqlCommand(
            @"SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES
              WHERE TABLE_NAME IN ('Proj_BaseInfo','Proj_ReportInfo','Proj_SignReport',
                                   'File_Management','Sys_MessageBoard','Proj_ModifyReportLog')", conn);
        var found = Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
        if (found < 6)
            throw new InvalidOperationException(
                $"老库缺少所需表（找到 {found}/6）：Proj_BaseInfo/Proj_ReportInfo/Proj_SignReport/" +
                "File_Management/Sys_MessageBoard/Proj_ModifyReportLog");
    }

    private static void PrintUsage()
    {
        Console.WriteLine("""
            QQCPA.CosMigrator 老 COS 文件迁移工具

            用法:
              QQCPA.CosMigrator --conn "<老库连接串>" [--source-prefix <前缀>] [--dest-prefix <前缀>]
                                [--report <csv>] [--dry-run] [--include-root]

            选项:
              --conn            必填；OldSageLightDB 连接串（只读：项目 ID 解析与对账）
              --source-prefix   源前缀，默认 Oldsagelight/全企新系统/Upload
              --dest-prefix     目标前缀，默认 QQCPA
              --report          报告路径（UTF-8 BOM），默认 cos-migration-report.csv
              --dry-run         只列举、映射、对账，不写 COS
              --include-root    散置根对象也迁移到 {dest}/Legacy/_root/{name}（默认 report-only）

            凭据: 读 QQCPA.FileServer/appsettings.json + appsettings.local.json 的 Cos 节，
                  密钥只加载不回显。
            """);
    }

    private sealed record CosSettings(string Bucket, string Region, string SecretId, string SecretKey)
    {
        // 记录类型默认 ToString 会带上密钥；覆盖为不含密钥的形式。
        public override string ToString() => $"CosSettings {{ Bucket = {Bucket}, Region = {Region} }}";

        public static CosSettings Load()
        {
            var dir = FindFileServerDir();
            string? bucket = null, region = null, secretId = null, secretKey = null;

            foreach (var name in new[] { "appsettings.json", "appsettings.local.json" })
            {
                var path = Path.Combine(dir, name);
                if (!File.Exists(path)) continue;
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                if (!doc.RootElement.TryGetProperty("Cos", out var cos)) continue;
                if (cos.TryGetProperty("Bucket", out var b) && b.ValueKind == JsonValueKind.String)
                    bucket = b.GetString();
                if (cos.TryGetProperty("Region", out var r) && r.ValueKind == JsonValueKind.String)
                    region = r.GetString();
                if (cos.TryGetProperty("SecretId", out var s) && s.ValueKind == JsonValueKind.String)
                    secretId = s.GetString();
                if (cos.TryGetProperty("SecretKey", out var k) && k.ValueKind == JsonValueKind.String)
                    secretKey = k.GetString();
            }

            if (string.IsNullOrEmpty(bucket) || string.IsNullOrEmpty(region))
                throw new InvalidOperationException(
                    $"COS Bucket/Region 缺失：{Path.Combine(dir, "appsettings.json")} 的 Cos 节不完整");
            if (string.IsNullOrEmpty(secretId) || string.IsNullOrEmpty(secretKey))
                throw new InvalidOperationException(
                    $"COS 密钥缺失：请检查 {Path.Combine(dir, "appsettings.local.json")} 的 Cos:SecretId/SecretKey（不要提交该文件）");

            return new CosSettings(bucket, region, secretId, secretKey);
        }

        /// <summary>从输出目录/工作目录逐级向上找 QQCPA.FileServer（含 appsettings.json）。
        /// 可用环境变量 QQCPA_FILESERVER_DIR 覆盖。</summary>
        private static string FindFileServerDir()
        {
            var overrideDir = Environment.GetEnvironmentVariable("QQCPA_FILESERVER_DIR");
            if (!string.IsNullOrWhiteSpace(overrideDir))
            {
                var full = Path.GetFullPath(overrideDir);
                if (File.Exists(Path.Combine(full, "appsettings.json"))) return full;
                throw new InvalidOperationException(
                    $"QQCPA_FILESERVER_DIR 指向的目录缺少 appsettings.json: {full}");
            }

            var starts = new[]
            {
                AppContext.BaseDirectory,
                Environment.CurrentDirectory,
                Path.GetDirectoryName(typeof(Program).Assembly.Location) ?? string.Empty,
            };

            foreach (var start in starts.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var dir = Path.GetFullPath(start);
                while (!string.IsNullOrEmpty(dir))
                {
                    if (string.Equals(Path.GetFileName(dir), "QQCPA.FileServer", StringComparison.OrdinalIgnoreCase)
                        && File.Exists(Path.Combine(dir, "appsettings.json")))
                        return dir;

                    var nested = Path.Combine(dir, "QQCPA.FileServer");
                    if (File.Exists(Path.Combine(nested, "appsettings.json")))
                        return nested;

                    dir = Path.GetDirectoryName(dir)!;
                }
            }

            throw new InvalidOperationException(
                "找不到 QQCPA.FileServer/appsettings.json：请在解决方案目录内运行，或设置 QQCPA_FILESERVER_DIR");
        }
    }

    // ---------------------------------------------------------------- 参数/计数

    private sealed class Options
    {
        public string Conn { get; private set; } = string.Empty;
        public string SourcePrefix { get; private set; } = DefaultSourcePrefix;
        public string DestPrefix { get; private set; } = DefaultDestPrefix;
        public string Report { get; private set; } = DefaultReportPath;
        public bool DryRun { get; private set; }
        public bool IncludeRoot { get; private set; }
        public bool ShowHelp { get; private set; }

        public static Options Parse(string[] args)
        {
            var o = new Options();
            for (var i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--conn": o.Conn = RequireValue(args, ref i, "--conn"); break;
                    case "--source-prefix": o.SourcePrefix = RequireValue(args, ref i, "--source-prefix"); break;
                    case "--dest-prefix": o.DestPrefix = RequireValue(args, ref i, "--dest-prefix"); break;
                    case "--report": o.Report = RequireValue(args, ref i, "--report"); break;
                    case "--dry-run": o.DryRun = true; break;
                    case "--include-root": o.IncludeRoot = true; break;
                    case "--help" or "-h" or "/?": o.ShowHelp = true; break;
                    default: throw new ArgumentException($"未知参数 {args[i]}");
                }
            }

            if (!o.ShowHelp && string.IsNullOrWhiteSpace(o.Conn))
                throw new ArgumentException("缺少 --conn（老库连接串）");

            o.SourcePrefix = o.SourcePrefix.Trim().TrimEnd('/');
            o.DestPrefix = o.DestPrefix.Trim().TrimEnd('/');
            if (o.SourcePrefix.Length == 0) throw new ArgumentException("--source-prefix 不能为空");
            if (o.DestPrefix.Length == 0) throw new ArgumentException("--dest-prefix 不能为空");
            if (string.IsNullOrWhiteSpace(o.Report)) throw new ArgumentException("--report 不能为空");
            return o;
        }

        private static string RequireValue(string[] args, ref int index, string name)
        {
            if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"{name} 缺少值");
            return args[++index];
        }
    }

    private sealed class Counters
    {
        public int TotalObjects;
        public long TotalBytes;
        public int Planned;
        public int ReportOnly;
        public int Copied;
        public int Skipped;
        public int Failed;
        public int ProjectResolved;
        public int ProjectOrphan;
        public int DuplicateTargets;
        public readonly Dictionary<string, int> MapperStatus = new(StringComparer.Ordinal);
    }

    private sealed class DbCounters
    {
        public int FileMgmtRows;
        public int FileMgmtUnmappable;
        public int MessageRows;
        public int MessageNullPath;
        public int MessageChecked;
        public int ModifyRows;
        public int ModifyNullPath;
        public int ModifyChecked;
        public int Checked;
        public int Verified;
        public int Missing;
        public int Unmappable;
    }

    /// <summary>ProjectLookup 的记忆化包装：按 id 缓存，避免 24 万对象逐键开连接。</summary>
    private sealed class CachedLookup
    {
        private readonly ProjectLookup _inner;
        private readonly Dictionary<int, bool> _projectExists = new();
        private readonly Dictionary<int, int?> _reportToProject = new();
        private readonly Dictionary<int, int?> _signReportToReport = new();

        public CachedLookup(ProjectLookup inner) => _inner = inner;

        public bool ProjectExists(int id)
        {
            if (_projectExists.TryGetValue(id, out var cached)) return cached;
            var value = _inner.ProjectExists(id);
            _projectExists[id] = value;
            return value;
        }

        public int? ReportToProject(int id)
        {
            if (_reportToProject.TryGetValue(id, out var cached)) return cached;
            var value = _inner.ReportToProject(id);
            _reportToProject[id] = value;
            return value;
        }

        public int? SignReportToReport(int id)
        {
            if (_signReportToReport.TryGetValue(id, out var cached)) return cached;
            var value = _inner.SignReportToReport(id);
            _signReportToReport[id] = value;
            return value;
        }
    }
}
