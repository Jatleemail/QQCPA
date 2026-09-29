using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DevExpress.Xpf.Core;
using DevExpress.Xpf.Editors;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// ProjectWindow 基本信息「服务类型 → 子服务类型」级联，外加「工作方式」隐藏。
///
/// 数据事实（实测 sagelightdb，见 database/proj-baseinfo-subservicetype.sql 注释）：
/// Sys_FileDictionary 的 FileType 实际只有一个值 'ServiceSystem'，它是一棵四级树
/// （L1=4、L2=12、L3=102、L4=3，另有 21 行 Level 为空但 ParentID 正常的历史数据）。
/// 项目只用两级：Level 2 = 服务类型（Proj_BaseInfo.ServiceTypeID 全部 20524 行都指这里），
/// Level 3 = 子服务类型；子级按 ParentID 找，那 21 行脏数据才算得进来。
///
/// 触发方式沿用既有直测基建（本机无合成输入，见 ProjectWindowBasicInfoTests 文件头）：
/// RaiseEvent(LoadedEvent) 跑 Window_Loaded，RaiseEvent(ClickEvent) 真实派发 XAML 上挂的处理器。
/// </summary>
[Collection("QQCPA Backend")]
public class ProjectWindowSubServiceTypeTests
{
    /// <summary>夹具项目：id=52987「瑞得时尚…2026审计」，ServiceTypeID=5（审计，Level 2），
    /// 该节点库里有 50 个直接子节点，其中「基本建设工程财务决算审计」(146) 的 Level 字段为空。</summary>
    private const int ProjectId = 52987;
    private const int AuditServiceTypeId = 5;       // 审计（夹具项目的服务类型）
    private const int TaxServiceTypeId = 38;        // 税务（另一个 Level 2 节点，用于验证切换父级）
    private const int FinanceReportSubId = 6;       // 财务报表审计，ParentID=5
    private const int ConstructionAuditSubId = 146; // 基本建设工程财务决算审计，ParentID=5 但 Level 为空
    private const int IncomeTaxReviewSubId = 40;    // 所得税汇算清缴审核，ParentID=38
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);

    public ProjectWindowSubServiceTypeTests() => TestConfigBootstrap.Ensure();

    // ---------- TC-PWSUB-01：服务类型只列 Level 2 ----------

    [Fact(DisplayName = "TC-PWSUB-01 服务类型下拉只含 Level 2 节点，不再把一/三/四级拍平混在一起")]
    public void ServiceTypeCombo_ListsOnlyLevel2()
    {
        var s = RunOnSta(() =>
        {
            var items = Items(Combo(OpenWindow(), "ServiceTypeComboBox")).Cast<SysFileDictionary>().ToList();
            return (count: items.Count,
                allLevel2: items.All(d => d.Level == 2),
                noneRoot: items.All(d => d.ParentId != null),
                hasAudit: items.Any(d => d.FileDictionaryId == AuditServiceTypeId),
                hasTopCategory: items.Any(d => d.Name == "鉴证业务"),
                offending: string.Join(",", items.Where(d => d.Level != 2 || d.ParentId == null)
                    .Take(5).Select(d => $"{d.Name}(L{d.Level}/P{d.ParentId})")));
        });

        Assert.True(s.count > 0, "服务类型下拉不应为空");
        Assert.True(s.allLevel2, $"服务类型只应含 Level 2 节点，混进来的有 [{s.offending}]");
        Assert.True(s.noneRoot, $"服务类型不应含一级节点（ParentID 为空），混进来的有 [{s.offending}]");
        Assert.True(s.hasAudit, "应包含「审计」");
        Assert.False(s.hasTopCategory, "不应包含一级分类「鉴证业务」");
    }

    // ---------- TC-PWSUB-02：子级按 ParentID 级联 ----------

    [Fact(DisplayName = "TC-PWSUB-02 选中「审计」后，子服务类型只列 ParentID=5 的子节点（含 Level 为空的历史数据）")]
    public void SubServiceCombo_CascadesByParentId()
    {
        var s = RunOnSta(() =>
        {
            var window = OpenWindow();
            Combo(window, "ServiceTypeComboBox").EditValue = AuditServiceTypeId;  // 触级联
            var items = Items(Combo(window, "SubServiceTypeComboBox")).Cast<SysFileDictionary>().ToList();

            int expected;
            using (var db = new SageLightDbContext())
                expected = db.SysFileDictionaries.Count(d => d.ParentId == AuditServiceTypeId);

            return (count: items.Count, expected,
                allChildren: items.All(d => d.ParentId == AuditServiceTypeId),
                hasFinanceReport: items.Any(d => d.FileDictionaryId == FinanceReportSubId),
                hasNullLevelChild: items.Any(d => d.FileDictionaryId == ConstructionAuditSubId),
                excludesParent: items.All(d => d.FileDictionaryId != AuditServiceTypeId));
        });

        Assert.True(s.expected > 0, $"夹具前提：库中 ParentID=5 的子节点应非空");
        Assert.Equal(s.expected, s.count);
        Assert.True(s.allChildren, "子服务类型应只含 ParentID=5 的节点");
        Assert.True(s.hasFinanceReport, "应包含「财务报表审计」");
        Assert.True(s.hasNullLevelChild,
            "应包含「基本建设工程财务决算审计」——它的 Level 为空但 ParentID=5，只有按 ParentID 取才不会被埋掉");
        Assert.True(s.excludesParent, "子列表不应含服务类型自身");
    }

    // ---------- TC-PWSUB-03：改父级要清子级 ----------

    [Fact(DisplayName = "TC-PWSUB-03 改选服务类型后，子服务类型清空并换成新父级的子节点")]
    public void ChangingParent_ResetsChildAndReloads()
    {
        var s = RunOnSta(() =>
        {
            var window = OpenWindow();
            Combo(window, "ServiceTypeComboBox").EditValue = AuditServiceTypeId;
            var child = Combo(window, "SubServiceTypeComboBox");
            child.EditValue = FinanceReportSubId;                    // 先选一个子级
            var selectedBefore = child.EditValue;

            Combo(window, "ServiceTypeComboBox").EditValue = TaxServiceTypeId;  // 换父级
            var items = Items(child).Cast<SysFileDictionary>().ToList();
            return (selectedBefore,
                selectedAfter: child.EditValue,
                count: items.Count,
                allChildrenOfTax: items.All(d => d.ParentId == TaxServiceTypeId));
        });

        Assert.Equal(FinanceReportSubId, s.selectedBefore);
        Assert.Null(s.selectedAfter);  // 不清会把「税务 + 财务报表审计」这种跨父级错配存进库
        Assert.True(s.count > 0, "换父级后子列表应重新填上新父级的子节点");
        Assert.True(s.allChildrenOfTax, "子列表应换成 ParentID=38 的节点");
    }

    // ---------- TC-PWSUB-04：父子两级回显 ----------

    [Fact(DisplayName = "TC-PWSUB-04 打开已存子服务类型的项目，父子两级都正确回显")]
    public void OpeningProject_ShowsBothLevels()
    {
        // 本列 2026-09-28 才加，库里 20524 行全是 NULL。先给夹具项目置一条子级（跑完还原），
        // 测的才是真实的 entity→UI 回显，而不是只测了「空值显示成空」。
        WithSubServiceType(ProjectId, ConstructionAuditSubId, () =>
        {
            var s = RunOnSta(() =>
            {
                var window = OpenWindow();
                return (svc: Combo(window, "ServiceTypeComboBox").EditValue as int?,
                    sub: Combo(window, "SubServiceTypeComboBox").EditValue as int?,
                    subItemCount: Items(Combo(window, "SubServiceTypeComboBox")).Count);
            });

            Assert.Equal(AuditServiceTypeId, s.svc);
            Assert.Equal(ConstructionAuditSubId, s.sub);  // Level 为空的那个子级也要能回显
            Assert.True(s.subItemCount > 0, "回显父级时子列表必须先填好，否则子级回显会被空列表吞掉");
        });
    }

    // ---------- TC-PWSUB-05：子级跟随父级的可用状态 ----------

    [Fact(DisplayName = "TC-PWSUB-05 子服务类型的灰显/可用始终跟随服务类型（只读态与编辑态）")]
    public void ChildFollowsParentEnabledState()
    {
        var s = RunOnSta(() =>
        {
            var window = OpenWindow();
            var svc = Combo(window, "ServiceTypeComboBox");
            var sub = Combo(window, "SubServiceTypeComboBox");
            var readOnly = (svc: svc.IsEnabled, sub: sub.IsEnabled);

            ((ButtonBase)window.FindName("ModifyButton"))
                .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            return (readOnly, editing: (svc: svc.IsEnabled, sub: sub.IsEnabled));
        });

        Assert.False(s.readOnly.svc, "窗口打开时服务类型应为只读（灰）");
        Assert.Equal(s.readOnly.svc, s.readOnly.sub);
        Assert.Equal(s.editing.svc, s.editing.sub);
    }

    // ---------- TC-PWSUB-06：报告页「服务子类」不再是空下拉（同根因顺带修复）----------

    [Fact(DisplayName = "TC-PWSUB-06 报告页「服务子类」下拉不再为空，且只列本项目服务类型下的子节点")]
    public void ReportSubServiceCombo_NotEmpty()
    {
        var s = RunOnSta(() =>
        {
            var window = OpenWindow();
            var tabs = (DXTabControl)window.FindName("ProjectTabControl");
            var reportTab = tabs.Items.OfType<DXTabItem>().First(t => t.Header?.ToString() == "报告信息");
            tabs.SelectedItem = reportTab;   // 触发 FilterReportSubServices
            var items = Items(Combo(window, "ReportSubServiceComboBox")).Cast<SysFileDictionary>().ToList();
            return (count: items.Count,
                allChildren: items.All(d => d.ParentId == AuditServiceTypeId),
                hasFinanceReport: items.Any(d => d.FileDictionaryId == FinanceReportSubId));
        });

        Assert.True(s.count > 0,
            "报告页服务子类不应为空——此前按 FileType=='Service' 加载，而该值在库里一行都没有");
        Assert.True(s.allChildren, "应只列当前项目服务类型（审计）下的子节点");
        Assert.True(s.hasFinanceReport, "应包含「财务报表审计」");
    }

    // ---------- TC-PWSUB-07：工作方式已隐藏 ----------

    [Fact(DisplayName = "TC-PWSUB-07 工作方式已隐藏，且所在行塌陷不留空白带")]
    public void WorkMethod_Hidden_AndRowCollapses()
    {
        var s = RunOnSta(() =>
        {
            var window = OpenWindow();
            var combo = (FrameworkElement)window.FindName("WorkMethodComboBox");
            Assert.NotNull(combo);
            var grid = (Grid)combo.Parent;
            var row = Grid.GetRow(combo);
            var label = grid.Children.OfType<TextBlock>().FirstOrDefault(t => t.Text == "工作方式");
            return (comboCollapsed: combo.Visibility == Visibility.Collapsed,
                labelExists: label != null,
                labelCollapsed: label?.Visibility == Visibility.Collapsed,
                row,
                rowAuto: grid.RowDefinitions[row].Height.IsAuto,
                height: grid.RowDefinitions[row].Height.ToString());
        });

        Assert.True(s.comboCollapsed, "工作方式下拉应已 Collapsed");
        Assert.True(s.labelExists && s.labelCollapsed, "工作方式标签应已 Collapsed");
        Assert.True(s.rowAuto, $"工作方式所在第 {s.row} 行应为 Auto 才会塌陷，实际高度 [{s.height}]");
    }

    // ---------- TC-PWSUB-08：落库与往返 ----------

    [Fact(DisplayName = "TC-PWSUB-08 选定的父子两级写回实体、写进库，并以同样的值重新打开")]
    public void EditedPair_PersistsAndRoundTrips()
    {
        var projectId = CreateThrowawayProject();   // ServiceTypeID=5（审计），跑完删掉，不碰夹具项目
        try
        {
            var s = RunOnSta(() =>
            {
                var window = OpenWindow(LoadProject(projectId));
                Combo(window, "ServiceTypeComboBox").EditValue = TaxServiceTypeId;      // 税务
                Combo(window, "SubServiceTypeComboBox").EditValue = IncomeTaxReviewSubId;

                // 1) 表单 → 实体（SaveProject 第一段）
                window.ReadFormIntoProject();
                var onEntity = (svc: window.ProjectForTest.ServiceTypeId,
                    sub: window.ProjectForTest.SubServiceTypeId);

                // 2) 实体 → 库（SaveProject 修改分支）
                using (var db = new SageLightDbContext())
                {
                    window.CopyEditableFields(db.ProjBaseInfos.First(p => p.ProjectId == projectId));
                    db.SaveChanges();
                }

                // 3) 重新打开 → 回显（顺带证明库里确实写进去了）
                var reopened = OpenWindow(LoadProject(projectId));
                return (onEntity,
                    svcShown: Combo(reopened, "ServiceTypeComboBox").EditValue as int?,
                    subShown: Combo(reopened, "SubServiceTypeComboBox").EditValue as int?);
            });

            Assert.Equal(TaxServiceTypeId, s.onEntity.svc);
            Assert.Equal(IncomeTaxReviewSubId, s.onEntity.sub);
            Assert.Equal(TaxServiceTypeId, s.svcShown);
            Assert.Equal(IncomeTaxReviewSubId, s.subShown);
        }
        finally
        {
            DeleteProject(projectId);
        }
    }

    // ---------- 夹具 ----------

    private static ProjectWindow OpenWindow() => OpenWindow(LoadProject());

    private static ProjectWindow OpenWindow(ProjBaseInfo project)
    {
        var window = new ProjectWindow(project);
        window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));  // 跑 Window_Loaded
        return window;
    }

    private static ComboBoxEdit Combo(FrameworkElement window, string name)
    {
        var combo = window.FindName(name) as ComboBoxEdit;
        Assert.NotNull(combo);   // 控件尚不存在时给出清晰断言失败，而不是 NRE
        return combo!;
    }

    private static IList Items(ComboBoxEdit combo) =>
        combo.ItemsSource as IList ?? new ArrayList();

    private static ProjBaseInfo LoadProject() => LoadProject(ProjectId);

    private static ProjBaseInfo LoadProject(int projectId)
    {
        BackendSession.LoginAsTestUser();
        using var db = new SageLightDbContext();
        return db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == projectId);
    }

    /// <summary>建一条用完即删的临时项目（字段取值同 ProjectCrudTests 的既有夹具），
    /// 这样断言「存进库了」不必去改夹具项目、也就没有还原不干净的风险。</summary>
    private static int CreateThrowawayProject()
    {
        BackendSession.LoginAsTestUser();
        using var db = new SageLightDbContext();
        var project = new ProjBaseInfo
        {
            Name = "UITEST_子服务类型_" + Guid.NewGuid().ToString("N").Substring(0, 8),
            InstitutionId = 1,
            ReferenceId = 1,
            Annual = "2022",
            ServiceTypeId = AuditServiceTypeId,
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

    /// <summary>临时给项目置一条子服务类型，跑完无条件还原成 NULL（本列存量数据一律为 NULL）。</summary>
    private static void WithSubServiceType(int projectId, int subId, Action action)
    {
        using (var db = new SageLightDbContext())
        {
            db.ProjBaseInfos.First(p => p.ProjectId == projectId).SubServiceTypeId = subId;
            db.SaveChanges();
        }
        try { action(); }
        finally
        {
            using var db = new SageLightDbContext();
            db.ProjBaseInfos.First(p => p.ProjectId == projectId).SubServiceTypeId = null;
            db.SaveChanges();
        }
    }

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
        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }
}
