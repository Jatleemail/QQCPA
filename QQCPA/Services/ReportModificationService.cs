using Microsoft.EntityFrameworkCore;
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace QQCPA.Services;

/// <summary>报告修改记录列表行（Proj_SignReport + 用户/状态名解析）。</summary>
public sealed class ReportModificationRow
{
    public int SignReportId { get; init; }
    public string ModifyNumber { get; init; } = "";
    /// <summary>修改流程当前节点名；未启动/历史数据时为空。</summary>
    public string CurrentNodeName { get; init; } = "";
    public string Title { get; init; } = "";
    public DateTime? SignTime { get; init; }
    public string SignTimeText => SignTime?.ToString("yyyy-MM-dd HH:mm") ?? "";
    public string CreatorName { get; init; } = "";
    public string Opinion { get; init; } = "";
    public string StatusName { get; init; } = "";
    public bool IsReceiveReport { get; init; }
    public string ReceiveText => IsReceiveReport ? "是" : "";
    public string TransationGuid { get; init; } = "";
}

/// <summary>报告修改记录（Proj_SignReport）的保存/列表/删除。
/// 修改流程的启动/流转仍由 FlowWindow（模块 003002003）负责；
/// 新建记录保存后由 ReportFolderService 建目录并发类型3群聊通知。</summary>
public class ReportModificationService
{
    private readonly SageLightDbContext _db;
    private readonly ReportFolderService _folders;

    public ReportModificationService(SageLightDbContext? db = null, ReportFolderService? folders = null)
    {
        _db = db ?? new SageLightDbContext();
        _folders = folders ?? new ReportFolderService();
    }

    /// <summary>未开始（NotStart）才显示“启动流程”。</summary>
    public static bool CanStartFlow(short? status)
    {
        var notStart = (short)(DataConfigModel.Instance.ProjectStatus
            .GetValueOrDefault("NotStart")?.DatabaseValue ?? 90);
        return status == notStart;
    }

    /// <summary>已启动且未完成/结束/终止才显示“流转”。</summary>
    public static bool CanGotoFlow(short? status)
    {
        if (status == null) return false;
        var ps = DataConfigModel.Instance.ProjectStatus;
        return status != ps.GetValueOrDefault("NotStart")?.DatabaseValue
            && status != ps.GetValueOrDefault("Complete")?.DatabaseValue
            && status != ps.GetValueOrDefault("Finish")?.DatabaseValue
            && status != ps.GetValueOrDefault("Abort")?.DatabaseValue;
    }

    /// <summary>项目列表“修改N次”：一次分组查询所有项目的报告修改次数。
    /// 统计全部 Proj_SignReport（匹配老系统 GetReportChangeCount）。</summary>
    public static Dictionary<int, int> CountByProject(SageLightDbContext db) =>
        (from s in db.ProjSignReports.AsNoTracking()
         join r in db.ProjReportInfos.AsNoTracking() on s.ReportId equals r.ReportId
         group s by r.ProjectId into g
         select new { ProjectId = g.Key, Count = g.Count() })
        .ToDictionary(x => x.ProjectId, x => x.Count);

    /// <summary>该报告是否存在任何修改记录（删除报告前的保护）。</summary>
    public bool HasAny(int reportId) =>
        _db.ProjSignReports.AsNoTracking().Any(s => s.ReportId == reportId);

    /// <summary>按报告查询修改记录，解析创建人姓名与状态名。</summary>
    public List<ReportModificationRow> Load(int reportId)
    {
        var signs = _db.ProjSignReports.AsNoTracking()
            .Where(s => s.ReportId == reportId)
            .OrderByDescending(s => s.CreateTime)
            .ThenByDescending(s => s.SignReportId)
            .ToList();
        if (signs.Count == 0) return new List<ReportModificationRow>();

        var userIds = signs.Where(s => s.CreateUserId.HasValue)
            .Select(s => s.CreateUserId!.Value).Distinct().ToList();
        var users = _db.SysUsers.AsNoTracking()
            .Where(u => userIds.Contains(u.UserId))
            .ToDictionary(u => u.UserId, u => u.Name);
        var statuses = _db.SysProjectDictionaries.AsNoTracking()
            .Where(d => d.ProjectDictionary == "Status")
            .ToDictionary(d => d.ProjectDictionaryId, d => d.Name);

        // 修改流程节点：整项目一次批量汇总，避免逐条查流程表。
        var projectId = _db.ProjReportInfos.AsNoTracking()
            .Where(r => r.ReportId == reportId)
            .Select(r => r.ProjectId)
            .FirstOrDefault();
        var flowBySign = projectId > 0
            ? ReportFlowService.LoadProjectSummaries(_db, projectId)
                .SelectMany(x => x.Signs)
                .ToDictionary(x => x.SignReportId)
            : new Dictionary<int, ReportFlowService.SignFlowRow>();

        return signs.Select(s => new ReportModificationRow
        {
            SignReportId = s.SignReportId,
            ModifyNumber = s.ModifyNumber ?? "",
            CurrentNodeName = flowBySign.TryGetValue(s.SignReportId, out var flow)
                ? flow.CurrentNodeName : "",
            Title = s.Title ?? "",
            SignTime = s.SignTime,
            CreatorName = s.CreateUserId.HasValue && users.TryGetValue(s.CreateUserId.Value, out var name)
                ? name : "",
            Opinion = s.Opinion ?? "",
            StatusName = s.Status.HasValue && statuses.TryGetValue(s.Status.Value, out var statusName)
                ? statusName : (s.Status?.ToString() ?? ""),
            IsReceiveReport = s.IsReceiveReport == true,
            TransationGuid = s.TransationGuid ?? ""
        }).ToList();
    }

