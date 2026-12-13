using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;

namespace QQCPA.Server.Features.UC015_Collection;

/// <summary>实收拆分明细行（HasReceivedId=0 表示新增行）。</summary>
public sealed record CollectionSplitEntry(
    int HasReceivedId,
    int? ContractId,
    int? ProjectId,
    decimal? Amount,
    DateTime? BeginTime,
    DateTime? EndTime);

/// <summary>移植 WPF RealCollectionSplitService 的校验：合计等于主单、财务服务填期间、不超项目剩余应收。</summary>
public static class CollectionSplitRules
{
    /// <summary>Sys_FileDictionary 中「财务服务」的服务类型编号（Level 2）。</summary>
    public const int FinancialServiceTypeId = 68;

    public static string? ValidateEntries(IEnumerable<CollectionSplitEntry> entries, decimal total)
    {
        var list = entries?.ToList() ?? new List<CollectionSplitEntry>();
        if (list.Count == 0)
            return "尚未拆分任何明细，请先把收款金额分配到项目";

        foreach (var entry in list)
        {
            if (entry.ContractId is null || entry.ProjectId is null)
                return "存在未选择合同或项目的拆分行，请补全后再保存";
            if (entry.Amount is null || entry.Amount <= 0)
                return "拆分行金额必须大于 0";
        }

        var sum = list.Sum(e => e.Amount ?? 0);
        if (sum != total)
            return $"拆分错误：已分配 {sum:F2} 元，应等于实收金额 {total:F2} 元";

        return null;
    }

    public static string? ValidateFinancialPeriods(
        IEnumerable<CollectionSplitEntry> entries,
        IReadOnlyDictionary<int, int> projectServiceTypes)
    {
        foreach (var entry in entries ?? Enumerable.Empty<CollectionSplitEntry>())
        {
            if (entry.ProjectId is not int projectId) continue;
            if (!projectServiceTypes.TryGetValue(projectId, out var serviceTypeId)) continue;
            if (serviceTypeId != FinancialServiceTypeId) continue;
            if (entry.BeginTime == null || entry.EndTime == null)
                return "财务服务项目的已收信息必须填写开始时间和结束时间";
        }

        return null;
    }

    /// <summary>
    /// 逐项目校验：应收 = Contract_Receiveable 合计；剩余 = 应收 − 其他实收单已收
    /// （编辑时排除当前实收单）；本次分配合计不得超过剩余。
    /// </summary>
    public static async Task<string?> ValidateProjectReceivableAsync(
        SageLightDbContext db,
        IEnumerable<CollectionSplitEntry> entries,
        int realCollectionId)
    {
        var groups = (entries ?? Enumerable.Empty<CollectionSplitEntry>())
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

            var receivable = await db.ContractReceiveables.AsNoTracking()
                .Where(r => r.ProjectId == projectId)
                .SumAsync(r => r.Amount ?? 0);

            var otherHas = await db.FinaHasReceiveds.AsNoTracking()
                .Where(h => h.ProjectId == projectId
                            && (realCollectionId <= 0 || h.RealCollectionId != realCollectionId))
                .SumAsync(h => h.Amount ?? 0);

            var remaining = receivable - otherHas;
            if (receivable == 0)
                return $"项目「{name}」暂无应收信息，无法分配收款";
            if (remaining <= 0)
                return $"项目「{name}」已收金额已达到应收金额，无法继续分配";

            var sum = group.Sum(e => e.Amount ?? 0);
            if (sum > remaining)
                return $"拆分错误：项目「{name}」分配 {sum:F2} 元超过项目应收余额 {remaining:F2} 元";
        }

        return null;
    }
}
