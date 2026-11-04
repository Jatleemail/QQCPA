using System;
using System.Collections.Generic;
using System.Linq;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.FinanceManagement;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 实收列表页「已收信息」tab（主从表）直测：
/// 选中主表实收行后，明细必须只返回该实收下的已收记录，并带出合同名/项目名。
/// 自清理：唯一前缀命名，测试结束物理删除。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class RealCollectionTabsTests : IDisposable
{
    private const string Prefix = "UITEST_TAB_";
    private readonly ITestOutputHelper _out;
    private readonly int _collectionId;
    private readonly int _otherCollectionId;
    private readonly int _otherDetailId;
    private readonly string _collectionTitle;
    private readonly string _serialNumber;
    private readonly string _projectName;
    private readonly string _projectNumber;

    public RealCollectionTabsTests(ITestOutputHelper output)
    {
        TestConfigBootstrap.Ensure();
        _out = output;

        using var db = new SageLightDbContext();
        var project = db.ProjBaseInfos
            .Where(p => p.ContractId > 0
                        && p.ProjectNumber != null && p.ProjectNumber != "")
            .OrderBy(p => p.ProjectId)
            .First();
        var contractName = db.ContractBaseInfos.Find(project.ContractId)?.Name ?? "";
        var projectName = project.Name ?? "";

        var token = Guid.NewGuid().ToString("N")[..8];
        var now = DateTime.Now;

        _collectionTitle = Prefix + "主_" + token;
        _serialNumber = "TAB" + token;
        _projectName = projectName;
        _projectNumber = project.ProjectNumber ?? "";

        var collection = new FinaRealCollection
        {
            Title = _collectionTitle,
            Amount = 1000m,
            RealCollectionTime = now,
            SerialNumber = _serialNumber,
            CreateTime = now,
            CreateUserId = 1,
            RelationId = Guid.NewGuid().ToString()
        };
        var otherCollection = new FinaRealCollection
        {
            Title = Prefix + "其他_" + token,
            Amount = 200m,
            RealCollectionTime = now,
            SerialNumber = "TABO" + token,
            CreateTime = now,
            CreateUserId = 1,
            RelationId = Guid.NewGuid().ToString()
        };
        db.FinaRealCollections.AddRange(collection, otherCollection);
        db.SaveChanges();

        _collectionId = collection.RealCollectionId;
        _otherCollectionId = otherCollection.RealCollectionId;

        // 第一条明细 CreateTime 较晚，用于验证结果按 CreateTime 升序
        db.FinaHasReceiveds.AddRange(
            new FinaHasReceived
            {
                RealCollectionId = _collectionId,
                HasReceivedNumber = "SK" + token + "1",
                Title = Prefix + "一期款",
                ContractId = project.ContractId,
                ProjectId = project.ProjectId,
                Amount = 600m,
                Description = Prefix + "说明1",
                BeginTime = now.AddDays(-10),
                EndTime = now.AddDays(-1),
                CreateTime = now.AddMinutes(-5)
            },
            new FinaHasReceived
            {
                RealCollectionId = _collectionId,
                HasReceivedNumber = "SK" + token + "2",
                Title = Prefix + "二期款",
                ContractId = project.ContractId,
                ProjectId = project.ProjectId,
                Amount = 400m,
                Description = Prefix + "说明2",
                CreateTime = now.AddMinutes(-10)
            });
        db.SaveChanges();

        // 另一实收下的明细：不应混入主实收的明细列表
        var otherDetail = new FinaHasReceived
        {
            RealCollectionId = _otherCollectionId,
            HasReceivedNumber = "SKO" + token,
            Title = Prefix + "其他明细",
            Amount = 200m,
            CreateTime = now
        };
        db.FinaHasReceiveds.Add(otherDetail);
        db.SaveChanges();
        _otherDetailId = otherDetail.HasReceivedId;

        _out.WriteLine(
            $"夹具：实收 {_collectionId}（2 条明细）/ 其他实收 {_otherCollectionId}（明细 {_otherDetailId}），" +
            $"合同={project.ContractId}「{contractName}」，项目={project.ProjectId}「{projectName}」");
    }

    [Fact(DisplayName = "TC-TAB-DETAIL-01 返回该实收的全部明细并带出合同/项目名")]
    public void TC_TAB_DETAIL_01_ReturnsAllDetailsWithContractAndProjectName()
    {
        using var db = new SageLightDbContext();
        var rows = RealCollectionListPage.QueryDetails(db, _collectionId);

        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal(_collectionId, r.RealCollectionId));
        Assert.All(rows, r => Assert.False(string.IsNullOrEmpty(r.ContractName)));
        Assert.All(rows, r => Assert.False(string.IsNullOrEmpty(r.ProjectName)));
        Assert.Contains(rows, r => r.Title == Prefix + "一期款" && r.Amount == 600m);
        Assert.Contains(rows, r => r.Title == Prefix + "二期款" && r.Amount == 400m);
    }

    [Fact(DisplayName = "TC-TAB-DETAIL-02 明细按创建时间升序")]
    public void TC_TAB_DETAIL_02_OrderedByCreateTime()
    {
        using var db = new SageLightDbContext();
        var rows = RealCollectionListPage.QueryDetails(db, _collectionId);

        Assert.Equal(new[] { Prefix + "二期款", Prefix + "一期款" }, rows.Select(r => r.Title).ToArray());
    }

    [Fact(DisplayName = "TC-TAB-DETAIL-03 不返回其他实收的明细")]
    public void TC_TAB_DETAIL_03_ExcludesOtherCollectionDetails()
    {
        using var db = new SageLightDbContext();
        var rows = RealCollectionListPage.QueryDetails(db, _collectionId);

        Assert.DoesNotContain(rows, r => r.HasReceivedId == _otherDetailId);
        Assert.DoesNotContain(rows, r => r.RealCollectionId == _otherCollectionId);
    }

    [Fact(DisplayName = "TC-TAB-DETAIL-04 无明细或无效实收编号时返回空列表")]
    public void TC_TAB_DETAIL_04_EmptyForInvalidOrDetailLessCollection()
    {
        using var db = new SageLightDbContext();

        Assert.Empty(RealCollectionListPage.QueryDetails(db, 0));
        Assert.Empty(RealCollectionListPage.QueryDetails(db, _otherCollectionId)
            .Where(r => r.HasReceivedId != _otherDetailId));
    }

    // ============================ 合并列表（已收明细 + 实收单字段） ============================

    [Fact(DisplayName = "TC-TAB-MERGE-01 以已收明细为主并带出实收单字段")]
    public void TC_TAB_MERGE_01_ReturnsDetailRowsWithMasterFields()
    {
        using var db = new SageLightDbContext();
        var rows = RealCollectionListPage.QueryMergedDetails(db, 1, serialNumber: _serialNumber);

        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal(_collectionId, r.RealCollectionId));
        Assert.All(rows, r => Assert.Equal(_collectionTitle, r.RealCollectionTitle));
        Assert.All(rows, r => Assert.Equal(1000m, r.RealCollectionAmount));
        Assert.All(rows, r => Assert.NotNull(r.RealCollectionTime));
        Assert.Contains(rows, r => r.Title == Prefix + "一期款" && r.HasReceivedNumber.Length > 0);
    }

    [Fact(DisplayName = "TC-TAB-MERGE-02 按项目名称搜索命中/未命中")]
    public void TC_TAB_MERGE_02_FiltersByProjectName()
    {
        using var db = new SageLightDbContext();

        var rows = RealCollectionListPage.QueryMergedDetails(db, 1, projectKeyword: _projectName);
        Assert.Contains(rows, r => r.Title == Prefix + "一期款");
        Assert.Contains(rows, r => r.Title == Prefix + "二期款");
        Assert.DoesNotContain(rows, r => r.RealCollectionId == _otherCollectionId);

        var missing = RealCollectionListPage.QueryMergedDetails(db, 1,
            projectKeyword: "UITEST_无此项目_" + Guid.NewGuid().ToString("N"));
        Assert.Empty(missing);
    }

    [Fact(DisplayName = "TC-TAB-MERGE-05 搜索框同时按项目编号匹配")]
    public void TC_TAB_MERGE_05_AlsoMatchesProjectNumber()
    {
        using var db = new SageLightDbContext();
        var rows = RealCollectionListPage.QueryMergedDetails(db, 1, projectKeyword: _projectNumber);

        Assert.Contains(rows, r => r.Title == Prefix + "一期款");
        Assert.Contains(rows, r => r.Title == Prefix + "二期款");
    }

    [Fact(DisplayName = "TC-TAB-MERGE-03 明细的合同/项目/起止时间/说明完整带出")]
    public void TC_TAB_MERGE_03_CarriesDetailFields()
    {
        using var db = new SageLightDbContext();
        var rows = RealCollectionListPage.QueryMergedDetails(db, 1, serialNumber: _serialNumber);

        var first = rows.Single(r => r.Title == Prefix + "一期款");
        Assert.False(string.IsNullOrEmpty(first.ContractName));
        Assert.Equal(_projectName, first.ProjectName);
        Assert.NotNull(first.BeginTime);
        Assert.NotNull(first.EndTime);
        Assert.Equal(Prefix + "说明1", first.Description);
    }

    [Fact(DisplayName = "TC-TAB-MERGE-04 左侧搜索面板关键字继续作用于实收单")]
    public void TC_TAB_MERGE_04_SharedKeywordStillApplies()
    {
        using var db = new SageLightDbContext();
        var rows = RealCollectionListPage.QueryMergedDetails(db, 1, keyword: _collectionTitle);

        Assert.Equal(2, rows.Count);
        Assert.DoesNotContain(rows, r => r.RealCollectionId == _otherCollectionId);
    }

    public void Dispose()
    {
        try
        {
            using var db = new SageLightDbContext();
            var ids = new[] { _collectionId, _otherCollectionId };
            var details = db.FinaHasReceiveds.Where(h => h.RealCollectionId != null
                && ids.Contains(h.RealCollectionId.Value)).ToList();
            db.FinaHasReceiveds.RemoveRange(details);
            db.FinaRealCollections.RemoveRange(
                db.FinaRealCollections.Where(r => ids.Contains(r.RealCollectionId)));
            db.SaveChanges();
        }
        catch { }
    }
}
