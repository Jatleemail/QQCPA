using QQCPA.Server.Data.Entities;

namespace QQCPA.Server.Features.Shared;

/// <summary>
/// 流程实体适配：项目、发票、冲销各自决定流程号存在哪、节点状态写回哪、流转前后做什么。
/// FlowEngine 只负责与实体无关的流转机制。
/// </summary>
public interface IFlowEntityAdapter
{
    /// <summary>Flow_FormType.ModuleID。</summary>
    string ModuleId { get; }

    Task<FlowEntityState?> LoadEntityAsync(int entityId);

    Task SaveTransactionGuidAsync(int entityId, string guid);

    Task SyncStatusAsync(int? flowId, int? nodeId, string guid);

    /// <summary>当前用户是否有权启动该流程。</summary>
    Task<bool> CanStartAsync(int entityId, int userId);

    /// <summary>当前用户是否有权推进/退回该流程（当前处理人，或该实体的特权用户）。</summary>
    Task<bool> CanActAsync(int entityId, int userId);

    /// <summary>流转前校验；返回 null 表示通过。</summary>
    Task<string?> BeforeGotoAsync(int entityId, string guid);

    /// <summary>进入节点后的动作（项目编号生成等）；返回 null 表示成功。</summary>
    Task<string?> AfterEnterNodeAsync(int entityId, FlowNode? node, string guid);

    /// <summary>流程结束（无下一节点）后的动作（冲销完成等）；返回 null 表示成功。</summary>
    Task<string?> OnFlowEndedAsync(int entityId, string guid, int userId);
}
