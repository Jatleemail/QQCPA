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

    [Fact(DisplayName = "TC-CPS-02 历史合同编号已回填且与列表 SQL 语义全量一致")]
    public void Backfill_MatchesContractListSql_ForAllRows()
    {
        using var db = new SageLightDbContext();
        var conn = db.Database.GetDbConnection();
        conn.Open();

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT COUNT(*) FROM dbo.Contract_BaseInfo WHERE ContractNumber IS NOT NULL";
            var backfilled = Convert.ToInt32(cmd.ExecuteScalar());
            Assert.True(backfilled > 19000, $"回填行数过少，疑似未执行回填：{backfilled}");
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"
;WITH calc AS (
    SELECT c.ContractID, c.ContractNumber,
           CASE WHEN nr.Expression IS NULL THEN NULL
                ELSE REPLACE(REPLACE(REPLACE(nr.Expression,
                    '{CustomerName}', ISNULL(cust.Name, '')),
                    '{Annual}', ISNULL(c.Annual, '')),
                    '{SequenceNumber}', ISNULL(NULLIF(c.SequenceNumber, ''), ''))
           END AS Expected
    FROM dbo.Contract_BaseInfo c
    OUTER APPLY (
        SELECT TOP 1 pn.Expression
        FROM dbo.Contract_NumberRule pn
        INNER JOIN dbo.Sys_Institution si ON pn.InstitutionID = si.InstitutionID
        WHERE pn.Annual = c.Annual
          AND CHARINDEX(',' + CAST(pn.InstitutionID AS nvarchar(20)) + ',',
                        ',' + ISNULL(c.InstitutionID, '') + ',') > 0
    ) nr
    OUTER APPLY (
        SELECT TOP 1 co.Name
        FROM dbo.Cust_Organization co
        WHERE co.CustID IN (
            SELECT TRY_CAST(s.value AS int)
            FROM STRING_SPLIT(ISNULL(c.Customers, ''), ',') s)
    ) cust
    WHERE c.ContractNumber IS NOT NULL
)
SELECT COUNT(*)
FROM calc
WHERE ISNULL(ContractNumber, '') <> ISNULL(Expected, '')";
            var mismatches = Convert.ToInt32(cmd.ExecuteScalar());
            Assert.Equal(0, mismatches);
        }
    }
}
