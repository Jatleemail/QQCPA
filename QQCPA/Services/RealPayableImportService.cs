using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

public sealed record RealPayableImportProgress(int Done, int Total, string Current = "");

public sealed class RealPayableImportResult
{
    public List<RealPayableImportResultRow> Rows { get; init; } = new();
    public int Total => Rows.Count;
    public int Success => Rows.Count(r => r.IsSuccess);
    public int Fail => Total - Success;
}

public sealed class RealPayableImportResultRow
{
    public string Identifier { get; init; } = "";
    public string Title { get; init; } = "";
    public decimal? Amount { get; init; }
    public int DetailCount { get; init; }
    public decimal DetailAmount { get; init; }
    public int? RealPayableId { get; init; }
    public bool IsSuccess { get; init; }
    public string Message { get; init; } = "";
}
