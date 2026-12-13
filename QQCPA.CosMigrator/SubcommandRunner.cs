using System.Text;
using Microsoft.Data.SqlClient;
using QQCPA.FileServer;

namespace QQCPA.CosMigrator;

/// <summary>
/// import / sync 两个新子命令的运行器。旧 COS→COS 仍由 Program 的无子命令路径处理。
/// 配置、根、COS 凭据都从 FileServer 目录读取，保证迁移目标与 FileServer 读取的完全一致。
/// </summary>
internal static class SubcommandRunner
{
    public static async Task<int> RunImportAsync(
        ImportCommand cmd,
        Func<int, bool> projectExists,
        Func<int, int?> reportToProject,
        Func<int, int?> signReportToReport,
        CancellationToken ct)
    {
        if (cmd.Source != "local")
            throw new NotSupportedException("import 当前只支持 --source local（老服务器磁盘目录）");

        var config = StorageConfig.Load(cmd.FileServerDir);
        var dest = cmd.Dest == "auto"
            ? config.Settings.Mode.ToString().ToLowerInvariant()
            : cmd.Dest;
        var roots = config.ToRoots();
        if (cmd.Move && dest == "cos")
            Console.WriteLine("警告: COS 目标不支持移动，--move 将退化为复制（源保留）。");
        var (sink, exists) = CreateSink(dest, config, roots);
        var dbRefs = LoadDbRefs(cmd.Conn, projectExists, reportToProject, signReportToReport);
        EnsureParent(cmd.Report);

        Console.WriteLine($"模式: {dest}");
        Console.WriteLine($"根: Chat={roots.ChatRoot} ProjectFiles={roots.ProjectFilesRoot} " +
                          $"Knowledge={roots.KnowledgeRoot} Legacy={roots.LegacyRoot}");

        using var report = new StreamWriter(cmd.Report, append: false, new UTF8Encoding(true));
        var importer = new LegacyImporter(sink, projectExists, reportToProject,
            signReportToReport, report, dbRefs.Index.Describe);
        var summary = await importer.RunAsync(
            new LegacyImportRequest(cmd.SourceRoot, cmd.IncludeRoot, cmd.DryRun, cmd.Move, cmd.Concurrency),
            ct);
        report.Flush();

        Console.WriteLine(
            $"文件: total={summary.Total} copied={summary.Copied} skipped={summary.Skipped} " +
            $"failed={summary.Failed} report-only={summary.ReportOnly} bytes={summary.TotalBytes}");

        if (cmd.DryRun)
        {
            Console.WriteLine("dry-run: 未写入目标，跳过 DB 对账。");
            Console.WriteLine($"报告: {Path.GetFullPath(cmd.Report)}");
            return summary.Failed > 0 ? 1 : 0;
        }

        var knownGaps = LoadKnownGaps(cmd.KnownGaps);
        var reconcilePath = cmd.Report + ".reconcile.csv";
        EnsureParent(reconcilePath);
        using var reconcileReport = new StreamWriter(reconcilePath, append: false, new UTF8Encoding(true));
        var reconcile = await new Reconciler(exists)
            .RunAsync(dbRefs.Rows, knownGaps, reconcileReport, ct);
        reconcileReport.Flush();

        Console.WriteLine(
            $"对账: checked={reconcile.Checked} verified={reconcile.Verified} " +
            $"known-gap={reconcile.KnownGap} missing={reconcile.Missing} unmappable={dbRefs.Unmappable}");
        Console.WriteLine($"报告: {Path.GetFullPath(cmd.Report)}");
        Console.WriteLine($"对账报告: {Path.GetFullPath(reconcilePath)}");

        return summary.Failed > 0 || reconcile.Missing > 0 ? 1 : 0;
    }