    /// <summary>新建修改记录：状态 NotStart、独立流程 GUID、创建人/时间。</summary>
    public ProjSignReport Create(ProjReportInfo report, string title, DateTime? signTime,
        string opinion, bool isReceive)
    {
        if (report == null) throw new ArgumentNullException(nameof(report));
        var normalizedTitle = (title ?? "").Trim();
        if (normalizedTitle.Length == 0) throw new ArgumentException("修改原因不能为空", nameof(title));
        if (normalizedTitle.Length > 50) throw new ArgumentException("修改原因不能超过50个字符", nameof(title));
        if ((opinion ?? "").Length > 500) throw new ArgumentException("审核意见不能超过500个字符", nameof(opinion));

        var notStart = (short)(DataConfigModel.Instance.ProjectStatus
            .GetValueOrDefault("NotStart")?.DatabaseValue ?? 90);
        var modifyNumber = ReportNumberService.NextModifyNumber(_db, report);
        var sign = new ProjSignReport
        {
            ReportId = report.ReportId,
            Title = normalizedTitle,
            SignTime = signTime ?? DateTime.Now,
            Opinion = opinion,
            IsReceiveReport = isReceive,
            Status = notStart,
            ModifyNumber = modifyNumber,
            ModifyFolderName = string.IsNullOrWhiteSpace(modifyNumber)
                ? null
                : ReportNumberService.TruncateFolderName(modifyNumber),
            TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant(),
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser?.UserId
        };
        _db.ProjSignReports.Add(sign);
        _db.SaveChanges();
        return sign;
    }

    /// <summary>新建并确保修改文件夹/群聊通知。文件夹失败时记录已保存，异常交给调用方提示。</summary>
    public async Task<ProjSignReport> CreateAndEnsureFolderAsync(ProjReportInfo report, string title,
        DateTime? signTime, string opinion, bool isReceive)
    {
        var sign = Create(report, title, signTime, opinion, isReceive);
        await EnsureFolderAsync(report, sign);
        return sign;
    }

    /// <summary>记录已保存后单独确保目录/通知，便于 UI 把“记录已保存”与“附属动作失败”分开提示。</summary>
    public Task EnsureFolderAsync(ProjReportInfo report, ProjSignReport sign) =>
        _folders.EnsureModificationFolderAsync(report, sign);

    /// <summary>更新修改原因/时间/审核意见/回收标记；不重复建目录或发通知。</summary>
    public void Update(int signReportId, string title, DateTime? signTime, string opinion, bool isReceive)
    {
        var normalizedTitle = (title ?? "").Trim();
        if (normalizedTitle.Length == 0) throw new ArgumentException("修改原因不能为空", nameof(title));
        if (normalizedTitle.Length > 50) throw new ArgumentException("修改原因不能超过50个字符", nameof(title));
        if ((opinion ?? "").Length > 500) throw new ArgumentException("审核意见不能超过500个字符", nameof(opinion));

        var sign = _db.ProjSignReports.Find(signReportId)
            ?? throw new InvalidOperationException("修改记录不存在");
        sign.Title = normalizedTitle;
        sign.SignTime = signTime;
        sign.Opinion = opinion;
        sign.IsReceiveReport = isReceive;
        _db.SaveChanges();
    }

    /// <summary>删除修改记录：该 GUID 已有流程处理记录时禁止（匹配老系统）。</summary>
    public bool Delete(int signReportId)
    {
        var sign = _db.ProjSignReports.Find(signReportId);
        if (sign == null) return false;
        if (!string.IsNullOrWhiteSpace(sign.TransationGuid)
            && _db.FlowDealTransations.AsNoTracking()
                .Any(t => t.TransationGuid == sign.TransationGuid))
            return false;

        _db.ProjSignReports.Remove(sign);
        _db.SaveChanges();
        return true;
    }
}
