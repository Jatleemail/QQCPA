namespace QQCPA.Server.Features.UC012_ProjectDetail;

/// <summary>
/// 流程对话框（FlowDialog）的业务操作契约：项目流程（FlowActionService）与
/// 报告流程（UC010 ReportFlowService）都实现它，界面组件按业务模块注入。
/// </summary>
public interface IFlowDialogOperations
{
    Task<List<FlowCandidate>> GetStartCandidatesAsync(int entityId);
    Task<FlowCurrentInfo?> GetCurrentInfoAsync(int entityId);
    Task<FlowActionResult> StartAsync(int entityId, int userId, int flowId, string? opinion);
    Task<FlowActionResult> GotoAsync(int entityId, int userId, int? nextNodeId, string? opinion);
    Task<FlowActionResult> BackAsync(int entityId, int userId, string? opinion);
}
