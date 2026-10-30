using System;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ReportNumberSchemaTests
{
    public ReportNumberSchemaTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-RPTNUM-S01 编号列存在")]
    public void Columns_Exist()
    {
        using var db = new SageLightDbContext();
        var conn = db.Database.GetDbConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT
  COL_LENGTH('dbo.Proj_ReportInfo','ReportNumber'),
  COL_LENGTH('dbo.Proj_ReportInfo','ReportFolderName'),
  COL_LENGTH('dbo.Proj_SignReport','ModifyNumber'),
  COL_LENGTH('dbo.Proj_SignReport','ModifyFolderName')";
        using var reader = cmd.ExecuteReader();
        Assert.True(reader.Read());
        for (var i = 0; i < 4; i++)
            Assert.False(reader.IsDBNull(i), $"第 {i + 1} 个编号列不存在");
    }

    [Fact(DisplayName = "TC-RPTNUM-S02 历史报告/修改编号已回填")]
    public void Historical_Rows_Backfilled()
    {
        using var db = new SageLightDbContext();
        var conn = db.Database.GetDbConnection();
        conn.Open();

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT COUNT(*) FROM dbo.Proj_ReportInfo WHERE ReportNumber IS NULL";
            var missing = Convert.ToInt32(cmd.ExecuteScalar());
            Assert.True(missing == 0, $"仍有 {missing} 份报告没有编号");
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"SELECT COUNT(*) FROM dbo.Proj_SignReport s
                                JOIN dbo.Proj_ReportInfo r ON r.ReportID = s.ReportID
                                WHERE r.ReportNumber IS NOT NULL AND s.ModifyNumber IS NULL";
            var missing = Convert.ToInt32(cmd.ExecuteScalar());
            Assert.True(missing == 0, $"仍有 {missing} 条修改记录没有编号");
        }
    }

    [Fact(DisplayName = "TC-RPTNUM-S03 报告编号全库唯一")]
    public void ReportNumber_Unique()
    {
        using var db = new SageLightDbContext();
        var conn = db.Database.GetDbConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"SELECT COUNT(*) FROM (
            SELECT ReportNumber FROM dbo.Proj_ReportInfo
            WHERE ReportNumber IS NOT NULL
            GROUP BY ReportNumber HAVING COUNT(*) > 1) x";
        Assert.Equal(0, Convert.ToInt32(cmd.ExecuteScalar()));
    }
}