    public static async Task<int> RunSyncAsync(
        SyncCommand cmd,
        Func<int, bool>? projectExists,
        Func<int, int?>? reportToProject,
        Func<int, int?>? signReportToReport,
        CancellationToken ct)
    {
        var config = StorageConfig.Load(cmd.FileServerDir);
        var roots = config.ToRoots();

        ICosStorage? cos = null;
        if (cmd.From == "cos" || cmd.To == "cos")
        {
            if (!config.HasCosCredentials)
                throw new InvalidOperationException(
                    "COS 密钥缺失：请在 FileServer 的 appsettings.local.json 填写 Cos:SecretId/SecretKey");
            cos = new CosStorageService(config.CosBucket, config.CosRegion,
                config.CosSecretId!, config.CosSecretKey!);
        }
        if (cos is null)
            throw new InvalidOperationException("sync 的 --from / --to 至少一端必须是 cos");

        var runner = new SyncRunner(roots, new LocalBlobSink(roots), new CosBlobSink(cos), cos);
        EnsureParent(cmd.Report);
        using var report = new StreamWriter(cmd.Report, append: false, new UTF8Encoding(true));
        var summary = cmd.From == "local"
            ? await runner.RunLocalToCosAsync(includeEmptyDirs: true, report, ct)
            : await runner.RunCosToLocalAsync(report, ct);
        report.Flush();

        Console.WriteLine(
            $"sync {cmd.From}->{cmd.To}: total={summary.Total} copied={summary.Copied} " +
            $"skipped={summary.Skipped} failed={summary.Failed}");
        Console.WriteLine($"报告: {Path.GetFullPath(cmd.Report)}");

        if (cmd.Conn is null || projectExists is null || reportToProject is null || signReportToReport is null)
        {
            Console.WriteLine("未提供 --conn，跳过 DB 对账。");
            return summary.Failed > 0 ? 1 : 0;
        }

        var dbRefs = LoadDbRefs(cmd.Conn, projectExists, reportToProject, signReportToReport);
        Func<string, Task<bool>> exists = cmd.To == "cos"
            ? key => HeadExistsAsync(cos!, key)
            : key => Task.FromResult(File.Exists(StoragePaths.ToLocalPath(key, roots)));
        var reconcilePath = cmd.Report + ".reconcile.csv";
        EnsureParent(reconcilePath);
        using var reconcileReport = new StreamWriter(reconcilePath, append: false, new UTF8Encoding(true));
        var reconcile = await new Reconciler(exists)
            .RunAsync(dbRefs.Rows, LoadKnownGaps(cmd.KnownGaps), reconcileReport, ct);
        reconcileReport.Flush();

        Console.WriteLine(
            $"对账: checked={reconcile.Checked} verified={reconcile.Verified} " +
            $"known-gap={reconcile.KnownGap} missing={reconcile.Missing} unmappable={dbRefs.Unmappable}");
        Console.WriteLine($"对账报告: {Path.GetFullPath(reconcilePath)}");
        return summary.Failed > 0 || reconcile.Missing > 0 ? 1 : 0;
    }

    private static (IBlobSink Sink, Func<string, Task<bool>> Exists) CreateSink(
        string dest, StorageConfig config, StorageRoots roots)
    {
        if (dest == "local")
        {
            var sink = new LocalBlobSink(roots);
            return (sink, key => Task.FromResult(File.Exists(StoragePaths.ToLocalPath(key, roots))));
        }

        if (!config.HasCosCredentials)
            throw new InvalidOperationException(
                "COS 密钥缺失：请在 FileServer 的 appsettings.local.json 填写 Cos:SecretId/SecretKey");

        var cos = new CosStorageService(config.CosBucket, config.CosRegion,
            config.CosSecretId!, config.CosSecretKey!);
        return (new CosBlobSink(cos), key => HeadExistsAsync(cos, key));
    }

    private static async Task<bool> HeadExistsAsync(ICosStorage cos, string key)
        => await cos.HeadObjectAsync(key) is not null;

