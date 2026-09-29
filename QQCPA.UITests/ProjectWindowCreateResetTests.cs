using System;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DevExpress.Xpf.Core;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Controls;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 「在已有项目窗口里点『新增』」这条路径：原项目的一切痕迹都必须清干净，
/// 窗口回到与「从列表页新增」完全一致的新建态。
///
/// 为什么单独立一个文件：`ProjectWindowBasicInfoTests` 覆盖的是只读/可编辑切换，
/// 本文件覆盖的是**状态转移**（已有项目 → 新建态），两者失败原因不同，混在一起会互相掩盖。
///
/// 触发方式沿用既有直测基建：`RaiseEvent(LoadedEvent)` 跑 `Window_Loaded`，
/// `RaiseEvent(ClickEvent)` 真实派发 XAML 上挂的 `BtnCreate_Click`
/// （本机无合成输入，见 `ProjectWindowBasicInfoTests` 的文件头注释）。
/// </summary>
[Collection("QQCPA Backend")]
public class ProjectWindowCreateResetTests
{
    private const int ProjectId = 52987;
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);

    public ProjectWindowCreateResetTests() => TestConfigBootstrap.Ensure();

    // ---------- TC-PWCREATE-01：点「新增」清空原项目全部痕迹 ----------

    [Fact(DisplayName = "TC-PWCREATE-01 已有项目窗口点「新增」后，摘要栏/流程进度/关联项目/流程明细/右列全部清空")]
    public void CreateFromExistingProject_ClearsPriorProjectEverything()
    {
        var s = RunOnSta(() =>
        {
            BackendSession.LoginAsTestUser();
            ProjBaseInfo project;
            using (var db = new SageLightDbContext())
                project = db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == ProjectId);

            var window = new ProjectWindow(project);
            window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));

            T Find<T>(string name) where T : FrameworkElement => (T)window.FindName(name);

            // 前置：窗口确实是「装着原项目」开的。没有这一步，下面的断言可能只是在
            // 断言一个本来就没被填过的空控件（假绿）。
            var barBefore = Find<FrameworkElement>("ProjectInfoBar").Visibility;
            var nameBefore = Find<TextBlock>("ProjectNameText").Text;
            var titleBefore = window.Title;
            var chatPanelBefore = ((ProjectRightColumn)window.FindName("RightColumn")).ChatPanel.Visibility;

            ((ButtonBase)Find<FrameworkElement>("CreateButton"))
                .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            var right = (ProjectRightColumn)window.FindName("RightColumn");

            return (barBefore, nameBefore, titleBefore, chatPanelBefore,
                title: window.Title,
                barAfter: Find<FrameworkElement>("ProjectInfoBar").Visibility,
                nameAfter: Find<TextBlock>("ProjectNameText").Text,
                numberAfter: Find<TextBlock>("ProjectNumberText").Text,
                statusAfter: Find<TextBlock>("ProjectStatusText").Text,
                flowBorder: Find<FrameworkElement>("FlowProgressBorder").Visibility,
                flowNodeCount: Find<ItemsControl>("FlowProgressItems").Items.Count,
                relatedRows: Find<GridControl>("RelatedProjectGrid").ItemsSource,
                detailRows: Find<GridControl>("FlowDetailGrid").ItemsSource,
                flowName: Find<TextBlock>("FlowNameText").Text,
                flowNodeName: Find<TextBlock>("FlowNodeNameText").Text,
                flowDealUser: Find<TextBlock>("FlowDealUserText").Text,
                chatPanelAfter: right.ChatPanel.Visibility,
                chatTab: right.ChatTabVisibilityForTest,
                chatHint: right.ChatHintTextForTest,
                pendingProjectId: right.CurrentProjectId,
                createButton: Find<FrameworkElement>("CreateButton").Visibility);
        });

        // 前置
        Assert.Equal(Visibility.Visible, s.barBefore);
        Assert.False(string.IsNullOrEmpty(s.nameBefore), "原项目名称应已填进摘要栏");
        Assert.Contains("编辑项目", s.titleBefore);
        Assert.Equal(Visibility.Visible, s.chatPanelBefore);

        // 摘要栏（用户明确点名的「项目信息摘要栏」）
        Assert.Equal(Visibility.Collapsed, s.barAfter);
        Assert.Equal("", s.nameAfter);
        Assert.Equal("", s.numberAfter);
        Assert.Equal("", s.statusAfter);
        Assert.Equal("新增项目", s.title);

        // 流程进度条 + 流程明细（原项目流程数据的两个出口，都要清）
        Assert.Equal(Visibility.Collapsed, s.flowBorder);
        Assert.Equal(0, s.flowNodeCount);
        Assert.Equal("", s.flowName);
        Assert.Equal("", s.flowNodeName);
        Assert.Equal("", s.flowDealUser);

        // 关联项目 / 流程明细两个网格
        Assert.Null(s.relatedRows);
        Assert.Null(s.detailRows);

        // 右列：群聊页签仍在（只折叠内容并提示，spec 2026-09-19B §4.2/§5 第 2 条），
        // 但身份已归还，文件管理回到「未保存」只读态 —— 即「保存后才生效」。
        Assert.Equal(Visibility.Visible, s.chatTab);
        Assert.Equal(Visibility.Collapsed, s.chatPanelAfter);
        Assert.Equal("保存项目后可用", s.chatHint);
        Assert.Equal(0, s.pendingProjectId);

        // 「新增」按钮不得把自己隐藏掉（SetToolbarPermission 里「基本信息 Tab 且非新建态」
        // 会隐藏它，_isNew 复位后该分支不应再命中）
        Assert.Equal(Visibility.Visible, s.createButton);
    }

    // ---------- TC-PWCREATE-02：点「新增」后选中项回到「基本信息」 ----------

    [Fact(DisplayName = "TC-PWCREATE-02 停在「报告信息」Tab 上点「新增」后，选中的 Tab 切回「基本信息」")]
    public void CreateFromNonBasicTab_ReturnsSelectionToBasicInfo()
    {
        var s = RunOnSta(() =>
        {
            BackendSession.LoginAsTestUser();
            ProjBaseInfo project;
            using (var db = new SageLightDbContext())
                project = db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == ProjectId);

            var window = new ProjectWindow(project);
            window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));

            var tabs = (DXTabControl)window.FindName("ProjectTabControl");
            var basicTab = tabs.Items.OfType<DXTabItem>().First(t => t.Header?.ToString() == "基本信息");
            var reportTab = tabs.Items.OfType<DXTabItem>().First(t => t.Header?.ToString() == "报告信息");

            // 前置：确实停在了「报告信息」上。没有这一步，下面可能在断言一个
            // 本来就停在「基本信息」的默认态（假绿）。
            tabs.SelectedItem = reportTab;
            var before = ReferenceEquals(tabs.SelectedItem, reportTab);

            ((ButtonBase)window.FindName("CreateButton"))
                .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            return (before,
                onBasic: ReferenceEquals(tabs.SelectedItem, basicTab),
                actual: ((DXTabItem)tabs.SelectedItem)?.Header?.ToString());
        });

        Assert.True(s.before, "前置：应已停在「报告信息」Tab 上");
        Assert.True(s.onBasic, $"点「新增」后选中项应切回「基本信息」，实际停在「{s.actual}」");
    }

    // ---------- 夹具 ----------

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
