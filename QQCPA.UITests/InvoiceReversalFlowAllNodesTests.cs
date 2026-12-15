using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 发票冲销（模块 004005001）流程全节点测试：FlowWindow 启动「发票冲销流程」（FlowID=3266），
/// 覆盖 发起冲销申请→财务审核→总经理审批→结束，验证结束时原票 276、红字发票生成、幂等；以及退回。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class InvoiceReversalFlowAllNodesTests : IDisposable
{
    private const string Prefix = "UITEST_冲销流程_";
    private const string FlowName = "发票冲销流程";
    private const string ModuleId = "004005001";
    private const int FlowId = 3266;

    private readonly int _userId;
    private readonly int _contractId;
    private readonly int _originalInvoiceId;

    public InvoiceReversalFlowAllNodesTests()
    {
        TestConfigBootstrap.Ensure();
        _userId = BackendSession.LoginAsTestUser().UserId;
        using var db = new SageLightDbContext();
        var contract = new ContractBaseInfo
        {
            Name = Prefix + Guid.NewGuid().ToString("N")[..8],
            ContractNumber = "REV-" + Guid.NewGuid().ToString("N")[..8],
            InstitutionId = "1",
            Status = 0,
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.ContractBaseInfos.Add(contract);
        db.SaveChanges();
        _contractId = contract.ContractId;

        var invoice = new FinaInvoice
        {
            Title = Prefix + Guid.NewGuid().ToString("N")[..8],
            Amount = 321m,
            Type = 3,
            CustomerId = 131,
            InstitutionId = 1,
            ContractId = _contractId,
            Status = InvoiceStatusService.Completed,
            Description = "UITEST_REV 原发票",
            InvoiceDate = new DateTime(2026, 11, 1),
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.FinaInvoices.Add(invoice);
        db.SaveChanges();
        _originalInvoiceId = invoice.InvoiceId;
    }

    [Fact(DisplayName = "TC-REVFLOW-01 冲销流程全节点与完成动作（5840→5841→5842→结束）")]
    public void FullPath_CompletesReversal()
    {
        var (reversalId, guid) = CreateReversal();
        try
        {
            var start = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Start(
                ModuleId, guid, null, FlowName, "发起冲销", "发票冲销"));
            Assert.True(start.Success, $"启动失败：{start.Error}");
            AssertCurrent(guid, 5840, "发起冲销申请");
            AssertReversalStatus(reversalId, 249);

            var audit = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Goto(
                ModuleId, guid, null, "财务审核", "审核通过", "发票冲销"));
            Assert.True(audit.Success, $"流转到财务审核失败：{audit.Error}");
            AssertCurrent(guid, 5841, "财务审核");
            AssertReversalStatus(reversalId, 249);

            var approve = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Goto(
                ModuleId, guid, null, "总经理审批", "审批通过", "发票冲销"));
            Assert.True(approve.Success, $"流转到总经理审批失败：{approve.Error}");
            AssertCurrent(guid, 5842, "总经理审批");
            AssertReversalStatus(reversalId, 249);

            // 无下一节点：确认流转即结束流程，触发冲销完成动作。
            var finish = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Goto(
                ModuleId, guid, null, null, "完成", "发票冲销"));
            Assert.True(finish.Success, $"结束冲销流程失败：{finish.Error}");

            using var db = new SageLightDbContext();
            var reversal = db.FinaInvoiceReversals.AsNoTracking().Single(r => r.ReversalId == reversalId);
            Assert.Equal(InvoiceStatusService.Completed, reversal.Status);
            Assert.DoesNotContain(db.FlowDealTransations.AsNoTracking()
                .Where(t => t.TransationGuid == guid), t => t.IsCurrentDeal == true);

            var original = db.FinaInvoices.AsNoTracking().Single(i => i.InvoiceId == _originalInvoiceId);
            Assert.Equal(InvoiceStatusService.Reversed, original.Status);

            var red = db.FinaInvoices.AsNoTracking()
                .Single(i => i.Description == $"REVERSAL:{reversalId}");
            Assert.Equal(-321m, red.Amount);
            Assert.Equal(InvoiceStatusService.Completed, red.Status);
            Assert.Equal("【冲销】" + original.Title, red.Title);
            Assert.Null(red.TransationGuid);

            // 幂等：再次执行完成动作不生成第二张红字发票。
            Assert.False(InvoiceReversalService.CompleteReversal(db, guid));
            Assert.Single(db.FinaInvoices.Where(i => i.Description == $"REVERSAL:{reversalId}"));
        }
        finally { CleanupReversal(reversalId, guid); }
    }

    [Fact(DisplayName = "TC-REVFLOW-02 退回上一步回到上一节点")]
    public void Back_ReturnsToPreviousNode()
    {
        var (reversalId, guid) = CreateReversal();
        try
        {
            var start = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Start(
                ModuleId, guid, null, FlowName, "发起冲销", "发票冲销"));
            Assert.True(start.Success, $"启动失败：{start.Error}");
            var audit = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Goto(
                ModuleId, guid, null, "财务审核", "提交审核", "发票冲销"));
            Assert.True(audit.Success, $"流转失败：{audit.Error}");
            AssertCurrent(guid, 5841, "财务审核");

            var back = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Back(
                ModuleId, guid, null, "退回补充", "发票冲销"));
            Assert.True(back.Success, $"退回失败：{back.Error}");
            AssertCurrent(guid, 5840, "发起冲销申请");
            AssertReversalStatus(reversalId, 249);
        }
        finally { CleanupReversal(reversalId, guid); }
    }

    private static void AssertCurrent(string guid, int nodeId, string nodeName)
    {
        using var db = new SageLightDbContext();
        var current = db.FlowDealTransations.AsNoTracking()
            .Single(t => t.TransationGuid == guid && t.IsCurrentDeal);
        var node = db.FlowNodes.AsNoTracking().Single(n => n.NodeId == current.NodeId);
        Assert.Equal(FlowId, current.FlowId);
        Assert.Equal(nodeId, current.NodeId);
        Assert.Equal(nodeName, node.NodeName?.Trim());
    }

    private static void AssertReversalStatus(int reversalId, short expected)
    {
        using var db = new SageLightDbContext();
        Assert.Equal(expected,
            db.FinaInvoiceReversals.AsNoTracking().Single(r => r.ReversalId == reversalId).Status);
    }

    private (int ReversalId, string Guid) CreateReversal()
    {
        using var db = new SageLightDbContext();
        var reversal = new FinaInvoiceReversal
        {
            Title = Prefix + Guid.NewGuid().ToString("N")[..8],
            OriginalInvoiceId = _originalInvoiceId,
            ContractId = _contractId,
            Amount = 321m,
            Reason = "UITEST_REV 重复开票",
            TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant(),
            Status = 249,
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.FinaInvoiceReversals.Add(reversal);
        db.SaveChanges();
        return (reversal.ReversalId, reversal.TransationGuid!);
    }

    private void CleanupReversal(int reversalId, string guid)
    {
        using var db = new SageLightDbContext();
        var trans = db.FlowDealTransations.Where(t => t.TransationGuid == guid).ToList();
        var ids = trans.Select(t => t.TransationId).ToList();
        db.FlowOpinions.RemoveRange(db.FlowOpinions.Where(o => o.TransationId != null && ids.Contains(o.TransationId.Value)));
        db.FlowDealTransations.RemoveRange(trans);
        db.FinaInvoices.RemoveRange(db.FinaInvoices.Where(i => i.Description == $"REVERSAL:{reversalId}"));
        var reversal = db.FinaInvoiceReversals.Find(reversalId);
        if (reversal != null) db.FinaInvoiceReversals.Remove(reversal);
        db.SaveChanges();
    }

    public void Dispose()
    {
        using var db = new SageLightDbContext();
        var reversals = db.FinaInvoiceReversals
            .Where(r => r.ContractId == _contractId || r.OriginalInvoiceId == _originalInvoiceId).ToList();
        var guids = reversals.Select(r => r.TransationGuid).Where(g => !string.IsNullOrEmpty(g)).ToList();
        var trans = db.FlowDealTransations.Where(t => guids.Contains(t.TransationGuid)).ToList();
        var ids = trans.Select(t => t.TransationId).ToList();
        db.FlowOpinions.RemoveRange(db.FlowOpinions.Where(o => o.TransationId != null && ids.Contains(o.TransationId.Value)));
        db.FlowDealTransations.RemoveRange(trans);
        db.FinaInvoices.RemoveRange(db.FinaInvoices.Where(i => i.ContractId == _contractId));
        db.FinaInvoiceReversals.RemoveRange(reversals);
        var c = db.ContractBaseInfos.Find(_contractId);
        if (c != null) db.ContractBaseInfos.Remove(c);
        db.SaveChanges();
    }
}
