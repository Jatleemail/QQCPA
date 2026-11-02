using Microsoft.EntityFrameworkCore;
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using System;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

public sealed class ReportFlowState
{
    public bool HasGuid { get; init; }
    public bool HasRecords { get; init; }
    public bool HasCurrent { get; init; }
    public int? FlowId { get; init; }
    public int? CurrentNodeId { get; init; }
    public string CurrentNodeName { get; init; } = "";
    /// <summary>当前节点状态字典名（进行/审核/完成…）。</summary>
    public string CurrentStatusName { get; init; } = "";
    public string CurrentToDoUser { get; init; } = "";
    public IReadOnlyList<FlowNodeItem> Progress { get; init; } = Array.Empty<FlowNodeItem>();
    public IReadOnlyList<ReportFlowHistoryItem> HistoryItems { get; init; } = Array.Empty<ReportFlowHistoryItem>();
}

public sealed class ReportFlowHistoryItem
{
    public string NodeName { get; set; } = "";
    public string DealUser { get; set; } = "";
    public string CompleteTimeText { get; set; } = "";
    public string Opinion { get; set; } = "";
}

/// <summary>报告主表（Proj_ReportInfo）的项目报告流程。</summary>
public static class ReportFlowService
{
    /// <summary>
    /// 项目报告流程对应的表单模块号：Flow_FormType(项目报告流程表单) 的 ModuleID 是 003007。
    /// 注意 003002002 是 Sys_Module 的“报告信息”权限子模块，不是流程表单模块；
    /// 两者混用会导致流程列表和流程状态都查不到。
    /// </summary>
    public const string ModuleId = "003007";
    public const string ModificationModuleId = "003002003";

    /// <summary>表单模块为 003007 的流程编号。历史遗留报告可能与其他流程
    /// （如 003002003 修改报告流程，FlowID 15）共享同一个 TransationGUID，
    /// 只按 GUID 查会误把别的流程记录当成本报告的流程。</summary>
    private static List<int> GetReportFlowIds(SageLightDbContext db) =>
        db.FlowBaseInfos.AsNoTracking()
            .Where(f => f.FormType.ModuleId == ModuleId)
            .Select(f => f.FlowId)
            .ToList();

    public static ReportFlowState Load(SageLightDbContext db, ProjReportInfo report)
    {
        var guid = report.TransationGuid;
        if (string.IsNullOrWhiteSpace(guid))
            return new ReportFlowState
            {
                HasGuid = false,
                Progress = BuildFallbackProgress(db, report)
            };

        var reportFlowIds = GetReportFlowIds(db);
        var history = db.FlowDealTransations.AsNoTracking()
            .Where(t => t.TransationGuid == guid
                        && t.FlowId.HasValue && reportFlowIds.Contains(t.FlowId.Value))
            .OrderBy(t => t.CreateTime).ThenBy(t => t.TransationId)
            .ToList();
        if (history.Count == 0)
            return new ReportFlowState
            {
                HasGuid = true,
                HasRecords = false,
                Progress = BuildFallbackProgress(db, report)
            };

        var flowId = history.First().FlowId;
        var templateNodes = flowId == null
            ? new List<FlowNode>()
            : db.FlowNodes.AsNoTracking().Where(n => n.FlowId == flowId.Value).ToList();
        var progress = FlowProgressBuilder.Build(history, templateNodes);
        var current = history.FirstOrDefault(t => t.IsCurrentDeal);
        var nodeNames = templateNodes.ToDictionary(n => n.NodeId, n => n.NodeName);
        var users = db.SysUsers.AsNoTracking().ToDictionary(u => u.UserId, u => u.Name);

        var historyItems = history.Select(t =>
        {
            var nodeName = t.NodeId is int nid && nodeNames.TryGetValue(nid, out var nn)
                ? nn : $"节点{t.NodeId}";
            var opinion = db.FlowOpinions.AsNoTracking()
                .Where(o => o.TransationId == t.TransationId)
                .Select(o => o.Opinion)
                .FirstOrDefault() ?? "";
            return new ReportFlowHistoryItem
            {
                NodeName = nodeName,
                DealUser = ResolveUserNames(t.DealUser, users),
                CompleteTimeText = t.CompleteTime?.ToString("yyyy-MM-dd HH:mm") ?? "",
                Opinion = opinion
            };
        }).ToList();

        var currentNodeName = current?.NodeId is int cnid && nodeNames.TryGetValue(cnid, out var cnn)
            ? cnn : "";

        return new ReportFlowState
        {
            HasGuid = true,
            HasRecords = true,
            HasCurrent = current != null,
            FlowId = flowId,
            CurrentNodeId = current?.NodeId,
            CurrentNodeName = currentNodeName,
            CurrentToDoUser = current?.ToDoUser ?? "",
            Progress = progress,
            HistoryItems = historyItems
        };
    }

