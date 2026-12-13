using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Features.UC012_ProjectDetail;

namespace QQCPA.Server.Features.UC010_ReportEdit;

/// <summary>报告流程历史行（对应 WPF ProjectReportWindow 流程历史表）。</summary>
public sealed record ReportFlowHistoryItem(
    string NodeName,
    string DealUser,
    string CompleteTimeText,
    string Opinion);

/// <summary>报告流程状态快照（移植 WPF Services\ReportFlowService.ReportFlowState）。</summary>
public sealed record ReportFlowState
{
    public bool HasGuid { get; init; }
    public bool HasRecords { get; init; }
    public bool HasCurrent { get; init; }
    public int? FlowId { get; init; }
    public string CurrentNodeName { get; init; } = "";
    /// <summary>当前待处理人（姓名，逗号分隔）。</summary>
    public string CurrentToDoUser { get; init; } = "";
    /// <summary>当前待处理人（原始用户 ID，逗号分隔），用于权限判定。</summary>
    public string CurrentToDoUserIds { get; init; } = "";
    public IReadOnlyList<FlowNodeItem> Progress { get; init; } = Array.Empty<FlowNodeItem>();
    public IReadOnlyList<ReportFlowHistoryItem> History { get; init; } = Array.Empty<ReportFlowHistoryItem>();
}

/// <summary>
/// 项目报告（Proj_ReportInfo）主流程：进度、历史、启动、流转、退回。
/// 移植 WPF Services\ReportFlowService + FlowWindow，共用同一张 Flow_DealTransation 表，
/// Web 与桌面端可交替推进同一条流程。
/// </summary>
public sealed class ReportFlowService : IFlowDialogOperations
{
    /// <summary>
    /// 项目报告流程对应的表单模块号：Flow_FormType(项目报告流程表单) 的 ModuleID 是 003007。
    /// 注意 003002002 是 Sys_Module 的“报告信息”权限子模块，不是流程表单模块。
    /// </summary>
    public const string ModuleId = "003007";
    public const string LegacyModuleId = "003002002";

    private const short NotStartStatus = 90;
    private static readonly HashSet<short> CompletedStatuses = new() { 94, 95, 96 };
    private static readonly HashSet<short> CurrentStatuses = new() { 92, 93 };

    private readonly SageLightDbContext _db;

    public ReportFlowService(SageLightDbContext db) => _db = db;

    // ---- 查询 ----

