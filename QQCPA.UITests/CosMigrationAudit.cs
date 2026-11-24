using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Data.SqlClient;
using QQCPA.MigrationTool;

namespace QQCPA.UITests;

/// <summary>
/// L3 迁移对账：把「源 COS 前缀逐对象」与「老库三张文件表逐记录」推算出的期望目标键，
/// 与目标桶 <c>QQCPA/</c> 的全树列举（键 + 字节大小）做比对，产出
/// <c>docs/cos-migration-report.csv</c>。
///
/// 对生产桶严格只读：本类只调用 <see cref="CosReadOnlyAsserts.ListAll"/> 与
/// <see cref="CosReadOnlyAsserts.HeadOrNull"/>，不含任何写对象（上传/复制/删除）调用。
///
/// 为什么用「列举目标树」而不是逐对象 Head：实测源前缀 24.3 万个对象，逐对象 Head
/// （SDK 每次新建连接 + TLS 握手）需 44 分钟并产生上万 TIME_WAIT；全树列举只需约 1.5 分钟，
/// 键与大小信息完全相同。对列举中未命中的键仍用 HeadOrNull 复核一次，避免把列举异常误判为缺失。
///
/// 状态口径：
/// <list type="bullet">
/// <item>copied / missing / size-mismatch：源对象在目标桶已存在且等长 / 缺 / 长度不符。</item>
/// <item>report-only：源前缀根下的散置对象（无目录层级，无期望目标键），单列不判失败。</item>
/// <item>dir-marker：源前缀里键以 "/" 结尾的目录标记对象，单列不混入 missing 清单。</item>
/// <item>verify-hit / verify-miss：老库记录推出期望键后在目标桶命中 / 未命中。</item>
/// <item>unmappable：老库记录 Path 与 FullPath 均为 NULL（无法推算期望键）。</item>
/// </list>
///
/// 项目映射兜底：若老库查不到项目（最新项目可能晚于对账库快照），映射器会落
/// <c>ProjectFiles/_orphan/{category}/{id}</c>；此时再按「项目 ID + 历史文件 + 分类」检查一次
/// 目标桶，命中且等长仍记为 copied（否则会把已迁移文件虚报成 missing）。
///
/// 对称兜底（2026-11-24）：期望键与实际落点可能在「规范目录」与「_orphan」之间互换——
/// 映射器按当前老库快照推键，而文件是按迁移当时快照落盘的。因此定位时双向复核：
/// 规范键未命中再试 <c>_orphan</c> 键，<c>_orphan</c> 键未命中反试规范键。这样老库日后补全
/// 当前缺失的项目 ID 时，不会把当初落在隔离区的已迁移文件虚报成 missing（反之亦然）。
/// 命中后状态仍记 copied（不引入 copied-alt 这一新状态，保持汇总口径不变），DestKey 列写
/// 实际命中的键，使实际落点可见；summary 另单列 <c>_orphan</c> 下的 copied 数量。
/// </summary>
public sealed class CosMigrationAudit
{
    /// <summary>老系统 COS 源前缀（全量列举范围）。</summary>
    public const string SourcePrefix = "Oldsagelight/全企新系统/Upload/";

    /// <summary>目标 COS 前缀（全树列举范围）。</summary>
    public const string TargetPrefix = "QQCPA/";

    /// <summary>项目隔离区前缀（老库查不到项目 / 解析失败时的落点）。与迁移器的键格式保持一致。</summary>
    public const string OrphanProjectPrefix = "QQCPA/ProjectFiles/_orphan/";

    /// <summary>老库连接串，与 <c>QQCPA.MigrationTool/Program.cs</c> 的默认值一致（注意库名是 sagelightdb）。</summary>
    public const string DefaultConnectionString =
        "Server=localhost;Database=sagelightdb;User Id=sa;Password=1qaz!QAZ;TrustServerCertificate=True";

    public const string KindObject = "object";
    public const string KindFileManagement = "db-fm";
    public const string KindMessageBoard = "db-mb";
    public const string KindModifyReportLog = "db-rmrl";

    public const string StatusCopied = "copied";
    public const string StatusMissing = "missing";
    public const string StatusSizeMismatch = "size-mismatch";
    public const string StatusReportOnly = "report-only";
    public const string StatusVerifyHit = "verify-hit";
    public const string StatusVerifyMiss = "verify-miss";
    public const string StatusUnmappable = "unmappable";
    public const string StatusDirMarker = "dir-marker";

    private static readonly Lazy<string> RepoRoot = new(FindRepoRoot);

    private readonly string _connString;

