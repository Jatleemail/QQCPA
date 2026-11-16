using System;

namespace QQCPA.Services;

/// <summary>
/// 项目/报告列表「状态」列的流程状态分类器（纯函数，设计 2026-11-16 §1：流程优先、状态兜底）。
///
/// 只负责选择文本来源：有 open 当前流程行 → 节点名（终端节点且项目已办结 →「已结束」）；
/// 无 open 行但有流转历史 →「已结束」；完全无流转 → 回退调用方的 Status 字典文本。
/// 94/95/96 等状态值与字典映射由调用方 LookupStatus 承担，本类不硬编码状态文本。
/// 注意：删除管控、勾选门禁仍必须使用真实 Status 字段，不得反解本方法的显示文本。
/// </summary>
public static class FlowStatusResolver
{
    private const string EndedText = "已结束";

    /// <summary>
    /// 解析列表「状态」列显示文本。
    /// </summary>
    /// <param name="projectStatus">项目真实 Status（Proj_BaseInfo.Status），仅用于判定完成类与兜底字典文本。</param>
    /// <param name="openNodeName">当前 open 流程行的节点名；无 open 当前行为 null。</param>
    /// <param name="openNodeIsTerminal">该 open 行所属节点的 NextNode 为空或仅含 0（终端节点）。</param>
    /// <param name="hasFlowHistory">该流程 GUID 是否存在任何流转行（含已办结历史）。</param>
    /// <param name="statusTextLookup">调用方状态字典映射（如 90/0→未开始、92/93→进行中/审核中、94/95/96→已结束）。</param>
    public static string Resolve(
        short? projectStatus,
        string? openNodeName,
        bool openNodeIsTerminal,
        bool hasFlowHistory,
        Func<short, string> statusTextLookup)
    {
        ArgumentNullException.ThrowIfNull(statusTextLookup);

        if (openNodeName != null)
        {
            // 终端节点仍挂着 open 当前行、但项目 Status 属完成/终止类（94/95/96）→ 实际已办结。
            // Status 仍在进行中/审核中（92/93）时不吞节点名，避免把未办结项目误标成「已结束」。
            if (openNodeIsTerminal && IsFinishedStatus(projectStatus))
                return EndedText;
            return openNodeName;
        }

        if (hasFlowHistory)
            return EndedText;

        return projectStatus.HasValue ? statusTextLookup(projectStatus.Value) : "";
    }

    /// <summary>完成/终止类项目状态（老库 94=已结束、95=已终止、96=已完结）。</summary>
    private static bool IsFinishedStatus(short? status) => status is 94 or 95 or 96;
}
