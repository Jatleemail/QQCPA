using System;
using System.Collections.Generic;
using System.Linq;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;
using SplitEntry = QQCPA.Services.RealCollectionSplitService.SplitEntry;

namespace QQCPA.UITests;

/// <summary>
/// 实收金额拆分（RealCollectionInfoWindow「插入」功能）核心逻辑直测：
///   · ValidateEntries —— 双重校验第二道：明细合计必须等于实收金额，否则禁止保存
///   · ApplyPendingDetails —— 暂存明细与 DB 的 diff 落库（新增插入 / 变更更新 / 缺失删除）
///
/// 新建实收在保存前没有 RealCollectionID，明细先存内存（对齐老系统 hasReceviedList 暂存模式），
/// 保存主表拿到 ID 后由 ApplyPendingDetails 统一落库。
///
/// 自清理：唯一前缀命名，测试结束物理删除。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class RealCollectionSplitTests : IDisposable
{
    private const string Prefix = "UITEST_拆分_";
    private readonly ITestOutputHelper _out;

    public RealCollectionSplitTests(ITestOutputHelper output)
    {
        TestConfigBootstrap.Ensure();
        _out = output;
    }

    // ============================ ValidateEntries 纯逻辑 ============================

    [Fact(DisplayName = "TC-SPLIT-01 合计等于总额校验通过")]
    public void TC_SPLIT_01_SumEqualsTotal_Passes()
    {
        var entries = new List<SplitEntry>
        {
            new(1, 11, 1500m),
            new(2, 22, 500m)
        };
        Assert.Null(RealCollectionSplitService.ValidateEntries(entries, 2000m));
    }

    [Fact(DisplayName = "TC-SPLIT-02 单行全额分配校验通过")]
    public void TC_SPLIT_02_SingleRowFullAmount_Passes()
    {
        Assert.Null(RealCollectionSplitService.ValidateEntries(
            new List<SplitEntry> { new(1, 11, 2000m) }, 2000m));
    }

    [Fact(DisplayName = "TC-SPLIT-03 合计不等于总额返回拆分错误")]
    public void TC_SPLIT_03_SumMismatch_BlockedWithMessage()
    {
        var entries = new List<SplitEntry>
        {
            new(1, 11, 1500m),
            new(2, 22, 400m)   // 合计 1900 ≠ 2000
        };
        var error = RealCollectionSplitService.ValidateEntries(entries, 2000m);
        Assert.NotNull(error);
        Assert.Contains("拆分错误", error);
        Assert.Contains("1900", error);
        Assert.Contains("2000", error);
    }

    [Fact(DisplayName = "TC-SPLIT-04 合计超过总额返回拆分错误")]
    public void TC_SPLIT_04_SumExceeds_Blocked()
    {
        var entries = new List<SplitEntry> { new(1, 11, 2500m) };
        Assert.NotNull(RealCollectionSplitService.ValidateEntries(entries, 2000m));
    }

    [Fact(DisplayName = "TC-SPLIT-05 无明细返回提示")]
    public void TC_SPLIT_05_EmptyEntries_Blocked()
    {
        Assert.NotNull(RealCollectionSplitService.ValidateEntries(new List<SplitEntry>(), 2000m));
    }

    [Fact(DisplayName = "TC-SPLIT-06 行缺合同/项目/金额校验拦截")]
    public void TC_SPLIT_06_IncompleteRow_Blocked()
    {
        // 缺项目
        Assert.NotNull(RealCollectionSplitService.ValidateEntries(
            new List<SplitEntry> { new(1, null, 2000m) }, 2000m));
        // 缺合同
        Assert.NotNull(RealCollectionSplitService.ValidateEntries(
            new List<SplitEntry> { new(null, 11, 2000m) }, 2000m));
        // 金额为 0
        Assert.NotNull(RealCollectionSplitService.ValidateEntries(
            new List<SplitEntry> { new(1, 11, 0m) }, 2000m));
        // 金额为负
        Assert.NotNull(RealCollectionSplitService.ValidateEntries(
            new List<SplitEntry> { new(1, 11, -100m) }, 2000m));
    }

    // ============================ ApplyPendingDetails 真实库 diff ============================

    [Fact(DisplayName = "TC-SPLIT-07 暂存明细落库：新增行补全 RealCollectionID 等固定字段")]
    public void TC_SPLIT_07_ApplyPendingDetails_Insert()
    {
        int rcId;
        var (contractId, projectId) = PickRealContractProject();

        using (var db = new SageLightDbContext())
        {
            var rc = NewTestCollection(2000m);
            db.FinaRealCollections.Add(rc);
            db.SaveChanges();
            rcId = rc.RealCollectionId;

            var pending = new List<FinaHasReceived>
            {
                new() { ContractId = contractId, ProjectId = projectId, Amount = 1500m },
                new() { ContractId = contractId, ProjectId = projectId, Amount = 500m }
            };
            RealCollectionSplitService.ApplyPendingDetails(db, rcId, pending, DateTime.Now, 1);
        }

        using (var db = new SageLightDbContext())
        {
            var rows = db.FinaHasReceiveds.Where(h => h.RealCollectionId == rcId).ToList();
            Assert.Equal(2, rows.Count);
            Assert.All(rows, r =>
            {
                Assert.Equal(rcId, r.RealCollectionId);
                Assert.NotNull(r.CreateTime);
                Assert.NotNull(r.CreateUserId);
                Assert.Equal(r.Amount, r.BalanceAmount);
            });
            Assert.Equal(2000m, rows.Sum(r => r.Amount ?? 0));
        }
        _out.WriteLine($"RealCollectionID={rcId} 落库 2 行拆分明细，合计 2000 ✓");
    }

    [Fact(DisplayName = "TC-SPLIT-08 修改流程 diff：更新/删除/新增一次应用")]
    public void TC_SPLIT_08_ApplyPendingDetails_Diff()
    {
        int rcId, keptRowId;
        var (contractId, projectId) = PickRealContractProject();

        // 初始落库 2 行：1000 + 1000
        using (var db = new SageLightDbContext())
        {
            var rc = NewTestCollection(2000m);
            db.FinaRealCollections.Add(rc);
            db.SaveChanges();
            rcId = rc.RealCollectionId;

            var pending = new List<FinaHasReceived>
            {
                new() { ContractId = contractId, ProjectId = projectId, Amount = 1000m },
                new() { ContractId = contractId, ProjectId = projectId, Amount = 1000m }
            };
            RealCollectionSplitService.ApplyPendingDetails(db, rcId, pending, DateTime.Now, 1);
        }

        using (var db = new SageLightDbContext())
            keptRowId = db.FinaHasReceiveds.Where(h => h.RealCollectionId == rcId).OrderBy(h => h.HasReceivedId).First().HasReceivedId;

        // 暂存列表：保留第 1 行改金额为 800，删除第 2 行，新增 1 行 1200（合计仍 2000）
        using (var db = new SageLightDbContext())
        {
            var pending = new List<FinaHasReceived>
            {
                new() { HasReceivedId = keptRowId, ContractId = contractId, ProjectId = projectId, Amount = 800m },
                new() { ContractId = contractId, ProjectId = projectId, Amount = 1200m }
            };
            RealCollectionSplitService.ApplyPendingDetails(db, rcId, pending, DateTime.Now, 1);
        }

        using (var db = new SageLightDbContext())
        {
            var rows = db.FinaHasReceiveds.Where(h => h.RealCollectionId == rcId).OrderBy(h => h.HasReceivedId).ToList();
            Assert.Equal(2, rows.Count);
            Assert.Contains(rows, r => r.HasReceivedId == keptRowId && r.Amount == 800m);
            Assert.Equal(2000m, rows.Sum(r => r.Amount ?? 0));
        }
        _out.WriteLine($"RealCollectionID={rcId} diff 后：保留行改 800、旧行删除、新行 1200 ✓");
    }

    [Fact(DisplayName = "TC-SPLIT-09 级联取合同下项目列表")]
    public void TC_SPLIT_09_ProjectsByContract()
    {
        var (contractId, projectId) = PickRealContractProject();
        using var db = new SageLightDbContext();
        var projects = RealCollectionSplitService.GetProjectsByContract(db, contractId);
        Assert.Contains(projects, p => p.ProjectId == projectId);
        _out.WriteLine($"合同 {contractId} 下项目数 {projects.Count}，含真实项目 {projectId} ✓");
    }

    // ============================ 项目应收校验（移植老系统 HasReceivedWindow） ============================

    /// <summary>取真实库中「应收余额最大」的项目（有 Contract_Receiveable 记录），供校验用例取样。</summary>
    private static (int ContractId, int ProjectId, decimal Receivable, decimal Remaining)? PickProjectWithReceivable()
    {
        using var db = new SageLightDbContext();
        var receivable = db.ContractReceiveables
            .Where(r => r.ProjectId > 0)
            .GroupBy(r => r.ProjectId)
            .Select(g => new { ProjectId = (int)g.Key!, Receivable = g.Sum(r => r.Amount ?? 0) })
            .OrderByDescending(x => x.Receivable)
            .Take(30).ToList();
        foreach (var r in receivable)
        {
            var otherHas = db.FinaHasReceiveds
                .Where(h => h.ProjectId == r.ProjectId)
                .Sum(h => h.Amount ?? 0);
            // 只取余额为正的项目（应收最大的项目可能已收满）
            if (r.Receivable - otherHas <= 0) continue;
            var proj = db.ProjBaseInfos.AsNoTracking().FirstOrDefault(p => p.ProjectId == r.ProjectId && p.ContractId > 0);
            if (proj != null)
                return (proj.ContractId, r.ProjectId, r.Receivable, r.Receivable - otherHas);
        }
        return null;
    }

    [Fact(DisplayName = "TC-SPLIT-10 分配额不超过项目应收余额时校验通过")]
    public void TC_SPLIT_10_WithinProjectReceivable_Passes()
    {
        var target = PickProjectWithReceivable();
        Assert.NotNull(target);
        var t = target!.Value;
        Assert.True(t.Remaining > 0, $"取样前提：项目 {t.ProjectId} 应有正的应收余额（实际 {t.Remaining}）");

        var amount = Math.Min(Math.Floor(t.Remaining), 1000m);
        Assert.Null(RealCollectionSplitService.ValidateProjectReceivable(
            new List<SplitEntry> { new(t.ContractId, t.ProjectId, amount) }, realCollectionId: 0));
    }

    [Fact(DisplayName = "TC-SPLIT-11 分配额超过项目应收余额被拦截")]
    public void TC_SPLIT_11_ExceedsProjectReceivable_Blocked()
    {
        var target = PickProjectWithReceivable();
        Assert.NotNull(target);
        var t = target!.Value;
        Assert.True(t.Remaining > 0, "取样前提：应有正的应收余额");

        // 超额（余额全给还不够）：remaining+1
        var error = RealCollectionSplitService.ValidateProjectReceivable(
            new List<SplitEntry> { new(t.ContractId, t.ProjectId, t.Remaining + 1m) }, realCollectionId: 0);
        Assert.NotNull(error);
        Assert.Contains("超过项目应收余额", error);
    }

    [Fact(DisplayName = "TC-SPLIT-12 项目无应收信息时拦截")]
    public void TC_SPLIT_12_NoReceivableInfo_Blocked()
    {
        using var db = new SageLightDbContext();
        // 找一个没有 Contract_Receiveable 记录的项目
        var proj = db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ContractId > 0
                && !db.ContractReceiveables.Any(r => r.ProjectId == p.ProjectId))
            .OrderBy(p => p.ProjectId)
            .FirstOrDefault();
        if (proj == null) return; // 库里所有项目都有应收记录时本用例无取样对象，跳过

        var error = RealCollectionSplitService.ValidateProjectReceivable(
            new List<SplitEntry> { new(proj.ContractId, proj.ProjectId, 100m) }, realCollectionId: 0);
        Assert.NotNull(error);
        Assert.Contains("暂无应收信息", error);
    }

    [Fact(DisplayName = "TC-SPLIT-13 应收信息查询：应收/已收/还需接收口径正确（排除当前实收单）")]
    public void TC_SPLIT_13_GetProjectReceivableInfo_ExcludesCurrentCollection()
    {
        var target = PickProjectWithReceivable();
        Assert.NotNull(target);
        var t = target!.Value;

        int rcId;
        using (var db = new SageLightDbContext())
        {
            var rc = NewTestCollection(1m);
            db.FinaRealCollections.Add(rc);
            db.SaveChanges();
            rcId = rc.RealCollectionId;
            // 当前实收单下挂一条该项目的已收 666——应被排除，不影响余额
            db.FinaHasReceiveds.Add(new FinaHasReceived
            {
                RealCollectionId = rcId, ProjectId = t.ProjectId,
                ContractId = t.ContractId, Amount = 666m, Title = Prefix + "排除"
            });
            db.SaveChanges();
        }

        using var db2 = new SageLightDbContext();
        var (receivable, remaining) =
            RealCollectionSplitService.GetProjectReceivableInfo(db2, t.ProjectId, rcId);
        Assert.Equal(t.Receivable, receivable);
        Assert.Equal(t.Remaining, remaining);  // 666 被排除 → 余额与取样口径一致

        // 不排除时余额应少 666
        var (_, remainingWithoutExclude) =
            RealCollectionSplitService.GetProjectReceivableInfo(db2, t.ProjectId, 0);
        Assert.Equal(t.Remaining - 666m, remainingWithoutExclude);
    }

    // ============================ 辅助与自清理 ============================

    private static FinaRealCollection NewTestCollection(decimal amount) => new()
    {
        Title = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8),
        Amount = amount,
        RealCollectionTime = DateTime.Now,
        RelationId = Guid.NewGuid().ToString(),
        CreateTime = DateTime.Now,
        CreateUserId = 1
    };

    /// <summary>取真实库中一对有效的 (ContractId, ProjectId)（ProjBaseInfo 带 ContractId）。</summary>
    private static (int ContractId, int ProjectId) PickRealContractProject()
    {
        using var db = new SageLightDbContext();
        var proj = db.ProjBaseInfos.Where(p => p.ContractId > 0).OrderBy(p => p.ProjectId).First();
        return (proj.ContractId, proj.ProjectId);
    }

    private static void CleanupLeftovers()
    {
        try
        {
            using var db = new SageLightDbContext();
            var ids = db.FinaRealCollections
                .Where(r => r.Title != null && r.Title.StartsWith(Prefix))
                .Select(r => r.RealCollectionId).ToList();
            db.FinaHasReceiveds.RemoveRange(db.FinaHasReceiveds.Where(h => ids.Contains(h.RealCollectionId!.Value)));
            db.FinaRealCollections.RemoveRange(db.FinaRealCollections.Where(r => ids.Contains(r.RealCollectionId)));
            db.SaveChanges();
        }
        catch { }
    }

    public void Dispose() => CleanupLeftovers();
}