    /// <summary>报告文件路径：<c>{仓库根}/docs/cos-migration-report.csv</c>（运行产物，已 gitignore）。</summary>
    public static string ReportPath => Path.Combine(RepoRoot.Value, "docs", "cos-migration-report.csv");

    /// <summary>创建对账器。<paramref name="connString"/> 指向老库 sagelightdb（只读查询）。</summary>
    public CosMigrationAudit(string connString)
    {
        _connString = string.IsNullOrWhiteSpace(connString)
            ? throw new ArgumentException("老库连接串不能为空。", nameof(connString))
            : connString;
    }

    /// <summary>
    /// 全量核对并写 CSV 报告。先全树列举目标桶（键 + 大小），再列举源前缀逐对象推算期望键并比对；
    /// 随后扫描老库三表逐条核对。任何 COS 读错误照常抛出，不静默吞掉。
    /// </summary>
    public MigrationAuditReport Run()
    {
        var (projectExists, reportToProject, signReportToReport) = CreateResolvers(_connString);

        // 一次列举目标树：后续源对象与老库记录都只做内存键/大小匹配。
        var targetIndex = LoadTargetIndex();
        var rows = new List<AuditRow>();

        // ① 源前缀全量对象。
        foreach (var item in CosReadOnlyAsserts.ListAll(SourcePrefix).OrderBy(i => i.Key, StringComparer.Ordinal))
        {
            var rel = item.Key.Substring(SourcePrefix.Length);

            // 目录标记对象（键以 "/" 结尾）：单列 dir-marker，不参与 missing 统计。
            if (item.Key.EndsWith("/", StringComparison.Ordinal))
            {
                var markerDest = rel.Length == 0
                    ? null
                    : MigrationKeyMapping.ExpectedDestKey(rel, projectExists, reportToProject, signReportToReport);
                rows.Add(new AuditRow(KindObject, item.Key, markerDest ?? string.Empty, item.Size, null, StatusDirMarker));
                continue;
            }

            var destKey = MigrationKeyMapping.ExpectedDestKey(rel, projectExists, reportToProject, signReportToReport);
            if (destKey is null)
            {
                // 散置根对象：无目录层级，不可能是迁移失败。
                rows.Add(new AuditRow(KindObject, item.Key, string.Empty, item.Size, null, StatusReportOnly));
                continue;
            }

            // 对称兜底：映射器落 _orphan 时再按规范目录复核；期望规范键时反向再试 _orphan 键。
            var alternate = destKey.StartsWith(OrphanProjectPrefix, StringComparison.Ordinal)
                ? AlternateProjectKey(rel)
                : OrphanAlternateKey(rel);
            var (usedKey, destSize) = Locate(destKey, alternate, targetIndex);
            rows.Add(new AuditRow(KindObject, item.Key, usedKey, item.Size, destSize,
                ObjectStatus(item.Size, destSize)));
        }

        // ② 老库三表逐记录核对。
        AddFileManagementRows(rows, targetIndex, projectExists, reportToProject, signReportToReport);
        AddMessageBoardRows(rows, targetIndex, projectExists, reportToProject, signReportToReport);
        AddModifyReportLogRows(rows, targetIndex, projectExists, reportToProject, signReportToReport);

        var report = new MigrationAuditReport(
            Rows: rows,
            Copied: Count(rows, StatusCopied),
            Missing: Count(rows, StatusMissing),
            SizeMismatch: Count(rows, StatusSizeMismatch),
            ReportOnly: Count(rows, StatusReportOnly),
            VerifyHit: Count(rows, StatusVerifyHit),
            VerifyMiss: Count(rows, StatusVerifyMiss));

        WriteCsv(ReportPath, rows);
        return report;
    }

