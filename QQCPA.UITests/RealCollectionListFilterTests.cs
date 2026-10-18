using System;
using System.Linq;
using System.Threading;
using System.Windows;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.FinanceManagement;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 收款管理列表页筛选直测：搜索面板的实收内容/流水号/机构/账户/日期范围
/// 必须真正作用到列表查询（原先只 ReloadData，条件被忽略）。
/// 自清理：唯一前缀命名，测试结束物理删除。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class RealCollectionListFilterTests : IDisposable
{
    private const string Prefix = "UITEST_筛选_";
    private readonly ITestOutputHelper _out;
    private readonly int _id;
    private readonly int _oldId;
    private readonly string _title;
    private readonly string _serial;
    private readonly byte _institutionId;
    private readonly int _accountId;
    private static readonly DateTime ReceivedAt = new(2026, 10, 18, 10, 30, 0);

    public RealCollectionListFilterTests(ITestOutputHelper output)
    {
        TestConfigBootstrap.Ensure();
        _out = output;

        var token = Guid.NewGuid().ToString("N")[..8];
        _title = Prefix + token;
        _serial = "SN" + token;

        using var db = new SageLightDbContext();
        _institutionId = db.SysInstitutions.OrderBy(i => i.InstitutionId).Select(i => i.InstitutionId).First();
        _accountId = db.BankAccounts.OrderBy(a => a.AccountId).Select(a => a.AccountId).First();

        var rc = new FinaRealCollection
        {
            Title = _title,
            Amount = 123.45m,
            RealCollectionTime = ReceivedAt,
            InstitutionId = _institutionId,
            AccountId = _accountId,
            SerialNumber = _serial,
            Description = Prefix + "说明",
            CreateTime = ReceivedAt,
            CreateUserId = 1,
            RelationId = Guid.NewGuid().ToString()
        };
        db.FinaRealCollections.Add(rc);

        // 历史日期记录：用于验证页面默认筛选不会把非当天数据过滤掉
        var old = new FinaRealCollection
        {
            Title = Prefix + "OLD_" + token,
            Amount = 1m,
            RealCollectionTime = new DateTime(2026, 1, 1, 9, 0, 0),
            InstitutionId = _institutionId,
            AccountId = _accountId,
            SerialNumber = "OLD" + token,
            Description = Prefix + "历史记录",
            CreateTime = ReceivedAt,
            CreateUserId = 1,
            RelationId = Guid.NewGuid().ToString()
        };
        db.FinaRealCollections.Add(old);

        db.SaveChanges();
        _id = rc.RealCollectionId;
        _oldId = old.RealCollectionId;
        _out.WriteLine($"夹具记录 RealCollectionID={_id}（当天）/ {_oldId}（2026-01-01），Title={_title}，Serial={_serial}");
    }

    [Fact(DisplayName = "TC-LIST-FILTER-01 实收内容关键字命中记录")]
    public void TC_LIST_FILTER_01_Keyword_MatchesTitle()
    {
        using var db = new SageLightDbContext();
        var rows = RealCollectionListPage.QueryRows(db, 1, keyword: _title).ToList();
        Assert.Contains(rows, r => r.RealCollectionId == _id);
    }

    [Fact(DisplayName = "TC-LIST-FILTER-02 实收内容关键字不匹配时不返回记录")]
    public void TC_LIST_FILTER_02_Keyword_MissExcludesRecord()
    {
        using var db = new SageLightDbContext();
        var rows = RealCollectionListPage.QueryRows(db, 1, keyword: "UITEST_不存在的关键字_" + Guid.NewGuid().ToString("N")).ToList();
        Assert.DoesNotContain(rows, r => r.RealCollectionId == _id);
    }

    [Fact(DisplayName = "TC-LIST-FILTER-03 流水号命中记录")]
    public void TC_LIST_FILTER_03_Serial_Matches()
    {
        using var db = new SageLightDbContext();
        var rows = RealCollectionListPage.QueryRows(db, 1, serialNumber: _serial).ToList();
        Assert.Contains(rows, r => r.RealCollectionId == _id);
    }

    [Fact(DisplayName = "TC-LIST-FILTER-04 机构与账户条件命中记录")]
    public void TC_LIST_FILTER_04_InstitutionAndAccount_Match()
    {
        using var db = new SageLightDbContext();
        var rows = RealCollectionListPage.QueryRows(db, 1,
            institutionId: _institutionId, accountId: _accountId).ToList();
        Assert.Contains(rows, r => r.RealCollectionId == _id);
    }

    [Fact(DisplayName = "TC-LIST-FILTER-05 日期范围覆盖收款日期时命中记录")]
    public void TC_LIST_FILTER_05_DateRange_CoversRecord()
    {
        using var db = new SageLightDbContext();
        var rows = RealCollectionListPage.QueryRows(db, 1,
            dateFrom: ReceivedAt.Date, dateTo: ReceivedAt.Date).ToList();
        Assert.Contains(rows, r => r.RealCollectionId == _id);
    }

    [Fact(DisplayName = "TC-LIST-FILTER-06 日期范围不覆盖收款日期时排除记录")]
    public void TC_LIST_FILTER_06_DateRange_OutsideExcludesRecord()
    {
        using var db = new SageLightDbContext();
        var rows = RealCollectionListPage.QueryRows(db, 1,
            dateFrom: ReceivedAt.Date.AddDays(1), dateTo: ReceivedAt.Date.AddDays(2)).ToList();
        Assert.DoesNotContain(rows, r => r.RealCollectionId == _id);
    }

    [Fact(DisplayName = "TC-LIST-FILTER-07 页面默认筛选不按日期过滤（历史记录仍显示）")]
    public void TC_LIST_FILTER_07_PageDefaults_DoNotFilterByDate()
    {
        var rows = RunOnSta(() =>
        {
            var page = new RealCollectionListPage();
            page.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            return page.QueryCurrentRowsForTest(int.MaxValue);
        });

        Assert.Contains(rows, r => r.RealCollectionId == _id);
        Assert.Contains(rows, r => r.RealCollectionId == _oldId);
    }

    private static T RunOnSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { result = action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null)
            throw new InvalidOperationException("STA 线程执行失败：" + error.Message, error);
        return result;
    }

    public void Dispose()
    {
        try
        {
            using var db = new SageLightDbContext();
            foreach (var id in new[] { _id, _oldId })
            {
                var entity = db.FinaRealCollections.Find(id);
                if (entity != null) db.FinaRealCollections.Remove(entity);
            }
            db.SaveChanges();
        }
        catch { }
    }
}
