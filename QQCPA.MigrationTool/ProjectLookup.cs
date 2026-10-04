using Microsoft.Data.SqlClient;

namespace QQCPA.MigrationTool;

/// <summary>只读业务 ID 解析（迁移零 DB 写入，spec 2026-10-04 §3）。</summary>
public sealed class ProjectLookup
{
    private readonly string _conn;

    public ProjectLookup(string connString) => _conn = connString;

    public bool ProjectExists(int projectId) =>
        ScalarLong("SELECT COUNT(1) FROM Proj_BaseInfo WHERE ProjectID = @id", projectId) > 0;

    public int? ReportToProject(int reportId) =>
        ScalarInt("SELECT ProjectID FROM Proj_ReportInfo WHERE ReportID = @id", reportId);

    public int? SignReportToReport(int signReportId) =>
        ScalarInt("SELECT ReportID FROM Proj_SignReport WHERE SignReportID = @id", signReportId);

    private long ScalarLong(string sql, int id)
    {
        using var conn = new SqlConnection(_conn);
        conn.Open();
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@id", id);
        // SqlClient 的 COUNT(1) 返回 Int32（与 EF 不同），用 Convert 兼容两种底层类型。
        return Convert.ToInt64(cmd.ExecuteScalar()!);
    }

    private int? ScalarInt(string sql, int id)
    {
        using var conn = new SqlConnection(_conn);
        conn.Open();
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@id", id);
        return cmd.ExecuteScalar() as int?;
    }
}
