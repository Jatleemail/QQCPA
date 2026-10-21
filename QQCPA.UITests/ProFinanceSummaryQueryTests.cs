using System;
using System.Linq;
using QQCPA.Data;
using QQCPA.Views.FinanceManagement;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 项目财务总表集合化查询（预聚合 LEFT JOIN）的后端直测：
/// 验证改写后的结果与原「每项目 4 个相关子查询」逐项一致，且覆盖全部项目。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class ProFinanceSummaryQueryTests
{
    private readonly ITestOutputHelper _out;

    public ProFinanceSummaryQueryTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-PROFIN-01 抽样项目的四项汇总与明细表直接求和一致")]
    public void TC_PROFIN_01_Totals_Match_Direct_Sums()
    {
        TestConfigBootstrap.Ensure();

        using var db = new SageLightDbContext();
        var rows = ProFinanceDataSummaryPage.QuerySummary(db);

        // 取有明细的项目作为抽样，另加一个无明细的项目验证 0 值。
        var sampleIds = db.ContractReceiveables
            .Where(r => r.ProjectId != null)
            .Select(r => r.ProjectId!.Value)
            .Distinct()
            .OrderBy(id => id)
            .Take(5)
            .ToList();

        Assert.NotEmpty(sampleIds);
        foreach (var id in sampleIds)
        {
            var row = rows.Single(r => r.ProjectId == id);
            Assert.Equal(Expected(db, id).rec, row.AccountReceiveable);
            Assert.Equal(Expected(db, id).hr, row.HasAmount);
            Assert.Equal(Expected(db, id).pay, row.Payable);
            Assert.Equal(Expected(db, id).hp, row.HasPayable);
        }

        var noDetailId = db.ProjBaseInfos
            .Select(p => p.ProjectId)
            .Where(id => !db.ContractReceiveables.Any(r => r.ProjectId == id)
                      && !db.FinaHasReceiveds.Any(r => r.ProjectId == id)
                      && !db.ContractPayables.Any(r => r.ProjectId == id)
                      && !db.FinaHasPayables.Any(r => r.ProjectId == id))
            .First();
        var noDetail = rows.Single(r => r.ProjectId == noDetailId);
        Assert.Equal(0m, noDetail.AccountReceiveable);
        Assert.Equal(0m, noDetail.HasAmount);
        Assert.Equal(0m, noDetail.Payable);
        Assert.Equal(0m, noDetail.HasPayable);

        _out.WriteLine($"抽样 {sampleIds.Count} 个项目金额一致；无明细项目 {noDetailId} 为 0 ✓");
    }

    [Fact(DisplayName = "TC-PROFIN-02 返回行数等于项目总数")]
    public void TC_PROFIN_02_Row_Count_Equals_Project_Count()
    {
        TestConfigBootstrap.Ensure();

        using var db = new SageLightDbContext();
        var expected = db.ProjBaseInfos.Count();
        var actual = ProFinanceDataSummaryPage.QuerySummary(db).Count;

        _out.WriteLine($"Proj_BaseInfo={expected}，汇总行={actual}");
        Assert.Equal(expected, actual);
    }

    private static (decimal rec, decimal hr, decimal pay, decimal hp) Expected(SageLightDbContext db, int projectId)
        => (
            db.ContractReceiveables.Where(r => r.ProjectId == projectId).Sum(r => r.Amount ?? 0),
            db.FinaHasReceiveds.Where(r => r.ProjectId == projectId).Sum(r => r.Amount ?? 0),
            db.ContractPayables.Where(r => r.ProjectId == projectId).Sum(r => r.Amount ?? 0),
            db.FinaHasPayables.Where(r => r.ProjectId == projectId).Sum(r => r.Amount ?? 0));
}
