namespace QQCPA.Server.Features.Shared;

/// <summary>流程实体适配器需要的最小状态：流程号、服务类型（用于候选流程收窄）、显示名。</summary>
public sealed record FlowEntityState(string TransactionGuid, int? ServiceTypeId, string DisplayName);
