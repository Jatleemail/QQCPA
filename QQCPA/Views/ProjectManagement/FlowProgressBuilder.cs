using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Views.ProjectManagement;

/// <summary>
/// 流程进度节点列表构造：纯函数，不碰 UI 与数据库，便于单测。
/// 输入 = 该 TransationGUID 的流转历史 + 该流程模板的全部节点，
/// 输出 = 进度条上从左到右的格子（一节点一格，含未开始的节点）。
/// </summary>
public static class FlowProgressBuilder
{
    public static List<FlowNodeItem> Build(
        IReadOnlyList<FlowDealTransation> history,
        IReadOnlyList<FlowNode> templateNodes)
    {
        // 历史按 NodeID 归并：一节点一格（同一节点来回流转多次只出一格）
        var rowsByNode = new Dictionary<int, List<FlowDealTransation>>();
        foreach (var row in history)
        {
            if (row?.NodeId is not int nodeId) continue;
            if (!rowsByNode.TryGetValue(nodeId, out var rows))
                rowsByNode[nodeId] = rows = new List<FlowDealTransation>();
            rows.Add(row);
        }

        // 已走过节点的顺序：CreateTime 升序。smalldatetime 只精确到分钟，
        // 同分（如同一次提交里连开两个节点）必须用 TransationID 这个自增主键定序，否则次序随机。
        var walkedOrder = rowsByNode.Keys
            .OrderBy(id => rowsByNode[id].Min(r => r.CreateTime) ?? DateTime.MaxValue)
            .ThenBy(id => rowsByNode[id].Min(r => r.TransationId))
            .ToList();

        var walkedIndex = new Dictionary<int, int>();
        for (int i = 0; i < walkedOrder.Count; i++) walkedIndex[walkedOrder[i]] = i;

        var byId = new Dictionary<int, FlowNode>();
        foreach (var node in templateNodes)
            if (node != null) byId[node.NodeId] = node;

        var predecessors = BuildPredecessorMap(templateNodes, byId);

        // 未走过的模板节点：锚到「最近的已走过前驱」之后，同锚点内按 NodeID 升序。
        // anchors 以「已走过节点在 walkedOrder 里的下标」为键 —— BFS 返回的是 NodeID，
        // 必须经 walkedIndex 换算成下标，两者混用会静默丢节点。
        var anchors = new Dictionary<int, List<FlowNode>>();
        var unanchored = new List<FlowNode>();
        foreach (var node in templateNodes
                     .Where(n => n != null && !walkedIndex.ContainsKey(n.NodeId))
                     .OrderBy(n => n.NodeId))
        {
            if (FindAnchorIndex(node.NodeId, predecessors, walkedIndex) is int anchorIndex)
            {
                if (!anchors.TryGetValue(anchorIndex, out var list))
                    anchors[anchorIndex] = list = new List<FlowNode>();
                list.Add(node);
            }
            else
            {
                unanchored.Add(node);
            }
        }

        var result = new List<FlowNodeItem>();
        for (int i = 0; i < walkedOrder.Count; i++)
        {
            result.Add(MakeItem(walkedOrder[i], rowsByNode[walkedOrder[i]], byId));
            if (anchors.TryGetValue(i, out var pending))
                foreach (var node in pending) result.Add(MakeItem(node.NodeId, null, byId));
        }
        foreach (var node in unanchored) result.Add(MakeItem(node.NodeId, null, byId));

        // 隐藏排在进行中节点之前的未开始节点：它们是流程当时选了别的分支、
        // 已经绕过去的岔路（如「二次分配」「项目终止」），标成「未开始」会让人
        // 误以为还可能绕回去。进行中之后的未开始节点才是真正待走的，保留。
        // 没有进行中节点（流程已办结）时不隐藏任何东西。
        var lastCurrentIndex = result.FindLastIndex(item => item.IsCurrent);
        if (lastCurrentIndex >= 0)
            result = result
                .Where((item, index) => !(item.IsPending && index < lastCurrentIndex))
                .ToList();

        if (result.Count > 0) result[0].IsFirst = true;
        return result;
    }

    /// <summary>NextNode 指向谁，谁就是它的前驱。0 是「终止」哨兵，不是真实节点。</summary>
    private static Dictionary<int, List<int>> BuildPredecessorMap(
        IReadOnlyList<FlowNode> templateNodes, Dictionary<int, FlowNode> byId)
    {
        var predecessors = new Dictionary<int, List<int>>();
        foreach (var node in templateNodes)
        {
            if (node == null) continue;
            foreach (var next in ParseNodeIds(node.NextNode))
            {
                if (!byId.ContainsKey(next)) continue;
                if (!predecessors.TryGetValue(next, out var list))
                    predecessors[next] = list = new List<int>();
                list.Add(node.NodeId);
            }
        }
        return predecessors;
    }

