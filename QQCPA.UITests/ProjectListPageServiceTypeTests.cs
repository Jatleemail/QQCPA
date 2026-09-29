using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DevExpress.Xpf.Editors;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 项目列表页的服务体系字典取法（与 ProjectWindow 同一根因）。
///
/// 老系统这一页同样是 ServiceSystemLevel2 做服务类型、ServiceSystemLevel3 按 ParentID 做子级
/// （老 ProjectListPage.xaml.cs:154/158 与 492），筛选条件分别走 ServiceTypeID 与 SunServiceTypeID。
/// 本仓此前有两点不符：服务类型下拉取了全量 142 行（一/三/四级混在一起）；
/// 子服务类型下拉虽然级联填得对，选中值却从没进过 BuildFilterQuery —— 是个死控件。
///
/// 本次按「项目级子服务类型」（Proj_BaseInfo.SubServiceTypeID，与基本信息窗口同一个字段）接通，
/// 语义与 ProjectWindow 一致，不走老系统那个报告级的 SunServiceTypeID。
/// </summary>
[Collection("QQCPA Backend")]
public class ProjectListPageServiceTypeTests
{
    private const int AuditServiceTypeId = 5;       // 审计（Level 2）
    private const int FinanceReportSubId = 6;       // 财务报表审计，ParentID=5
    private const int ConstructionAuditSubId = 146; // 基本建设工程财务决算审计，ParentID=5 但 Level 为空

    /// <summary>临时项目用的字段取值（同 ProjectCrudTests 既有夹具）。</summary>
    private const byte TestInstitutionId = 1;
    private const short TestReferenceId = 1;
    private const string TestAnnual = "2022";

    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(150);

    public ProjectListPageServiceTypeTests() => TestConfigBootstrap.Ensure();

    // ---------- TC-PLSUB-01：服务类型筛选只列 Level 2 ----------

    [Fact(DisplayName = "TC-PLSUB-01 列表页「服务类型」筛选只含 Level 2 节点，不再把一/三/四级混进去")]
    public void ServiceFilterCombo_ListsOnlyLevel2()
    {
        var s = RunOnSta(async () =>
        {
            BackendSession.LoginAsTestUser();
            var page = await OpenPageAsync();
            var items = Items(Combo(page, "ServiceComboBox")).Cast<SysFileDictionary>().ToList();
            return (count: items.Count,
                allLevel2: items.All(d => d.Level == 2),
                noneRoot: items.All(d => d.ParentId != null),
                hasAudit: items.Any(d => d.FileDictionaryId == AuditServiceTypeId),
                offending: string.Join(",", items.Where(d => d.Level != 2 || d.ParentId == null)
                    .Take(5).Select(d => $"{d.Name}(L{d.Level}/P{d.ParentId})")));
        });

        Assert.True(s.count > 0, "服务类型筛选下拉不应为空");
        Assert.True(s.allLevel2, $"只应含 Level 2 节点，混进来的有 [{s.offending}]");
        Assert.True(s.noneRoot, $"不应含一级节点（ParentID 为空），混进来的有 [{s.offending}]");
        Assert.True(s.hasAudit, "应包含「审计」");
    }

    // ---------- TC-PLSUB-02：子服务类型按 ParentID 级联 ----------

    [Fact(DisplayName = "TC-PLSUB-02 列表页选中「审计」后，子服务类型筛选只列 ParentID=5 的子节点")]
    public void SubServiceFilterCombo_CascadesByParentId()
    {
        var s = RunOnSta(async () =>
        {
            BackendSession.LoginAsTestUser();
            var page = await OpenPageAsync();
            Combo(page, "ServiceComboBox").EditValue = AuditServiceTypeId;
            var items = Items(Combo(page, "SubServiceComboBox")).Cast<SysFileDictionary>().ToList();

            int expected;
            using (var db = new SageLightDbContext())
                expected = db.SysFileDictionaries.Count(d => d.ParentId == AuditServiceTypeId);

            return (count: items.Count, expected,
                allChildren: items.All(d => d.ParentId == AuditServiceTypeId),
                hasFinanceReport: items.Any(d => d.FileDictionaryId == FinanceReportSubId),
                hasNullLevelChild: items.Any(d => d.FileDictionaryId == ConstructionAuditSubId));
        });

        Assert.True(s.expected > 0, "夹具前提：库中 ParentID=5 的子节点应非空");
        Assert.Equal(s.expected, s.count);
        Assert.True(s.allChildren, "子服务类型筛选应只含 ParentID=5 的节点");
        Assert.True(s.hasFinanceReport, "应包含「财务报表审计」");
        Assert.True(s.hasNullLevelChild, "应包含 Level 为空但 ParentID=5 的「基本建设工程财务决算审计」");
    }

    // ---------- TC-PLSUB-03：子服务类型筛选真的进了查询 ----------

    [Fact(DisplayName = "TC-PLSUB-03 选中子服务类型后按「修改」筛选，网格只剩该子类型的项目")]
    public void SubServiceFilter_ActuallyFiltersResults()
    {
        var projectId = CreateThrowawayProject(ConstructionAuditSubId);
        try
        {
            var s = RunOnSta(async () =>
            {
                BackendSession.LoginAsTestUser();
                var page = await OpenPageAsync();
                var grid = page.ProjectGridForTest;

                Combo(page, "ServiceComboBox").EditValue = AuditServiceTypeId;
                Combo(page, "SubServiceComboBox").EditValue = ConstructionAuditSubId;
                // 真实路径：点「修改」按钮走 SearchButton_Click → LoadData
                ((ButtonBase)page.FindName("SearchButton"))
                    .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

                // 子服务类型 146 只有那条临时项目，筛完应恰好剩它一条
                var ids = new List<int>();
                for (var i = 0; i < 300; i++)
                {
                    await Task.Delay(50);
                    if (grid.ItemsSource is not IEnumerable<ProjectListRow> source) continue;
                    ids = source.Select(r => r.ProjectId).ToList();
                    if (ids.Count == 1 && ids[0] == projectId) break;
                }
                return ids;
            });

            Assert.Equal(new[] { projectId }, s);
        }
        finally
        {
            DeleteProject(projectId);
        }
    }

