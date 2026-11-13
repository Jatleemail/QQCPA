using System;
using System.Linq;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 项目查重（模块 003002 新建项目）—— 后端直测。
///
/// 规则：同一年度 + 同一客户（CustomerIds 有交集）+ 同一服务类型 + 同一服务子类
/// 视为重复项目，不允许新建。ProjectWindow.SaveProject 落库前调用
/// ProjectDuplicateService.FindDuplicate，命中即提示并中止保存。
///
/// 自清理：用随机大整数做 CustomerIDs（真实客户表不可能占用），测试结束物理删除。
/// </summary>
[Collection("QQCPA App")]
public sealed class ProjectDuplicateTests : IDisposable
{
    private const string Prefix = "UITEST_查重_";
    private const int ServiceTypeId = 5;

    private readonly ITestOutputHelper _out;
    private readonly int _custId;

    public ProjectDuplicateTests(ITestOutputHelper output)
    {
        _out = output;
        _custId = 9_000_000 + new Random().Next(100_000); // 随机客户ID，避免撞真实数据
        BackendSession.LoginAsTestUser();
        CleanupLeftovers();
    }

    [Fact(DisplayName = "TC-PROJ-DUP-01 同年度同客户同服务类型同子类 → 判定重复")]
    public void TC_PROJ_DUP_01_SameScopeIsDuplicate()
    {
        using var db = new SageLightDbContext();
        var existing = InsertProject(db, subTypeId: 101);
        try
        {
            var candidate = NewCandidate(subTypeId: 101);
            var dup = ProjectDuplicateService.FindDuplicate(db, candidate);
            Assert.NotNull(dup);
            Assert.Equal(existing.ProjectId, dup.ProjectId);
            _out.WriteLine($"命中重复项目 ProjectID={dup.ProjectId} \"{dup.Name}\"");
        }
        finally
        {
            DeleteProject(db, existing.ProjectId);
        }
    }

    [Fact(DisplayName = "TC-PROJ-DUP-02 子类为 NULL 的双方也判定重复（老项目 SubServiceTypeID 均为 NULL）")]
    public void TC_PROJ_DUP_02_NullSubTypeCountsAsEqual()
    {
        using var db = new SageLightDbContext();
        var existing = InsertProject(db, subTypeId: null);
        try
        {
            var dup = ProjectDuplicateService.FindDuplicate(db, NewCandidate(subTypeId: null));
            Assert.NotNull(dup);
            Assert.Equal(existing.ProjectId, dup.ProjectId);
        }
        finally
        {
            DeleteProject(db, existing.ProjectId);
        }
    }

    [Fact(DisplayName = "TC-PROJ-DUP-03 年度/客户/服务类型/子类任一不同 → 不算重复")]
    public void TC_PROJ_DUP_03_AnyDifferenceIsNotDuplicate()
    {
        using var db = new SageLightDbContext();
        var existing = InsertProject(db, subTypeId: 101);
        try
        {
            Assert.Null(ProjectDuplicateService.FindDuplicate(db, NewCandidate(subTypeId: 102)));
            Assert.Null(ProjectDuplicateService.FindDuplicate(db, NewCandidate(subTypeId: 101, annual: "2023")));
            Assert.Null(ProjectDuplicateService.FindDuplicate(db, NewCandidate(subTypeId: 101, custId: _custId + 1)));
            Assert.Null(ProjectDuplicateService.FindDuplicate(db, NewCandidate(subTypeId: 101, serviceTypeId: 6)));
            _out.WriteLine("四个维度任一不同均未误报");
        }
        finally
        {
            DeleteProject(db, existing.ProjectId);
        }
    }

    [Fact(DisplayName = "TC-PROJ-DUP-04 多客户项目：候选客户与已有项目客户有交集即重复")]
    public void TC_PROJ_DUP_04_CustomerOverlapCounts()
    {
        using var db = new SageLightDbContext();
        var existing = InsertProject(db, subTypeId: 101, customerIds: $"{_custId},{_custId + 1}");
        try
        {
            var candidate = NewCandidate(subTypeId: 101, customerIds: $"{_custId + 1},{_custId + 2}");
            var dup = ProjectDuplicateService.FindDuplicate(db, candidate);
            Assert.NotNull(dup);
            Assert.Equal(existing.ProjectId, dup.ProjectId);
        }
        finally
        {
            DeleteProject(db, existing.ProjectId);
        }
    }

    [Fact(DisplayName = "TC-PROJ-DUP-05 编辑自己（ProjectId 相同）不算重复")]
    public void TC_PROJ_DUP_05_SameProjectIdExcluded()
    {
        using var db = new SageLightDbContext();
        var existing = InsertProject(db, subTypeId: 101);
        try
        {
            var candidate = NewCandidate(subTypeId: 101);
            candidate.ProjectId = existing.ProjectId;
            Assert.Null(ProjectDuplicateService.FindDuplicate(db, candidate));
        }
        finally
        {
            DeleteProject(db, existing.ProjectId);
        }
    }

    [Fact(DisplayName = "TC-PROJ-DUP-06 无客户或无年度不参与查重")]
    public void TC_PROJ_DUP_06_NoCustomerNoAnnualSkipsCheck()
    {
        using var db = new SageLightDbContext();
        var existing = InsertProject(db, subTypeId: 101);
        try
        {
            Assert.Null(ProjectDuplicateService.FindDuplicate(db, NewCandidate(subTypeId: 101, customerIds: "")));
            Assert.Null(ProjectDuplicateService.FindDuplicate(db, NewCandidate(subTypeId: 101, annual: "")));
        }
        finally
        {
            DeleteProject(db, existing.ProjectId);
        }
    }

    #region 数据构造
    private ProjBaseInfo NewCandidate(int? subTypeId, string annual = "2022",
        int? custId = null, string? customerIds = null, int serviceTypeId = ServiceTypeId)
        => new ProjBaseInfo
        {
            Name = Prefix + "候选_" + Guid.NewGuid().ToString("N").Substring(0, 8),
            Annual = annual,
            ServiceTypeId = serviceTypeId,
            SubServiceTypeId = subTypeId,
            CustomerIds = customerIds ?? (custId ?? _custId).ToString()
        };

    private ProjBaseInfo InsertProject(SageLightDbContext db, int? subTypeId,
        string? customerIds = null)
    {
        var project = NewCandidate(subTypeId, customerIds: customerIds);
        project.TransationGuid = Guid.NewGuid().ToString().ToUpper();
        project.CreateTime = DateTime.Now;
        project.BeginTime = DateTime.Now;
        project.Status = 0;
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        _out.WriteLine($"插入项目 ProjectID={project.ProjectId} CustomerIDs={project.CustomerIds}");
        return project;
    }

    private void DeleteProject(SageLightDbContext db, int projectId)
    {
        var project = db.ProjBaseInfos.Find(projectId);
        if (project != null)
        {
            db.ProjBaseInfos.Remove(project);
            db.SaveChanges();
        }
    }

    private void CleanupLeftovers()
    {
        using var db = new SageLightDbContext();
        var leftovers = db.ProjBaseInfos
            .Where(p => p.Name.StartsWith(Prefix))
            .ToList();
        if (leftovers.Count == 0) return;
        db.ProjBaseInfos.RemoveRange(leftovers);
        db.SaveChanges();
        _out.WriteLine($"清理残留 {leftovers.Count} 条");
    }
    #endregion

    public void Dispose() => CleanupLeftovers();
}
