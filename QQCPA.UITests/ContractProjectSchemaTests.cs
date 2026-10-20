using System;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ContractProjectSchemaTests
{
    public ContractProjectSchemaTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-CPS-01 ContractNumber / IsAutoCreated 列存在")]
    public void Columns_Exist()
    {
        using var db = new SageLightDbContext();
        var conn = db.Database.GetDbConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT
  COL_LENGTH('dbo.Contract_BaseInfo','ContractNumber'),
  COL_LENGTH('dbo.Contract_BaseInfo','IsAutoCreated')";
        using var reader = cmd.ExecuteReader();
        Assert.True(reader.Read());
        Assert.False(reader.IsDBNull(0), "Contract_BaseInfo.ContractNumber 列不存在");
        Assert.False(reader.IsDBNull(1), "Contract_BaseInfo.IsAutoCreated 列不存在");
    }

    [Fact(DisplayName = "TC-CPS-02 历史合同编号回填与旧函数抽样一致")]
    public void Backfill_MatchesLegacyFunction_ForSample()
    {
        using var db = new SageLightDbContext();
        var conn = db.Database.GetDbConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT COUNT(*)
FROM (
    SELECT TOP 500 c.ContractID, c.ContractNumber,
           dbo.F_GetContracttNumber(c.ContractID) AS Legacy
    FROM dbo.Contract_BaseInfo c
    WHERE c.ContractNumber IS NOT NULL
) t
WHERE ISNULL(t.ContractNumber,'') <> ISNULL(t.Legacy,'')";
        var mismatches = Convert.ToInt32(cmd.ExecuteScalar());
        Assert.Equal(0, mismatches);
    }
}
