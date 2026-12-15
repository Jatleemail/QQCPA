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
/// 发票管理（模块 004003001）流程全节点测试：FlowWindow 启动「发票流程」（FlowID=14），
/// 覆盖 发票新建→发票开具→修改信息→发票开具→开票完成→开票结束→结束、发票作废分支、退回。
/// 发票状态验证：249→250→251；作废 263。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class InvoiceFlowAllNodesTests : IDisposable
{
    private const string Prefix = "UITEST_发票流程_";
    private const string FlowName = "发票流程";
    private const string ModuleId = "004003001";
    private const int FlowId = 14;

    private readonly int _userId;
    private readonly int _contractId;

    public InvoiceFlowAllNodesTests()
    {
        TestConfigBootstrap.Ensure();
        _userId = BackendSession.LoginAsTestUser().UserId;
        using var db = new SageLightDbContext();
        var contract = new ContractBaseInfo
        {
            Name = Prefix + Guid.NewGuid().ToString("N")[..8],
            ContractNumber = "INV-" + Guid.NewGuid().ToString("N")[..8],
            InstitutionId = "1",
            Status = 0,
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.ContractBaseInfos.Add(contract);
        db.SaveChanges();
        _contractId = contract.ContractId;
    }

    [Fact(DisplayName = "TC-INVFLOW-01 发票流程主路径全节点（1268→150→1269→150→151→152→结束）")]
    public void FullPath_AllNodes()
    {
        var (invoiceId, guid) = CreateInvoice();
        try
        {
            var start = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Start(
                ModuleId, guid, null, FlowName, "开票", "发票"));
            Assert.True(start.Success, $"启动失败：{start.Error}");
            AssertStatus(invoiceId, 249);
            AssertCurrent(guid, 1268, "发票新建");

            AssertGoto(guid, "发票开具");
            AssertStatus(invoiceId, 250);
            AssertCurrent(guid, 150, "发票开具");

            AssertGoto(guid, "修改信息");
            AssertStatus(invoiceId, 250);
            AssertCurrent(guid, 1269, "修改信息");

            AssertGoto(guid, "发票开具");
            AssertStatus(invoiceId, 250);
            AssertCurrent(guid, 150, "发票开具");

            AssertGoto(guid, "开票完成");
            AssertStatus(invoiceId, 251);
            AssertCurrent(guid, 151, "开票完成");

            AssertGoto(guid, "开票结束");
            AssertStatus(invoiceId, 251);
            AssertCurrent(guid, 152, "开票结束");

            AssertGoto(guid, null); // 结束流程
            AssertStatus(invoiceId, 251);
            using var db = new SageLightDbContext();
            var trans = db.FlowDealTransations.AsNoTracking()
                .Where(t => t.TransationGuid == guid).ToList();
            Assert.Equal(6, trans.Count);
            Assert.All(trans, t => Assert.Equal(FlowId, t.FlowId));
            Assert.DoesNotContain(trans, t => t.IsCurrentDeal == true);
        }
        finally { CleanupInvoice(invoiceId, guid); }
    }

    [Fact(DisplayName = "TC-INVFLOW-02 分支：发票开具→发票作废→结束（状态 263）")]
    public void Branch_Abolish()
    {
        var (invoiceId, guid) = CreateInvoice();
        try
        {
            var start = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Start(
                ModuleId, guid, null, FlowName, "开票", "发票"));
            Assert.True(start.Success, $"启动失败：{start.Error}");
            AssertGoto(guid, "发票开具");
            AssertStatus(invoiceId, 250);
            AssertGoto(guid, "发票作废");
            AssertStatus(invoiceId, 263);
            AssertCurrent(guid, 1270, "发票作废");
            AssertGoto(guid, null);
            AssertStatus(invoiceId, 263);
        }
        finally { CleanupInvoice(invoiceId, guid); }
    }

    [Fact(DisplayName = "TC-INVFLOW-03 退回上一步回到发票新建（状态 249）")]
    public void Back_ReturnsToStart()
    {
        var (invoiceId, guid) = CreateInvoice();
        try
        {
            var start = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Start(
                ModuleId, guid, null, FlowName, "开票", "发票"));
            Assert.True(start.Success, $"启动失败：{start.Error}");
            AssertGoto(guid, "发票开具");
            AssertCurrent(guid, 150, "发票开具");

            var back = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Back(
                ModuleId, guid, null, "退回修改", "发票"));
            Assert.True(back.Success, $"退回失败：{back.Error}");
            AssertStatus(invoiceId, 249);
            AssertCurrent(guid, 1268, "发票新建");

            var again = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Back(
                ModuleId, guid, null, "再次退回", "发票"));
            Assert.False(again.Success);
            Assert.Contains("第一步", again.Error ?? "");
        }
        finally { CleanupInvoice(invoiceId, guid); }
    }

    private static void AssertGoto(string guid, string? nextNodeName)
    {
        var result = FlowWindowTestKit.RunResult(() => FlowWindowTestKit.Goto(
            ModuleId, guid, null, nextNodeName, "处理意见", "发票"));
        Assert.True(result.Success, $"流转到「{nextNodeName ?? "结束"}」失败：{result.Error}");
    }

    private static void AssertStatus(int invoiceId, short expected)
    {
        using var db = new SageLightDbContext();
        var invoice = db.FinaInvoices.AsNoTracking().Single(i => i.InvoiceId == invoiceId);
        Assert.Equal(expected, invoice.Status);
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

    private (int InvoiceId, string Guid) CreateInvoice()
    {
        using var db = new SageLightDbContext();
        var invoice = new FinaInvoice
        {
            Title = Prefix + Guid.NewGuid().ToString("N")[..8],
            Amount = 100m,
            Type = 3,
            CustomerId = 131,
            InstitutionId = 1,
            ContractId = _contractId,
            Status = 249,
            TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant(),
            InvoiceDate = DateTime.Today,
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.FinaInvoices.Add(invoice);
        db.SaveChanges();
        return (invoice.InvoiceId, invoice.TransationGuid);
    }

    private void CleanupInvoice(int invoiceId, string guid)
    {
        using var db = new SageLightDbContext();
        var trans = db.FlowDealTransations.Where(t => t.TransationGuid == guid).ToList();
        var ids = trans.Select(t => t.TransationId).ToList();
        db.FlowOpinions.RemoveRange(db.FlowOpinions.Where(o => o.TransationId != null && ids.Contains(o.TransationId.Value)));
        db.FlowDealTransations.RemoveRange(trans);
        var invoice = db.FinaInvoices.Find(invoiceId);
        if (invoice != null) db.FinaInvoices.Remove(invoice);
        db.SaveChanges();
    }

    public void Dispose()
    {
        using var db = new SageLightDbContext();
        var contracts = db.ContractBaseInfos.Where(c => c.Name.StartsWith(Prefix)).Select(c => c.ContractId).ToList();
        var invoices = db.FinaInvoices.Where(i => i.ContractId != null && contracts.Contains(i.ContractId.Value)).ToList();
        var invoiceIds = invoices.Select(i => i.InvoiceId).ToList();
        var reversals = db.FinaInvoiceReversals
            .Where(r => r.ContractId != null && contracts.Contains(r.ContractId.Value)).ToList();
        var guids = invoices.Select(i => i.TransationGuid).Where(g => !string.IsNullOrEmpty(g))
            .Concat(reversals.Select(r => r.TransationGuid)).Where(g => !string.IsNullOrEmpty(g)).ToList();
        var trans = db.FlowDealTransations.Where(t => guids.Contains(t.TransationGuid)).ToList();
        var ids = trans.Select(t => t.TransationId).ToList();
        db.FlowOpinions.RemoveRange(db.FlowOpinions.Where(o => o.TransationId != null && ids.Contains(o.TransationId.Value)));
        db.FlowDealTransations.RemoveRange(trans);
        db.FinaInvoiceReversals.RemoveRange(reversals);
        db.FinaInvoices.RemoveRange(invoices);
        db.FinaInvoices.RemoveRange(db.FinaInvoices.Where(i => i.Description != null &&
            i.Title.StartsWith("【冲销】" + Prefix)));
        foreach (var id in contracts)
        {
            var c = db.ContractBaseInfos.Find(id);
            if (c != null) db.ContractBaseInfos.Remove(c);
        }
        db.SaveChanges();
    }
}
