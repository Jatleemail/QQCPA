using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.FinanceManagement;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 项目财务总表「绩效」列批量勾选（需求 2026-11-04）：
/// · 第一列由「是/否」按钮改为 CheckBox，勾选立即写库（不再整表重载）；
/// · 列头三态全选：部分勾=不定，点击可全选/全清，批量落库。
/// 直测模式同 ProjectListPageCheckboxTests：STA + 真窗口。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class ProFinancePerformanceCheckboxTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);
    private readonly ITestOutputHelper _out;

    public ProFinancePerformanceCheckboxTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-PERF-CB-01 绩效列渲染为勾选框，表头带三态全选")]
    public void PerformanceColumn_RendersCheckbox_AndHeaderSelectAll()
    {
        TestConfigBootstrap.Ensure();

        var observed = RunOnSta(() =>
        {
            var page = new ProFinanceDataSummaryPage();
            var window = new Window { Width = 1600, Height = 900, ShowActivated = false, Content = page };
            window.Show();
            try
            {
                page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

                var grid = (GridControl)page.FindName("gridControl");
                var column = grid.Columns["IsPerformance"];
                var header = FindHeaderCheckbox(page);
                var rowCheckbox = Descendants(grid).OfType<CheckBox>()
                    .FirstOrDefault(c => c.Name != "SelectAllPerformanceCheckBox");

                return (hasColumn: column != null,
                        hasHeader: header != null,
                        threeState: header?.IsThreeState ?? false,
                        hasRowCheckbox: rowCheckbox != null);
            }
            finally { window.Close(); }
        });

        _out.WriteLine($"IsPerformance 列={observed.hasColumn}；表头全选={observed.hasHeader}" +
                       $"(三态={observed.threeState})；行勾选框={observed.hasRowCheckbox}");
        Assert.True(observed.hasColumn, "未找到 IsPerformance 列（绩效列应绑定该字段）");
        Assert.True(observed.hasHeader, "未找到表头全选框 SelectAllPerformanceCheckBox");
        Assert.True(observed.threeState, "表头全选框应为三态（部分勾显示不定）");
        Assert.True(observed.hasRowCheckbox, "绩效列未渲染勾选框（仍是按钮？）");
    }

    [Fact(DisplayName = "TC-PERF-CB-02 行勾选立即写库，且不整表重载")]
    public void RowCheckbox_TogglesProjectInDb_WithoutReload()
    {
        TestConfigBootstrap.Ensure();

        // 用首屏第一行（必已渲染，避开 2 万行虚拟化的滚动）；先留底，finally 还原。
        var observed = RunOnSta(() =>
        {
            var page = new ProFinanceDataSummaryPage();
            var window = new Window { Width = 1600, Height = 900, ShowActivated = false, Content = page };
            window.Show();
            try
            {
                page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

                var grid = (GridControl)page.FindName("gridControl");
                var rows = (grid.ItemsSource as IEnumerable<ProFinanceSummaryDisplayRow>)?.ToList()
                    ?? throw new InvalidOperationException("网格 ItemsSource 不是 ProFinanceSummaryDisplayRow 列表");
                var row = rows.First();
                var original = ReadDbPerformance(row.ProjectId);
                var expected = !original;
                try
                {
                    var sourceBefore = grid.ItemsSource;
                    var checkbox = FindRowCheckbox(page, row);

                    Toggle(checkbox);
                    RaiseClick(checkbox);
                    page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    var afterFirst = ReadDbPerformance(row.ProjectId);
                    var sourceAfter = grid.ItemsSource;

                    Toggle(checkbox);
                    RaiseClick(checkbox);
                    page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    var afterSecond = ReadDbPerformance(row.ProjectId);

                    return (projectId: row.ProjectId, original, expected, afterFirst, afterSecond,
                            sameSource: ReferenceEquals(sourceBefore, sourceAfter));
                }
                finally
                {
                    // 中途断言/读库失败也要把真实项目还原，绝不留下测试翻转值。
                    SetDbPerformance(row.ProjectId, original);
                }
            }
            finally { window.Close(); }
        });

        _out.WriteLine($"项目 {observed.projectId}：原值={observed.original}；" +
                       $"勾选后 DB={observed.afterFirst}；取消后 DB={observed.afterSecond}；" +
                       $"ItemsSource 未重载={observed.sameSource}");
        Assert.Equal(observed.expected, observed.afterFirst);
        Assert.Equal(observed.original, observed.afterSecond);
        Assert.True(observed.sameSource, "单行勾选不应触发整表 LoadData（ItemsSource 被替换）");
    }

    [Fact(DisplayName = "TC-PERF-CB-03 表头三态全选：全选/全清并批量提交")]
    public void SelectAllHeader_ThreeStateAndBulkApplies()
    {
        TestConfigBootstrap.Ensure();

        // 批量写库换成采集器：本用例只验三态与批量意图，不碰全库 2 万行。
        var originalSaver = ProFinanceDataSummaryPage.SavePerformanceBatch;
        var calls = new List<(IReadOnlyList<int> Ids, bool Value)>();
        ProFinanceDataSummaryPage.SavePerformanceBatch = (ids, value) => calls.Add((ids, value));
        try
        {
            var observed = RunOnSta(() =>
            {
                var page = new ProFinanceDataSummaryPage();
                var window = new Window { Width = 1600, Height = 900, ShowActivated = false, Content = page };
                window.Show();
                try
                {
                    page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

                    var grid = (GridControl)page.FindName("gridControl");
                    var rows = (grid.ItemsSource as IEnumerable<ProFinanceSummaryDisplayRow>)?.ToList()
                        ?? throw new InvalidOperationException("网格 ItemsSource 不是 ProFinanceSummaryDisplayRow 列表");
                    var header = FindHeaderCheckbox(page)
                        ?? throw new InvalidOperationException("没找到表头全选框（HeaderTemplate 未渲染）");

                    var initial = header.IsChecked;
                    var expectedInitial = TriState(rows);
                    var target1 = rows.Any(r => !r.IsPerformance);

                    RaiseClick(header);
                    page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    var afterFirst = rows.All(r => r.IsPerformance == target1);
                    var headerFirst = header.IsChecked;

                    RaiseClick(header);
                    page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    var target2 = !target1;
                    var afterSecond = rows.All(r => r.IsPerformance == target2);
                    var headerSecond = header.IsChecked;

                    return (rowCount: rows.Count, initial, expectedInitial, target1,
                            afterFirst, headerFirst, target2, afterSecond, headerSecond);
                }
                finally { window.Close(); }
            });

            _out.WriteLine($"行数={observed.rowCount}；初始表头={observed.initial}（期望 {observed.expectedInitial}）；" +
                           $"全选={observed.target1}→行全部一致={observed.afterFirst}、表头={observed.headerFirst}；" +
                           $"再点={observed.target2}→行全部一致={observed.afterSecond}、表头={observed.headerSecond}；" +
                           $"批量提交 {calls.Count} 次");
            Assert.Equal(observed.expectedInitial, observed.initial);
            Assert.True(observed.afterFirst, "点表头后所有行应变成同一目标值");
            Assert.Equal(observed.target1, observed.headerFirst);
            Assert.True(observed.afterSecond, "再点表头后所有行应翻回另一值");
            Assert.Equal(observed.target2, observed.headerSecond);
            Assert.Equal(2, calls.Count);
            Assert.Equal(observed.target1, calls[0].Value);
            Assert.Equal(observed.target2, calls[1].Value);
            Assert.All(calls, c => Assert.NotEmpty(c.Ids));
        }
        finally
        {
            ProFinanceDataSummaryPage.SavePerformanceBatch = originalSaver;
        }
    }

    [Fact(DisplayName = "TC-PERF-CB-04 批量绩效写入落库并写审计日志")]
    public void SavePerformanceBatch_WritesToDb()
    {
        TestConfigBootstrap.Ensure();
        var a = CreateProject(isPerformance: false);
        var b = CreateProject(isPerformance: false);
        var originalUser = Session.CurrentUser;
        var originalEnabled = UserAuditLogService.Enabled;
        var logIdBefore = MaxUserLogId();
        try
        {
            Session.CurrentUser = BackendSession.LoginAsTestUser();
            UserAuditLogService.Enabled = true;

            ProFinanceDataSummaryPage.SavePerformanceBatch(new[] { a.Id, b.Id }, true);
            Assert.True(ReadDbPerformance(a.Id), $"批量勾选后 {a.Id} 应为 true");
            Assert.True(ReadDbPerformance(b.Id), $"批量勾选后 {b.Id} 应为 true");

            using var db = new SageLightDbContext();
            var log = db.SysUserLogs.AsNoTracking()
                .Where(l => l.UserLogId > logIdBefore &&
                            l.ModuleName == "财务总表" && l.WorkType == "修改" &&
                            l.WorkContent != null && l.WorkContent.Contains("项目绩效"))
                .OrderByDescending(l => l.UserLogId).FirstOrDefault();
            Assert.NotNull(log);
            Assert.Contains("2 个项目", log!.WorkContent);

            ProFinanceDataSummaryPage.SavePerformanceBatch(new[] { a.Id, b.Id }, false);
            Assert.False(ReadDbPerformance(a.Id), $"批量取消后 {a.Id} 应为 false");
            Assert.False(ReadDbPerformance(b.Id), $"批量取消后 {b.Id} 应为 false");
            _out.WriteLine($"批量写库：{a.Id},{b.Id} true→false 均已落库，审计日志={log.WorkContent} ✓");
        }
        finally
        {
            // 清理在抑制作用域内执行，且先关总开关，避免清理本身再写审计日志。
            UserAuditLogService.Enabled = false;
            try
            {
                using (UserAuditLogService.Suppress())
                {
                    DeleteProject(a.Id);
                    DeleteProject(b.Id);
                    DeleteLogsAfter(logIdBefore);
                }
            }
            finally
            {
                Session.CurrentUser = originalUser;
                UserAuditLogService.Enabled = originalEnabled;
            }
        }
    }

    #region 测试脚手架

    private static bool? TriState(IReadOnlyList<ProFinanceSummaryDisplayRow> rows)
    {
        var checkedCount = rows.Count(r => r.IsPerformance);
        return rows.Count == 0 || checkedCount == 0
            ? false
            : checkedCount == rows.Count ? true : null;
    }

    /// <summary>建一个测试项目（字段同 ProjectListPageCheckboxTests 的新增分支），自清理用。</summary>
    private static (int Id, string Name) CreateProject(bool isPerformance)
    {
        var name = $"UITEST_绩效勾选_{Guid.NewGuid():N}".Substring(0, 36);
        using var db = new SageLightDbContext();
        var p = new ProjBaseInfo
        {
            Name = name,
            InstitutionId = 1,
            ServiceTypeId = 5,
            ReferenceId = 1,
            Annual = "2022",
            Description = "绩效勾选直测",
            TransationGuid = Guid.NewGuid().ToString("N").ToUpper(),
            CreateTime = DateTime.Now,
            BeginTime = DateTime.Now,
            Status = (short)(DataConfigModel.Instance.ProjectStatus.GetValueOrDefault("NotStart")?.DatabaseValue
                ?? throw new InvalidOperationException("DataConfig.xml 缺少 FlowStatus/NotStart，测试前置不成立")),
            IsPerformance = isPerformance
        };
        db.ProjBaseInfos.Add(p);
        db.SaveChanges();
        return (p.ProjectId, name);
    }

    private static void DeleteProject(int id)
    {
        using var db = new SageLightDbContext();
        var p = db.ProjBaseInfos.Find(id);
        if (p == null) return;
        db.ProjBaseInfos.Remove(p);
        db.SaveChanges();
    }

    private static bool ReadDbPerformance(int id)
    {
        using var db = new SageLightDbContext();
        return db.ProjBaseInfos.Find(id)?.IsPerformance ?? false;
    }

    private static void SetDbPerformance(int id, bool value)
    {
        using var db = new SageLightDbContext();
        db.ProjBaseInfos.Where(p => p.ProjectId == id)
            .ExecuteUpdate(s => s.SetProperty(p => p.IsPerformance, value));
    }

    private static int MaxUserLogId()
    {
        using var db = new SageLightDbContext();
        return db.SysUserLogs.Max(l => (int?)l.UserLogId) ?? 0;
    }

    /// <summary>删除本用例期间新增的审计日志（集合内串行，开关由本用例独占）。</summary>
    private static void DeleteLogsAfter(int logIdBefore)
    {
        using var db = new SageLightDbContext();
        db.SysUserLogs.Where(l => l.UserLogId > logIdBefore).ExecuteDelete();
    }

    /// <summary>按行模型定位该行的绩效勾选框（单元格模板 DataContext 是 GridCellData，Row 即行对象）。
    /// 不能按名称文本找：普通列是轻量渲染，视觉树里没有 Name 列的 TextBlock。</summary>
    private static CheckBox FindRowCheckbox(ProFinanceDataSummaryPage page, ProFinanceSummaryDisplayRow row)
    {
        var grid = (GridControl)page.FindName("gridControl");
        return Descendants(grid)
            .OfType<CheckBox>()
            .FirstOrDefault(c => c.Name != "SelectAllPerformanceCheckBox"
                                 && ReferenceEquals((c.DataContext as GridCellData)?.Row, row))
            ?? throw new InvalidOperationException($"没找到行 {row.ProjectId} 的绩效勾选框");
    }

    /// <summary>翻转勾选框：自动化 Peer 走控件真实翻转路径（本机无合成输入）。</summary>
    private static void Toggle(CheckBox checkbox)
    {
        System.Windows.Automation.Peers.AutomationPeer peer =
            System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(checkbox)
            ?? new System.Windows.Automation.Peers.CheckBoxAutomationPeer(checkbox);
        ((System.Windows.Automation.Provider.IToggleProvider)peer).Toggle();
    }

    /// <summary>抬一次 Click 路由事件（真实点击会同时完成翻转 + Click 派发）。</summary>
    private static void RaiseClick(CheckBox checkbox) =>
        checkbox.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, checkbox));

    private static CheckBox? FindHeaderCheckbox(ProFinanceDataSummaryPage page) =>
        Descendants(page).OfType<CheckBox>()
            .FirstOrDefault(c => c.Name == "SelectAllPerformanceCheckBox");

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var grand in Descendants(child)) yield return grand;
        }
    }

    private T RunOnSta<T>(Func<T> action)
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
        if (!done.Wait(StaTimeout))
            throw new TimeoutException($"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成");
        if (error is not null) throw new InvalidOperationException("STA 动作抛出", error);
        return result;
    }

    #endregion
}
