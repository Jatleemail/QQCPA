using System;
using System.IO;
using System.Linq;
using Microsoft.Data.SqlClient;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace QQCPA.UITests;

/// <summary>
/// L3 迁移对账的端到端入口：真实列举生产桶源前缀、真实扫描老库三表，产出
/// <c>docs/cos-migration-report.csv</c>。本套件对生产桶只读（只用 ListAll/HeadOrNull），
/// 跑一次即回答「老系统文件迁移到 COS QQCPA/ 成没成功、还差哪些没迁」。
///
/// 守卫：密钥缺失（<see cref="CosTestConfig.RequireCos"/>）或老库不可达时以明确原因失败，
/// 避免把环境问题误报成迁移缺口。
/// </summary>
[Trait("Category", "CosAudit")]
public class CosMigrationAuditTests
{
    /// <summary>报告允许出现的状态。dir-marker 是源前缀里的目录标记对象（键以 / 结尾），
    /// 单列该状态以免把「目录标记没迁」混进缺文件清单。</summary>
    private static readonly string[] LegalStatuses =
    {
        "copied", "missing", "size-mismatch", "report-only",
        "verify-hit", "verify-miss", "unmappable", "dir-marker",
    };

    private readonly ITestOutputHelper _output;

    public CosMigrationAuditTests(ITestOutputHelper output) => _output = output;

    [Fact(DisplayName = "TC-COS-AUDIT-01 全量对账：源对象 + 老库三表 → CSV 报告")]
    public void Audit_ProducesReport()
    {
        CosTestConfig.RequireCos();
        RequireLegacyDb(CosMigrationAudit.DefaultConnectionString);

        var audit = new CosMigrationAudit(CosMigrationAudit.DefaultConnectionString);
        var report = audit.Run();

        // 1) 明细非空，且每条状态都在合法枚举内。
        Assert.NotEmpty(report.Rows);
        foreach (var row in report.Rows)
            Assert.Contains(row.Status, LegalStatuses);

        // 2) 散置根对象（源前缀下无目录层级）一律 report-only，不算迁移失败。
        var rootObjects = report.Rows
            .Where(r => r.Kind == CosMigrationAudit.KindObject)
            .Where(r => r.Source.StartsWith(CosMigrationAudit.SourcePrefix, StringComparison.Ordinal))
            .Where(r =>
            {
                var rel = r.Source.Substring(CosMigrationAudit.SourcePrefix.Length);
                return rel.Length > 0 && rel.IndexOf('/') < 0;
            })
            .ToList();
        Assert.NotEmpty(rootObjects);
        Assert.All(rootObjects, r => Assert.Equal("report-only", r.Status));

        // 3) 目录标记对象单列 dir-marker，不能计入 missing（避免虚增未迁移清单）。
        var markers = report.Rows
            .Where(r => r.Kind == CosMigrationAudit.KindObject && r.Source.EndsWith("/", StringComparison.Ordinal))
            .ToList();
        Assert.All(markers, r => Assert.Equal("dir-marker", r.Status));
        Assert.DoesNotContain(markers, r => r.Status == "missing");

        // 4) 汇总计数必须与明细自洽（防止实现里漏算/错算）。
        Assert.Equal(report.Rows.Count(r => r.Status == "copied"), report.Copied);
        Assert.Equal(report.Rows.Count(r => r.Status == "missing"), report.Missing);
        Assert.Equal(report.Rows.Count(r => r.Status == "size-mismatch"), report.SizeMismatch);
        Assert.Equal(report.Rows.Count(r => r.Status == "report-only"), report.ReportOnly);
        Assert.Equal(report.Rows.Count(r => r.Status == "verify-hit"), report.VerifyHit);
        Assert.Equal(report.Rows.Count(r => r.Status == "verify-miss"), report.VerifyMiss);

        // 5) 老库三表都要实际参与核对（Proj_ModifyReportLog 当前为空时，这里至少要求查询路径被执行）。
        Assert.Contains(report.Rows, r => r.Kind == CosMigrationAudit.KindFileManagement);
        Assert.Contains(report.Rows, r => r.Kind == CosMigrationAudit.KindMessageBoard);

        // 6) CSV 存在、UTF-8 带 BOM、行数 = 明细数 + 表头。
        var csvPath = CosMigrationAudit.ReportPath;
        Assert.True(File.Exists(csvPath), $"CSV 报告未生成：{csvPath}");
        var bytes = File.ReadAllBytes(csvPath);
        Assert.True(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF,
            "CSV 必须 UTF-8 带 BOM（本机无 BOM 会按 GBK 解码导致中文乱码）。");
        var lines = File.ReadAllLines(csvPath);
        Assert.Equal(report.Rows.Count + 1, lines.Length);

        // 7) 汇总打给 ITestOutputHelper —— 这就是用户问题的答案。
        PrintSummary(report);
    }