    /// <summary>没有流程记录时进度条不能空着：
    /// 历史数据（Status = NULL）显示单个绿色「完结」；
    /// 新建但尚未启动（Status = 90，GUID 已分配）显示单个灰色「报告流程 / 潜在」，
    /// 其余状态按项目状态字典显示对应节点，避免把未启动报告误标成完结。</summary>
    public static IReadOnlyList<FlowNodeItem> BuildFallbackProgress(
        SageLightDbContext db, ProjReportInfo report)
    {
        if (report?.Status == null)
            return new List<FlowNodeItem>
            {
                new()
                {
                    NodeName = "完结",
                    StatusText = "已完成",
                    ToolTipText = "历史数据，无流程记录",
                    IsFirst = true,
                    IsCompleted = true
                }
            };

        var name = ResolveStatusName(db, report.Status.Value);
        var ps = DataConfigModel.Instance.ProjectStatus;
        var status = report.Status.Value;
        var isCompleted = status == ps.GetValueOrDefault("Complete")?.DatabaseValue
            || status == ps.GetValueOrDefault("Finish")?.DatabaseValue
            || status == ps.GetValueOrDefault("Abort")?.DatabaseValue;
        var isCurrent = !isCompleted
            && (status == ps.GetValueOrDefault("Process")?.DatabaseValue
                || status == ps.GetValueOrDefault("Verify")?.DatabaseValue);

        return new List<FlowNodeItem>
        {
            new()
            {
                NodeName = "报告流程",
                StatusText = name,
                ToolTipText = $"无流程记录（状态：{name}）",
                IsFirst = true,
                IsCompleted = isCompleted,
                IsCurrent = isCurrent,
                IsPending = !isCompleted && !isCurrent
            }
        };
    }

    /// <summary>报告状态值 → 字典显示名（Sys_ProjectDictionary Status）。查不到时退回数字。</summary>
    public static string ResolveStatusName(SageLightDbContext db, short status)
    {
        var name = db.SysProjectDictionaries.AsNoTracking()
            .Where(d => d.ProjectDictionary == "Status" && d.ProjectDictionaryId == status)
            .Select(d => d.Name)
            .FirstOrDefault();
        return string.IsNullOrWhiteSpace(name) ? status.ToString() : name;
    }

    public static string EnsureGuid(SageLightDbContext db, ProjReportInfo report)
    {
        var existing = report.TransationGuid;
        var reportFlowIds = GetReportFlowIds(db);

        if (!string.IsNullOrWhiteSpace(existing))
        {
            // 已有本报告流程记录：保留原 GUID，避免历史记录成为孤儿。
            var hasReportFlowRecords = db.FlowDealTransations.AsNoTracking()
                .Any(t => t.TransationGuid == existing
                          && t.FlowId.HasValue && reportFlowIds.Contains(t.FlowId.Value));
            if (hasReportFlowRecords)
                return existing;

            // GUID 被其他流程（如修改报告流程）或修改记录占用 → 不能复用。
            var occupied = db.FlowDealTransations.AsNoTracking()
                    .Any(t => t.TransationGuid == existing)
                || db.ProjSignReports.AsNoTracking()
                    .Any(s => s.TransationGuid == existing);
            if (!occupied)
                return existing; // 已分配但尚未启动，沿用原 GUID。
        }

        var guid = Guid.NewGuid().ToString().ToUpperInvariant();
        report.TransationGuid = guid;

        // 调用点可能传入 AsNoTracking 的实例：只改传入对象的属性不会产生 UPDATE，
        // 必须同步给同一 DbContext 里的跟踪实体再保存。若传入实例本身被跟踪，
        // Find 返回的就是同一个对象，赋值是幂等的。
        var tracked = db.ProjReportInfos.Find(report.ReportId);
        if (tracked != null) tracked.TransationGuid = guid;
        db.SaveChanges();
        return guid;
    }

    public static bool IsCurrentHandler(ReportFlowState state, int? userId)
    {
        if (userId == null || !state.HasCurrent) return false;
        return state.CurrentToDoUser
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Any(x => int.TryParse(x.Trim(), out var id) && id == userId.Value);
    }

    public static void ApplyStatus(SageLightDbContext db, string transationGuid, short? status)
    {
        if (string.IsNullOrWhiteSpace(transationGuid) || status == null) return;
        var report = db.ProjReportInfos.FirstOrDefault(r => r.TransationGuid == transationGuid);
        if (report != null) report.Status = status;
    }

