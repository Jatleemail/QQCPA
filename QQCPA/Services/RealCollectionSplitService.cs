using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

/// <summary>
/// 实收金额拆分（RealCollectionInfoWindow「插入」功能）核心逻辑：
/// 校验明细合计必须等于实收金额（老系统仅警告不拦截，此处按需求改为硬校验），
/// 以及暂存明细与 DB 的 diff 落库。
/// </summary>
public static class RealCollectionSplitService
{
    /// <summary>一行拆分明细（合同/项目/金额/起止时间）。HasReceivedId 供 UI 行编辑使用，不参与校验。</summary>
    public record SplitEntry(int? ContractId, int? ProjectId, decimal? Amount, int HasReceivedId = 0,
        DateTime? BeginTime = null, DateTime? EndTime = null);

    /// <summary>
    /// 校验拆分明细：非空、每行合同/项目已选且金额 &gt; 0、合计等于实收金额。
    /// 通过返回 null，否则返回提示文案（调用方禁止保存）。
    /// </summary>
    public static string? ValidateEntries(IEnumerable<SplitEntry> entries, decimal total)
    {
        var list = entries?.ToList() ?? new List<SplitEntry>();
        if (list.Count == 0)
            return "尚未拆分任何明细，请先使用「插入」按钮将收款金额分配到项目";

        foreach (var e in list)
        {
            if (e.ContractId is null || e.ProjectId is null)
                return "存在未选择合同或项目的拆分行，请补全后再保存";
            if (e.Amount is null || e.Amount <= 0)
                return "拆分行金额必须大于 0";
        }

        var sum = list.Sum(e => e.Amount ?? 0);
        if (sum != total)
            return $"拆分错误：已分配 {sum:F2} 元，应等于实收金额 {total:F2} 元";

        return null;
    }

    /// <summary>
    /// 按行项目的服务类型校验起止时间：项目为「财务服务」(68) 时必须填写开始和结束时间。
    /// projectServiceTypes = 项目编号 → ServiceTypeID。通过返回 null。
    /// </summary>
    public static string? ValidateFinancialPeriods(
        IEnumerable<SplitEntry> entries, IReadOnlyDictionary<int, int> projectServiceTypes)
    {
        foreach (var entry in entries ?? Enumerable.Empty<SplitEntry>())
        {
            if (entry.ProjectId is not int projectId) continue;
            if (!projectServiceTypes.TryGetValue(projectId, out var serviceTypeId)) continue;
            if (!ContractFinanceService.IsFinancialServiceType(serviceTypeId)) continue;
            if (entry.BeginTime == null || entry.EndTime == null)
                return "财务服务项目的已收信息必须填写开始时间和结束时间";
        }

        return null;
    }

    /// <summary>
    /// 将暂存明细 diff 落库（新建实收保存主表后调用）：
    /// 列表内 HasReceivedId &gt; 0 的行更新字段，= 0 的行新增并补全固定字段，
    /// DB 中已有但列表中缺失的行删除。一次 SaveChanges 提交。
    /// </summary>
    public static void ApplyPendingDetails(SageLightDbContext db, int realCollectionId,
        List<FinaHasReceived> pending, DateTime receivedDate, int userId)
    {
        var keptIds = pending.Where(p => p.HasReceivedId > 0).Select(p => p.HasReceivedId).ToList();

        var dbRows = db.FinaHasReceiveds
            .Where(h => h.RealCollectionId == realCollectionId)
            .ToList();
        foreach (var removed in dbRows.Where(r => !keptIds.Contains(r.HasReceivedId)))
            db.FinaHasReceiveds.Remove(removed);

        foreach (var row in pending)
        {
            if (row.HasReceivedId > 0)
            {
                var entity = dbRows.FirstOrDefault(r => r.HasReceivedId == row.HasReceivedId);
                if (entity == null) continue;
                entity.ContractId = row.ContractId;
                entity.ProjectId = row.ProjectId;
                entity.Amount = row.Amount;
                entity.BalanceAmount = row.Amount;
                entity.BeginTime = row.BeginTime;
                entity.EndTime = row.EndTime;
                entity.PaymentsReceivedDate = row.PaymentsReceivedDate ?? receivedDate;
                entity.Description = row.Description;
            }
            else
            {
                row.RealCollectionId = realCollectionId;
                row.BalanceAmount = row.Amount;
                row.PaymentsReceivedDate = row.PaymentsReceivedDate ?? receivedDate;
                row.CreateTime = DateTime.Now;
                row.CreateUserId = userId;
                if (string.IsNullOrWhiteSpace(row.HasReceivedNumber))
                    row.HasReceivedNumber = FinanceNumberService.NextNumber(
                        db, FinanceRecordKind.HasReceived);
                db.FinaHasReceiveds.Add(row);
            }
        }

        db.SaveChanges();
    }

    /// <summary>取合同下的项目列表（合同→项目级联下拉数据源）。</summary>
    public static List<ProjBaseInfo> GetProjectsByContract(SageLightDbContext db, int contractId)
        => db.ProjBaseInfos.Where(p => p.ContractId == contractId).OrderBy(p => p.Name).ToList();

