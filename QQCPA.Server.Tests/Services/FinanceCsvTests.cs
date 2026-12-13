using QQCPA.Server.Services.Finance;
using Xunit;

namespace QQCPA.Server.Tests.Services;

public class FinanceCsvTests
{
    [Theory]
    [InlineData("=SUM(A1)", "'=SUM(A1)")]
    [InlineData("+1", "'+1")]
    [InlineData("-100", "'-100")]
    [InlineData("@cmd", "'@cmd")]
    [InlineData("普通文本", "普通文本")]
    public void Escape_prefixes_formula_characters(string input, string expected)
    {
        Assert.Equal(expected, FinanceCsv.Escape(input));
    }

    [Fact]
    public void Escape_quotes_delimiters_and_quotes()
    {
        Assert.Equal("\"a,b\"", FinanceCsv.Escape("a,b"));
        Assert.Equal("\"a\"\"b\"", FinanceCsv.Escape("a\"b"));
        Assert.Equal("\"a\nb\"", FinanceCsv.Escape("a\nb"));
        Assert.Equal(string.Empty, FinanceCsv.Escape(null));
    }
}
