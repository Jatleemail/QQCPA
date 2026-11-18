using System;

namespace QQCPA.UITests;

/// <summary>
/// 测试宿主（testhost.exe）下 ConfigurationManager 读取的是 testhost 的配置而非被测程序集 .config，
/// 导致 SageLightDbContext 取不到连接串。这里通过环境变量 SAGELIGHTDB_CONNECTION 注入连接串
/// （SageLightDbContext.OnConfiguring 已支持该回退）。
/// FTP 配置无需注入：FileService 在 AppSettings 缺失时默认 localhost:21 / qqcpa / qqcpa123，与本机一致。
/// </summary>
internal static class TestConfigBootstrap
{
    private static bool _done;
    private static readonly object _lock = new();

    private const string ConnString =
        "Server=localhost;Database=sagelightdb;User Id=sa;Password=1qaz!QAZ;TrustServerCertificate=True;Connect Timeout=30;Command Timeout=120";

    public static void Ensure()
    {
        if (_done) return;
        lock (_lock)
        {
            if (_done) return;
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SAGELIGHTDB_CONNECTION")))
                Environment.SetEnvironmentVariable("SAGELIGHTDB_CONNECTION", ConnString);
            // 全量测试默认不写审计日志，避免数百处 SaveChanges 污染真实日志；
            // 日志专项用例在用例内临时打开并由 Dispose 还原。
            QQCPA.Services.UserAuditLogService.Enabled = false;
            _done = true;
        }
    }
}
