using QQCPA.Server.Features.UC015_Collection;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC015_Collection;

public class CollectionSplitRulesTests
{
    private static CollectionSplitEntry Entry(int? projectId, decimal? amount, DateTime? begin = null, DateTime? end = null)
        => new(0, 1, projectId, amount, begin, end);

    [Fact]
    public void Validate_entries_rejects_empty_list()
    {
        var error = CollectionSplitRules.ValidateEntries(Array.Empty<CollectionSplitEntry>(), 100m);

        Assert.NotNull(error);
        Assert.Contains("尚未拆分", error);
    }

    [Fact]
    public void Validate_entries_rejects_missing_project_or_zero_amount()
    {
        Assert.NotNull(CollectionSplitRules.ValidateEntries(new[] { Entry(null, 100m) }, 100m));
        Assert.NotNull(CollectionSplitRules.ValidateEntries(new[] { Entry(53009, 0m) }, 0m));
    }

    [Fact]
    public void Validate_entries_rejects_sum_mismatch()
    {
        var error = CollectionSplitRules.ValidateEntries(new[] { Entry(53009, 90m) }, 100m);

        Assert.NotNull(error);
        Assert.Contains("90.00", error);
        Assert.Contains("100.00", error);
    }

    [Fact]
    public void Validate_entries_accepts_exact_sum()
    {
        var error = CollectionSplitRules.ValidateEntries(
            new[] { Entry(53009, 60m), Entry(53006, 40m) }, 100m);

        Assert.Null(error);
    }

    [Fact]
    public void Financial_service_requires_period()
    {
        var entries = new[] { Entry(53009, 100m) };

        Assert.NotNull(CollectionSplitRules.ValidateFinancialPeriods(
            entries, new Dictionary<int, int> { [53009] = 68 }));
        Assert.Null(CollectionSplitRules.ValidateFinancialPeriods(
            entries, new Dictionary<int, int> { [53009] = 5 }));
    }

    [Fact]
    public async Task Project_receivable_allows_amount_within_remaining()
    {
        await using var db = TestDb.Create();

        var error = await CollectionSplitRules.ValidateProjectReceivableAsync(
            db, new[] { Entry(53009, 1000m) }, realCollectionId: 0);

        Assert.Null(error);
    }

    [Fact]
    public async Task Project_receivable_rejects_over_allocation()
    {
        await using var db = TestDb.Create();

        var error = await CollectionSplitRules.ValidateProjectReceivableAsync(
            db, new[] { Entry(53009, 12001m) }, realCollectionId: 0);

        Assert.NotNull(error);
        Assert.Contains("超过项目应收余额", error);
    }
}