    public sealed class ReportFlowSummaryRow
    {
        public int ReportId { get; init; }
        public string ReportFlowText { get; init; } = "";
        public string ModificationFlowText { get; init; } = "";
        public IReadOnlyList<SignFlowRow> Signs { get; init; } = Array.Empty<SignFlowRow>();
    }

    public sealed class SignFlowRow
    {
        public int SignReportId { get; init; }
        public string ModifyNumber { get; init; } = "";
        public string StatusText { get; init; } = "";
        public string CurrentNodeName { get; init; } = "";
        public string SummaryText { get; init; } = "";
    }

    /// <summary>流程状态文本：历史数据 / 未启动 / “状态 · 节点” / 已结束。</summary>
    public static string BuildFlowText(bool hasGuid, bool hasRecords, bool hasCurrent,
        string? statusName, string? nodeName)
    {
        if (!hasGuid) return "历史数据";
        if (!hasRecords) return "未启动";
        if (!hasCurrent) return "已结束";
        var status = string.IsNullOrWhiteSpace(statusName) ? "" : statusName!.Trim();
        var node = string.IsNullOrWhiteSpace(nodeName) ? "" : nodeName!.Trim();
        if (status.Length == 0) return node;
        if (node.Length == 0) return status;
        return $"{status} · {node}";
    }

    /// <summary>修改汇总：最多展示两项，其后追加“…等N次”。</summary>
    public static string BuildModificationSummary(IReadOnlyList<SignFlowRow> signs)
    {
        if (signs == null || signs.Count == 0) return "";
        var text = string.Join("；", signs.Take(2).Select(s => s.SummaryText));
        return signs.Count > 2 ? $"{text}；…等{signs.Count}次" : text;
    }

    /// <summary>按 GUID + 模块号加载流程状态（修改记录复用）。</summary>
    public static ReportFlowState LoadByGuid(SageLightDbContext db, string? guid, string moduleId)
    {
        if (string.IsNullOrWhiteSpace(guid))
            return new ReportFlowState { HasGuid = false, Progress = Array.Empty<FlowNodeItem>() };

        var flowIds = db.FlowBaseInfos.AsNoTracking()
            .Where(f => f.FormType.ModuleId == moduleId)
            .Select(f => f.FlowId).ToList();
        var history = db.FlowDealTransations.AsNoTracking()
            .Where(t => t.TransationGuid == guid
                        && t.FlowId.HasValue && flowIds.Contains(t.FlowId.Value))
            .OrderBy(t => t.CreateTime).ThenBy(t => t.TransationId)
            .ToList();
        if (history.Count == 0)
            return new ReportFlowState
            {
                HasGuid = true,
                HasRecords = false,
                Progress = Array.Empty<FlowNodeItem>()
            };

        var flowId = history.First().FlowId;
        var templateNodes = flowId == null
            ? new List<FlowNode>()
            : db.FlowNodes.AsNoTracking().Where(n => n.FlowId == flowId.Value).ToList();
        var current = history.FirstOrDefault(t => t.IsCurrentDeal);
        var nodeNames = templateNodes.ToDictionary(n => n.NodeId, n => n.NodeName);
        var nodeStatuses = templateNodes.ToDictionary(n => n.NodeId, n => n.Status);
        var statusNames = db.SysProjectDictionaries.AsNoTracking()
            .Where(d => d.ProjectDictionary == "Status")
            .ToDictionary(d => d.ProjectDictionaryId, d => d.Name);

        var currentNodeName = current?.NodeId is int cnid && nodeNames.TryGetValue(cnid, out var cnn)
            ? cnn : "";
        string statusName = "";
        if (current?.NodeId is int sid && nodeStatuses.TryGetValue(sid, out var st)
            && st.HasValue && statusNames.TryGetValue(st.Value, out var sn))
            statusName = sn;

        return new ReportFlowState
        {
            HasGuid = true,
            HasRecords = true,
            HasCurrent = current != null,
            FlowId = flowId,
            CurrentNodeId = current?.NodeId,
            CurrentNodeName = currentNodeName,
            CurrentStatusName = statusName,
            CurrentToDoUser = current?.ToDoUser ?? "",
            Progress = FlowProgressBuilder.Build(history, templateNodes)
        };
    }