    private static DbRefs LoadDbRefs(
        string connString,
        Func<int, bool> projectExists,
        Func<int, int?> reportToProject,
        Func<int, int?> signReportToReport)
    {
        var rows = new List<DbRecordRef>();
        var index = new DbReferenceIndex();
        var unmappable = 0;

        using var conn = new SqlConnection(connString);
        conn.Open();

        void Add(string recordType, string displayId, string? relativePath)
        {
            var rel = DbPathRules.Normalize(relativePath);
            if (rel.Length == 0)
            {
                unmappable++;
                return;
            }

            var sourceKey = "Upload/" + rel;
            var target = KeyMapper.Map("Upload", "QQCPA", sourceKey,
                projectExists, reportToProject, signReportToReport, includeRoot: true);
            if (target?.DestKey is null)
            {
                unmappable++;
                return;
            }

            rows.Add(new DbRecordRef(recordType, sourceKey, target.DestKey,
                DbPathRules.RuntimeLogicalKey(rel), displayId));
            index.Add(sourceKey, recordType);
        }

        using (var sql = new SqlCommand(
                   "SELECT FileID, Name, Path, FullPath FROM File_Management ORDER BY FileID", conn)
               { CommandTimeout = 120 })
        using (var r = sql.ExecuteReader())
        {
            while (r.Read())
            {
                var id = r.GetInt32(0);
                var name = r.IsDBNull(1) ? string.Empty : r.GetString(1);
                var path = r.IsDBNull(2) ? null : r.GetString(2);
                var fullPath = r.IsDBNull(3) ? null : r.GetString(3);
                Add(DbRecordTypes.FileManagement, $"File_Management:{id}/{name}",
                    DbPathRules.FileManagementRelativePath(path, fullPath, name));
            }
        }

        using (var sql = new SqlCommand(
                   "SELECT ID, FilePath FROM Sys_MessageBoard ORDER BY ID", conn)
               { CommandTimeout = 120 })
        using (var r = sql.ExecuteReader())
        {
            while (r.Read())
            {
                var id = r.GetInt32(0);
                var path = r.IsDBNull(1) ? null : r.GetString(1);
                // 空 FilePath 是正常数据（本库 3812/3877 行为空），不算 unmappable。
                if (string.IsNullOrWhiteSpace(path)) continue;
                Add(DbRecordTypes.MessageBoard, $"Sys_MessageBoard:{id}", path);
            }
        }

        using (var sql = new SqlCommand(
                   "SELECT ReportID, DocPath FROM Proj_ModifyReportLog ORDER BY ReportID", conn)
               { CommandTimeout = 120 })
        using (var r = sql.ExecuteReader())
        {
            while (r.Read())
            {
                var id = r.GetInt32(0);
                var path = r.IsDBNull(1) ? null : r.GetString(1);
                if (string.IsNullOrWhiteSpace(path)) continue;
                Add(DbRecordTypes.ModifyReportLog, $"Proj_ModifyReportLog:{id}", path);
            }
        }

        return new DbRefs(rows, index, unmappable);
    }

    private static HashSet<string> LoadKnownGaps(string path)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return set;

        var sourceIndex = 0;
        var headerSeen = false;
        foreach (var line in File.ReadLines(path))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var fields = SplitCsv(line);
            if (!headerSeen)
            {
                var index = fields.FindIndex(f => f.Equals("SourceKey", StringComparison.OrdinalIgnoreCase));
                if (index < 0)
                    index = fields.FindIndex(f => f.Equals("SourcePath", StringComparison.OrdinalIgnoreCase));
                if (index >= 0)
                {
                    sourceIndex = index;
                    headerSeen = true;
                    continue;
                }
            }
            headerSeen = true;
            if (sourceIndex >= fields.Count) continue;
            var value = fields[sourceIndex].Trim();
            if (value.Length > 0) set.Add(value);
        }

        return set;
    }

    /// <summary>最小 CSV 解析：支持引号与 "" 转义，供 known-gaps 读取报告列。</summary>
    private static List<string> SplitCsv(string line)
    {
        var fields = new List<string>();
        var buffer = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        buffer.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    buffer.Append(ch);
                }
            }
            else if (ch == '"')
            {
                inQuotes = true;
            }
            else if (ch == ',')
            {
                fields.Add(buffer.ToString());
                buffer.Clear();
            }
            else
            {
                buffer.Append(ch);
            }
        }
        fields.Add(buffer.ToString());
        return fields;
    }

    private static void EnsureParent(string path)
    {
        var parent = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
    }

    private sealed record DbRefs(List<DbRecordRef> Rows, DbReferenceIndex Index, int Unmappable);
}
