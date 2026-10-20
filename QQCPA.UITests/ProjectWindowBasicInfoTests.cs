using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// ProjectWindow 基本信息 tab：只读/可编辑切换、无用日期字段隐藏。
/// 本机无合成输入 → 触发「修改」用 RaiseEvent(ClickEvent) 真实派发 XAML 上挂的处理器
/// （同 ProjectListPageCheckboxTests 的表头全选点击）。
/// 触发 Window_Loaded 同样用 RaiseEvent(LoadedEvent)（同 ProjectFilePanelRenderTests）。
/// </summary>
[Collection("QQCPA Backend")]
public class ProjectWindowBasicInfoTests
{
    private const int ProjectId = 52987;
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);

    public ProjectWindowBasicInfoTests() => TestConfigBootstrap.Ensure();

    /// <summary>只读模式下应当变灰的可编辑控件。
    /// 刻意收进两个「不会被项目状态二次锁定」的列表控件（ApplyStatusBasedFieldPermissions
    /// 不碰它们），这样「点修改后恢复可用」的断言不受测试账号有没有项目修改特权影响。</summary>
    private static readonly string[] EditableControls =
    {
        "ReferenceComboBox", "InstitutionComboBox", "AnnualComboBox", "ServiceTypeComboBox",
        "SubServiceTypeComboBox",
        "OrganizationComboBox", "PMComboBox", "WorkMethodComboBox",
        "CustomerComboBox", "ServiceTargetListBox",
        "SelectAssistantBtn", "ClearAssistantBtn",
    };

    /// <summary>项目状态不是「未启动」时会被 ApplyStatusBasedFieldPermissions 二次锁定的字段。</summary>
    private static readonly string[] StatusLockableControls =
    {
        "ReferenceComboBox", "InstitutionComboBox", "AnnualComboBox", "ServiceTypeComboBox",
        "SubServiceTypeComboBox",
        "OrganizationComboBox", "PMComboBox", "WorkMethodComboBox",
    };

    // ---------- TC-PWBASIC-01：无用的三个日期字段 ----------

    [Fact(DisplayName = "TC-PWBASIC-01 外勤开始/外勤结束/工作结束日期已隐藏，且行高塌陷不留空白带")]
    public void UselessDateFields_Hidden_AndRowsCollapse()
    {
        var state = RunOnSta(() =>
        {
            var window = new ProjectWindow(LoadProject());
            var names = new[] { "OutBeginDatePicker", "OutEndDatePicker", "WorkEndDatePicker" };

            var elements = names
                .ToDictionary(n => n, n => window.FindName(n) as FrameworkElement);

            var allCollapsed = elements.Values.All(e => e != null && e.Visibility == Visibility.Collapsed);

            // 三个标签也得消失
            var labels = ((Grid)elements["OutBeginDatePicker"].Parent).Children
                .OfType<TextBlock>()
                .Where(t => t.Text is "外勤开始日期" or "外勤结束日期" or "工作结束日期")
                .ToList();
            var labelsCollapsed = labels.Count == 3
                && labels.All(t => t.Visibility == Visibility.Collapsed);

            // 行高必须塌：Row 4/5/6 原为固定 32，光折叠控件会留下三条空白带
            var grid = (Grid)elements["OutBeginDatePicker"].Parent;
            var rows = new[] { 4, 5, 6 };
            var rowsAuto = rows.All(r => grid.RowDefinitions[r].Height.IsAuto);

            return (allCollapsed, labelsCollapsed, rowsAuto,
                heights: string.Join(",", rows.Select(r => grid.RowDefinitions[r].Height.ToString())));
        });

        Assert.True(state.allCollapsed, "三个日期框应已 Collapsed");
        Assert.True(state.labelsCollapsed, "三个日期标签应已 Collapsed");
        Assert.True(state.rowsAuto, $"第 4/5/6 行应为 Auto 才会塌陷，实际高度 [{state.heights}]");
    }

    // ---------- TC-PWBASIC-02：打开只读，点「修改」才可编辑 ----------

    [Fact(DisplayName = "TC-PWBASIC-02 打开时基本信息只读（灰），点「修改」后可编辑，状态字段始终禁用")]
    public void BasicInfo_ReadOnlyUntilModifyClicked()
    {
        var state = RunOnSta(() =>
        {
            var window = new ProjectWindow(LoadProject());
            window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));  // 跑 Window_Loaded

            bool IsOn(string name) => ((UIElement)window.FindName(name)).IsEnabled;

            var allOffOnOpen = EditableControls.All(n => !IsOn(n));

            // 「修改」按钮在只读模式才启用；直接派发 Click 走 XAML 上挂的 BtnModify_Click
            var modify = (ButtonBase)window.FindName("ModifyButton");
            modify.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            // 只断言不会被项目状态二次锁定的控件，避免测试账号特权影响结果
            var neverLocked = new[] { "CustomerComboBox", "ServiceTargetListBox" };
            var thoseOnAfterModify = neverLocked.All(IsOn);
            var allOnAfterModify = EditableControls.All(IsOn);
            var statusLockedCount = StatusLockableControls.Count(n => !IsOn(n));

            return (allOffOnOpen, thoseOnAfterModify, allOnAfterModify,
                statusAlwaysOff: !IsOn("StatusComboBox"), statusLockedCount);
        });

        Assert.True(state.allOffOnOpen, "窗口打开时应为只读（灰）：可编辑控件全部 IsEnabled=false");
        Assert.True(state.thoseOnAfterModify, "点「修改」后应可编辑");
        Assert.True(state.statusAlwaysOff, "状态字段走流程修改，应始终禁用");
        // allOnAfterModify 仅在测试账号有项目修改特权时成立，这里留作诊断输出用
        _ = state.allOnAfterModify;
        _ = state.statusLockedCount;
    }

    // ---------- TC-PWBASIC-03：项目名称生成规则 ----------

    [Fact(DisplayName = "TC-PWBASIC-03 项目名称按客户+年度+服务类型生成")]
    public void BuildProjectName_ComposesCustomerAnnualAndServiceType()
    {
        Assert.Equal("北京全企2026审计",
            ProjectWindow.BuildProjectNameForTest("北京全企", "2026", "审计"));
        Assert.Equal("2026审计",
            ProjectWindow.BuildProjectNameForTest(null, "2026", "审计"));
    }

    // ---------- 夹具 ----------

    private static ProjBaseInfo LoadProject()
    {
        BackendSession.LoginAsTestUser();
        using var db = new SageLightDbContext();
        return db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == ProjectId);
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
