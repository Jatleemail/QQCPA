using Microsoft.EntityFrameworkCore;
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace QQCPA.Services;

/// <summary>
/// 项目列表显示行构造（设计 2026-12-16 §3）：把「投影查询 → 流程状态元数据/报告修改次数并行
/// → ID→名称查字典 → ProjectListRow 映射」整段从 ProjectListPage.LoadData 抽出，
/// 供「项目信息」列表与「我的项目」列表共用，保证两页列数据口径一致。
/// </summary>
public static class ProjectListRowBuilder
{
    /// <summary>对过滤后的项目查询执行全量投影并映射为显示行（按 CreateTime 倒序）。</summary>
    public static async Task<List<ProjectListRow>> BuildAsync(
        SageLightDbContext db, IQueryable<ProjBaseInfo> filtered)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(filtered);

        // 报告修改次数与主查询并行（独立 DbContext 安全并行）。
        var reportChangeCountsTask = Task.Run(() => LoadReportChangeCounts());

        // 主查询：一次全量投影（无 Take，显示全部数据）
        var projections = await filtered
            .OrderByDescending(p => p.CreateTime)
            .Select(p => new
            {
                p.ProjectId,
                p.ProjectNumber,
                p.Name,
                p.Status,
                p.TransationGuid,
                p.ServiceTypeId,
                p.SubServiceTypeId,
                p.SalesUserId,
                p.PmuserId,
                p.AssistantUserIds,
                p.ServiceTargetIds,
                p.CustomerIds,
                p.ContractId,
                p.BeginTime
            })
            .ToListAsync();

        if (projections.Count == 0)
        {
            // 等并行任务结束，避免卡在后台的任务带着异常无人观察。
            await reportChangeCountsTask;
            return new List<ProjectListRow>();
        }

        // 流程状态：只查本列表出现的 GUID（open 当前行 + 是否曾有任何流转行）
        var nodeNamesTask = Task.Run(() => LoadNodeNames(
            projections.Select(p => p.TransationGuid)));

        // 查找字典（与 ProjectListPage.InitializeSearchControls 同源）
        var lookups = BuildLookups(db);

        await Task.WhenAll(nodeNamesTask, reportChangeCountsTask);

        var nodeNames = nodeNamesTask.Result;
        var reportChangeCounts = reportChangeCountsTask.Result;

        // 勾选门禁（老系统 StatusIsEnable 转换器）：仅「未开始」状态可勾
        var notStartValue = DataConfigModel.Instance.ProjectStatus
            .GetValueOrDefault("NotStart")?.DatabaseValue;