    /// <summary>报告流程状态 + 进度条 + 历史（移植 WPF ReportFlowService.Load）。</summary>
    public async Task<ReportFlowState> LoadAsync(int reportId)
    {
        var report = await _db.ProjReportInfos.AsNoTracking()
            .FirstOrDefaultAsync(r => r.ReportId == reportId)
            ?? throw new InvalidOperationException("报告不存在。");

        var statusName = await ResolveStatusNameAsync(report.Status);

        if (string.IsNullOrWhiteSpace(report.TransationGuid))
        {
            return new ReportFlowState
            {
                Progress = BuildFallbackProgress(report.Status, statusName),
            };
        }

        var flowIds = await GetReportFlowIdsAsync();
        var history = flowIds.Count == 0
            ? new List<FlowDealTransation>()
            : await _db.FlowDealTransations.AsNoTracking()
                .Include(t => t.Node)
                .Where(t => t.TransationGuid == report.TransationGuid
                            && t.FlowId != null && flowIds.Contains(t.FlowId.Value))
                .OrderBy(t => t.CreateTime)
                .ThenBy(t => t.TransationId)
                .ToListAsync();

        if (history.Count == 0)
        {
            return new ReportFlowState
            {
                HasGuid = true,
                Progress = BuildFallbackProgress(report.Status, statusName),
            };
        }

        var flowId = history[0].FlowId;
        var templateNodes = flowId is null
            ? new List<FlowNode>()
            : await _db.FlowNodes.AsNoTracking().Where(n => n.FlowId == flowId.Value).ToListAsync();

        var progress = FlowProgressBuilder.Build(history, templateNodes);
        var current = history.FirstOrDefault(t => t.IsCurrentDeal);
        var nodeNames = templateNodes.ToDictionary(n => n.NodeId, n => n.NodeName);
        var users = await _db.SysUsers.AsNoTracking()
            .ToDictionaryAsync(u => u.UserId, u => u.Name ?? "");

        var transationIds = history.Select(t => t.TransationId).ToList();
        var opinionRows = await _db.FlowOpinions.AsNoTracking()
            .Where(o => o.TransationId != null && transationIds.Contains(o.TransationId.Value))
            .OrderBy(o => o.OpinionId)
            .Select(o => new { o.TransationId, o.Opinion })
            .ToListAsync();
        var opinionByTransation = opinionRows
            .GroupBy(o => o.TransationId!.Value)
            .ToDictionary(g => g.Key, g => g.First().Opinion ?? "");

        var historyItems = history.Select(t => new ReportFlowHistoryItem(
            NodeName: t.NodeId is int nid && nodeNames.TryGetValue(nid, out var nn) ? nn : $"节点{t.NodeId}",
            DealUser: ResolveUserNames(t.DealUser, users),
            CompleteTimeText: t.CompleteTime?.ToString("yyyy-MM-dd HH:mm") ?? "",
            Opinion: opinionByTransation.TryGetValue(t.TransationId, out var opinion) ? opinion : "")).ToList();

        var currentNodeName = current?.NodeId is int cnid && nodeNames.TryGetValue(cnid, out var cnn)
            ? cnn : "";

        return new ReportFlowState
        {
            HasGuid = true,
            HasRecords = true,
            HasCurrent = current != null,
            FlowId = flowId,
            CurrentNodeName = currentNodeName,
            CurrentToDoUser = ResolveUserNames(current?.ToDoUser, users),
            CurrentToDoUserIds = current?.ToDoUser ?? "",
            Progress = progress,
            History = historyItems,
        };
    }

    /// <summary>启动模式的候选流程（模块 003007 收窄 + 项目服务类型进一步收窄）。</summary>
    public async Task<List<FlowCandidate>> GetStartCandidatesAsync(int reportId)
    {
        var serviceTypeId = await _db.ProjReportInfos.AsNoTracking()
            .Where(r => r.ReportId == reportId)
            .Join(_db.ProjBaseInfos.AsNoTracking(), r => r.ProjectId, p => p.ProjectId,
                (r, p) => (int?)p.ServiceTypeId)
            .FirstOrDefaultAsync();

        var moduleHasFormTypes = await _db.FlowFormTypes.AsNoTracking()
            .AnyAsync(ft => ft.ModuleId == ModuleId);

        var query = _db.FlowBaseInfos.AsNoTracking()
            .Where(f => f.Flag == true || f.Flag == null);

        if (moduleHasFormTypes)
        {
            var formTypeIds = await _db.FlowFormTypes.AsNoTracking()
                .Where(ft => ft.ModuleId == ModuleId)
                .Select(ft => ft.FormTypeId)
                .ToListAsync();
            query = query.Where(f => formTypeIds.Contains(f.FormTypeId));
        }
        else if (serviceTypeId.HasValue)
        {
            var serviceTypeFormIds = await _db.FlowFormTypes.AsNoTracking()
                .Where(ft => ft.ServiceTypeId == serviceTypeId.Value)
                .Select(ft => ft.FormTypeId)
                .ToListAsync();
            query = query.Where(f => serviceTypeFormIds.Contains(f.FormTypeId));
        }
        else
        {
            return new List<FlowCandidate>();
        }

        var flows = await query.OrderBy(f => f.FlowName).ToListAsync();
        var formTypes = await _db.FlowFormTypes.AsNoTracking().ToListAsync();
        var formTypeById = formTypes.ToDictionary(ft => ft.FormTypeId);

        List<FlowBaseInfo> result = flows;
        if (serviceTypeId.HasValue)
        {
            var narrowed = flows
                .Where(f => formTypeById.TryGetValue(f.FormTypeId, out var ft)
                            && ft.ServiceTypeId == serviceTypeId.Value)
                .ToList();
            if (narrowed.Count > 0) result = narrowed;
        }

        var candidates = new List<FlowCandidate>();
        foreach (var flow in result)
        {
            var startNode = await _db.FlowNodes.AsNoTracking()
                .FirstOrDefaultAsync(n => n.FlowId == flow.FlowId && n.IsStartNode);
            candidates.Add(new FlowCandidate(flow.FlowId, flow.FlowName, startNode?.NodeName ?? "（未找到起始节点）"));
        }
        return candidates;
    }