    /// <summary>老库连通性守卫：失败时给出不含密码的明确原因。</summary>
    private static void RequireLegacyDb(string connString)
    {
        var builder = new SqlConnectionStringBuilder(connString);
        try
        {
            using var conn = new SqlConnection(connString);
            conn.Open();
            using var cmd = new SqlCommand("SELECT 1", conn);
            cmd.ExecuteScalar();
        }
        catch (Exception ex)
        {
            throw new XunitException(
                $"老库不可达（{builder.DataSource}/{builder.InitialCatalog}）：{ex.Message}。" +
                "L3 对账需要老库 sagelightdb 的三张文件表（File_Management / Sys_MessageBoard / Proj_ModifyReportLog）。");
        }
    }

    private void PrintSummary(MigrationAuditReport report)
    {
        _output.WriteLine("========== L3 COS 迁移对账汇总 ==========");
        _output.WriteLine($"明细总数：{report.Rows.Count}");
        _output.WriteLine($"源对象：copied={report.Copied}，missing={report.Missing}，size-mismatch={report.SizeMismatch}，report-only={report.ReportOnly}，dir-marker={report.DirMarkers}");
        _output.WriteLine($"老库核对：verify-hit={report.VerifyHit}，verify-miss={report.VerifyMiss}，unmappable={report.Unmappable}");

        // DestKey 记录实际命中位置（含对称兜底），故这里能如实统计真正落在隔离区的已迁移文件。
        var orphanCopied = report.Rows.Count(r =>
            r.Status == CosMigrationAudit.StatusCopied
            && r.DestKey.StartsWith(CosMigrationAudit.OrphanProjectPrefix, StringComparison.Ordinal));
        _output.WriteLine($"隔离区：copied 且实际落在 {CosMigrationAudit.OrphanProjectPrefix} 的文件 = {orphanCopied}");

        _output.WriteLine($"按 Kind 统计：object={Count(report, CosMigrationAudit.KindObject)}，db-fm={Count(report, CosMigrationAudit.KindFileManagement)}，db-mb={Count(report, CosMigrationAudit.KindMessageBoard)}，db-rmrl={Count(report, CosMigrationAudit.KindModifyReportLog)}");
        _output.WriteLine($"报告：{CosMigrationAudit.ReportPath}");

        _output.WriteLine("未迁移（missing，最多列 20 条）：");
        foreach (var row in report.Rows.Where(r => r.Status == "missing").Take(20))
            _output.WriteLine($"  {row.Source} -> {row.DestKey}（源 {row.SourceSize} 字节）");

        _output.WriteLine("老库核对未命中（verify-miss，最多列 20 条）：");
        foreach (var row in report.Rows.Where(r => r.Status == "verify-miss").Take(20))
            _output.WriteLine($"  [{row.Kind}] {row.Source} -> {row.DestKey}");
    }

    private static int Count(MigrationAuditReport report, string kind) =>
        report.Rows.Count(r => r.Kind == kind);
}
