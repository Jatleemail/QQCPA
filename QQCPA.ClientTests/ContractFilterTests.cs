using QQCPA.Helpers;
using QQCPA.Views.CustomerManagement;

namespace QQCPA.ClientTests;

/// <summary>
/// 合同列表筛选：年度条件拼装与列名限定（Contract_BaseInfo c.Annual）。
/// </summary>
public class ContractFilterTests
{
    [Fact]
    public void Annual_AddsExactMatchFilter()
    {
        var filter = new ContractFilter { Annual = "2024" };

        Assert.Contains("Annual:2024", filter.BuildFilters());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Annual_Empty_IsIgnored(string annual)
    {
        var filter = new ContractFilter { Annual = annual };

        Assert.DoesNotContain(filter.BuildFilters(), f => f.StartsWith("Annual:"));
    }

    [Fact]
    public void Annual_Filter_IsQualifiedToContractAlias()
    {
        var where = CombinationFilter.BuildWhere(new ContractFilter { Annual = "2024" }.BuildFilters());

        var sql = ContractListPage.BuildListSql(where, string.Empty);

        Assert.Contains("cast(c.Annual as nvarchar)", sql);
    }
}
