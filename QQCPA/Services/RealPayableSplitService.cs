using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

/// <summary>
/// 实付金额拆分（RealPayableWindow「插入」功能）核心逻辑，对齐老系统
/// PayableInfoWindow 的「已付信息」流程：
///   · 明细合计必须等于实付金额（老系统 RealPayableAndPayableValidate 的硬校验）
///   · 项目应付校验：Contract_Payable 按项目合计；已付排除当前实付单
///     （老系统 Get_ContractTotalPayableMoney）
///   · 暂存明细与 DB 的 diff 落库
/// </summary>
public static class RealPayableSplitService
{
    /// <summary>一行付款拆分明细。</summary>
    public record SplitEntry(int? ContractId, int? ProjectId, decimal? Amount, int HasPayableId = 0);

    /// <summary>
    /// 校验拆分明细：非空、每行合同/项目已选且金额 &gt; 0、合计等于实付金额。
    /// 通过返回 null，否则返回提示文案（调用方禁止保存）。
    /// </summary>
    public static string? ValidateEntries(IEnumerable<SplitEntry> entries, decimal total)
    {
        var list = entries?.ToList() ?? new List<SplitEntry>();
        if (list.Count == 0)
            return "尚未拆分任何明细，请先使用「插入」按钮将付款金额分配到项目";

        foreach (var e in list)
        {
            if (e.ContractId is null || e.ProjectId is null)
                return "存在未选择合同或项目的拆分行，请补全后再保存";
            if (e.Amount is null || e.Amount <= 0)
                return "拆分行金额必须大于 0";
        }

        var sum = list.Sum(e => e.Amount ?? 0);
        if (sum != total)
            return $"拆分错误：已分配 {sum:F2} 元，应等于实付金额 {total:F2} 元";

        return null;
    }

    /// <summary>
    /// 将暂存明细 diff 落库（新建实付保存主表后调用）：
    /// 列表内 HasPayableId &gt; 0 的行更新字段，= 0 的行新增并补全固定字段，
    /// DB 中已有但列表中缺失的行删除。一次 SaveChanges 提交。
    /// </summary>
    public static void ApplyPendingDetails(SageLightDbContext db, int realPayableId,
        List<FinaHasPayable> pending, DateTime payableDate, int userId)
    {
        var keptIds = pending.Where(p => p.HasPayableId > 0).Select(p => p.HasPayableId).ToList();

        var dbRows = db.FinaHasPayables
            .Where(h => h.RealPayableId == realPayableId)
            .ToList();
        foreach (var removed in dbRows.Where(r => !keptIds.Contains(r.HasPayableId)))
            db.FinaHasPayables.Remove(removed);

        foreach (var row in pending)
        {
            if (row.HasPayableId > 0)
            {
                var entity = dbRows.FirstOrDefault(r => r.HasPayableId == row.HasPayableId);
                if (entity == null) continue;
                entity.ContractId = row.ContractId;
                entity.ProjectId = row.ProjectId;
                entity.Title = row.Title;
                entity.Amount = row.Amount;
                entity.BalanceAmount = row.Amount;
                entity.HasPayableType = row.HasPayableType;
                entity.HasPayableDate = row.HasPayableDate ?? payableDate;
                entity.Description = row.Description;
            }
            else
            {
                row.RealPayableId = realPayableId;
                row.BalanceAmount = row.Amount;
                row.HasPayableDate = row.HasPayableDate ?? payableDate;
                row.CreateTime = DateTime.Now;
                row.CreateUserId = userId;
                if (string.IsNullOrWhiteSpace(row.HasPayableNumber))
                    row.HasPayableNumber = FinanceNumberService.NextNumber(
                        db, FinanceRecordKind.HasPayable);
                db.FinaHasPayables.Add(row);
            }
        }

        db.SaveChanges();
    }

    /// <summary>
    /// 项目应付信息（移植老系统 FinanceDomainService.Get_ContractTotalPayableMoney）：
    /// 应付 = Contract_Payable 按项目合计；余额 = 应付 - 其他实付单该项目已付合计。
    /// realPayableId &gt; 0 时排除该实付单的明细（其正在被本次拆分替换）。
    /// </summary>
    public static (decimal Payable, decimal Remaining) GetProjectPayableInfo(
        SageLightDbContext db, int projectId, int realPayableId)
    {
        var payable = db.ContractPayables
            .Where(p => p.ProjectId == projectId)
            .Sum(p => p.Amount ?? 0);

        var otherHas = db.FinaHasPayables
            .Where(h => h.ProjectId == projectId
                && (realPayableId <= 0 || h.RealPayableId != realPayableId))
            .Sum(h => h.Amount ?? 0);

        return (payable, payable - otherHas);
    }

    /// <summary>
    /// 项目应付校验（移植老系统 HasPayableWindow.PayableValidate）：
    /// 按项目聚合拆分行金额，逐项目比对——无应付信息 / 余额已用尽 / 分配额超过应付余额，均拦截。
    /// pendingByProject 用于批量导入时扣减同文件先前组已保留的金额。
    /// 通过返回 null，否则返回提示文案。
    /// </summary>
    public static string? ValidateProjectPayable(
        IEnumerable<SplitEntry> entries,
        int realPayableId,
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
            var names = db.ProjBaseInfos
                .Where(p => projectIds.Contains(p.ProjectId))
                .ToDictionary(p => p.ProjectId, p => p.Name ?? "");

            foreach (var g in groups)
            {
                var projectId = g.Key;
                var name = names.GetValueOrDefault(projectId, $"#{projectId}");
                var pending = pendingByProject?.GetValueOrDefault(projectId) ?? 0m;

                var (payable, remaining) = GetProjectPayableInfo(db, projectId, realPayableId);
                remaining -= pending;
                if (payable == 0)
                    return $"项目「{name}」暂无应付信息，无法分配付款";
                if (remaining <= 0)
                    return $"项目「{name}」已付金额已达到应付金额，无法继续分配";

                var sum = g.Sum(e => e.Amount ?? 0);
                if (sum > remaining)
                    return $"拆分错误：项目「{name}」分配 {sum:F2} 元超过项目应付余额 {remaining:F2} 元";
            }

            return null;
        }
        finally
        {
            if (owned) db.Dispose();
        }
    }
}
