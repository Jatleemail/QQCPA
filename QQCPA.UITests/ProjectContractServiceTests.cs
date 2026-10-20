using System;
using System.Linq;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ProjectContractServiceTests : IDisposable
{
    private const string Prefix = "UITEST_PCS_";
    private readonly int _userId;

    public ProjectContractServiceTests()
    {
        TestConfigBootstrap.Ensure();
        BackendSession.LoginAsTestUser();
        _userId = Session.CurrentUser!.UserId;
        CleanupLeftovers();
    }

    private static ProjBaseInfo NewProject(string suffix, int contractId = 0) => new()
    {
        Name = Prefix + suffix,
        ContractId = contractId,
        ReferenceId = 1,
        InstitutionId = 1,
        ServiceTypeId = 1,
        Annual = "9999",
        Status = 0,
        CustomerIds = FirstCustomerId(),
        ServiceTargetIds = FirstCustomerId(),
        CreateTime = DateTime.Now,
        CreateUserId = Session.CurrentUser?.UserId
    };

    private static string FirstCustomerId()
    {
        using var db = new SageLightDbContext();
        return db.CustOrganizations.OrderBy(c => c.CustId)
            .Select(c => c.CustId).FirstOrDefault().ToString();
    }

    [Fact(DisplayName = "TC-PCS-01 新建项目自动创建镜像合同")]
    public void Ensure_NewProject_CreatesMirroredContract()
    {
        using var db = new SageLightDbContext();
        var project = NewProject(Guid.NewGuid().ToString("N")[..8]);
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();

        var contract = ProjectContractService.EnsureContractForProject(project, db, _userId);
        db.SaveChanges();

        Assert.NotNull(contract);
        Assert.Equal(contract!.ContractId, project.ContractId);
        Assert.True(contract.IsAutoCreated);
        Assert.Equal(project.Name, contract.Name);
        Assert.Equal(project.Annual, contract.Annual);
        Assert.Equal(project.InstitutionId.ToString(), contract.InstitutionId);
        Assert.Equal(project.CustomerIds, contract.Customers);
        Assert.Equal(project.ServiceTargetIds, contract.ServiceOrganization);
        Assert.Null(contract.ContractNumber);
    }

    [Fact(DisplayName = "TC-PCS-02 修改项目只同步自动合同")]
    public void Ensure_ExistingAutoContract_Syncs()
    {
        using var db = new SageLightDbContext();
        var project = NewProject(Guid.NewGuid().ToString("N")[..8]);
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        var contract = ProjectContractService.EnsureContractForProject(project, db, _userId)!;
        db.SaveChanges();

        project.Name = "同步后的名称";
        db.SaveChanges();
        ProjectContractService.EnsureContractForProject(project, db, _userId);
        db.SaveChanges();

        using var verify = new SageLightDbContext();
        Assert.Equal("同步后的名称",
            verify.ContractBaseInfos.Find(contract.ContractId)!.Name);
    }

    [Fact(DisplayName = "TC-PCS-03 历史合同不被项目修改同步")]
    public void Ensure_HistoricalContract_NotModified()
    {
        using var db = new SageLightDbContext();
        var historical = new ContractBaseInfo
        {
            Name = "历史合同",
            IsAutoCreated = false,
            InstitutionId = "1",
            Annual = "9999",
            Status = 0,
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.ContractBaseInfos.Add(historical);
        db.SaveChanges();

        var project = NewProject(Guid.NewGuid().ToString("N")[..8], historical.ContractId);
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();

        project.Name = "项目改名";
        db.SaveChanges();
        ProjectContractService.EnsureContractForProject(project, db, _userId);
        db.SaveChanges();

        using var verify = new SageLightDbContext();
        Assert.Equal("历史合同", verify.ContractBaseInfos.Find(historical.ContractId)!.Name);
    }

    [Fact(DisplayName = "TC-PCS-04 删除孤立自动合同；有财务数据时保留")]
    public void DeleteOrphanAutoContract_Rules()
    {
        using var db = new SageLightDbContext();
        var project = NewProject(Guid.NewGuid().ToString("N")[..8]);
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        var contract = ProjectContractService.EnsureContractForProject(project, db, _userId)!;
        db.SaveChanges();

        db.ContractReceiveables.Add(new ContractReceiveable
        {
            ContractId = contract.ContractId, Title = "应收", Amount = 1m, CreateTime = DateTime.Now
        });
        db.SaveChanges();
        Assert.False(ProjectContractService.TryDeleteOrphanAutoContract(
            contract.ContractId, project.ProjectId, db));

        db.ContractReceiveables.RemoveRange(
            db.ContractReceiveables.Where(r => r.ContractId == contract.ContractId));
        db.SaveChanges();

        Assert.True(ProjectContractService.TryDeleteOrphanAutoContract(
            contract.ContractId, project.ProjectId, db));
        Assert.Null(new SageLightDbContext().ContractBaseInfos.Find(contract.ContractId));
    }

    public void Dispose()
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
    }

    private static void CleanupLeftovers()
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
    }
}
