using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Services.Finance;
using Xunit;

namespace QQCPA.Server.Tests.Services;

public class FinanceNumberServiceTests
{
    [Fact]
    public void BuildNumber_formats_prefix_and_three_digit_sequence()
    {
        Assert.Equal("YS001", FinanceNumberService.BuildNumber(FinanceRecordKind.Receiveable, 1));
        Assert.Equal("SK999", FinanceNumberService.BuildNumber(FinanceRecordKind.HasReceived, 999));
        Assert.Equal("YF042", FinanceNumberService.BuildNumber(FinanceRecordKind.Payable, 42));
    }

    [Fact]
    public void BuildNumber_widens_past_999()
    {
        Assert.Equal("FK1000", FinanceNumberService.BuildNumber(FinanceRecordKind.HasPayable, 1000));
    }

    [Fact]
    public async Task NextNumber_increments_atomically_and_rolls_back()
    {
        await using var db = TestDb.Create();

        var before = await db.FinNumberSequences.AsNoTracking()
            .Where(s => s.SeqType == "YS")
            .Select(s => (int?)s.LastValue)
            .FirstOrDefaultAsync();

        await using var tx = await db.Database.BeginTransactionAsync();

        var first = await FinanceNumberService.NextNumberAsync(db, FinanceRecordKind.Receiveable);
        var second = await FinanceNumberService.NextNumberAsync(db, FinanceRecordKind.Receiveable);

        Assert.Equal(SequenceOf(first) + 1, SequenceOf(second));
        Assert.StartsWith("YS", first);

        await tx.RollbackAsync();

        var after = await db.FinNumberSequences.AsNoTracking()
            .Where(s => s.SeqType == "YS")
            .Select(s => (int?)s.LastValue)
            .FirstOrDefaultAsync();
        Assert.Equal(before, after);
    }

    private static int SequenceOf(string number)
        => int.Parse(number[2..]);
}
