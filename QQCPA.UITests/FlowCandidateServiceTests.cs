using System.Linq;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 启动流程时的候选流程筛选：
///   模块 → 服务类型（有匹配才收窄，无匹配回退模块级）→ 不再全量兜底。
/// 数据来自真实库（与 FinanceCrudTests 等后端直测一致）。
/// </summary>
public sealed class FlowCandidateServiceTests
{
    public FlowCandidateServiceTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-FLOWCAND-01 模块+服务类型命中时只返回该服务类型的流程")]
    public void ModuleAndServiceType_NarrowsToServiceType()
    {
        using var db = new SageLightDbContext();

        var all = FlowCandidateService.Resolve(db, "003002001", null);
        var narrowed = FlowCandidateService.Resolve(db, "003002001", 5);

        Assert.NotEmpty(narrowed);
        Assert.True(narrowed.Count < all.Count,
            $"服务类型 5 应比模块全量少，实际 {narrowed.Count}/{all.Count}");
        Assert.All(narrowed, f => Assert.Equal(5, f.FormType.ServiceTypeId));
    }

    [Fact(DisplayName = "TC-FLOWCAND-02 服务类型在模块内无匹配时回退到模块级")]
    public void ServiceTypeWithoutMatch_FallsBackToModule()
    {
        using var db = new SageLightDbContext();

        var all = FlowCandidateService.Resolve(db, "003002001", null);
        var fallback = FlowCandidateService.Resolve(db, "003002001", 1);

        Assert.Equal(
            all.Select(f => f.FlowId).OrderBy(id => id),
            fallback.Select(f => f.FlowId).OrderBy(id => id));
    }

    [Fact(DisplayName = "TC-FLOWCAND-03 发票模块只返回发票表单类型下的流程")]
    public void InvoiceModule_ReturnsInvoiceFlows()
    {
        using var db = new SageLightDbContext();

        var flows = FlowCandidateService.Resolve(db, WorkflowConfigService.InvoiceModuleId, null);

        Assert.NotEmpty(flows);
        Assert.All(flows, f => Assert.Equal(
            WorkflowConfigService.InvoiceModuleId, f.FormType.ModuleId));
        Assert.Contains(flows, f => f.FlowName == "发票流程");
    }

    [Fact(DisplayName = "TC-FLOWCAND-04 未知模块不返回任何流程（不再全量兜底）")]
    public void UnknownModule_ReturnsEmpty()
    {
        using var db = new SageLightDbContext();

        Assert.Empty(FlowCandidateService.Resolve(db, "999999", null));
    }

    [Fact(DisplayName = "TC-FLOWCAND-05 发票模块传服务类型无匹配时仍回退发票模块")]
    public void InvoiceModuleWithUnmatchedServiceType_FallsBackToInvoiceModule()
    {
        using var db = new SageLightDbContext();

        var moduleOnly = FlowCandidateService.Resolve(
            db, WorkflowConfigService.InvoiceModuleId, null);
        var withServiceType = FlowCandidateService.Resolve(
            db, WorkflowConfigService.InvoiceModuleId, 999999);

        Assert.Equal(
            moduleOnly.Select(f => f.FlowId).OrderBy(id => id),
            withServiceType.Select(f => f.FlowId).OrderBy(id => id));
    }
}
