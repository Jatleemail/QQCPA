using System;
using System.Linq;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// S4 ContractWindow 6 Tab 后端验证：每个 Tab 的数据加载查询能正确按 ContractId 过滤。
/// 应收/应付为 Customer 模块负责的 CRUD 数据；已收/已付/发票为只读占位（Finance 模块负责 CRUD）；
/// 关联项目走 Proj_BaseInfo.ContractId 关联。
/// </summary>
[Collection("QQCPA App")]
public sealed class ContractWindowTabTests : IDisposable
{
    private const string Prefix = "UITEST_CWTAB_";
    private readonly ITestOutputHelper _out;
    private readonly int _contractId;
    private readonly int _receiveableId;

    public ContractWindowTabTests(ITestOutputHelper output)
    {
        _out = output;
        TestConfigBootstrap.Ensure();
        BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.ContractModuleId;

        using var db = new SageLightDbContext();
        var inst = db.SysInstitutions.OrderBy(i => i.InstitutionId).First();
        var contract = new ContractBaseInfo
        {
            Name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8),
            ContractNumber = "CNT-" + Guid.NewGuid().ToString("N").Substring(0, 8),
            InstitutionId = inst.InstitutionId.ToString(),
            InstitutionName = inst.Name,
            Status = 0,
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser!.UserId
        };
        db.ContractBaseInfos.Add(contract);
        db.SaveChanges();
        _contractId = contract.ContractId;

        // 给应收 Tab 加一条数据
        var r = new ContractReceiveable
        {
            ContractId = _contractId,
            Title = "测试应收项",
            Amount = 1000m,
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser.UserId
        };
        db.ContractReceiveables.Add(r);
        db.SaveChanges();
        _receiveableId = r.ReceiveableId;
        _out.WriteLine($"前置：合同 {_contractId} + 应收 {_receiveableId}");
    }

    [Fact(DisplayName = "TC-CWTAB-01 应收信息按 ContractId 过滤命中")]
    public void TC_CWTAB_01_Receiveable_FilteredByContractId()
    {
        using var db = new SageLightDbContext();
        var list = db.ContractReceiveables
            .Where(r => r.ContractId == _contractId)
            .ToList();
        Assert.Single(list);
        Assert.Equal("测试应收项", list[0].Title);
        Assert.Equal(1000m, list[0].Amount);
    }

    [Fact(DisplayName = "TC-CWTAB-02 应付/已收/已付/发票/关联项目空集查询不抛异常")]
    public void TC_CWTAB_02_EmptyTabs_QueryReturnsEmpty()
    {
        using var db = new SageLightDbContext();
        Assert.Empty(db.ContractPayables.Where(p => p.ContractId == _contractId).ToList());
        Assert.Empty(db.FinaHasReceiveds.Where(h => h.ContractId == _contractId).ToList());
        Assert.Empty(db.FinaHasPayables.Where(h => h.ContractId == _contractId).ToList());
        Assert.Empty(db.FinaInvoices.Where(i => i.ContractId == _contractId).ToList());
        Assert.Empty(db.ProjBaseInfos.Where(p => p.ContractId == _contractId).ToList());
    }

    public void Dispose()
    {
        using var db = new SageLightDbContext();
        var r = db.ContractReceiveables.Find(_receiveableId);
        if (r != null) db.ContractReceiveables.Remove(r);
        var c = db.ContractBaseInfos.Find(_contractId);
        if (c != null) db.ContractBaseInfos.Remove(c);
        db.SaveChanges();
    }
}
