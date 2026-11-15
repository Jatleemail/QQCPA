using System.Collections.Generic;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class RealPayableImportTests
{
    public RealPayableImportTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-RP-IMP-02 同文件已保留金额会扣减应付余额")]
    public void ValidateProjectPayable_WithPendingAllocation_BlocksOverAllocation()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        using var db = new SageLightDbContext();
        var pending = new Dictionary<int, decimal>
        {
            [project.ProjectId] = project.Remaining / 2m
        };

        var error = RealPayableSplitService.ValidateProjectPayable(
            new[] { new RealPayableSplitService.SplitEntry(
                project.ContractId, project.ProjectId, project.Remaining) },
            realPayableId: 0,
            db: db,
            pendingByProject: pending);

        Assert.NotNull(error);
        Assert.Contains("超过项目应付余额", error);
    }
}