    /// <summary>
    /// 沿前驱反向逐层 BFS，找该节点「最近的一层已走过前驱」，返回它在 walkedOrder 里的下标。
    /// 同一层里有多个已走过前驱时取下标最大的那个：终止/驳回这类从多处汇入的分支，
    /// 应显示在流程走到的最靠后那个岔口之后，而不是最早那个。
    /// 到不了任何已走过节点的返回 null（调用方追加到末尾）。
    /// </summary>
    private static int? FindAnchorIndex(
        int start,
        Dictionary<int, List<int>> predecessors,
        Dictionary<int, int> walkedIndex)
    {
        var seen = new HashSet<int> { start };
        var frontier = new List<int>();
        if (predecessors.TryGetValue(start, out var direct)) frontier.AddRange(direct);

        while (frontier.Count > 0)
        {
            int bestIndex = -1;
            var nextFrontier = new List<int>();
            foreach (var nodeId in frontier)
            {
                if (!seen.Add(nodeId)) continue;
                if (walkedIndex.TryGetValue(nodeId, out var index))
                {
                    if (index > bestIndex) bestIndex = index;
                }
                else if (predecessors.TryGetValue(nodeId, out var more))
                {
                    nextFrontier.AddRange(more);
                }
            }
            if (bestIndex >= 0) return bestIndex;
            frontier = nextFrontier;
        }
        return null;
    }

    private static IEnumerable<int> ParseNodeIds(string? nextNode)
    {
        if (string.IsNullOrWhiteSpace(nextNode)) yield break;
        foreach (var part in nextNode.Split(',', StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(part.Trim(), out var id) && id > 0) yield return id;
    }

    private static FlowNodeItem MakeItem(
        int nodeId, List<FlowDealTransation>? rows, Dictionary<int, FlowNode> byId)
    {
        var name = byId.TryGetValue(nodeId, out var node) && !string.IsNullOrWhiteSpace(node.NodeName)
            ? node.NodeName
            : rows?.Select(r => r.Node?.NodeName).FirstOrDefault(n => !string.IsNullOrEmpty(n))
              ?? $"节点{nodeId}";

        // 有历史行 = 已走过，没有 = 未开始。
        // 「进行中」要求既标了 isCurrentDeal、又没有完成时间：标了却已有完成时间的是脏数据，
        // 按已完成处理，否则同一格会既算进行中又算已完成。
        var currentRow = rows?.FirstOrDefault(r => r.IsCurrentDeal && r.CompleteTime == null);
        var lastComplete = rows?
            .Where(r => r.CompleteTime != null)
            .OrderBy(r => r.CompleteTime)
            .ThenBy(r => r.TransationId)
            .LastOrDefault();

        bool isPending = rows == null || rows.Count == 0;
        bool isCurrent = currentRow != null;
        bool isCompleted = !isPending && !isCurrent;

        var completeTimeText = isCompleted && lastComplete?.CompleteTime != null
            ? lastComplete.CompleteTime.Value.ToString("yyyy-MM-dd HH:mm")
            : "";
        var statusText = isCurrent ? "进行中" : isPending ? "未开始" : "已完成";

        var tooltip = new List<string> { name, statusText };
        if (completeTimeText.Length > 0) tooltip.Add(completeTimeText);
        if (isCurrent && !string.IsNullOrWhiteSpace(currentRow!.ToDoUser))
            tooltip.Add($"待处理: {currentRow.ToDoUser}");
        if (isCompleted && !string.IsNullOrWhiteSpace(lastComplete!.DealUser))
            tooltip.Add($"处理人: {lastComplete.DealUser}");

        return new FlowNodeItem
        {
            NodeName = name,
            StatusText = statusText,
            CompleteTimeText = completeTimeText,
            ToolTipText = string.Join("\n", tooltip),
            IsCurrent = isCurrent,
            IsCompleted = isCompleted,
            IsPending = isPending,
        };
    }
}

/// <summary>
/// 流程进度节点项（匹配老系统 WorkFlowItemModel / ProjectFlowItem 显示）
/// </summary>
public class FlowNodeItem
{
    public string NodeName { get; set; } = "";
    public string StatusText { get; set; } = "";
    public string CompleteTimeText { get; set; } = "";
    public string ToolTipText { get; set; } = "";
    public bool IsFirst { get; set; }
    public bool IsCurrent { get; set; }
    public bool IsCompleted { get; set; }
    public bool IsPending { get; set; }
}
