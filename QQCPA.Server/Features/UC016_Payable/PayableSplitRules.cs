using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;

namespace QQCPA.Server.Features.UC016_Payable;

public sealed record PayableSplitEntry(
    int HasPayableId,
    int? ContractId,
    int? ProjectId,
    decimal? Amount,
    short? HasPayableType,
    string? Description,
    string? Title);

/// <summary>移植 WPF RealPayableSplitService 的校验：合计等于主单、不超项目剩余应付。</summary>
public static class PayableSplitRules
{
    public static string? ValidateEntries(IEnumerable<PayableSplitEntry> entries, decimal total)
    {
        var list = entries?.ToList() ?? new List<PayableSplitEntry>();
        if (list.Count == 0)
            return "尚未拆分任何明细，请先把付款金额分配到项目";

        foreach (var entry in list)
        {
            if (entry.ContractId is null || entry.ProjectId is null)
                return "存在未选择合同或项目的拆分行，请补全后再保存";
            if (entry.Amount is null || entry.Amount <= 0)
                return "拆分行金额必须大于 0";
        }

        var sum = list.Sum(e => e.Amount ?? 0);
        if (sum != total)
            return $"拆分错误：已分配 {sum:F2} 元，应等于实付金额 {total:F2} 元";

        return null;
    }

    /// <summary>
    /// 逐项目校验：应付 = Contract_Payable 合计；剩余 = 应付 − 其他实付单已付
    /// （编辑时排除当前实付单）；本次分配合计不得超过剩余。
    /// </summary>
    public static async Task<string?> ValidateProjectPayableAsync(
        SageLightDbContext db,
        IEnumerable<PayableSplitEntry> entries,
        int realPayableId)
    {
        var groups = (entries ?? Enumerable.Empty<PayableSplitEntry>())
            .Where(e => e.ProjectId != null)
            .GroupBy(e => e.ProjectId!.Value)
            .ToList();
        if (groups.Count == 0) return null;

        var projectIds = groups.Select(g => g.Key).ToList();
        var names = await db.ProjBaseInfos.AsNoTracking()
            .Where(p => projectIds.Contains(p.ProjectId))
            .ToDictionaryAsync(p => p.ProjectId, p => p.Name ?? "");

        foreach (var group in groups)
        {
            var projectId = group.Key;
            var name = names.GetValueOrDefault(projectId, $"#{projectId}");

            var payable = await db.ContractPayables.AsNoTracking()
                .Where(p => p.ProjectId == projectId)
                .SumAsync(p => p.Amount ?? 0);

            var otherHas = await db.FinaHasPayables.AsNoTracking()
                .Where(h => h.ProjectId == projectId
                            && (realPayableId <= 0 || h.RealPayableId != realPayableId))
                .SumAsync(h => h.Amount ?? 0);

            var remaining = payable - otherHas;
            if (payable == 0)
                return $"项目「{name}」暂无应付信息，无法分配付款";
            if (remaining <= 0)
                return $"项目「{name}」已付金额已达到应付金额，无法继续分配";

            var sum = group.Sum(e => e.Amount ?? 0);
            if (sum > remaining)
                return $"拆分错误：项目「{name}」分配 {sum:F2} 元超过项目应付余额 {remaining:F2} 元";
        }

        return null;
    }
}
