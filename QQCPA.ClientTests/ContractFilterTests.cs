using QQCPA.Helpers;
using QQCPA.Views.CustomerManagement;

namespace QQCPA.ClientTests;

/// <summary>
/// 合同列表筛选：年度多选条件拼装与列名限定（Contract_BaseInfo c.Annual）。
/// </summary>
public class ContractFilterTests
{
    [Fact]
    public void Annuals_AddOrFilterForMultipleYears()
    {
        var filter = new ContractFilter { Annuals = new List<string> { "2023", "2024" } };

        Assert.Contains("Annual|or:2023,2024", filter.BuildFilters());
    }

    [Fact]
    public void Annuals_SingleYear_UsesSameOrBranch()
    {
        var filter = new ContractFilter { Annuals = new List<string> { "2024" } };

        Assert.Contains("Annual|or:2024", filter.BuildFilters());
    }

    [Fact]
    public void Annuals_Empty_IsIgnored()
    {
        var filter = new ContractFilter { Annuals = new List<string>() };

        Assert.DoesNotContain(filter.BuildFilters(), f => f.StartsWith("Annual"));
    }

    [Fact]
    public void Annuals_Filter_IsQualifiedToContractAlias()
    {
        var where = CombinationFilter.BuildWhere(
            new ContractFilter { Annuals = new List<string> { "2023", "2024" } }.BuildFilters());

        var sql = ContractListPage.BuildListSql(where, string.Empty);

        Assert.Contains("cast(c.Annual as nvarchar)", sql);
        Assert.Contains("2023", sql);
        Assert.Contains("2024", sql);
    }
}
