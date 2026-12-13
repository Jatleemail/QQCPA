using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;

namespace QQCPA.Server.Features.UC012_ProjectDetail;

/// <summary>
/// 流程进度节点项（移植 WPF Views\ProjectManagement\FlowProgressBuilder.cs 的 FlowNodeItem，
/// 匹配老系统 WorkFlowItemModel / ProjectFlowItem 显示）。
/// </summary>
public sealed record FlowNodeItem
{
    public required string NodeName { get; init; }
    public string StatusText { get; init; } = "";
    public string CompleteTimeText { get; init; } = "";
    public bool IsFirst { get; init; }
    public bool IsCurrent { get; init; }
    public bool IsCompleted { get; init; }
    public bool IsPending { get; init; }
    /// <summary>进行中节点的待处理人（姓名），无则空。</summary>
    public string ToDoUserText { get; init; } = "";
    /// <summary>已完成节点的处理人（姓名），无则空。</summary>
    public string DealUserText { get; init; } = "";
}

/// <summary>
/// 流程进度节点列表构造：纯函数，不碰 UI 与数据库，便于单测（移植 WPF FlowProgressBuilder）。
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

        if (result.Count > 0) result[0] = result[0] with { IsFirst = true };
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
        var toDoUserText = isCurrent && !string.IsNullOrWhiteSpace(currentRow!.ToDoUser)
            ? currentRow.ToDoUser
            : "";
        var dealUserText = isCompleted && lastComplete is not null
                           && !string.IsNullOrWhiteSpace(lastComplete.DealUser)
            ? lastComplete.DealUser
            : "";

        return new FlowNodeItem
        {
            NodeName = name,
            StatusText = statusText,
            CompleteTimeText = completeTimeText,
            IsCurrent = isCurrent,
            IsCompleted = isCompleted,
            IsPending = isPending,
            ToDoUserText = toDoUserText,
            DealUserText = dealUserText,
        };
    }
}

/// <summary>
/// 流程进度只读查询（移植 WPF FlowHistoryService + ProjectWindow.LoadFlowProgress 的装配逻辑）。
/// 必须始终 AsNoTracking：流转服务用别的 DbContext 推进流程后，
/// 跟踪查询会返回电路内存里的旧行，进度条不刷新。
/// </summary>
public sealed class FlowProgressService
{
    private readonly SageLightDbContext _db;

    public FlowProgressService(SageLightDbContext db) => _db = db;

    /// <summary>按流程 GUID 取全部处理记录：时间升序 + 自增主键定序。</summary>
    public async Task<List<FlowDealTransation>> LoadHistoryAsync(string? transationGuid)
        => string.IsNullOrWhiteSpace(transationGuid)
            ? new List<FlowDealTransation>()
            : await _db.FlowDealTransations.AsNoTracking()
                .Include(t => t.Node)
                .Where(t => t.TransationGuid == transationGuid)
                .OrderBy(t => t.CreateTime)
                .ThenBy(t => t.TransationId)
                .ToListAsync();

    /// <summary>当前待处理行（IsCurrentDeal），没有则 null。带 Node 导航。</summary>
    public async Task<FlowDealTransation?> LoadCurrentAsync(string? transationGuid)
        => string.IsNullOrWhiteSpace(transationGuid)
            ? null
            : await _db.FlowDealTransations.AsNoTracking()
                .Include(t => t.Node)
                .FirstOrDefaultAsync(t => t.TransationGuid == transationGuid && t.IsCurrentDeal);

    /// <summary>装配进度条节点：历史 + 流程模板全部节点（未开始节点只有模板里有）。
    /// 待处理人/处理人字段存的是逗号分隔的用户 ID，装配后批量翻译为姓名。</summary>
    public async Task<List<FlowNodeItem>> LoadItemsAsync(string? transationGuid)
    {
        var history = await LoadHistoryAsync(transationGuid);
        if (history.Count == 0) return new List<FlowNodeItem>();

        var flowId = history.First().FlowId;
        var templateNodes = flowId == null
            ? new List<FlowNode>()
            : await _db.FlowNodes.AsNoTracking().Where(n => n.FlowId == flowId.Value).ToListAsync();

        var items = FlowProgressBuilder.Build(history, templateNodes);
        return await ResolveUserNamesAsync(items);
    }

    /// <summary>把节点里的用户 ID 列表（待处理/处理人）翻译成姓名；翻译不了的保留原样。</summary>
    private async Task<List<FlowNodeItem>> ResolveUserNamesAsync(List<FlowNodeItem> items)
    {
        var ids = new HashSet<int>();
        foreach (var item in items)
        {
            CollectIds(item.ToDoUserText, ids);
            CollectIds(item.DealUserText, ids);
        }
        if (ids.Count == 0) return items;

        var nameById = await _db.SysUsers.AsNoTracking()
            .Where(u => ids.Contains(u.UserId))
            .ToDictionaryAsync(u => u.UserId, u => u.Name ?? "");

        return items.Select(item => item with
        {
            ToDoUserText = Translate(item.ToDoUserText, nameById),
            DealUserText = Translate(item.DealUserText, nameById),
        }).ToList();
    }

    private static void CollectIds(string csv, HashSet<int> ids)
    {
        if (string.IsNullOrWhiteSpace(csv)) return;
        foreach (var part in csv.Split(',', StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(part.Trim(), out var id) && id > 0) ids.Add(id);
    }

    private static string Translate(string csv, Dictionary<int, string> nameById)
    {
        if (string.IsNullOrWhiteSpace(csv)) return csv;
        var parts = csv.Split(',', StringSplitOptions.RemoveEmptyEntries);
        var translated = parts.Select(p => int.TryParse(p.Trim(), out var id) && nameById.TryGetValue(id, out var name)
            ? name : p.Trim());
        return string.Join(", ", translated);
    }
}
