using System;
using System.Collections.Generic;
using System.Linq;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;
using SplitEntry = QQCPA.Services.RealPayableSplitService.SplitEntry;

namespace QQCPA.UITests;

/// <summary>
/// 实付金额拆分（RealPayableWindow「插入」功能）核心逻辑直测，对齐老系统
/// PayableInfoWindow + HasPayableWindow 的校验口径：
///   · ValidateEntries —— 明细合计必须等于实付金额
///   · ValidateProjectPayable —— Contract_Payable 按项目合计，已付排除当前实付单
///   · ApplyPendingDetails —— 暂存明细与 DB 的 diff 落库
///
/// 自清理：唯一前缀命名，测试结束物理删除。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class RealPayableSplitTests : IDisposable
{
    private const string Prefix = "UITEST_付款拆分_";
    private readonly ITestOutputHelper _out;
    private readonly List<int> _createdPayableIds = new();

    public RealPayableSplitTests(ITestOutputHelper output)
    {
        TestConfigBootstrap.Ensure();
        _out = output;
    }

    // ============================ ValidateEntries 纯逻辑 ============================

    [Fact(DisplayName = "TC-PAYSPLIT-01 合计等于总额校验通过")]
    public void TC_PAYSPLIT_01_SumEqualsTotal_Passes()
    {
        var entries = new List<SplitEntry> { new(1, 11, 1500m), new(2, 22, 500m) };
        Assert.Null(RealPayableSplitService.ValidateEntries(entries, 2000m));
    }

    [Fact(DisplayName = "TC-PAYSPLIT-02 合计不等于总额返回拆分错误")]
    public void TC_PAYSPLIT_02_SumMismatch_BlockedWithMessage()
    {
        var error = RealPayableSplitService.ValidateEntries(
            new List<SplitEntry> { new(1, 11, 1500m), new(2, 22, 400m) }, 2000m);
        Assert.NotNull(error);
        Assert.Contains("拆分错误", error);
        Assert.Contains("1900", error);
        Assert.Contains("2000", error);
    }

    [Fact(DisplayName = "TC-PAYSPLIT-03 无明细返回提示")]
    public void TC_PAYSPLIT_03_EmptyEntries_Blocked()
    {
        Assert.NotNull(RealPayableSplitService.ValidateEntries(new List<SplitEntry>(), 2000m));
    }

    [Fact(DisplayName = "TC-PAYSPLIT-04 行缺合同/项目/金额校验拦截")]
    public void TC_PAYSPLIT_04_IncompleteRow_Blocked()
    {
        Assert.NotNull(RealPayableSplitService.ValidateEntries(
            new List<SplitEntry> { new(1, null, 2000m) }, 2000m));
        Assert.NotNull(RealPayableSplitService.ValidateEntries(
            new List<SplitEntry> { new(null, 11, 2000m) }, 2000m));
        Assert.NotNull(RealPayableSplitService.ValidateEntries(
            new List<SplitEntry> { new(1, 11, 0m) }, 2000m));
        Assert.NotNull(RealPayableSplitService.ValidateEntries(
            new List<SplitEntry> { new(1, 11, -100m) }, 2000m));
    }

    // ============================ ApplyPendingDetails 真实库 diff ============================

    [Fact(DisplayName = "TC-PAYSPLIT-05 暂存明细落库：新增行补全 RealPayableID 等固定字段")]
    public void TC_PAYSPLIT_05_ApplyPendingDetails_Insert()
    {
        var target = PickProjectWithPayable();
        Assert.NotNull(target);
        var (contractId, projectId, _, _) = target!.Value;

        int payableId;
        using (var db = new SageLightDbContext())
        {
            var rp = NewTestPayable(2000m);
            db.FinaRealPayables.Add(rp);
            db.SaveChanges();
            payableId = rp.RealPayableId;
            _createdPayableIds.Add(payableId);

            RealPayableSplitService.ApplyPendingDetails(db, payableId, new List<FinaHasPayable>
            {
                new() { ContractId = contractId, ProjectId = projectId, Title = Prefix + "A", Amount = 1500m },
                new() { ContractId = contractId, ProjectId = projectId, Title = Prefix + "B", Amount = 500m }
            }, DateTime.Now, 1);
        }

        using (var db = new SageLightDbContext())
        {
            var rows = db.FinaHasPayables.Where(h => h.RealPayableId == payableId).ToList();
            Assert.Equal(2, rows.Count);
            Assert.All(rows, r =>
            {
                Assert.Equal(payableId, r.RealPayableId);
                Assert.NotNull(r.CreateTime);
                Assert.Equal(1, r.CreateUserId);
                Assert.Equal(r.Amount, r.BalanceAmount);
            });
            Assert.Equal(2000m, rows.Sum(r => r.Amount ?? 0));
        }
        _out.WriteLine($"RealPayableID={payableId} 落库 2 行付款明细，合计 2000 ✓");
    }

    [Fact(DisplayName = "TC-PAYSPLIT-06 修改流程 diff：更新/删除/新增一次应用")]
    public void TC_PAYSPLIT_06_ApplyPendingDetails_Diff()
    {
        var target = PickProjectWithPayable();
        Assert.NotNull(target);
        var (contractId, projectId, _, _) = target!.Value;

        int payableId, keptRowId;
        using (var db = new SageLightDbContext())
        {
            var rp = NewTestPayable(2000m);
            db.FinaRealPayables.Add(rp);
            db.SaveChanges();
            payableId = rp.RealPayableId;
            _createdPayableIds.Add(payableId);

            RealPayableSplitService.ApplyPendingDetails(db, payableId, new List<FinaHasPayable>
            {
                new() { ContractId = contractId, ProjectId = projectId, Title = Prefix + "A", Amount = 1000m },
                new() { ContractId = contractId, ProjectId = projectId, Title = Prefix + "B", Amount = 1000m }
            }, DateTime.Now, 1);
        }

        using (var db = new SageLightDbContext())
            keptRowId = db.FinaHasPayables.Where(h => h.RealPayableId == payableId)
                .OrderBy(h => h.HasPayableId).First().HasPayableId;

        using (var db = new SageLightDbContext())
        {
            RealPayableSplitService.ApplyPendingDetails(db, payableId, new List<FinaHasPayable>
            {
                new() { HasPayableId = keptRowId, ContractId = contractId, ProjectId = projectId,
                        Title = Prefix + "A", Amount = 800m },
                new() { ContractId = contractId, ProjectId = projectId, Title = Prefix + "C", Amount = 1200m }
            }, DateTime.Now, 1);
        }

        using (var db = new SageLightDbContext())
        {
            var rows = db.FinaHasPayables.Where(h => h.RealPayableId == payableId)
                .OrderBy(h => h.HasPayableId).ToList();
            Assert.Equal(2, rows.Count);
            Assert.Contains(rows, r => r.HasPayableId == keptRowId && r.Amount == 800m);
            Assert.Equal(2000m, rows.Sum(r => r.Amount ?? 0));
        }
        _out.WriteLine($"RealPayableID={payableId} diff 后：保留行改 800、旧行删除、新行 1200 ✓");
    }

    // ============================ 项目应付校验 ============================

    [Fact(DisplayName = "TC-PAYSPLIT-07 应付信息查询：应付/已付/还可付口径正确（排除当前实付单）")]
    public void TC_PAYSPLIT_07_GetProjectPayableInfo_ExcludesCurrentPayable()
    {
        var target = PickProjectWithPayable();
        Assert.NotNull(target);
        var t = target!.Value;

        int payableId;
        using (var db = new SageLightDbContext())
        {
            var rp = NewTestPayable(666m);
            db.FinaRealPayables.Add(rp);
            db.SaveChanges();
            payableId = rp.RealPayableId;
            _createdPayableIds.Add(payableId);

            RealPayableSplitService.ApplyPendingDetails(db, payableId, new List<FinaHasPayable>
            {
                new() { ContractId = t.ContractId, ProjectId = t.ProjectId, Title = Prefix + "排除", Amount = 666m }
            }, DateTime.Now, 1);
        }

        using var db2 = new SageLightDbContext();
        var (payable, remaining) =
            RealPayableSplitService.GetProjectPayableInfo(db2, t.ProjectId, payableId);
        Assert.Equal(t.Payable, payable);
        Assert.Equal(t.Remaining, remaining);   // 当前实付单的 666 被排除

        var (_, remainingWithoutExclude) =
            RealPayableSplitService.GetProjectPayableInfo(db2, t.ProjectId, 0);
        Assert.Equal(t.Remaining - 666m, remainingWithoutExclude);
    }

    [Fact(DisplayName = "TC-PAYSPLIT-08 分配额不超过项目应付余额时校验通过")]
    public void TC_PAYSPLIT_08_WithinProjectPayable_Passes()
    {
        var target = PickProjectWithPayable();
        Assert.NotNull(target);
        var t = target!.Value;

        var amount = Math.Min(Math.Floor(t.Remaining), 1000m);
        Assert.Null(RealPayableSplitService.ValidateProjectPayable(
            new List<SplitEntry> { new(t.ContractId, t.ProjectId, amount) }, realPayableId: 0));
    }

    [Fact(DisplayName = "TC-PAYSPLIT-09 分配额超过项目应付余额被拦截")]
    public void TC_PAYSPLIT_09_ExceedsProjectPayable_Blocked()
    {
        var target = PickProjectWithPayable();
        Assert.NotNull(target);
        var t = target!.Value;

        var error = RealPayableSplitService.ValidateProjectPayable(
            new List<SplitEntry> { new(t.ContractId, t.ProjectId, t.Remaining + 1m) }, realPayableId: 0);
        Assert.NotNull(error);
        Assert.Contains("超过项目应付余额", error);
    }

    [Fact(DisplayName = "TC-PAYSPLIT-10 项目无应付信息时拦截")]
    public void TC_PAYSPLIT_10_NoPayableInfo_Blocked()
    {
        using var db = new SageLightDbContext();
        var proj = db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ContractId > 0
                && !db.ContractPayables.Any(x => x.ProjectId == p.ProjectId))
            .OrderBy(p => p.ProjectId)
            .FirstOrDefault();
        if (proj == null) return; // 库里所有项目都有应付记录时本用例无取样对象，跳过

        var error = RealPayableSplitService.ValidateProjectPayable(
            new List<SplitEntry> { new(proj.ContractId, proj.ProjectId, 100m) }, realPayableId: 0);
        Assert.NotNull(error);
        Assert.Contains("暂无应付信息", error);
    }

    // ============================ 辅助与自清理 ============================

    private static FinaRealPayable NewTestPayable(decimal amount) => new()
    {
        Title = Prefix + Guid.NewGuid().ToString("N")[..8],
        Amount = amount,
        PayableTime = DateTime.Now,
        CreateTime = DateTime.Now,
        CreateUserId = 1,
        RelationId = Guid.NewGuid().ToString()
    };

    /// <summary>取一个「应付余额为正」的真实项目（Contract_Payable 有记录）。</summary>
    private static (int ContractId, int ProjectId, decimal Payable, decimal Remaining)? PickProjectWithPayable()
    {
        using var db = new SageLightDbContext();
        var payable = db.ContractPayables
            .Where(p => p.ProjectId > 0)
            .GroupBy(p => p.ProjectId)
            .Select(g => new { ProjectId = (int)g.Key!, Payable = g.Sum(x => x.Amount ?? 0) })
            .OrderByDescending(x => x.Payable)
            .Take(50).ToList();

        foreach (var p in payable)
        {
            var otherHas = db.FinaHasPayables
                .Where(h => h.ProjectId == p.ProjectId)
                .Sum(h => h.Amount ?? 0);
            if (p.Payable - otherHas <= 0) continue;

            var proj = db.ProjBaseInfos.AsNoTracking()
                .FirstOrDefault(x => x.ProjectId == p.ProjectId && x.ContractId > 0);
            if (proj != null)
                return (proj.ContractId, p.ProjectId, p.Payable, p.Payable - otherHas);
        }
        return null;
    }

    public void Dispose()
    {
        try
        {
            using var db = new SageLightDbContext();
            if (_createdPayableIds.Count > 0)
            {
                var details = db.FinaHasPayables
                    .Where(h => h.RealPayableId != null && _createdPayableIds.Contains(h.RealPayableId.Value))
                    .ToList();
                db.FinaHasPayables.RemoveRange(details);
                var payables = db.FinaRealPayables
                    .Where(p => _createdPayableIds.Contains(p.RealPayableId))
                    .ToList();
                db.FinaRealPayables.RemoveRange(payables);
                db.SaveChanges();
            }
        }
        catch { }
    }
}
