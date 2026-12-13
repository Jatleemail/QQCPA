using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using QQCPA.Server.Data;

namespace QQCPA.Server.Services.Finance;

/// <summary>财务记录类型，决定编号前缀（YS/SK/YF/FK）。移植 WPF FinanceRecordKind。</summary>
public enum FinanceRecordKind
{
    /// <summary>应收：YS</summary>
    Receiveable,

    /// <summary>已收：SK</summary>
    HasReceived,

    /// <summary>应付：YF</summary>
    Payable,

    /// <summary>已付：FK</summary>
    HasPayable,
}

/// <summary>
/// 财务编号生成：类型前缀 + 三位全局序号（YS001 / SK001 / YF001 / FK001）。
/// 每类各自在 Fin_NumberSequence 上递增，取号在数据库端原子完成。
/// 编号只在新增时生成、生成后不可变；保存失败允许跳号。
/// </summary>
public static class FinanceNumberService
{
    public const int SuffixDigits = 3;

    public static string Prefix(FinanceRecordKind kind) => kind switch
    {
        FinanceRecordKind.Receiveable => "YS",
        FinanceRecordKind.HasReceived => "SK",
        FinanceRecordKind.Payable => "YF",
        FinanceRecordKind.HasPayable => "FK",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>格式化编号：序号 1 → YS001；超过 999 自然变四位。</summary>
    public static string BuildNumber(FinanceRecordKind kind, int sequence)
        => Prefix(kind) + sequence.ToString(new string('0', SuffixDigits));

    /// <summary>原子取下一个编号（MERGE + OUTPUT，立即占用序号）。</summary>
    public static async Task<string> NextNumberAsync(SageLightDbContext db, FinanceRecordKind kind)
        => BuildNumber(kind, await NextSequenceAsync(db, Prefix(kind)));

    private static async Task<int> NextSequenceAsync(SageLightDbContext db, string seqType)
    {
        var conn = db.Database.GetDbConnection();
        var shouldClose = conn.State != ConnectionState.Open;
        if (shouldClose) await conn.OpenAsync();

        try
        {
            using var cmd = conn.CreateCommand();
            var current = db.Database.CurrentTransaction;
            if (current != null) cmd.Transaction = current.GetDbTransaction();

            cmd.CommandText = """
                MERGE INTO dbo.Fin_NumberSequence WITH (HOLDLOCK) AS t
                USING (SELECT @SeqType AS SeqType) AS s ON t.SeqType = s.SeqType
                WHEN MATCHED THEN UPDATE SET LastValue = t.LastValue + 1
                WHEN NOT MATCHED THEN INSERT (SeqType, LastValue) VALUES (@SeqType, 1)
                OUTPUT inserted.LastValue;
                """;
            var p = cmd.CreateParameter();
            p.ParameterName = "@SeqType";
            p.DbType = DbType.String;
            p.Value = seqType;
            cmd.Parameters.Add(p);

            var value = await cmd.ExecuteScalarAsync();
            if (value is null or DBNull)
                throw new InvalidOperationException($"财务编号发号失败：{seqType}");
            return Convert.ToInt32(value);
        }
        finally
        {
            if (shouldClose) await conn.CloseAsync();
        }
    }
}