    // ---------- TC-PLSUB-04：列表行带出子服务类型（列可见）----------

    [Fact(DisplayName = "TC-PLSUB-04 项目列表有「子服务类型」列，且行上带出对应名称")]
    public void Row_ExposesSubServiceTypeName_AndColumnExists()
    {
        var projectId = CreateThrowawayProject(ConstructionAuditSubId);
        try
        {
            var s = RunOnSta(async () =>
            {
                BackendSession.LoginAsTestUser();
                var page = await OpenPageAsync();
                var grid = page.ProjectGridForTest;

                var hasColumn = grid.Columns.Cast<GridColumn>()
                    .Any(c => c.FieldName == "SubServiceTypeName");

                ProjectListRow? row = null;
                for (var i = 0; i < 300 && row is null; i++)
                {
                    if (grid.ItemsSource is IEnumerable<ProjectListRow> source)
                        row = source.FirstOrDefault(r => r.ProjectId == projectId);
                    if (row is null) await Task.Delay(50);
                }
                return (hasColumn, name: row?.SubServiceTypeName, svcName: row?.ServiceTypeName);
            });

            Assert.True(s.hasColumn, "项目列表应有绑定 SubServiceTypeName 的列（否则用户看不到子服务类型）");
            Assert.Equal("基本建设工程财务决算审计", s.name);
            Assert.Equal("审计", s.svcName);
        }
        finally
        {
            DeleteProject(projectId);
        }
    }

    // ---------- 夹具 ----------

    /// <summary>
    /// 构造列表页并**等 LoadData 落地**。这一步不是可选的礼节：页面构造期就发起了异步查询，
    /// 不泵消息（同步版 RunOnSta）它的续体永远不会跑，而它一直占着页面的 <c>_db</c> ——
    /// 此时再去动服务类型下拉，级联查询会撞上同一个 DbContext 的并发操作而抛，
    /// 被 <c>ServiceComboBox_EditValueChanged</c> 的 catch 吞掉后子下拉就停在空列表
    /// （本用例初版读到的 Actual: 0 就是这么来的，不是功能本身为空）。
    /// 故本文件一律走异步版 RunOnSta，且动控件前先过这一关。
    /// </summary>
    private static async Task<ProjectListPage> OpenPageAsync()
    {
        var page = new ProjectListPage();
        var grid = page.ProjectGridForTest;
        for (var i = 0; i < 300 && grid.ItemsSource is null; i++)
            await Task.Delay(50);
        if (grid.ItemsSource is null)
            throw new InvalidOperationException("LoadData 未在 15 秒内落地");
        return page;
    }

    /// <summary>建一条用完即删的临时项目：服务类型=审计(5)、子服务类型由调用方指定。</summary>
    private static int CreateThrowawayProject(int? subServiceTypeId)
    {
        using var db = new SageLightDbContext();
        var project = new ProjBaseInfo
        {
            Name = "UITEST_列表子服务_" + Guid.NewGuid().ToString("N").Substring(0, 8),
            InstitutionId = TestInstitutionId,
            ReferenceId = TestReferenceId,
            Annual = TestAnnual,
            ServiceTypeId = AuditServiceTypeId,
            SubServiceTypeId = subServiceTypeId,
            TransationGuid = Guid.NewGuid().ToString().ToUpper(),
            CreateTime = DateTime.Now,
            BeginTime = DateTime.Now,
            Status = 0,
        };
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        return project.ProjectId;
    }

    private static void DeleteProject(int projectId)
    {
        using var db = new SageLightDbContext();
        var project = db.ProjBaseInfos.FirstOrDefault(p => p.ProjectId == projectId);
        if (project == null) return;
        db.ProjBaseInfos.Remove(project);
        db.SaveChanges();
    }

    private static ComboBoxEdit Combo(FrameworkElement host, string name)
    {
        var combo = host.FindName(name) as ComboBoxEdit;
        Assert.NotNull(combo);   // 控件不存在时给出清晰断言失败，而不是 NRE
        return combo!;
    }

    private static IList Items(ComboBoxEdit combo) =>
        combo.ItemsSource as IList ?? new ArrayList();

    private static T RunOnSta<T>(Func<T> action)
    {
        Exception? error = null;
        T result = default!;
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
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }

    /// <summary>异步版：动作未完成时 PushFrame 泵消息，LoadData 的续体才有机会跑
    /// （同步版里它永远不会跑，读到的只是加载前的瞬时态）。见 ProjectListPageRightColumnTests。</summary>
    private static T RunOnSta<T>(Func<Task<T>> action)
    {
        Exception? error = null;
        T result = default!;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(dispatcher));
                var task = action();
                var frame = new DispatcherFrame();
                _ = task.ContinueWith(_ => frame.Continue = false, CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                if (!task.IsCompleted) Dispatcher.PushFrame(frame);
                result = task.GetAwaiter().GetResult();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(StaTimeout))
            throw new TimeoutException($"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成");
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }
}