        // 内存中映射为显示行（ID→名称解析通过 O(1) 字典完成）
        return projections.Select(p => new ProjectListRow
        {
            ProjectId = p.ProjectId,
            ProjectNumber = p.ProjectNumber ?? "",
            Name = p.Name ?? "",
            Status = p.Status,
            // 状态列：流程优先、状态兜底（设计 2026-11-16 §1）。
            // Status 原值仍原样保留在行上：勾选门禁/删除管控不反解显示文本。
            StatusText = ResolveStatusText(p.Status, p.TransationGuid, nodeNames, lookups.StatusLookup),
            CanSelect = notStartValue != null && p.Status == notStartValue.Value,
            NodeName = ResolveOpenNodeName(p.TransationGuid, nodeNames),
            ServiceTargetText = LookupNames(p.ServiceTargetIds, lookups),
            SalesUserName = LookupUser(p.SalesUserId, lookups.UserNameLookup),
            ServiceTypeName = LookupServiceType(p.ServiceTypeId, lookups.ServiceTypeLookup),
            SubServiceTypeName = LookupSubServiceType(p.SubServiceTypeId, lookups.SubServiceTypeLookup),
            BeginTime = p.BeginTime,
            PmUserName = LookupUser(p.PmuserId, lookups.UserNameLookup),
            AssistantUserName = LookupNames(p.AssistantUserIds, lookups),
            ReportChangeText = ReportRules.FormatReportChange(
                reportChangeCounts.GetValueOrDefault(p.ProjectId)),
            ServiceTargetIds = p.ServiceTargetIds,
            CustomerIds = p.CustomerIds,
            ContractId = p.ContractId,
            ServiceTypeId = p.ServiceTypeId,
            PmuserId = p.PmuserId,
            AssistantUserIds = p.AssistantUserIds,
            SalesUserId = p.SalesUserId,
            TransationGuid = p.TransationGuid,
            BbsFormId = null,
            Model = null!
        }).ToList();
    }

    /// <summary>
    /// 同步加载流程状态元数据（独立 DbContext，可安全并行）。只查本列表出现的 GUID：
    /// 避免把全表流转记录拉进内存（EF Core 9 对 Contains 走 OPENJSON，不受 2100 参数限制）。
    ///
    /// 每个 GUID 返回：
    /// - OpenNodeName = open 当前行（<c>IsCurrentDeal &amp;&amp; CompleteTime == null</c>）的节点名；
    ///   无 open 行为 null。多个 open 行取最新 CreateTime、再按 TransationID，消除旧字典的随机覆盖。
    /// - IsTerminal = open 行的 Node.NextNode 为空或仅含 0（终端节点）
    /// - HasHistory = 该 GUID 存在任何流转行（含已办结历史）
    /// </summary>
    public static Dictionary<string, (string? OpenNodeName, bool IsTerminal, bool HasHistory)> LoadNodeNames(
        IEnumerable<string?> transationGuids)
    {
        var result = new Dictionary<string, (string? OpenNodeName, bool IsTerminal, bool HasHistory)>();

        var guids = transationGuids
            .Where(g => !string.IsNullOrEmpty(g))
            .Select(g => g!)
            .Distinct()
            .ToList();
        if (guids.Count == 0) return result;

        using var db = new SageLightDbContext();

        var openRows = db.FlowDealTransations
            .AsNoTracking()
            .Where(t => t.TransationGuid != null && guids.Contains(t.TransationGuid)
                        && t.IsCurrentDeal && t.CompleteTime == null)
            .Select(t => new
            {
                t.TransationGuid,
                t.NodeId,
                t.CreateTime,
                t.TransationId,
                NodeName = t.Node != null ? t.Node.NodeName : null,
                NextNode = t.Node != null ? t.Node.NextNode : null
            })
            .ToList();

        // Node 导航缺失（NodeID 为空/孤儿）时回退查节点名与 NextNode（与旧实现同款兜底）
        var missingNodeIds = openRows
            .Where(r => string.IsNullOrEmpty(r.NodeName) && r.NodeId.HasValue)
            .Select(r => r.NodeId!.Value)
            .Distinct()
            .ToList();
        var nodeFallback = new Dictionary<int, (string? NodeName, string? NextNode)>();
        if (missingNodeIds.Count > 0)
        {
            var nodes = db.FlowNodes
                .AsNoTracking()
                .Where(n => missingNodeIds.Contains(n.NodeId))
                .Select(n => new { n.NodeId, n.NodeName, n.NextNode })
                .ToList();
            foreach (var n in nodes)
                nodeFallback[n.NodeId] = (n.NodeName, n.NextNode);
        }

        // 有任意流转行（含已办结）的 GUID
        var hasHistory = db.FlowDealTransations
            .AsNoTracking()
            .Where(t => t.TransationGuid != null && guids.Contains(t.TransationGuid))
            .Select(t => t.TransationGuid!)
            .Distinct()
            .ToList();

        var latestOpen = openRows
            .GroupBy(r => r.TransationGuid!)
            .Select(g => g
                .OrderByDescending(r => r.CreateTime)
                .ThenByDescending(r => r.TransationId)
                .First());

        foreach (var row in latestOpen)
        {
            var nodeName = row.NodeName;
            string? nextNode = row.NextNode;
            if (string.IsNullOrEmpty(nodeName) && row.NodeId.HasValue
                && nodeFallback.TryGetValue(row.NodeId.Value, out var fb))
            {
                nodeName = fb.NodeName;
                nextNode = fb.NextNode;
            }
            // openNodeName 非 null 表示「有 open 当前行」；节点名缺失给空串，不伪装成无 open
            result[row.TransationGuid!] = (nodeName ?? "", IsTerminalNode(nextNode), true);
        }

        // 只有历史、无 open 当前行：HasHistory=true（分类器据此判「已结束」）
        foreach (var guid in hasHistory)
        {
            if (!result.ContainsKey(guid))
                result[guid] = (null, false, true);
        }

        return result;
    }

    /// <summary>终端节点判定：NextNode 为空或仅含 0（多个编号用逗号分隔）。</summary>
    private static bool IsTerminalNode(string? nextNode)
    {
        if (string.IsNullOrWhiteSpace(nextNode)) return true;
        return nextNode
            .Split(',')
            .Select(part => part.Trim())
            .Where(part => part.Length > 0)
            .All(part => part == "0");
    }

    /// <summary>「状态」列显示文本：流程优先、状态兜底（设计 2026-11-16 §1）。</summary>
    private static string ResolveStatusText(
        short status,
        string? transationGuid,
        Dictionary<string, (string? OpenNodeName, bool IsTerminal, bool HasHistory)> nodeNames,
        Dictionary<short, string> statusLookup)
    {
        var flow = transationGuid != null && nodeNames.TryGetValue(transationGuid, out var info)
            ? info
            : (OpenNodeName: (string?)null, IsTerminal: false, HasHistory: false);
        return FlowStatusResolver.Resolve(
            status, flow.OpenNodeName, flow.IsTerminal, flow.HasHistory,
            s => statusLookup.TryGetValue(s, out var name) ? name : s.ToString());
    }

    /// <summary>open 当前行的节点名（列表「节点」列已删，值仍保留供导出等使用）；无 open 行为空串。</summary>
    private static string ResolveOpenNodeName(
        string? transationGuid,
        Dictionary<string, (string? OpenNodeName, bool IsTerminal, bool HasHistory)> nodeNames)
        => transationGuid != null && nodeNames.TryGetValue(transationGuid, out var info)
            ? info.OpenNodeName ?? ""
            : "";

    /// <summary>
    /// 同步加载每个项目的报告修改次数（独立 DbContext，可安全并行）。
    /// 匹配老系统 GetReportChangeCount：统计全部 Proj_SignReport，
    /// 不再用 Status != 2 猜“待处理”（真实状态值是 90/92/93/94/95/96）。
    /// </summary>
    private static Dictionary<int, int> LoadReportChangeCounts()
    {
        using var db = new SageLightDbContext();
        return ReportModificationService.CountByProject(db);
    }

    // ------------------------------------------------------------------ 查找字典

    private sealed class Lookups
    {
        public Dictionary<int, string> UserNameLookup { get; init; } = new();
        public Dictionary<int, string> ServiceTypeLookup { get; init; } = new();
        public Dictionary<int, string> SubServiceTypeLookup { get; init; } = new();
        public Dictionary<int, string> CustomerLookup { get; init; } = new();
        public Dictionary<short, string> StatusLookup { get; init; } = new();
    }

    /// <summary>预构建 O(1) 查找字典（与 ProjectListPage.InitializeSearchControls 同源、同口径）。</summary>
    private static Lookups BuildLookups(SageLightDbContext db)
    {
        var users = db.SysUsers.AsNoTracking().OrderBy(u => u.Name).ToList();
        var serviceTypes = db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileType == "ServiceSystem" && d.Level == 2)
            .OrderBy(d => d.Sort)
            .ToList();
        var level2Ids = serviceTypes.Select(s => s.FileDictionaryId).ToList();
        var subServiceTypes = db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileType == "ServiceSystem"
                        && d.ParentId != null && level2Ids.Contains(d.ParentId.Value)
                        && !string.IsNullOrEmpty(d.Name))
            .GroupBy(d => d.FileDictionaryId).Select(g => g.First())
            .ToDictionary(d => d.FileDictionaryId, d => d.Name!);
        var customers = db.CustOrganizations.AsNoTracking().OrderBy(c => c.Name).ToList();
        var projectDicts = db.SysProjectDictionaries.AsNoTracking().ToList();

        return new Lookups
        {
            UserNameLookup = users
                .Where(u => !string.IsNullOrEmpty(u.Name))
                .GroupBy(u => u.UserId).Select(g => g.First())
                .ToDictionary(u => u.UserId, u => u.Name ?? ""),
            ServiceTypeLookup = serviceTypes
                .Where(s => !string.IsNullOrEmpty(s.Name))
                .GroupBy(s => s.FileDictionaryId).Select(g => g.First())
                .ToDictionary(s => s.FileDictionaryId, s => s.Name ?? ""),
            SubServiceTypeLookup = subServiceTypes,
            CustomerLookup = customers
                .Where(c => !string.IsNullOrEmpty(c.Name))
                .GroupBy(c => c.CustId).Select(g => g.First())
                .ToDictionary(c => c.CustId, c => c.Name ?? ""),
            StatusLookup = projectDicts
                .Where(d => !string.IsNullOrEmpty(d.Name))
                .GroupBy(d => d.ProjectDictionaryId).Select(g => g.First())
                .ToDictionary(d => d.ProjectDictionaryId, d => d.Name ?? "")
        };
    }

    /// <summary>服务对象ID解析：逗号分隔ID → 逗号分隔名称（先客户字典再用户字典，O(1)）。</summary>
    private static string LookupNames(string? ids, Lookups lookups)
    {
        if (string.IsNullOrEmpty(ids)) return "";
        var sb = new StringBuilder();
        foreach (var part in ids.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(part.Trim(), out var id))
            {
                if (lookups.CustomerLookup.TryGetValue(id, out var name) ||
                    lookups.UserNameLookup.TryGetValue(id, out name))
                    sb.Append(name).Append(", ");
            }
        }
        if (sb.Length > 0) sb.Length -= 2;
        return sb.ToString();
    }

    private static string LookupUser(int? userId, Dictionary<int, string> userNameLookup)
    {
        if (!userId.HasValue) return "";
        return userNameLookup.TryGetValue(userId.Value, out var name) ? name : "";
    }

    private static string LookupServiceType(int serviceTypeId, Dictionary<int, string> serviceTypeLookup)
        => serviceTypeLookup.TryGetValue(serviceTypeId, out var name) ? name : "";

    private static string LookupSubServiceType(int? subServiceTypeId, Dictionary<int, string> subServiceTypeLookup)
        => subServiceTypeId.HasValue
           && subServiceTypeLookup.TryGetValue(subServiceTypeId.Value, out var name)
            ? name : "";
}