    /// <summary>流转界面需要的当前流程信息。</summary>
    public async Task<FlowCurrentInfo?> GetCurrentInfoAsync(int reportId)
    {
        var report = await _db.ProjReportInfos.AsNoTracking()
            .FirstOrDefaultAsync(r => r.ReportId == reportId);
        if (report?.TransationGuid is not { Length: > 0 } guid) return null;

        var current = await FindCurrentAsyncReadOnly(guid);
        if (current is null) return null;

        var flow = current.FlowId is int flowId
            ? await _db.FlowBaseInfos.AsNoTracking().FirstOrDefaultAsync(f => f.FlowId == flowId)
            : null;
        var currentNode = current.NodeId is int nodeId
            ? await _db.FlowNodes.AsNoTracking().FirstOrDefaultAsync(n => n.NodeId == nodeId)
            : null;

        var nextNodes = new List<FlowNextNode>();
        if (currentNode?.NextNode is { Length: > 0 } next)
        {
            var nextIds = next.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => int.TryParse(s.Trim(), out var id) && id > 0 ? id : 0)
                .Where(id => id > 0)
                .ToList();
            if (nextIds.Count > 0)
            {
                var nodes = await _db.FlowNodes.AsNoTracking()
                    .Where(n => nextIds.Contains(n.NodeId))
                    .OrderBy(n => n.Sort)
                    .ToListAsync();
                foreach (var node in nodes)
                    nextNodes.Add(new FlowNextNode(node.NodeId, node.NodeName, await ResolveNodeDealUsersAsync(node)));
            }
        }

