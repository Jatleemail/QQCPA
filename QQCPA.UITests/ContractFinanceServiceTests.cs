using System;
using System.Linq;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA App")]
public sealed class ContractFinanceServiceTests : IDisposable
{
    private readonly int _contractId;
    private readonly int _userId;

    public ContractFinanceServiceTests()
    {
        TestConfigBootstrap.Ensure();
        BackendSession.LoginAsTestUser();
        _userId = Session.CurrentUser!.UserId;

        using var db = new SageLightDbContext();
        var inst = db.SysInstitutions.OrderBy(i => i.InstitutionId).First();
        var contract = new ContractBaseInfo
        {
            Name = "UITEST_CFS_" + Guid.NewGuid().ToString("N")[..8],
            ContractNumber = "CFS-" + Guid.NewGuid().ToString("N")[..8],
            InstitutionId = inst.InstitutionId.ToString(),
            InstitutionName = inst.Name,
            Status = 0,
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.ContractBaseInfos.Add(contract);
        db.SaveChanges();
        _contractId = contract.ContractId;
    }

    [Fact(DisplayName = "TC-CFS-01 应收新增/修改/删除")]
    public void Receiveable_Crud_RoundTrip()
    {
        var id = ContractFinanceService.SaveReceiveable(new ContractReceiveable
        {
            ContractId = _contractId,
            Title = "首期款",
            Amount = 1200m,
            ProjectId = null
        }, _userId);
        Assert.True(id > 0);

        var saved = ContractFinanceService.ListReceiveables(_contractId).Single(r => r.ReceiveableId == id);
        Assert.Equal("首期款", saved.Title);

        saved.Title = "首期款-改";
        saved.Amount = 1500m;
        ContractFinanceService.SaveReceiveable(saved, _userId);

        var updated = ContractFinanceService.ListReceiveables(_contractId).Single(r => r.ReceiveableId == id);
        Assert.Equal("首期款-改", updated.Title);
        Assert.Equal(1500m, updated.Amount);

        Assert.Null(ContractFinanceService.DeleteReceiveable(id));
        Assert.Empty(ContractFinanceService.ListReceiveables(_contractId));
    }

    [Fact(DisplayName = "TC-CFS-02 应付新增/修改/删除")]
    public void Payable_Crud_RoundTrip()
    {
        var id = ContractFinanceService.SavePayable(new ContractPayable
        {
            ContractId = _contractId,
            Title = "渠道费",
            Amount = 800m
        }, _userId);
        Assert.True(id > 0);

        var saved = ContractFinanceService.ListPayables(_contractId).Single(p => p.PayableId == id);
        saved.Title = "渠道费-改";
        ContractFinanceService.SavePayable(saved, _userId);

        Assert.Equal("渠道费-改",
            ContractFinanceService.ListPayables(_contractId).Single(p => p.PayableId == id).Title);
        Assert.Null(ContractFinanceService.DeletePayable(id));
        Assert.Empty(ContractFinanceService.ListPayables(_contractId));
    }

    [Fact(DisplayName = "TC-CFS-03 应收/应付校验")]
    public void Validations_ReturnMessages()
    {
        Assert.Equal("请填写应收内容", ContractFinanceService.ValidateReceiveable("", 10m, 1));
        Assert.Equal("请填写金额", ContractFinanceService.ValidateReceiveable("x", null, 1));
        Assert.Equal("金额不能小于 0", ContractFinanceService.ValidateReceiveable("x", -1m, 1));
        Assert.Equal("请选择项目", ContractFinanceService.ValidateReceiveable("x", 1m, null));
        Assert.Null(ContractFinanceService.ValidateReceiveable("x", 0m, 1));

        Assert.Equal("请填写应付内容", ContractFinanceService.ValidatePayable("", 10m));
        Assert.Equal("请填写金额", ContractFinanceService.ValidatePayable("x", null));
        Assert.Equal("金额不能小于 0", ContractFinanceService.ValidatePayable("x", -1m));
        Assert.Null(ContractFinanceService.ValidatePayable("x", 0m));
    }

    [Fact(DisplayName = "TC-CFS-04 合同已有已收时禁止删除应收")]
    public void DeleteReceiveable_Blocked_WhenReceivedExists()
    {
        var recId = ContractFinanceService.SaveReceiveable(new ContractReceiveable
        {
            ContractId = _contractId, Title = "应收", Amount = 100m
        }, _userId);

        using (var db = new SageLightDbContext())
        {
            db.FinaHasReceiveds.Add(new FinaHasReceived
            {
                ContractId = _contractId,
                Title = "已收",
                Amount = 100m,
                CreateTime = DateTime.Now,
                CreateUserId = _userId
            });
            db.SaveChanges();
        }

        Assert.Equal("该应收信息已被使用，不能删除",
            ContractFinanceService.DeleteReceiveable(recId));
        Assert.Single(ContractFinanceService.ListReceiveables(_contractId));
    }

    [Fact(DisplayName = "TC-CFS-05 合同已有已付时禁止删除应付")]
    public void DeletePayable_Blocked_WhenHasPayableExists()
    {
        var payId = ContractFinanceService.SavePayable(new ContractPayable
        {
            ContractId = _contractId, Title = "应付", Amount = 100m
        }, _userId);

        using (var db = new SageLightDbContext())
        {
            db.FinaHasPayables.Add(new FinaHasPayable
            {
                ContractId = _contractId,
                Title = "已付",
                Amount = 100m,
                CreateTime = DateTime.Now,
                CreateUserId = _userId
            });
            db.SaveChanges();
        }

        Assert.Equal("该应付信息已被使用，不能删除",
            ContractFinanceService.DeletePayable(payId));
        Assert.Single(ContractFinanceService.ListPayables(_contractId));
    }

    [Fact(DisplayName = "TC-CFS-06 开票金额不得超过项目应收合计")]
    public void ValidateInvoiceAmount_AgainstProjectReceivableSum()
    {
        var projectId = _contractId; // ProjectID 无 FK 约束，fixture id 即测试项目号
        ContractFinanceService.SaveReceiveable(new ContractReceiveable
        {
            ContractId = _contractId, ProjectId = projectId, Title = "应收A", Amount = 100m
        }, _userId);
        ContractFinanceService.SaveReceiveable(new ContractReceiveable
        {
            ContractId = _contractId, ProjectId = projectId, Title = "应收B", Amount = 50.30m
        }, _userId);
        // 其他项目的应收不应计入
        ContractFinanceService.SaveReceiveable(new ContractReceiveable
        {
            ContractId = _contractId, ProjectId = projectId + 1000000, Title = "他项目", Amount = 9999m
        }, _userId);

        using var db = new SageLightDbContext();
        Assert.Null(ContractFinanceService.ValidateInvoiceAmount(db, null, 999m)); // 未选项目不校验
        Assert.Null(ContractFinanceService.ValidateInvoiceAmount(db, projectId, 150.30m)); // 恰好等于
        Assert.Null(ContractFinanceService.ValidateInvoiceAmount(db, projectId, 0m));       // 空/非法输入按 0
        Assert.Null(ContractFinanceService.ValidateInvoiceAmount(db, projectId, null));
        var over = ContractFinanceService.ValidateInvoiceAmount(db, projectId, 150.31m);
        Assert.NotNull(over);
        Assert.Contains("不能超过项目应收金额", over!, StringComparison.Ordinal);
        Assert.Contains("150.30", over, StringComparison.Ordinal);
        Assert.Equal("该项目无应收金额，不能开票",
            ContractFinanceService.ValidateInvoiceAmount(db, projectId + 2000000, 1m));
    }

    public void Dispose()
    {
        using var db = new SageLightDbContext();
        db.FinaHasReceiveds.RemoveRange(db.FinaHasReceiveds.Where(h => h.ContractId == _contractId));
        db.FinaHasPayables.RemoveRange(db.FinaHasPayables.Where(h => h.ContractId == _contractId));
        db.ContractReceiveables.RemoveRange(db.ContractReceiveables.Where(r => r.ContractId == _contractId));
        db.ContractPayables.RemoveRange(db.ContractPayables.Where(p => p.ContractId == _contractId));
        var c = db.ContractBaseInfos.Find(_contractId);
        if (c != null) db.ContractBaseInfos.Remove(c);
        db.SaveChanges();
    }
}
