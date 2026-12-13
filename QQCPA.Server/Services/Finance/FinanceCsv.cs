using System.Text;

namespace QQCPA.Server.Services.Finance;

/// <summary>财务 CSV 输出：防公式注入 + 引号转义。</summary>
public static class FinanceCsv
{
    private static readonly char[] FormulaPrefixes = { '=', '+', '-', '@', '\t', '\r' };

    public static string Escape(string? value)
    {
        var text = value ?? string.Empty;
        if (text.Length > 0 && Array.IndexOf(FormulaPrefixes, text[0]) >= 0)
            text = "'" + text;

        return text.Contains('"') || text.Contains(',') || text.Contains('\n') || text.Contains('\r')
            ? "\"" + text.Replace("\"", "\"\"") + "\""
            : text;
    }
}