    /// <summary>全树列举目标前缀，构建 键 → 字节大小 索引（自动翻页）。</summary>
    private static Dictionary<string, long> LoadTargetIndex()
    {
        var index = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var item in CosReadOnlyAsserts.ListAll(TargetPrefix))
            index[item.Key] = item.Size;
        return index;
    }

    /// <summary>
    /// 在目标索引里定位期望键（或对称兜底键）。索引未命中时再用 HeadOrNull 复核一次：
    /// 命中说明是列举异常而非未迁移；确实 404 才返回 size=null（missing / verify-miss）。
    /// 返回的 DestKey 是实际命中的键（可能是兜底位置），供 CSV 展示真实落点。
    /// </summary>
    private static (string DestKey, long? DestSize) Locate(string destKey, string? alternate,
        IReadOnlyDictionary<string, long> targetIndex)
    {
        if (targetIndex.TryGetValue(destKey, out var size)) return (destKey, size);

        if (alternate is not null && targetIndex.TryGetValue(alternate, out var altSize))
            return (alternate, altSize);

        // 列举未命中：用 Head 复核（只对少量 miss 触发，开销可忽略）。
        if (CosReadOnlyAsserts.HeadOrNull(destKey) is { } head)
            return (destKey, head.Size);
        if (alternate is not null && CosReadOnlyAsserts.HeadOrNull(alternate) is { } altHead)
            return (alternate, altHead.Size);

        return (destKey, null);
    }

    /// <summary>源对象状态：目标存在且等长 → copied；存在但长度不同 → size-mismatch；不存在 → missing。</summary>
    private static string ObjectStatus(long sourceSize, long? destSize) =>
        destSize is null ? StatusMissing
        : destSize.Value != sourceSize ? StatusSizeMismatch
        : StatusCopied;

    /// <summary>
    /// 为落 _orphan 的项目对象推算「项目确实存在时」的规范目标键：
    /// <c>QQCPA/ProjectFiles/{id}/历史文件/{分类}/{tail}</c>。只覆盖分类明确的
    /// Base/Communication/Summary；Report/ReportModification 需要报告→项目关联，无法仅凭源键推出。
    /// </summary>
    private static string? AlternateProjectKey(string rel)
    {
        var parts = rel.Split('/');
        if (parts.Length < 4
            || !parts[0].Equals("Project", StringComparison.OrdinalIgnoreCase)
            || !parts[1].Equals("Project", StringComparison.OrdinalIgnoreCase)
            || !int.TryParse(parts[3], out var projectId))
        {
            return null;
        }

        var categoryFolder = parts[2] switch
        {
            "Base" => ProjectPathResolver.BaseCategory,
            "Communication" => ProjectPathResolver.CommunicationCategory,
            "Summary" => ProjectPathResolver.SummaryCategory,
            _ => null,
        };
        if (categoryFolder is null) return null;

        var tail = parts.Length > 4 ? "/" + string.Join("/", parts, 4, parts.Length - 4) : string.Empty;
        // 「历史文件」这一层名以 ProjectPathResolver.HistoryRootName / ProjectTarget.RelativePath
        // 为唯一事实来源（此处用常量拼接，避免两边字面量漂移）。
        return $"{TargetPrefix}ProjectFiles/{projectId}/{ProjectPathResolver.HistoryRootName}/{categoryFolder}{tail}";
    }

    /// <summary>
    /// 反向兜底：期望键落在规范项目目录时，按源键推算同一文件的隔离区键
    /// <c>QQCPA/ProjectFiles/_orphan/{源分类}/{id}{tail}</c>（保留源分类原名，与迁移器一致）。
    /// 迁移时项目若不在当时的老库快照里，文件会落 _orphan；老库日后补全项目 ID 后，
    /// 仅凭规范键定位会漏找。只覆盖 Project/Project/{分类}/{数字 id} 形式的源键。
    /// </summary>
    private static string? OrphanAlternateKey(string rel)
    {
        var parts = rel.Split('/');
        if (parts.Length < 4
            || !parts[0].Equals("Project", StringComparison.OrdinalIgnoreCase)
            || !parts[1].Equals("Project", StringComparison.OrdinalIgnoreCase)
            || !int.TryParse(parts[3], out _))
        {
            return null;
        }

        var tail = parts.Length > 4 ? "/" + string.Join("/", parts, 4, parts.Length - 4) : string.Empty;
        return $"{OrphanProjectPrefix}{parts[2]}/{parts[3]}{tail}";
    }

    /// <summary>File_Management：优先用 FullPath（完整路径），否则 Path + "/" + Name；
    /// Path 与 FullPath 均 NULL 的记录无法推算，记 unmappable。</summary>
    private void AddFileManagementRows(List<AuditRow> rows, Dictionary<string, long> targetIndex,
        Func<int, bool> projectExists, Func<int, int?> reportToProject, Func<int, int?> signReportToReport)
    {
        using var conn = new SqlConnection(_connString);
        conn.Open();
        using var cmd = new SqlCommand(
            "SELECT FileID, Path, FullPath, Name, FileSize FROM File_Management ORDER BY FileID", conn);
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            var fileId = reader.GetInt32(0);
            var path = reader.IsDBNull(1) ? null : reader.GetString(1);
            var fullPath = reader.IsDBNull(2) ? null : reader.GetString(2);
            var name = reader.GetString(3);
            long? fileSize = reader.IsDBNull(4) ? null : Convert.ToInt64(reader.GetValue(4));

            // 老库路径可能是 "\" 分隔或带前导 "/"（相对 Upload 根）：统一规范化后再推键。
            var rel = !string.IsNullOrWhiteSpace(fullPath)
                ? NormalizeDbPath(fullPath)
                : !string.IsNullOrWhiteSpace(path) ? NormalizeDbPath(path.TrimEnd('/') + "/" + name) : null;

            if (rel is null)
            {
                rows.Add(new AuditRow(KindFileManagement, $"[FileID={fileId}] {name}",
                    string.Empty, fileSize, null, StatusUnmappable));
                continue;
            }

            var source = fullPath ?? path!.TrimEnd('/') + "/" + name;
            AddDbRow(rows, targetIndex, KindFileManagement, source, rel, fileSize,
                projectExists, reportToProject, signReportToReport);
        }
    }

    /// <summary>Sys_MessageBoard：只核对带附件的记录（FilePath 非空）；消息正文无附件不需要迁移。</summary>
    private void AddMessageBoardRows(List<AuditRow> rows, Dictionary<string, long> targetIndex,
        Func<int, bool> projectExists, Func<int, int?> reportToProject, Func<int, int?> signReportToReport)
    {
        using var conn = new SqlConnection(_connString);
        conn.Open();
        using var cmd = new SqlCommand(
            "SELECT ID, FilePath FROM Sys_MessageBoard " +
            "WHERE FilePath IS NOT NULL AND LTRIM(RTRIM(FilePath)) <> '' ORDER BY ID", conn);
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            var filePath = reader.GetString(1);
            var rel = NormalizeDbPath(filePath);
            if (rel is null)
            {
                rows.Add(new AuditRow(KindMessageBoard, filePath, string.Empty, null, null, StatusUnmappable));
                continue;
            }

            AddDbRow(rows, targetIndex, KindMessageBoard, filePath, rel, null,
                projectExists, reportToProject, signReportToReport);
        }
    }

    /// <summary>Proj_ModifyReportLog：DocPath 非空的报告修改附件逐条核对（当前老库该表可能为空）。</summary>
    private void AddModifyReportLogRows(List<AuditRow> rows, Dictionary<string, long> targetIndex,
        Func<int, bool> projectExists, Func<int, int?> reportToProject, Func<int, int?> signReportToReport)
    {
        using var conn = new SqlConnection(_connString);
        conn.Open();
        // 该表主键列名是 ReportLogID（不是 ID）；DocPath 是 nchar 形式的附件路径。
        using var cmd = new SqlCommand(
            "SELECT ReportLogID, DocPath FROM Proj_ModifyReportLog " +
            "WHERE DocPath IS NOT NULL AND LTRIM(RTRIM(DocPath)) <> '' ORDER BY ReportLogID", conn);
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            var docPath = reader.GetString(1);
            var rel = NormalizeDbPath(docPath);
            if (rel is null)
            {
                rows.Add(new AuditRow(KindModifyReportLog, docPath, string.Empty, null, null, StatusUnmappable));
                continue;
            }

            AddDbRow(rows, targetIndex, KindModifyReportLog, docPath, rel, null,
                projectExists, reportToProject, signReportToReport);
        }
    }

    /// <summary>单条老库记录：推期望键 → 目标索引定位 → verify-hit / verify-miss；推不出键记 unmappable。</summary>
    private static void AddDbRow(List<AuditRow> rows, Dictionary<string, long> targetIndex,
        string kind, string source, string rel, long? sourceSize,
        Func<int, bool> projectExists, Func<int, int?> reportToProject, Func<int, int?> signReportToReport)
    {
        var destKey = MigrationKeyMapping.ExpectedDestKey(rel, projectExists, reportToProject, signReportToReport);
        if (destKey is null)
        {
            // 理论上不到这里（DB 路径都有目录层级）；防御性归入 unmappable，避免误报 verify-miss。
            rows.Add(new AuditRow(kind, source, string.Empty, sourceSize, null, StatusUnmappable));
            return;
        }

        var (usedKey, destSize) = Locate(destKey, null, targetIndex);
        rows.Add(new AuditRow(kind, source, usedKey, sourceSize, destSize,
            destSize is null ? StatusVerifyMiss : StatusVerifyHit));
    }

    /// <summary>
    /// 老库路径 → 源前缀相对路径：反斜杠统一为 "/"，去掉相对 Upload 根的前导 "/"。
    /// 老系统存的是 <c>/BBS/123/x.jpg</c>、<c>/Knowledge/File/...</c> 这类 Upload 内路径。
    /// </summary>
    private static string? NormalizeDbPath(string? dbPath)
    {
        if (string.IsNullOrWhiteSpace(dbPath)) return null;

        var normalized = dbPath.Trim().Replace('\\', '/').TrimStart('/');
        while (normalized.Contains("//", StringComparison.Ordinal))
            normalized = normalized.Replace("//", "/", StringComparison.Ordinal);

        return normalized.Length == 0 ? null : normalized;
    }

    /// <summary>
    /// 用 <see cref="ProjectLookup"/> 的查询语义创建 resolver 委托，并按 id 记忆化：
    /// 源前缀里同一项目/报告/签报会重复出现，避免每个对象各开一次 DB 连接查同样的 id。
    /// ProjectLookup 每次查询自开连接（沿用 MigrationTool 的既有写法），记忆化只减少重复查询。
    /// </summary>
    private static (Func<int, bool> ProjectExists, Func<int, int?> ReportToProject, Func<int, int?> SignReportToReport)
        CreateResolvers(string connString)
    {
        var lookup = new ProjectLookup(connString);
        var exists = new Dictionary<int, bool>();
        var report = new Dictionary<int, int?>();
        var sign = new Dictionary<int, int?>();

        bool ProjectExists(int id)
        {
            if (exists.TryGetValue(id, out var cached)) return cached;
            var value = lookup.ProjectExists(id);
            exists[id] = value;
            return value;
        }

        int? ReportToProject(int id)
        {
            if (report.TryGetValue(id, out var cached)) return cached;
            var value = lookup.ReportToProject(id);
            report[id] = value;
            return value;
        }

        int? SignReportToReport(int id)
        {
            if (sign.TryGetValue(id, out var cached)) return cached;
            var value = lookup.SignReportToReport(id);
            sign[id] = value;
            return value;
        }

        return (ProjectExists, ReportToProject, SignReportToReport);
    }

    /// <summary>UTF-8 带 BOM 写 CSV（本机无 BOM 会被按 GBK 解码而中文乱码）。</summary>
    private static void WriteCsv(string path, IReadOnlyList<AuditRow> rows)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var writer = new StreamWriter(path, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        writer.WriteLine("Kind,Source,DestKey,SourceSize,DestSize,Status");
        foreach (var row in rows)
        {
            writer.WriteLine(string.Join(",",
                Escape(row.Kind),
                Escape(row.Source),
                Escape(row.DestKey),
                Escape(row.SourceSize?.ToString(CultureInfo.InvariantCulture)),
                Escape(row.DestSize?.ToString(CultureInfo.InvariantCulture)),
                Escape(row.Status)));
        }
    }

    /// <summary>RFC4180 字段转义；文件名里的 CR/LF 换成空格，保证一行一条明细。</summary>
    private static string Escape(string? value)
    {
        if (value is null) return string.Empty;

        var text = value.Replace('\r', ' ').Replace('\n', ' ');
        if (text.Contains(',') || text.Contains('"'))
            text = "\"" + text.Replace("\"", "\"\"") + "\"";

        return text;
    }

    private static int Count(IReadOnlyList<AuditRow> rows, string status) =>
        rows.Count(r => r.Status == status);

    /// <summary>从测试运行目录逐级向上找 QQCPA.sln，确保报告落在仓库 docs/ 而非 bin 下。</summary>
    private static string FindRepoRoot()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "QQCPA.sln"))) return dir.FullName;
            }
        }

        throw new InvalidOperationException(
            "找不到仓库根（含 QQCPA.sln 的目录），无法确定 docs/cos-migration-report.csv 的落点。");
    }
}

/// <summary>一次对账的汇总：逐条明细 + 六类计数（明细里的 dir-marker/unmappable 另由计算属性给出）。</summary>
public sealed record MigrationAuditReport(
    IReadOnlyList<AuditRow> Rows,
    int Copied, int Missing, int SizeMismatch, int ReportOnly, int VerifyHit, int VerifyMiss)
{
    /// <summary>老库记录无法推算期望键（Path 与 FullPath 均 NULL）的条数。</summary>
    public int Unmappable => Rows.Count(r => r.Status == CosMigrationAudit.StatusUnmappable);

    /// <summary>源前缀目录标记对象（键以 / 结尾）的条数；不计入 Missing。</summary>
    public int DirMarkers => Rows.Count(r => r.Status == CosMigrationAudit.StatusDirMarker);
}

/// <summary>逐对象/逐记录明细。DestKey 为空串表示无可推算目标键（report-only / unmappable）。</summary>
public sealed record AuditRow(
    string Kind, string Source, string DestKey, long? SourceSize, long? DestSize, string Status);