    /// <summary>
    /// 项目下拉选项（多列展示：名称/编号/业务人员/项目经理/状态，合同名随选带出）。
    /// 只含带合同的项目（合同由项目派生，无合同的项目无法参与拆分）。
    /// </summary>
    public class ProjectOption
    {
        public int ProjectId { get; set; }
        public string Name { get; set; } = "";
        public string ProjectNumber { get; set; } = "";
        public string SalesUserName { get; set; } = "";
        public string PmUserName { get; set; } = "";
        public string StatusText { get; set; } = "";
        public int ContractId { get; set; }
        public string ContractName { get; set; } = "";
        public int ServiceTypeId { get; set; }
    }

    /// <summary>加载项目下拉选项（状态文案取 Sys_ProjectDictionary，人名取 Sys_User，与项目列表页同口径）。</summary>
    public static List<ProjectOption> GetProjectOptions(SageLightDbContext db)
    {
        var users = db.SysUsers
            .Where(u => u.Name != null && u.Name != "")
            .GroupBy(u => u.UserId).Select(g => g.First())
            .ToDictionary(u => u.UserId, u => u.Name ?? "");
        var statusNames = db.SysProjectDictionaries
            .Where(d => d.Name != null && d.Name != "")
            .GroupBy(d => d.ProjectDictionaryId).Select(g => g.First())
            .ToDictionary(d => d.ProjectDictionaryId, d => d.Name ?? "");
        var contractNames = db.ContractBaseInfos
            .Where(c => c.Name != null && c.Name != "")
            .GroupBy(c => c.ContractId).Select(g => g.First())
            .ToDictionary(c => c.ContractId, c => c.Name ?? "");

        return db.ProjBaseInfos
            .Where(p => p.ContractId > 0)
            .OrderBy(p => p.Name)
            .AsEnumerable()
            .Select(p => new ProjectOption
            {
                ProjectId = p.ProjectId,
                Name = p.Name ?? "",
                ProjectNumber = p.ProjectNumber ?? "",
                SalesUserName = p.SalesUserId is int sid && users.TryGetValue(sid, out var sales) ? sales : "",
                PmUserName = p.PmuserId is int mid && users.TryGetValue(mid, out var pm) ? pm : "",
                StatusText = statusNames.TryGetValue(p.Status, out var st) ? st : p.Status.ToString(),
                ContractId = p.ContractId,
                ContractName = contractNames.GetValueOrDefault(p.ContractId, ""),
                ServiceTypeId = p.ServiceTypeId
            })
            .ToList();
    }

    /// <summary>
    /// 项目应收信息（移植老系统 FinanceDomainService.Get_ContractTotalReceiveableMoney——
    /// 老库并无该 DB 函数，实为服务端 LINQ）：
    /// 应收 = Contract_Receiveable 按项目合计；余额 = 应收 - 其他实收单该项目已收合计。
    /// realCollectionId &gt; 0 时排除该实收单的明细（其正在被本次拆分替换）。
    /// </summary>
    public static (decimal Receivable, decimal Remaining) GetProjectReceivableInfo(
        SageLightDbContext db, int projectId, int realCollectionId, decimal pendingAmount = 0m)
    {
        var receivable = db.ContractReceiveables
            .Where(r => r.ProjectId == projectId)
            .Sum(r => r.Amount ?? 0);

        var otherHas = db.FinaHasReceiveds
            .Where(h => h.ProjectId == projectId
                && (realCollectionId <= 0 || h.RealCollectionId != realCollectionId))
            .Sum(h => h.Amount ?? 0);

        return (receivable, receivable - otherHas - pendingAmount);
    }

    /// <summary>
    /// 项目应收校验（移植老系统 HasReceivedWindow.ReceivedValidateWithSave，校验失败不保存）：
    /// 按项目聚合拆分行金额，逐项目比对——无应收信息 / 余额已用尽 / 分配额超过应收余额，均拦截。
    /// 通过返回 null，否则返回提示文案。
    /// </summary>
    public static string? ValidateProjectReceivable(
        IEnumerable<SplitEntry> entries,
        int realCollectionId,
        SageLightDbContext? db = null,
        IReadOnlyDictionary<int, decimal>? pendingByProject = null)
    {
        var groups = entries.Where(e => e.ProjectId != null)
            .GroupBy(e => e.ProjectId!.Value)
            .ToList();
        if (groups.Count == 0) return null;

        var owned = db == null;
        db ??= new SageLightDbContext();
        try
        {
            var projectIds = groups.Select(g => g.Key).ToList();
            var names = db.ProjBaseInfos.AsNoTracking()
                .Where(p => projectIds.Contains(p.ProjectId))
                .ToDictionary(p => p.ProjectId, p => p.Name ?? "");

            foreach (var g in groups)
            {
                var projectId = g.Key;
                var name = names.GetValueOrDefault(projectId, $"#{projectId}");
                var pending = pendingByProject?.GetValueOrDefault(projectId) ?? 0m;

                var (receivable, remaining) =
                    GetProjectReceivableInfo(db, projectId, realCollectionId, pending);
                if (receivable == 0)
                    return $"项目「{name}」暂无应收信息，无法分配收款";
                if (remaining <= 0)
                    return $"项目「{name}」已收金额已达到应收金额，无法继续分配";

                var sum = g.Sum(e => e.Amount ?? 0);
                if (sum > remaining)
                    return $"拆分错误：项目「{name}」分配 {sum:F2} 元超过项目应收余额 {remaining:F2} 元";
            }

            return null;
        }
        finally
        {
            if (owned) db.Dispose();
        }
    }
}
