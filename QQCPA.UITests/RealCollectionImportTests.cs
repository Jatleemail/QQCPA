using System.Collections.Generic;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class RealCollectionImportTests
{
    public RealCollectionImportTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-RC-IMP-02 同文件已保留金额会扣减应收余额")]
    public void ValidateProjectReceivable_WithPendingAllocation_BlocksOverAllocation()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        using var db = new SageLightDbContext();
        // 先保留一半，再分配全额：余额仍为正，因此命中「超过应收余额」而非「已收满」。
        var pending = new Dictionary<int, decimal>
        {
            [project.ProjectId] = project.Remaining / 2m
        };

        var error = RealCollectionSplitService.ValidateProjectReceivable(
            new[] { new RealCollectionSplitService.SplitEntry(
                project.ContractId, project.ProjectId, project.Remaining) },
            realCollectionId: 0,
            db: db,
            pendingByProject: pending);

        Assert.NotNull(error);
        Assert.Contains("超过项目应收余额", error);
    }
}