    /// <summary>项目内全部报告/修改记录的流程状态，一次性批量查询。</summary>
    public static IReadOnlyList<ReportFlowSummaryRow> LoadProjectSummaries(
        SageLightDbContext db, int projectId)
    {
        if (projectId <= 0) return Array.Empty<ReportFlowSummaryRow>();

        var reports = db.ProjReportInfos.AsNoTracking()
            .Where(r => r.ProjectId == projectId)
            .Select(r => new { r.ReportId, r.TransationGuid })
            .ToList();
        var signs = (from s in db.ProjSignReports.AsNoTracking()
                     join r in db.ProjReportInfos.AsNoTracking() on s.ReportId equals r.ReportId
                     where r.ProjectId == projectId
                     orderby s.SignReportId
                     select new { s.SignReportId, s.ReportId, s.TransationGuid, s.ModifyNumber })
                    .ToList();

        var reportFlowIds = db.FlowBaseInfos.AsNoTracking()
            .Where(f => f.FormType.ModuleId == ModuleId).Select(f => f.FlowId).ToList();
        var modFlowIds = db.FlowBaseInfos.AsNoTracking()
            .Where(f => f.FormType.ModuleId == ModificationModuleId).Select(f => f.FlowId).ToList();

        var guids = reports.Select(r => r.TransationGuid)
            .Concat(signs.Select(s => s.TransationGuid))
            .Where(g => !string.IsNullOrWhiteSpace(g))
            .Distinct().ToList();

        var transactions = guids.Count == 0
            ? new List<FlowDealTransation>()
            : db.FlowDealTransations.AsNoTracking()
                .Where(t => t.TransationGuid != null && guids.Contains(t.TransationGuid))
                .ToList();
        var flowIds = reportFlowIds.Concat(modFlowIds).Distinct().ToList();
        var nodes = flowIds.Count == 0
            ? new List<FlowNode>()
            : db.FlowNodes.AsNoTracking().Where(n => flowIds.Contains(n.FlowId)).ToList();
        var nodeById = nodes.ToDictionary(n => n.NodeId);
        var statusNames = db.SysProjectDictionaries.AsNoTracking()
            .Where(d => d.ProjectDictionary == "Status")
            .ToDictionary(d => d.ProjectDictionaryId, d => d.Name);

        List<FlowDealTransation> HistoryFor(string? guid, List<int> allowedFlowIds) =>
            string.IsNullOrWhiteSpace(guid)
                ? new List<FlowDealTransation>()
                : transactions
                    .Where(t => t.TransationGuid == guid && t.FlowId.HasValue
                                && allowedFlowIds.Contains(t.FlowId.Value))
                    .OrderBy(t => t.CreateTime).ThenBy(t => t.TransationId)
                    .ToList();

        string TextFor(string? guid, List<int> allowedFlowIds)
        {
            var history = HistoryFor(guid, allowedFlowIds);
            if (string.IsNullOrWhiteSpace(guid)) return BuildFlowText(false, false, false, null, null);
            if (history.Count == 0) return BuildFlowText(true, false, false, null, null);
            var current = history.FirstOrDefault(t => t.IsCurrentDeal);
            var nodeName = current?.NodeId is int nid && nodeById.TryGetValue(nid, out var node)
                ? node.NodeName : "";
            string statusName = "";
            if (current?.NodeId is int cid && nodeById.TryGetValue(cid, out var cn)
                && cn.Status.HasValue && statusNames.TryGetValue(cn.Status.Value, out var sn))
                statusName = sn;
            return BuildFlowText(true, true, current != null, statusName, nodeName);
        }

        string NodeNameFor(string? guid, List<int> allowedFlowIds)
        {
            var current = HistoryFor(guid, allowedFlowIds).FirstOrDefault(t => t.IsCurrentDeal);
            return current?.NodeId is int nid && nodeById.TryGetValue(nid, out var node)
                ? node.NodeName : "";
        }

        var result = new List<ReportFlowSummaryRow>();
        foreach (var report in reports)
        {
            var signRows = signs.Where(s => s.ReportId == report.ReportId)
                .Select((s, index) =>
                {
                    var text = TextFor(s.TransationGuid, modFlowIds);
                    return new SignFlowRow
                    {
                        SignReportId = s.SignReportId,
                        ModifyNumber = s.ModifyNumber ?? "",
                        StatusText = text,
                        CurrentNodeName = NodeNameFor(s.TransationGuid, modFlowIds),
                        SummaryText = $"{index + 1}:{text}"
                    };
                }).ToList();

            result.Add(new ReportFlowSummaryRow
            {
                ReportId = report.ReportId,
                ReportFlowText = TextFor(report.TransationGuid, reportFlowIds),
                ModificationFlowText = BuildModificationSummary(signRows),
                Signs = signRows
            });
        }
        return result;
    }

    private static string ResolveUserNames(string csv, IReadOnlyDictionary<int, string> users)
    {
        if (string.IsNullOrWhiteSpace(csv)) return "";
        return string.Join(",", csv
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => int.TryParse(x.Trim(), out var id) && users.TryGetValue(id, out var name)
                ? name : x.Trim())
            .Where(x => x.Length > 0));
    }
}