        return new FlowCurrentInfo(
            flow?.FlowName ?? $"流程{current.FlowId}",
            currentNode?.NodeName ?? $"节点{current.NodeId}",
            await ResolveUserNamesAsync(current.ToDoUser),
            nextNodes,
            current.PreviousTransationId != null);
    }

    /// <summary>当前用户是否报告流程待处理人。</summary>
    public static bool IsCurrentHandler(ReportFlowState state, int userId) =>
        IsHandler(state.CurrentToDoUserIds, userId);

    /// <summary>当前用户是否项目流程待处理人（报告字段/流程启动的权限门禁，同 WPF）。</summary>
    public async Task<bool> IsProjectCurrentHandlerAsync(int projectId, int userId)
    {
        var guid = await _db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ProjectId == projectId)
            .Select(p => p.TransationGuid)
            .FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(guid)) return false;

        var todo = await _db.FlowDealTransations.AsNoTracking()
            .Where(t => t.TransationGuid == guid && t.IsCurrentDeal)
            .OrderByDescending(t => t.CreateTime).ThenByDescending(t => t.TransationId)
            .Select(t => t.ToDoUser)
            .FirstOrDefaultAsync();
        return IsHandler(todo, userId);
    }

    // ---- 操作 ----

    /// <summary>启动报告流程（移植 WPF FlowWindow.ExecuteStart + ReportFlowService.EnsureGuid）。</summary>
    public async Task<FlowActionResult> StartAsync(int reportId, int userId, int flowId, string? opinion)
    {
        var report = await _db.ProjReportInfos.FirstOrDefaultAsync(r => r.ReportId == reportId);
        if (report is null) return FlowActionResult.Fail("报告不存在。");

        if (!await IsReportFlowAsync(flowId))
            return FlowActionResult.Fail("所选流程不是项目报告流程，请联系管理员。");

        var startNode = await _db.FlowNodes.AsNoTracking()
            .FirstOrDefaultAsync(n => n.FlowId == flowId && n.IsStartNode);
        if (startNode is null)
            return FlowActionResult.Fail("所选流程没有配置起始节点，请联系管理员。");

        var guid = await EnsureGuidAsync(report);

        var transation = new FlowDealTransation
        {
            TransationGuid = guid,
            FlowId = flowId,
            NodeId = startNode.NodeId,
            IsCurrentDeal = true,
            DealFlag = 0,
            DealUser = "",
            ToDoUser = string.Join(",", await GetNodeDealUserIdsAsync(startNode)),
            CreateTime = DateTime.Now,
            CreateUserId = userId,
        };
        _db.FlowDealTransations.Add(transation);
        await _db.SaveChangesAsync();

        if (!string.IsNullOrWhiteSpace(opinion))
        {
            _db.FlowOpinions.Add(new FlowOpinion
            {
                TransationId = transation.TransationId,
                Opinion = opinion,
                CreateTime = DateTime.Now,
                UserId = userId,
            });
            await _db.SaveChangesAsync();
        }

        await SyncStatusAsync(flowId, startNode.NodeId, guid);
        await _db.SaveChangesAsync();
        return FlowActionResult.Ok();
    }

    /// <summary>流转到下一节点；nextNodeId 传空 = 流程结束。</summary>
    public async Task<FlowActionResult> GotoAsync(int reportId, int userId, int? nextNodeId, string? opinion)
    {
        var report = await _db.ProjReportInfos.FirstOrDefaultAsync(r => r.ReportId == reportId);
        if (report?.TransationGuid is not { Length: > 0 } guid)
            return FlowActionResult.Fail("报告没有流程实例。");

        var current = await FindCurrentTrackedAsync(guid);
        if (current is null) return FlowActionResult.Fail("未找到当前流程处理记录，流程可能已结束。");

        if (!IsHandler(current.ToDoUser, userId))
            return FlowActionResult.Fail("当前用户不是该流程的待处理人。");

        current.DealUser = AppendUser(current.DealUser, userId);
        current.DealFlag++;
        current.CompleteTime = DateTime.Now;

        if (!string.IsNullOrWhiteSpace(opinion))
        {
            _db.FlowOpinions.Add(new FlowOpinion
            {
                TransationId = current.TransationId,
                Opinion = opinion,
                CreateTime = DateTime.Now,
                UserId = userId,
            });
        }

        FlowNode? enteredNode = null;
        if (nextNodeId is int id && id > 0)
        {
            var node = await _db.FlowNodes.FindAsync(id);
            if (node is null || node.FlowId != current.FlowId)
                return FlowActionResult.Fail("下一节点不存在或不属于当前流程。");

            enteredNode = node;
            _db.FlowDealTransations.Add(new FlowDealTransation
            {
                TransationGuid = guid,
                FlowId = current.FlowId,
                NodeId = id,
                PreviousTransationId = current.TransationId,
                IsCurrentDeal = true,
                DealFlag = 0,
                DealUser = "",
                ToDoUser = string.Join(",", await GetNodeDealUserIdsAsync(node)),
                CreateTime = DateTime.Now,
                CreateUserId = userId,
            });
        }
        current.IsCurrentDeal = false;

        await _db.SaveChangesAsync();

        await SyncStatusAsync(current.FlowId, nextNodeId ?? current.NodeId, guid);
        await _db.SaveChangesAsync();
        return FlowActionResult.Ok();
    }

    /// <summary>退回上一步（移植 WPF FlowWindow.ExecuteBack / spBackToLastStep）。</summary>
    public async Task<FlowActionResult> BackAsync(int reportId, int userId, string? opinion)
    {
        var report = await _db.ProjReportInfos.FirstOrDefaultAsync(r => r.ReportId == reportId);
        if (report?.TransationGuid is not { Length: > 0 } guid)
            return FlowActionResult.Fail("报告没有流程实例。");

        var current = await FindCurrentTrackedAsync(guid);
        if (current is null) return FlowActionResult.Fail("未找到当前流程处理记录。");
        if (current.PreviousTransationId is null)
            return FlowActionResult.Fail("当前已是流程第一步，无法退回。");

        if (!IsHandler(current.ToDoUser, userId))
            return FlowActionResult.Fail("当前用户不是该流程的待处理人。");

        var prevTrans = await _db.FlowDealTransations.FindAsync(current.PreviousTransationId.Value);
        if (prevTrans is null) return FlowActionResult.Fail("未找到上一步处理记录。");

        var backTrans = new FlowDealTransation
        {
            TransationGuid = guid,
            FlowId = current.FlowId,
            NodeId = prevTrans.NodeId,
            PreviousTransationId = prevTrans.PreviousTransationId,
            CompleteTime = null,
            Reader = prevTrans.Reader,
            ToDoUser = prevTrans.DealUser,
            IsCurrentDeal = true,
            DealFlag = prevTrans.DealFlag,
            DealUser = userId.ToString(),
            CreateTime = DateTime.Now,
            CreateUserId = userId,
        };
        _db.FlowDealTransations.Add(backTrans);
        await _db.SaveChangesAsync();

        if (!string.IsNullOrWhiteSpace(opinion))
        {
            _db.FlowOpinions.Add(new FlowOpinion
            {
                TransationId = backTrans.TransationId,
                Opinion = opinion,
                CreateTime = DateTime.Now,
                UserId = userId,
            });
        }

        current.CompleteTime = DateTime.Now;
        current.Reader = FilterUser(current.Reader, userId);
        current.ToDoUser = "";
        current.IsCurrentDeal = false;
        current.DealFlag = 1;
        current.DealUser = userId.ToString();

        await _db.SaveChangesAsync();

        await SyncStatusAsync(current.FlowId, backTrans.NodeId ?? prevTrans.NodeId, guid);
        await _db.SaveChangesAsync();
        return FlowActionResult.Ok();
    }

    // ---- 内部 ----

    private async Task<List<int>> GetReportFlowIdsAsync() =>
        await (from f in _db.FlowBaseInfos.AsNoTracking()
               join ft in _db.FlowFormTypes.AsNoTracking() on f.FormTypeId equals ft.FormTypeId
               where ft.ModuleId == ModuleId
               select f.FlowId).ToListAsync();

    private async Task<bool> IsReportFlowAsync(int flowId) =>
        await (from f in _db.FlowBaseInfos.AsNoTracking()
               join ft in _db.FlowFormTypes.AsNoTracking() on f.FormTypeId equals ft.FormTypeId
               where f.FlowId == flowId && ft.ModuleId == ModuleId
               select f.FlowId).AnyAsync();

    private async Task<FlowDealTransation?> FindCurrentTrackedAsync(string guid)
    {
        var flowIds = await GetReportFlowIdsAsync();
        if (flowIds.Count == 0) return null;
        return await _db.FlowDealTransations
            .Where(t => t.TransationGuid == guid
                        && t.FlowId != null && flowIds.Contains(t.FlowId.Value)
                        && t.IsCurrentDeal)
            .OrderByDescending(t => t.CreateTime).ThenByDescending(t => t.TransationId)
            .FirstOrDefaultAsync();
    }

    private async Task<FlowDealTransation?> FindCurrentAsyncReadOnly(string guid)
    {
        var flowIds = await GetReportFlowIdsAsync();
        if (flowIds.Count == 0) return null;
        return await _db.FlowDealTransations.AsNoTracking()
            .Where(t => t.TransationGuid == guid
                        && t.FlowId != null && flowIds.Contains(t.FlowId.Value)
                        && t.IsCurrentDeal)
            .OrderByDescending(t => t.CreateTime).ThenByDescending(t => t.TransationId)
            .FirstOrDefaultAsync();
    }

    /// <summary>确保报告有可用的流程 GUID（移植 WPF ReportFlowService.EnsureGuid）。</summary>
    private async Task<string> EnsureGuidAsync(ProjReportInfo report)
    {
        var existing = report.TransationGuid;
        if (!string.IsNullOrWhiteSpace(existing))
        {
            var flowIds = await GetReportFlowIdsAsync();
            var hasReportFlowRecords = flowIds.Count > 0 && await _db.FlowDealTransations.AsNoTracking()
                .AnyAsync(t => t.TransationGuid == existing
                               && t.FlowId != null && flowIds.Contains(t.FlowId.Value));
            if (hasReportFlowRecords) return existing;

            var occupied = await _db.FlowDealTransations.AsNoTracking()
                    .AnyAsync(t => t.TransationGuid == existing)
                || await _db.ProjSignReports.AsNoTracking()
                    .AnyAsync(s => s.TransationGuid == existing);
            if (!occupied) return existing;
        }

        var guid = Guid.NewGuid().ToString().ToUpperInvariant();
        report.TransationGuid = guid;
        await _db.SaveChangesAsync();
        return guid;
    }

    /// <summary>节点状态 → Proj_ReportInfo.Status（等价老系统 spSetRecordStatus）。</summary>
    private async Task SyncStatusAsync(int? flowId, int? nodeId, string guid)
    {
        if (nodeId is null || string.IsNullOrWhiteSpace(guid)) return;

        var node = await _db.FlowNodes.AsNoTracking()
            .FirstOrDefaultAsync(n => n.NodeId == nodeId.Value);
        if (node?.Status is not short status) return;

        var moduleId = await (from f in _db.FlowBaseInfos.AsNoTracking()
                              join ft in _db.FlowFormTypes.AsNoTracking() on f.FormTypeId equals ft.FormTypeId
                              where f.FlowId == flowId
                              select ft.ModuleId).FirstOrDefaultAsync();
        if (moduleId != ModuleId && moduleId != LegacyModuleId) return;

        var report = await _db.ProjReportInfos.FirstOrDefaultAsync(r => r.TransationGuid == guid);
        if (report is not null) report.Status = status;
    }

    private async Task<string> ResolveStatusNameAsync(short? status)
    {
        if (status is null) return "";
        var name = await _db.SysProjectDictionaries.AsNoTracking()
            .Where(d => d.ProjectDictionary == "Status" && d.ProjectDictionaryId == status.Value)
            .Select(d => d.Name)
            .FirstOrDefaultAsync();
        return string.IsNullOrWhiteSpace(name) ? status.Value.ToString() : name;
    }

    /// <summary>没有流程记录时的单格进度（移植 WPF BuildFallbackProgress）。</summary>
    private static List<FlowNodeItem> BuildFallbackProgress(short? status, string statusName)
    {
        if (status is null)
        {
            return new List<FlowNodeItem>
            {
                new()
                {
                    NodeName = "完结",
                    StatusText = "已完成",
                    IsFirst = true,
                    IsCompleted = true,
                },
            };
        }

        var value = status.Value;
        var isCompleted = CompletedStatuses.Contains(value);
        var isCurrent = !isCompleted && CurrentStatuses.Contains(value);
        return new List<FlowNodeItem>
        {
            new()
            {
                NodeName = "报告流程",
                StatusText = statusName,
                IsFirst = true,
                IsCompleted = isCompleted,
                IsCurrent = isCurrent,
                IsPending = !isCompleted && !isCurrent,
            },
        };
    }

    private async Task<List<string>> GetNodeDealUserIdsAsync(FlowNode? node)
    {
        var userIds = new List<string>();
        if (node is null) return userIds;

        if (!string.IsNullOrEmpty(node.Users))
        {
            userIds.AddRange(node.Users.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(u => u.Trim()));
        }

        if (!string.IsNullOrEmpty(node.Roles))
        {
            var roleIds = node.Roles.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(r => short.TryParse(r.Trim(), out var id) ? id : (short?)null)
                .Where(id => id.HasValue)
                .Select(id => id!.Value)
                .ToList();
            if (roleIds.Count > 0)
            {
                var roleUserIds = await _db.SysUserRoles.AsNoTracking()
                    .Where(ur => roleIds.Contains(ur.RoleId))
                    .Select(ur => ur.UserId)
                    .Distinct()
                    .ToListAsync();
                foreach (var uid in roleUserIds)
                {
                    var text = uid.ToString();
                    if (!userIds.Contains(text)) userIds.Add(text);
                }
            }
        }
        return userIds;
    }

    private async Task<string> ResolveNodeDealUsersAsync(FlowNode node)
    {
        var names = new List<string>();
        if (!string.IsNullOrEmpty(node.Users))
        {
            foreach (var part in node.Users.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                if (int.TryParse(part.Trim(), out var uid))
                {
                    var name = await _db.SysUsers.AsNoTracking()
                        .Where(u => u.UserId == uid).Select(u => u.Name).FirstOrDefaultAsync();
                    if (name != null) names.Add(name);
                }
            }
        }
        if (!string.IsNullOrEmpty(node.Roles))
        {
            var roleIds = node.Roles.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(r => short.TryParse(r.Trim(), out var id) ? id : (short?)null)
                .Where(id => id.HasValue)
                .Select(id => id!.Value)
                .ToList();
            if (roleIds.Count > 0)
            {
                var roleUserNames = await _db.SysUserRoles.AsNoTracking()
                    .Where(ur => roleIds.Contains(ur.RoleId))
                    .Select(ur => ur.User.Name)
                    .ToListAsync();
                foreach (var name in roleUserNames)
                    if (!names.Contains(name)) names.Add(name);
            }
        }
        return names.Count > 0 ? string.Join(", ", names) : "（未指定处理人）";
    }

    private async Task<string> ResolveUserNamesAsync(string? userIdsStr)
    {
        if (string.IsNullOrEmpty(userIdsStr)) return "";
        var users = await _db.SysUsers.AsNoTracking()
            .ToDictionaryAsync(u => u.UserId, u => u.Name ?? "");
        return ResolveUserNames(userIdsStr, users);
    }

    private static string ResolveUserNames(string? csv, IReadOnlyDictionary<int, string> users)
    {
        if (string.IsNullOrWhiteSpace(csv)) return "";
        return string.Join(",", csv
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => int.TryParse(x.Trim(), out var id) && users.TryGetValue(id, out var name)
                ? name : x.Trim())
            .Where(x => x.Length > 0));
    }

    private static bool IsHandler(string? csv, int userId)
    {
        if (string.IsNullOrWhiteSpace(csv)) return false;
        var id = userId.ToString();
        return csv.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Any(x => string.Equals(x.Trim(), id, StringComparison.Ordinal));
    }

    private static string AppendUser(string? existing, int userId)
    {
        var id = userId.ToString();
        if (string.IsNullOrWhiteSpace(existing)) return id;
        return IsHandler(existing, userId) ? existing : existing + "," + id;
    }

    /// <summary>过滤已处理的用户ID（等价老系统 dbo.F_FilterUserID）。</summary>
    private static string FilterUser(string? reader, int userId)
    {
        if (string.IsNullOrEmpty(reader)) return reader ?? "";
        var parts = reader.Split(new[] { ",", "，" }, StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim())
            .Where(p => p != userId.ToString())
            .ToList();
        return string.Join(",", parts);
    }
}
