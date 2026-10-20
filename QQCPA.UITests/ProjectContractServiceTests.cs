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

    [Fact(DisplayName = "TC-PCS-05 其他项目引用同一自动合同时不删除")]
    public void DeleteOrphanAutoContract_SharedByAnotherProject_Kept()
    {
        using var db = new SageLightDbContext();
        var project = NewProject(Guid.NewGuid().ToString("N")[..8]);
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        var contract = ProjectContractService.EnsureContractForProject(project, db, _userId)!;
        db.SaveChanges();

        var other = NewProject(Guid.NewGuid().ToString("N")[..8], contract.ContractId);
        db.ProjBaseInfos.Add(other);
        db.SaveChanges();

        Assert.False(ProjectContractService.TryDeleteOrphanAutoContract(
            contract.ContractId, project.ProjectId, db));
        using var verify = new SageLightDbContext();
        Assert.NotNull(verify.ContractBaseInfos.Find(contract.ContractId));
    }

    [Fact(DisplayName = "TC-PCS-06 历史合同即使无人引用也不删除")]
    public void DeleteOrphanAutoContract_HistoricalContract_Kept()
    {
        using var db = new SageLightDbContext();
        var historical = new ContractBaseInfo
        {
            Name = "历史合同-不删",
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

        Assert.False(ProjectContractService.TryDeleteOrphanAutoContract(
            historical.ContractId, project.ProjectId, db));
        using var verify = new SageLightDbContext();
        Assert.NotNull(verify.ContractBaseInfos.Find(historical.ContractId));
    }

    [Fact(DisplayName = "TC-PCS-07 悬空 ContractId 会补建合同并回写新 ID")]
    public void Ensure_DanglingContractId_CreatesAndWritesBack()
    {
        using var db = new SageLightDbContext();
        var danglingId = db.ContractBaseInfos.Max(c => c.ContractId) + 100000;
        var project = NewProject(Guid.NewGuid().ToString("N")[..8], danglingId);
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();

        var contract = ProjectContractService.EnsureContractForProject(project, db, _userId)!;
        db.SaveChanges();

        Assert.NotNull(contract);
        Assert.NotEqual(danglingId, contract.ContractId);
        Assert.Equal(contract.ContractId, project.ContractId);
        using var verify = new SageLightDbContext();
        Assert.Equal(contract.ContractId,
            verify.ProjBaseInfos.Find(project.ProjectId)!.ContractId);
        Assert.NotNull(verify.ContractBaseInfos.Find(contract.ContractId));
    }

    [Theory(DisplayName = "TC-PCS-08 其余四张财务表有数据时均阻止删除")]
    [InlineData("ContractPayable")]
    [InlineData("FinaHasReceived")]
    [InlineData("FinaHasPayable")]
    [InlineData("FinaInvoice")]
    public void DeleteOrphanAutoContract_BlockedByRemainingFinanceTables(string table)
    {
        using var db = new SageLightDbContext();
        var project = NewProject(Guid.NewGuid().ToString("N")[..8]);
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        var contract = ProjectContractService.EnsureContractForProject(project, db, _userId)!;
        db.SaveChanges();

        AddFinanceRow(db, table, contract.ContractId);
        try
        {
            Assert.False(ProjectContractService.TryDeleteOrphanAutoContract(
                contract.ContractId, project.ProjectId, db));
            using var verify = new SageLightDbContext();
            Assert.NotNull(verify.ContractBaseInfos.Find(contract.ContractId));
        }
        finally
        {
            RemoveFinanceRows(db, table, contract.ContractId);
        }
    }

    private static void AddFinanceRow(SageLightDbContext db, string table, int contractId)
    {
        switch (table)
        {
            case "ContractPayable":
                db.ContractPayables.Add(new ContractPayable
                {
                    ContractId = contractId, Title = "应付", Amount = 1m, CreateTime = DateTime.Now
                });
                break;
            case "FinaHasReceived":
                db.FinaHasReceiveds.Add(new FinaHasReceived
                {
                    ContractId = contractId, Title = "已收", Amount = 1m, CreateTime = DateTime.Now
                });
                break;
            case "FinaHasPayable":
                db.FinaHasPayables.Add(new FinaHasPayable
                {
                    ContractId = contractId, Title = "已付", Amount = 1m, CreateTime = DateTime.Now
                });
                break;
            case "FinaInvoice":
                db.FinaInvoices.Add(new FinaInvoice
                {
                    ContractId = contractId, Title = "发票", Amount = 1m,
                    CustomerId = 0, Status = 0, CreateTime = DateTime.Now
                });
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(table), table, "未知财务表");
        }
        db.SaveChanges();
    }

    private static void RemoveFinanceRows(SageLightDbContext db, string table, int contractId)
    {
        var sql = table switch
        {
            "ContractPayable" => "DELETE FROM dbo.Contract_Payable WHERE ContractID = {0}",
            "FinaHasReceived" => "DELETE FROM dbo.Fina_HasReceived WHERE ContractID = {0}",
            "FinaHasPayable" => "DELETE FROM dbo.Fina_HasPayable WHERE ContractID = {0}",
            "FinaInvoice" => "DELETE FROM dbo.Fina_Invoice WHERE ContractID = {0}",
            _ => throw new ArgumentOutOfRangeException(nameof(table), table, "未知财务表")
        };
        db.Database.ExecuteSqlRaw(sql, contractId);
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
