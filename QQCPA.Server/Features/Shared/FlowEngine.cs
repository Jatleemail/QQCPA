using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Features.UC012_ProjectDetail;

namespace QQCPA.Server.Features.Shared;

/// <summary>
/// 与实体无关的流程机制：候选流程、当前节点、启动、流转、退回、处理人解析。
/// 实体差异（流程号存哪、状态写回哪、编号/完成钩子）由 <see cref="IFlowEntityAdapter"/> 提供。
/// </summary>
public sealed class FlowEngine
{
    private readonly SageLightDbContext _db;

    public FlowEngine(SageLightDbContext db) => _db = db;

    public async Task<List<FlowCandidate>> GetStartCandidatesAsync(IFlowEntityAdapter adapter, int entityId)
    {
        var entity = await adapter.LoadEntityAsync(entityId);
        if (entity is null) return new List<FlowCandidate>();

        var moduleHasFormTypes = await _db.FlowFormTypes.AsNoTracking()
            .AnyAsync(ft => ft.ModuleId == adapter.ModuleId);

        var query = _db.FlowBaseInfos.AsNoTracking()
            .Where(f => f.Flag == true || f.Flag == null);

        if (moduleHasFormTypes)
        {
            var formTypeIds = await _db.FlowFormTypes.AsNoTracking()
                .Where(ft => ft.ModuleId == adapter.ModuleId)
                .Select(ft => ft.FormTypeId)
                .ToListAsync();
            query = query.Where(f => formTypeIds.Contains(f.FormTypeId));
        }
        else if (entity.ServiceTypeId is int serviceTypeId)
        {
            var serviceTypeFormIds = await _db.FlowFormTypes.AsNoTracking()
                .Where(ft => ft.ServiceTypeId == serviceTypeId)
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

        var result = flows;
        if (entity.ServiceTypeId is int serviceType)
        {
            var narrowed = flows
                .Where(f => f.FormTypeId is int formTypeId
                            && formTypeById.TryGetValue(formTypeId, out var ft)
                            && ft.ServiceTypeId == serviceType)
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

    public async Task<FlowCurrentInfo?> GetCurrentInfoAsync(IFlowEntityAdapter adapter, int entityId)
    {
        var entity = await adapter.LoadEntityAsync(entityId);
        if (entity?.TransactionGuid is not string guid || guid.Length == 0) return null;

        var current = await _db.FlowDealTransations.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TransationGuid == guid && t.IsCurrentDeal);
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

    public async Task<FlowActionResult> StartAsync(
        IFlowEntityAdapter adapter, int entityId, int userId, int flowId, string? opinion)
    {
        var entity = await adapter.LoadEntityAsync(entityId);
        if (entity is null) return FlowActionResult.Fail("业务记录不存在。");

        var startNode = await _db.FlowNodes.AsNoTracking()
            .FirstOrDefaultAsync(n => n.FlowId == flowId && n.IsStartNode);
        if (startNode is null)
            return FlowActionResult.Fail("所选流程没有配置起始节点，请联系管理员。");

        if (!await IsFlowOfModuleAsync(flowId, adapter.ModuleId))
            return FlowActionResult.Fail("所选流程不属于当前模块。");
        if (!await adapter.CanStartAsync(entityId, userId))
            return FlowActionResult.Fail("没有启动流程的权限。");

        var guid = entity.TransactionGuid;
        var ownsTransaction = _db.Database.CurrentTransaction is null;
        await using var tx = ownsTransaction ? await _db.Database.BeginTransactionAsync() : null;
        try
        {
            if (string.IsNullOrWhiteSpace(guid))
            {
                guid = Guid.NewGuid().ToString().ToUpperInvariant();
                await adapter.SaveTransactionGuidAsync(entityId, guid);
            }

            if (await _db.FlowDealTransations.AnyAsync(t => t.TransationGuid == guid && t.IsCurrentDeal))
                return FlowActionResult.Fail("流程已启动，不能重复启动。");

            var startNodeTracked = await _db.FlowNodes.FindAsync(startNode.NodeId);

            var transation = new FlowDealTransation
            {
                TransationGuid = guid,
                FlowId = flowId,
                NodeId = startNode.NodeId,
                IsCurrentDeal = true,
                DealFlag = 0,
                DealUser = "",
                ToDoUser = string.Join(",", await GetNodeDealUserIdsAsync(startNodeTracked)),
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

            await adapter.SyncStatusAsync(flowId, startNode.NodeId, guid);
            await _db.SaveChangesAsync();

            var actionError = await adapter.AfterEnterNodeAsync(entityId, startNodeTracked, guid);
            if (actionError is not null)
            {
                if (ownsTransaction) await tx!.RollbackAsync();
                return FlowActionResult.Fail(actionError);
            }

            if (ownsTransaction) await tx!.CommitAsync();
            return FlowActionResult.Ok();
        }
        catch (Exception)
        {
            if (ownsTransaction) await tx!.RollbackAsync();
            return FlowActionResult.Fail("启动流程失败，请稍后重试。");
        }
    }

    public async Task<FlowActionResult> GotoAsync(
        IFlowEntityAdapter adapter, int entityId, int userId, int? nextNodeId, string? opinion)
    {
        var entity = await adapter.LoadEntityAsync(entityId);
        if (entity?.TransactionGuid is not string guid || guid.Length == 0)
            return FlowActionResult.Fail("业务记录不存在或尚未启动流程。");

        var current = await _db.FlowDealTransations
            .FirstOrDefaultAsync(t => t.TransationGuid == guid && t.IsCurrentDeal);
        if (current is null) return FlowActionResult.Fail("未找到当前流程处理记录，流程可能已结束。");

        if (!await adapter.CanActAsync(entityId, userId))
            return FlowActionResult.Fail("没有权限处理当前流程节点。");

        var validationError = await adapter.BeforeGotoAsync(entityId, guid);
        if (validationError is not null) return FlowActionResult.Fail(validationError);

        var currentNode = await _db.FlowNodes.AsNoTracking()
            .FirstOrDefaultAsync(n => n.NodeId == current.NodeId);
        if (nextNodeId is int id && id > 0)
        {
            var allowed = (currentNode?.NextNode ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => int.TryParse(s.Trim(), out var nodeId) ? nodeId : 0)
                .Where(nodeId => nodeId > 0)
                .ToList();
            if (!allowed.Contains(id))
                return FlowActionResult.Fail("下一节点不在当前节点的可选范围内。");
        }

        var ownsTransaction = _db.Database.CurrentTransaction is null;
        await using var tx = ownsTransaction ? await _db.Database.BeginTransactionAsync() : null;
        try
        {
            var currentUserId = userId.ToString();
            if (!TokenContains(current.DealUser, currentUserId))
                current.DealUser = string.IsNullOrEmpty(current.DealUser)
                    ? currentUserId
                    : current.DealUser + "," + currentUserId;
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
            var flowEnded = nextNodeId is not int nextId || nextId <= 0;
            if (!flowEnded)
            {
                current.IsCurrentDeal = false;
                enteredNode = await _db.FlowNodes.FindAsync(nextNodeId!.Value);
                _db.FlowDealTransations.Add(new FlowDealTransation
                {
                    TransationGuid = guid,
                    FlowId = current.FlowId,
                    NodeId = nextNodeId.Value,
                    PreviousTransationId = current.TransationId,
                    IsCurrentDeal = true,
                    DealFlag = 0,
                    DealUser = "",
                    ToDoUser = string.Join(",", await GetNodeDealUserIdsAsync(enteredNode)),
                    CreateTime = DateTime.Now,
                    CreateUserId = userId,
                });
            }
            else
            {
                current.IsCurrentDeal = false;
            }

            await _db.SaveChangesAsync();

            await adapter.SyncStatusAsync(current.FlowId, nextNodeId ?? current.NodeId, guid);
            await _db.SaveChangesAsync();

            if (flowEnded)
            {
                var endedError = await adapter.OnFlowEndedAsync(entityId, guid, userId);
                if (endedError is not null)
                {
                    if (ownsTransaction) await tx!.RollbackAsync();
                    return FlowActionResult.Fail(endedError);
                }
            }

            var actionError = await adapter.AfterEnterNodeAsync(entityId, enteredNode, guid);
            if (actionError is not null)
            {
                if (ownsTransaction) await tx!.RollbackAsync();
                return FlowActionResult.Fail(actionError);
            }

            if (ownsTransaction) await tx!.CommitAsync();
            return FlowActionResult.Ok();
        }
        catch (Exception)
        {
            if (ownsTransaction) await tx!.RollbackAsync();
            return FlowActionResult.Fail("流转失败，请稍后重试。");
        }
    }

    public async Task<FlowActionResult> BackAsync(
        IFlowEntityAdapter adapter, int entityId, int userId, string? opinion)
    {
        var entity = await adapter.LoadEntityAsync(entityId);
        if (entity?.TransactionGuid is not string guid || guid.Length == 0)
            return FlowActionResult.Fail("业务记录不存在或尚未启动流程。");

        var current = await _db.FlowDealTransations
            .FirstOrDefaultAsync(t => t.TransationGuid == guid && t.IsCurrentDeal);
        if (current is null) return FlowActionResult.Fail("未找到当前流程处理记录。");
        if (current.PreviousTransationId == null)
            return FlowActionResult.Fail("当前已是流程第一步，无法退回。");

        if (!await adapter.CanActAsync(entityId, userId))
            return FlowActionResult.Fail("没有权限处理当前流程节点。");

        var prevTrans = await _db.FlowDealTransations.FindAsync(current.PreviousTransationId.Value);
        if (prevTrans is null) return FlowActionResult.Fail("未找到上一步处理记录。");

        var ownsTransaction = _db.Database.CurrentTransaction is null;
        await using var tx = ownsTransaction ? await _db.Database.BeginTransactionAsync() : null;
        try
        {
            var backTrans = new FlowDealTransation
            {
                TransationGuid = guid,
                FlowId = current.FlowId,
                NodeId = prevTrans.NodeId,
                PreviousTransationId = prevTrans.PreviousTransationId,
                CompleteTime = null,
                Reader = prevTrans.Reader,
                ToDoUser = string.IsNullOrWhiteSpace(prevTrans.DealUser)
                    ? prevTrans.ToDoUser
                    : prevTrans.DealUser,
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

            await adapter.SyncStatusAsync(current.FlowId, backTrans.NodeId ?? prevTrans.NodeId, guid);
            await _db.SaveChangesAsync();

            if (ownsTransaction) await tx!.CommitAsync();
            return FlowActionResult.Ok();
        }
        catch (Exception)
        {
            if (ownsTransaction) await tx!.RollbackAsync();
            return FlowActionResult.Fail("退回失败，请稍后重试。");
        }
    }

    private async Task<bool> IsFlowOfModuleAsync(int flowId, string moduleId)
    {
        var formTypeId = await _db.FlowBaseInfos.AsNoTracking()
            .Where(f => f.FlowId == flowId)
            .Select(f => (int?)f.FormTypeId)
            .FirstOrDefaultAsync();
        if (formTypeId is null) return false;

        return await _db.FlowFormTypes.AsNoTracking()
            .AnyAsync(ft => ft.FormTypeId == formTypeId && ft.ModuleId == moduleId);
    }

    private static bool TokenContains(string? csv, string value)
        => ("," + (csv ?? "") + ",").Contains("," + value + ",");

    public async Task<bool> IsCurrentHandlerAsync(IFlowEntityAdapter adapter, int entityId, int userId)
    {
        var entity = await adapter.LoadEntityAsync(entityId);
        if (entity?.TransactionGuid is not string guid || guid.Length == 0) return false;

        var current = await _db.FlowDealTransations.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TransationGuid == guid && t.IsCurrentDeal);
        var dealUserIds = current?.ToDoUser ?? "";
        var userIdStr = userId.ToString();
        return dealUserIds.Length > 0
            && ("," + dealUserIds + ",").Contains("," + userIdStr + ",");
    }

    /// <summary>节点的处理人ID列表（Users 直取 + Roles 展开为用户）。</summary>
    public async Task<List<string>> GetNodeDealUserIdsAsync(FlowNode? node)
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
                    .Select(ur => ur.UserId.ToString())
                    .Distinct()
                    .ToListAsync();
                foreach (var uid in roleUserIds)
                    if (!userIds.Contains(uid)) userIds.Add(uid);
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
        var names = new List<string>();
        foreach (var part in userIdsStr.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(part.Trim(), out var uid))
            {
                var name = await _db.SysUsers.AsNoTracking()
                    .Where(u => u.UserId == uid).Select(u => u.Name).FirstOrDefaultAsync();
                if (name != null) names.Add(name);
            }
        }
        return names.Count > 0 ? string.Join(", ", names) : userIdsStr;
    }

    /// <summary>过滤已处理的用户ID（等价老系统 dbo.F_FilterUserID）。</summary>
    private static string FilterUser(string? reader, int? userId)
    {
        if (string.IsNullOrEmpty(reader) || userId == null) return reader ?? "";
        var parts = reader.Split(new[] { ",", "，" }, StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim())
            .Where(p => p != userId.Value.ToString())
            .ToList();
        return string.Join(",", parts);
    }
}
