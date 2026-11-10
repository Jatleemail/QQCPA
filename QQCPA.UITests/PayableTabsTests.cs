using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DevExpress.Xpf.Grid;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.FinanceManagement;
using Xunit;
using Xunit.Abstractions;
using Window = System.Windows.Window;

namespace QQCPA.UITests;

/// <summary>
/// 付款列表页「已付列表」tab（已付明细 + 所属实付单的合并列表）直测，
/// 以及列表筛选与双 sheet 导出。自清理：唯一前缀命名，测试结束物理删除。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class PayableTabsTests : IDisposable
{
    private const string Prefix = "UITEST_PAYTAB_";
    private readonly ITestOutputHelper _out;
    private readonly int _payableId;
    private readonly int _otherPayableId;
    private readonly int _otherDetailId;
    private readonly string _payableTitle;
    private readonly string _otherPayableTitle;
    private readonly string _serialNumber;
    private readonly string _projectName;
    private readonly string _projectNumber;
    private readonly short _payTypeId;
    private readonly string _payTypeName;
    private readonly byte _institutionId;
    private readonly string _institutionName;
    private readonly int _accountId;
    private readonly string _accountInfo;
    private readonly int _contractId;
    private readonly int _projectId;
    private readonly DateTime _payableTime;

    public PayableTabsTests(ITestOutputHelper output)
    {
        TestConfigBootstrap.Ensure();
        _out = output;

        using var db = new SageLightDbContext();
        var project = db.ProjBaseInfos
            .Where(p => p.ContractId > 0
                        && p.ProjectNumber != null && p.ProjectNumber != "")
            .OrderBy(p => p.ProjectId)
            .First();
        _contractId = project.ContractId;
        _projectId = project.ProjectId;
        _projectName = project.Name ?? "";
        _projectNumber = project.ProjectNumber!;
        var contractName = db.ContractBaseInfos.Find(_contractId)?.Name ?? "";

        var institution = db.SysInstitutions.OrderBy(i => i.InstitutionId).First();
        _institutionId = institution.InstitutionId;
        _institutionName = institution.Name ?? "";

        var account = db.BankAccounts.OrderBy(a => a.AccountId).First();
        _accountId = account.AccountId;
        _accountInfo = $"{account.AccountName} ({account.AccountNumber})";

        var payType = db.SysDictionaries
            .Where(d => d.TableName == "Fina_HasPayableType" && d.Type == "HasPayableType")
            .OrderBy(d => d.DictionaryId)
            .First();
        _payTypeId = payType.DictionaryId;
        _payTypeName = payType.Name ?? "";

        var token = Guid.NewGuid().ToString("N")[..8];
        var now = DateTime.Now;
        // smalldatetime 只保留到分钟，夹具时间先截断，便于读回后精确比较。
        _payableTime = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0);

        _payableTitle = Prefix + "主_" + token;
        _otherPayableTitle = Prefix + "其他_" + token;
        _serialNumber = "PAYT" + token;

        var payable = new FinaRealPayable
        {
            Title = _payableTitle,
            Amount = 1000m,
            PayableTime = _payableTime,
            SerialNumber = _serialNumber,
            PayableTarget = Prefix + "对象",
            InstitutionId = _institutionId,
            AccountId = _accountId,
            CreateTime = now,
            CreateUserId = 1,
            RelationId = Guid.NewGuid().ToString()
        };
        var otherPayable = new FinaRealPayable
        {
            Title = _otherPayableTitle,
            Amount = 200m,
            PayableTime = _payableTime.AddDays(1),
            SerialNumber = "PAYO" + token,
            CreateTime = now,
            CreateUserId = 1,
            RelationId = Guid.NewGuid().ToString()
        };
        db.FinaRealPayables.AddRange(payable, otherPayable);
        db.SaveChanges();

        _payableId = payable.RealPayableId;
        _otherPayableId = otherPayable.RealPayableId;

        // 第一条明细创建时间较晚，用于验证同一实付内按明细创建时间升序。
        db.FinaHasPayables.AddRange(
            new FinaHasPayable
            {
                RealPayableId = _payableId,
                HasPayableNumber = "FK" + token + "1",
                Title = Prefix + "一期款",
                ContractId = _contractId,
                ProjectId = _projectId,
                HasPayableType = _payTypeId,
                Amount = 600m,
                Description = Prefix + "说明1",
                CreateTime = now.AddMinutes(-5)
            },
            new FinaHasPayable
            {
                RealPayableId = _payableId,
                HasPayableNumber = "FK" + token + "2",
                Title = Prefix + "二期款",
                ContractId = _contractId,
                ProjectId = _projectId,
                HasPayableType = _payTypeId,
                Amount = 400m,
                Description = Prefix + "说明2",
                CreateTime = now.AddMinutes(-10)
            });
        db.SaveChanges();

        // 另一实付下的明细：不应混入主实付的明细列表。
        var otherDetail = new FinaHasPayable
        {
            RealPayableId = _otherPayableId,
            HasPayableNumber = "FKO" + token,
            Title = Prefix + "其他明细",
            Amount = 200m,
            CreateTime = now
        };
        db.FinaHasPayables.Add(otherDetail);
        db.SaveChanges();
        _otherDetailId = otherDetail.HasPayableId;

        _out.WriteLine(
            $"夹具：实付 {_payableId}（2 条明细）/ 其他实付 {_otherPayableId}（明细 {_otherDetailId}），" +
            $"合同={_contractId}「{contractName}」，项目={_projectId}「{_projectName}」，付款类型={_payTypeName}");
    }

    // ============================ 合并列表（已付明细 + 实付单字段） ============================

    [Fact(DisplayName = "TC-PAYTAB-MERGE-01 以已付明细为主并带出实付单与合同/项目/付款类型")]
    public void TC_PAYTAB_MERGE_01_ReturnsDetailRowsWithMasterFields()
    {
        using var db = new SageLightDbContext();
        var rows = PayableListPage.QueryMergedDetails(db, 1, serialNumber: _serialNumber);

        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal(_payableId, r.RealPayableId));
        Assert.All(rows, r => Assert.Equal(_payableTitle, r.RealPayableTitle));
        Assert.All(rows, r => Assert.Equal(1000m, r.RealPayableAmount));
        Assert.All(rows, r => Assert.Equal(_payableTime, r.PayableTime));
        Assert.All(rows, r => Assert.Equal(_institutionName, r.InstitutionName));
        Assert.All(rows, r => Assert.Equal(_accountInfo, r.AccountInfo));
        Assert.All(rows, r => Assert.Equal(_serialNumber, r.SerialNumber));
        Assert.All(rows, r => Assert.Equal(Prefix + "对象", r.PayableTarget));
        Assert.All(rows, r => Assert.Equal(_payTypeName, r.PayTypeName));
        Assert.All(rows, r => Assert.Equal(_projectName, r.ProjectName));
        Assert.All(rows, r => Assert.False(string.IsNullOrEmpty(r.ContractName)));
        Assert.Contains(rows, r => r.Title == Prefix + "一期款"
                                   && r.Amount == 600m
                                   && r.HasPayableNumber.Length > 0);
    }

    [Fact(DisplayName = "TC-PAYTAB-MERGE-02 同一实付内明细按创建时间升序")]
    public void TC_PAYTAB_MERGE_02_OrderedByDetailCreateTime()
    {
        using var db = new SageLightDbContext();
        var rows = PayableListPage.QueryMergedDetails(db, 1, serialNumber: _serialNumber);

        Assert.Equal(new[] { Prefix + "二期款", Prefix + "一期款" },
            rows.Select(r => r.Title).ToArray());
    }

    [Fact(DisplayName = "TC-PAYTAB-MERGE-03 不返回其他实付的明细")]
    public void TC_PAYTAB_MERGE_03_ExcludesOtherPayableDetails()
    {
        using var db = new SageLightDbContext();
        var rows = PayableListPage.QueryMergedDetails(db, 1, serialNumber: _serialNumber);

        Assert.DoesNotContain(rows, r => r.HasPayableId == _otherDetailId);
        Assert.DoesNotContain(rows, r => r.RealPayableId == _otherPayableId);
    }

    [Fact(DisplayName = "TC-PAYTAB-MERGE-04 按项目名称/编号搜索命中")]
    public void TC_PAYTAB_MERGE_04_FiltersByProjectNameAndNumber()
    {
        using var db = new SageLightDbContext();

        var byName = PayableListPage.QueryMergedDetails(db, 1, projectKeyword: _projectName);
        Assert.Contains(byName, r => r.Title == Prefix + "一期款");
        Assert.Contains(byName, r => r.Title == Prefix + "二期款");
        Assert.DoesNotContain(byName, r => r.RealPayableId == _otherPayableId);

        var byNumber = PayableListPage.QueryMergedDetails(db, 1, projectKeyword: _projectNumber);
        Assert.Contains(byNumber, r => r.Title == Prefix + "一期款");
        Assert.Contains(byNumber, r => r.Title == Prefix + "二期款");

        var missing = PayableListPage.QueryMergedDetails(db, 1,
            projectKeyword: "UITEST_无此项目_" + Guid.NewGuid().ToString("N"));
        Assert.Empty(missing);
    }

    [Fact(DisplayName = "TC-PAYTAB-MERGE-05 左侧搜索面板关键字继续作用于实付单")]
    public void TC_PAYTAB_MERGE_05_SharedKeywordStillApplies()
    {
        using var db = new SageLightDbContext();
        var rows = PayableListPage.QueryMergedDetails(db, 1, keyword: _payableTitle);

        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal(_payableId, r.RealPayableId));
    }

    [Fact(DisplayName = "TC-PAYTAB-MERGE-06 跨实付按付款日期倒序")]
    public void TC_PAYTAB_MERGE_06_OrderedByPayableTimeDesc()
    {
        using var db = new SageLightDbContext();
        var rows = PayableListPage.QueryMergedDetails(db, 1, keyword: Prefix);

        Assert.Contains(rows, r => r.HasPayableId == _otherDetailId);
        Assert.Equal(_otherDetailId, rows[0].HasPayableId);
        Assert.Equal(new[] { Prefix + "二期款", Prefix + "一期款" },
            rows.Skip(1).Select(r => r.Title).ToArray());
    }

    // ============================ 列表筛选（QueryRows） ============================

    [Fact(DisplayName = "TC-PAYTAB-FILTER-01 流水号/关键字/机构/账户/日期条件作用到 SQL")]
    public void TC_PAYTAB_FILTER_01_AllConditionsApply()
    {
        using var db = new SageLightDbContext();

        var bySerial = PayableListPage.QueryRows(db, 1, serialNumber: _serialNumber).ToList();
        Assert.Contains(bySerial, r => r.RealPayableId == _payableId);
        Assert.DoesNotContain(bySerial, r => r.RealPayableId == _otherPayableId);

        var byKeyword = PayableListPage.QueryRows(db, 1, keyword: _payableTitle).ToList();
        Assert.Single(byKeyword);
        Assert.Equal(_payableId, byKeyword[0].RealPayableId);

        var byInstitutionAndAccount = PayableListPage.QueryRows(db, 1,
            serialNumber: _serialNumber,
            institutionId: _institutionId,
            accountId: _accountId).ToList();
        Assert.Contains(byInstitutionAndAccount, r => r.RealPayableId == _payableId);

        var inRange = PayableListPage.QueryRows(db, 1,
            serialNumber: _serialNumber,
            dateFrom: _payableTime.Date,
            dateTo: _payableTime.Date).ToList();
        Assert.Contains(inRange, r => r.RealPayableId == _payableId);

        var outOfRange = PayableListPage.QueryRows(db, 1,
            serialNumber: _serialNumber,
            dateFrom: _payableTime.Date.AddDays(2)).ToList();
        Assert.Empty(outOfRange);
    }

    [Fact(DisplayName = "TC-PAYTAB-FILTER-02 通配符按字面匹配")]
    public void TC_PAYTAB_FILTER_02_WildcardsAreLiteral()
    {
        using var db = new SageLightDbContext();
        var rows = PayableListPage.QueryRows(db, 1, keyword: "%").ToList();

        Assert.DoesNotContain(rows, r => r.RealPayableId == _payableId);
    }

    // ============================ 导出（实付列表 + 已付列表） ============================

    [Fact(DisplayName = "TC-PAYTAB-EXP-01 导出包含实付列表与已付列表两个 sheet")]
    public void TC_PAYTAB_EXP_01_ExportToWorkbook_WritesBothSheets()
    {
        var path = TempPath();
        try
        {
            PayableListPage.ExportToWorkbook(
                path,
                new[]
                {
                    new RealPayableListRow
                    {
                        RealPayableId = 1,
                        Title = "实付A",
                        Amount = 1234.5m,
                        PayableTime = new DateTime(2026, 3, 4),
                        InstitutionName = "机构A",
                        AccountInfo = "账户A",
                        SerialNumber = "SN001",
                        PayableTarget = "对象A"
                    }
                },
                new[]
                {
                    new PayableListPage.HasPayableMergedRow
                    {
                        HasPayableId = 10,
                        RealPayableId = 1,
                        HasPayableNumber = "HP001",
                        Title = "已付A",
                        Amount = 100.5m,
                        ContractName = "合同A",
                        ProjectName = "项目A",
                        PayTypeName = "付款类型A",
                        Description = "说明A",
                        RealPayableTitle = "实付A",
                        RealPayableAmount = 1234.5m,
                        PayableTime = new DateTime(2026, 3, 4),
                        InstitutionName = "机构A",
                        AccountInfo = "账户A",
                        SerialNumber = "SN001",
                        PayableTarget = "对象A"
                    }
                });

            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var pkg = new ExcelPackage(new FileInfo(path));
            var names = pkg.Workbook.Worksheets.Select(s => s.Name).ToList();
            _out.WriteLine($"sheet：{string.Join(" | ", names)}");

            Assert.Equal(new[] { "实付列表", "已付列表" }, names);

            var payable = pkg.Workbook.Worksheets["实付列表"];
            Assert.Equal(new[] { "实付内容", "实付金额", "付款日期", "付款方式", "付款机构", "付款账户", "流水号", "收款对象" },
                ReadHeaders(payable, 8));
            Assert.Equal("实付A", payable.Cells[2, 1].Text);
            Assert.Equal(1234.5m, Convert.ToDecimal(payable.Cells[2, 2].Value));
            Assert.Equal("2026-03-04", payable.Cells[2, 3].Text);
            Assert.Equal("对象A", payable.Cells[2, 8].Text);

            var hasPayable = pkg.Workbook.Worksheets["已付列表"];
            Assert.Equal(new[]
                {
                    "编号", "已付内容", "金额", "合同", "项目", "付款类型", "说明",
                    "实付内容", "实付金额", "付款日期", "付款方式", "付款机构", "付款账户", "流水号", "收款对象"
                },
                ReadHeaders(hasPayable, 15));
            Assert.Equal("HP001", hasPayable.Cells[2, 1].Text);
            Assert.Equal("已付A", hasPayable.Cells[2, 2].Text);
            Assert.Equal("合同A", hasPayable.Cells[2, 4].Text);
            Assert.Equal("项目A", hasPayable.Cells[2, 5].Text);
            Assert.Equal("付款类型A", hasPayable.Cells[2, 6].Text);
            Assert.Equal("实付A", hasPayable.Cells[2, 8].Text);
            Assert.Equal("2026-03-04", hasPayable.Cells[2, 10].Text);
            Assert.Equal("对象A", hasPayable.Cells[2, 15].Text);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-PAYTAB-EXP-02 无数据时仍生成两个带表头的 sheet")]
    public void TC_PAYTAB_EXP_02_ExportToWorkbook_NoRows_StillWritesHeaders()
    {
        var path = TempPath();
        try
        {
            PayableListPage.ExportToWorkbook(
                path,
                Array.Empty<RealPayableListRow>(),
                Array.Empty<PayableListPage.HasPayableMergedRow>());

            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var pkg = new ExcelPackage(new FileInfo(path));
            var payable = pkg.Workbook.Worksheets["实付列表"];
            var hasPayable = pkg.Workbook.Worksheets["已付列表"];
            Assert.NotNull(payable);
            Assert.NotNull(hasPayable);
            Assert.Equal("实付内容", payable.Cells[1, 1].Text);
            Assert.Equal("编号", hasPayable.Cells[1, 1].Text);
            Assert.Null(payable.Cells[2, 1].Value);
            Assert.Null(hasPayable.Cells[2, 1].Value);
        }
        finally { File.Delete(path); }
    }

    // ============================ 页面结构 ============================

    [Fact(DisplayName = "TC-PAYTAB-UI-01 两个 tab 且原 gridControl 位于实付列表内")]
    public void TC_PAYTAB_UI_01_TabsAndGrids()
    {
        var observed = RunOnSta(() =>
        {
            var page = new PayableListPage();
            var window = new Window { Width = 1600, Height = 900, ShowActivated = false, Content = page };
            window.Show();
            try
            {
                page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

                var tab = (TabControl)page.FindName("tabMain");
                var headers = tab.Items.OfType<TabItem>()
                    .Select(t => t.Header?.ToString() ?? "").ToArray();
                var grid = (GridControl)page.FindName("gridControl");
                var merged = (GridControl)page.FindName("hasPayableMergedGrid");
                var firstTabContent = ((TabItem)tab.Items[0]).Content as DependencyObject;
                var gridInFirstTab = firstTabContent != null
                                     && Descendants(firstTabContent).OfType<GridControl>().Contains(grid);
                var columns = merged.Columns.Select(c => c.FieldName).ToList();

                return (headers, gridInFirstTab, columns);
            }
            finally { window.Close(); }
        });

        _out.WriteLine($"tabs={string.Join("|", observed.headers)}；" +
                       $"已付列表列={string.Join(",", observed.columns)}");
        Assert.Equal(new[] { "实付列表", "已付列表" }, observed.headers);
        Assert.True(observed.gridInFirstTab, "原 gridControl 应位于「实付列表」tab");
        Assert.Contains("Title", observed.columns);
        Assert.Contains("ContractName", observed.columns);
        Assert.Contains("ProjectName", observed.columns);
        Assert.Contains("RealPayableTitle", observed.columns);
        Assert.Contains("SerialNumber", observed.columns);
    }

    // ============================ 辅助与自清理 ============================

    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), $"qqcpa_paytab_export_{Guid.NewGuid():N}.xlsx");

    private static string[] ReadHeaders(ExcelWorksheet sheet, int count) =>
        Enumerable.Range(1, count).Select(c => sheet.Cells[1, c].Text).ToArray();

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        var count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }

    private static T RunOnSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(dispatcher));
                result = action();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(TimeSpan.FromSeconds(180)))
            throw new TimeoutException("STA 线程未在 180 秒内完成");
        if (error is not null) throw new InvalidOperationException("STA 动作抛出", error);
        return result;
    }

    public void Dispose()
    {
        try
        {
            using var db = new SageLightDbContext();
            var ids = new[] { _payableId, _otherPayableId };
            var details = db.FinaHasPayables
                .Where(h => h.RealPayableId != null && ids.Contains(h.RealPayableId.Value))
                .ToList();
            db.FinaHasPayables.RemoveRange(details);
            db.FinaRealPayables.RemoveRange(
                db.FinaRealPayables.Where(p => ids.Contains(p.RealPayableId)));
            db.SaveChanges();
        }
        catch { }
    }
}
