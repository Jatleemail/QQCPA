using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ProjectNumberServiceTests : IDisposable
{
    private const string TempAnnual = "9999";
    /// <summary>刻意不配置 Contract_NumberRule 的年度。</summary>
    private const string NoRuleAnnual = "7777";
    private const string Prefix = "UITEST_PNS_";
    private readonly int _userId;

    public ProjectNumberServiceTests()
    {
        TestConfigBootstrap.Ensure();
        BackendSession.LoginAsTestUser();
        _userId = Session.CurrentUser!.UserId;
        Cleanup();
        SeedRules();
    }

    [Fact(DisplayName = "TC-PNS-01 流程编号生成写入项目与合同")]
    public void Generate_AssignsProjectAndContractNumbers()
    {
        using var db = new SageLightDbContext();
        var project = new ProjBaseInfo
        {
            Name = Prefix + Guid.NewGuid().ToString("N")[..8],
            ContractId = 0,
            ReferenceId = 1,
            InstitutionId = 1,
            ServiceTypeId = 1,
            Annual = TempAnnual,
            Status = 0,
            CustomerIds = FirstCustomerId(),
            ServiceTargetIds = FirstCustomerId(),
            TransationGuid = Guid.NewGuid().ToString().ToUpper(),
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        var contract = ProjectContractService.EnsureContractForProject(project, db, _userId)!;
        db.SaveChanges();

        var result = ProjectNumberService.GenerateForProject(project.ProjectId);

        Assert.True(result.Success, result.ErrorMessage);
        using var verify = new SageLightDbContext();
        var p = verify.ProjBaseInfos.Find(project.ProjectId)!;
        Assert.Equal("0001", p.SequenceNumber!.Trim());
        Assert.Contains("0001", p.ProjectNumber);

        var c = verify.ContractBaseInfos.Find(contract.ContractId)!;
        Assert.Equal("0001", c.SequenceNumber!.Trim());
        Assert.False(string.IsNullOrWhiteSpace(c.ContractNumber));
        Assert.Contains("0001", c.ContractNumber);
        Assert.Equal(p.Name, c.Name);
        Assert.Equal((short)208, c.Status);
    }

    [Fact(DisplayName = "TC-PNS-02 重复生成幂等，不递增序号")]
    public void Generate_IsIdempotent()
    {
        using var db = new SageLightDbContext();
        var project = new ProjBaseInfo
        {
            Name = Prefix + Guid.NewGuid().ToString("N")[..8],
            ContractId = 0,
            ReferenceId = 1,
            InstitutionId = 1,
            ServiceTypeId = 1,
            Annual = TempAnnual,
            Status = 0,
            CustomerIds = FirstCustomerId(),
            ServiceTargetIds = FirstCustomerId(),
            TransationGuid = Guid.NewGuid().ToString().ToUpper(),
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        ProjectContractService.EnsureContractForProject(project, db, _userId);
        db.SaveChanges();

        var first = ProjectNumberService.GenerateForProject(project.ProjectId);
        var second = ProjectNumberService.GenerateForProject(project.ProjectId);

        Assert.True(first.Success, first.ErrorMessage);
        Assert.True(second.Success, second.ErrorMessage);
        using var verify = new SageLightDbContext();
        var p = verify.ProjBaseInfos.Find(project.ProjectId)!;
        Assert.Equal("0001", p.SequenceNumber!.Trim());
    }

    [Fact(DisplayName = "TC-PNS-03 补偿路径恢复合同名称与状态")]
    public void Generate_RestoresNameAndStatusOnCompensatingPath()
    {
        using var db = new SageLightDbContext();
        var project = new ProjBaseInfo
        {
            Name = Prefix + Guid.NewGuid().ToString("N")[..8],
            ContractId = 0,
            ReferenceId = 1,
            InstitutionId = 1,
            ServiceTypeId = 1,
            Annual = TempAnnual,
            Status = 0,
            CustomerIds = FirstCustomerId(),
            ServiceTargetIds = FirstCustomerId(),
            TransationGuid = Guid.NewGuid().ToString().ToUpper(),
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        var contract = ProjectContractService.EnsureContractForProject(project, db, _userId)!;
        db.SaveChanges();

        // 模拟 spGenerateContractNumber 已提交但后续保存失败：
        // 序号已写入、SP 已把 Name 改成编号、状态仍为 Latent。
        contract.SequenceNumber = "0001";
        contract.Name = "SP-NUMBER-NAME";
        contract.Status = 206;
        db.SaveChanges();

        var result = ProjectNumberService.GenerateForProject(project.ProjectId);

        Assert.True(result.Success, result.ErrorMessage);
        using var verify = new SageLightDbContext();
        var c = verify.ContractBaseInfos.Find(contract.ContractId)!;
        Assert.Equal("0001", c.SequenceNumber!.Trim());
        Assert.False(string.IsNullOrWhiteSpace(c.ContractNumber));
        Assert.Contains("0001", c.ContractNumber);
        Assert.Equal(project.Name, c.Name);
        Assert.Equal((short)208, c.Status);
    }

    [Fact(DisplayName = "TC-PNS-03 只有 isCreateNumber 节点触发生成")]
    public void ShouldGenerate_OnlyWhenNodeFlagSet()
    {
        Assert.True(QQCPA.Views.ProjectManagement.FlowWindow.ShouldGenerateNumberForNode(
            new FlowNode { IsCreateNumber = true }));
        Assert.False(QQCPA.Views.ProjectManagement.FlowWindow.ShouldGenerateNumberForNode(
            new FlowNode { IsCreateNumber = false }));
        Assert.False(QQCPA.Views.ProjectManagement.FlowWindow.ShouldGenerateNumberForNode(null));
    }

    [Fact(DisplayName = "TC-PNS-04 无合同编号规则时失败并保留合同名称")]
    public void GenerateContractNumber_NoRule_FailsAndPreservesName()
    {
        using var db = new SageLightDbContext();
        var project = NewProject(NoRuleAnnual, FirstCustomerId());
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        var contract = ProjectContractService.EnsureContractForProject(project, db, _userId)!;
        db.SaveChanges();
        var expectedName = project.Name;

        var result = ProjectNumberService.GenerateContractNumber(contract.ContractId);

        Assert.False(result.Success);
        using var verify = new SageLightDbContext();
        var reloaded = verify.ContractBaseInfos.Find(contract.ContractId)!;
        Assert.Equal(expectedName, reloaded.Name);
        Assert.Null(reloaded.ContractNumber);
    }

    [Fact(DisplayName = "TC-PNS-05 编号计算结果为空时失败并保留合同名称")]
    public void GenerateContractNumber_EmptyComputedNumber_FailsAndPreservesName()
    {
        using var db = new SageLightDbContext();
        // Customers = "0"：不存在该客户 → F_GetContracttNumber 返回 NULL。
        var project = NewProject(TempAnnual, "0");
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        var contract = ProjectContractService.EnsureContractForProject(project, db, _userId)!;
        db.SaveChanges();
        var expectedName = project.Name;

        var result = ProjectNumberService.GenerateContractNumber(contract.ContractId);

        Assert.False(result.Success);
        Assert.Contains("计算为空", result.ErrorMessage);
        using var verify = new SageLightDbContext();
        var reloaded = verify.ContractBaseInfos.Find(contract.ContractId)!;
        Assert.Equal(expectedName, reloaded.Name);
        Assert.True(string.IsNullOrEmpty(reloaded.ContractNumber));
    }

    private static ProjBaseInfo NewProject(string annual, string customerIds) => new()
    {
        Name = Prefix + Guid.NewGuid().ToString("N")[..8],
        ContractId = 0,
        ReferenceId = 1,
        InstitutionId = 1,
        ServiceTypeId = 1,
        Annual = annual,
        Status = 0,
        CustomerIds = customerIds,
        ServiceTargetIds = customerIds,
        TransationGuid = Guid.NewGuid().ToString().ToUpper(),
        CreateTime = DateTime.Now,
        CreateUserId = Session.CurrentUser?.UserId
    };

    public void Dispose() => Cleanup();

    private void SeedRules()
    {
        using var db = new SageLightDbContext();
        db.Database.ExecuteSqlRaw(
            "DELETE FROM dbo.Proj_NumberRule WHERE Annual = {0}", TempAnnual);
        db.ProjNumberRules.Add(new ProjNumberRule
        {
            ReferenceId = 1,
            InstitutionId = 1,
            Annual = TempAnnual,
            ServiceTypeId = 1,
            MarkName = "T",
            DigitCapacity = 4,
            InitialNumber = 1,
            SequenceNumber = 0,
            ReserveNumber = "",
            Expression = "{Reference}{Institution}[{MarkName}][{Annual}]{SequenceNumber}"
        });
        db.SaveChanges();

        db.Database.ExecuteSqlRaw(
            "DELETE FROM dbo.Contract_NumberRule WHERE Annual = {0}", TempAnnual);
        db.Database.ExecuteSqlRaw(
            "DELETE FROM dbo.Contract_NumberRule WHERE Annual = {0}", NoRuleAnnual);
        db.Database.ExecuteSqlRaw(
            @"INSERT INTO dbo.Contract_NumberRule
              (InstitutionID, Annual, DigitCapacity, InitialNumber, SequenceNumber, ReserveNumber, Expression)
              VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6})",
            1, TempAnnual, 4, 1, 0, "", "{CustomerName}[{Annual}]{SequenceNumber}");
    }

    private static string FirstCustomerId()
    {
        using var db = new SageLightDbContext();
        return db.CustOrganizations.OrderBy(c => c.CustId)
            .Select(c => c.CustId).FirstOrDefault().ToString();
    }

    private static void Cleanup()
    {
        using var db = new SageLightDbContext();
        var projects = db.ProjBaseInfos.Where(p => p.Name.StartsWith(Prefix)).ToList();
        var contractIds = projects.Select(p => p.ContractId).Where(id => id > 0).Distinct().ToList();
        db.ProjBaseInfos.RemoveRange(projects);
        foreach (var id in contractIds)
        {
            var c = db.ContractBaseInfos.Find(id);
            if (c != null) db.ContractBaseInfos.Remove(c);
        }
        db.SaveChanges();

        db.Database.ExecuteSqlRaw(
            "DELETE FROM dbo.Proj_NumberRule WHERE Annual = {0}", TempAnnual);
        db.Database.ExecuteSqlRaw(
            "DELETE FROM dbo.Contract_NumberRule WHERE Annual = {0}", TempAnnual);
        db.Database.ExecuteSqlRaw(
            "DELETE FROM dbo.Contract_NumberRule WHERE Annual = {0}", NoRuleAnnual);
    }
}
