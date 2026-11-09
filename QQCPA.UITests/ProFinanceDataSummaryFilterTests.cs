using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DevExpress.Xpf.Editors;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 项目财务总表搜索面板两处回归：
/// 1) 服务类型/状态下拉的数据源（此前误查 Sys_Dictionary 的 Proj_BaseInfo 行，库中 0 行）；
/// 2) 搜索按钮的布局行（Grid.Row=10 但只定义了 10 行时会被 WPF 钳到第 10 行，和绩效下拉重合）。
/// 均不依赖 QQCPA.exe 进程，归入后端集合串行执行。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class ProFinanceDataSummaryFilterTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);

    [Fact(DisplayName = "TC-PROFIN-FILTER-01 服务类型与状态下拉加载字典数据")]
    public void FilterCombos_Load_Dictionary_Data()
    {
        TestConfigBootstrap.Ensure();

        // 期望值直接取自库：钉住「数据源必须是有数据的那张字典表」，
        // 将来若有人改回空表，这里立刻失败。
        int expectedServiceTypes;
        int expectedStatuses;
        using (var db = new SageLightDbContext())
        {
            expectedServiceTypes = db.SysFileDictionaries
                .Count(d => d.FileType == "ServiceSystem" && d.Level == 2);
            expectedStatuses = db.SysProjectDictionaries
                .Count(d => d.ProjectDictionary == "Status");
        }
        Assert.True(expectedServiceTypes > 0, "库中服务体系二级字典为空，无法验证");
        Assert.True(expectedStatuses > 0, "库中项目状态字典为空，无法验证");

        var observed = RunOnSta(() =>
        {
            var page = new ProFinanceDataSummaryPage();
            var window = new Window
            {
                Width = 1400, Height = 900, ShowActivated = false, Content = page
            };
            window.Show();
            page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

            var cmbService = (ComboBoxEdit)page.FindName("CmbServiceType")!;
            var cmbStatus = (ComboBoxEdit)page.FindName("CmbStatus")!;

            var serviceItems = (cmbService.ItemsSource as System.Collections.IEnumerable)?
                .Cast<object>().ToList() ?? new();
            var statusItems = (cmbStatus.ItemsSource as System.Collections.IEnumerable)?
                .Cast<object>().ToList() ?? new();

            var result = (
                serviceCount: serviceItems.Count,
                serviceFirst: (serviceItems.FirstOrDefault() as SysFileDictionary)?.Name,
                serviceDisplay: cmbService.DisplayMember,
                serviceSelected: cmbService.SelectedIndex,
                statusCount: statusItems.Count,
                statusFirst: (statusItems.FirstOrDefault() as SysProjectDictionary)?.Name,
                statusDisplay: cmbStatus.DisplayMember,
                statusSelected: cmbStatus.SelectedIndex);

            window.Close();
            return result;
        });

        // +1 是首项“全部”
        Assert.Equal(expectedServiceTypes + 1, observed.serviceCount);
        Assert.Equal(expectedStatuses + 1, observed.statusCount);
        Assert.Equal("全部", observed.serviceFirst);
        Assert.Equal("全部", observed.statusFirst);
        Assert.Equal("Name", observed.serviceDisplay);
        Assert.Equal("Name", observed.statusDisplay);
        Assert.Equal(0, observed.serviceSelected);
        Assert.Equal(0, observed.statusSelected);
    }

    [Fact(DisplayName = "TC-PROFIN-LAYOUT-01 搜索按钮在绩效下拉下方且不重合")]
    public void SearchButton_Below_Performance_Combo()
    {
        TestConfigBootstrap.Ensure();

        var observed = RunOnSta(() =>
        {
            var page = new ProFinanceDataSummaryPage();
            var root = (Grid)page.Content;
            var cmb = (FrameworkElement)page.FindName("CmbPerformance")!;
            var btn = (FrameworkElement)page.FindName("BtnSearch")!;
            var panel = (ScrollViewer)page.FindName("SearchPanel")!;
            var column = (ColumnDefinition)page.FindName("SearchColumn")!;

            // 展开面板后直接 Measure/Arrange 宿主 Grid（无需建窗）。
            panel.Visibility = Visibility.Visible;
            column.Width = new GridLength(310);
            root.Measure(new Size(1600, 900));
            root.Arrange(new Rect(0, 0, 1600, 900));

            var innerGrid = (Grid)cmb.Parent;
            var cmbTop = cmb.TransformToAncestor(innerGrid).Transform(new Point(0, 0)).Y;
            var btnTop = btn.TransformToAncestor(innerGrid).Transform(new Point(0, 0)).Y;

            return (row: Grid.GetRow(btn),
                    rows: innerGrid.RowDefinitions.Count,
                    cmbBottom: cmbTop + cmb.ActualHeight,
                    btnTop,
                    btnHeight: btn.ActualHeight);
        });

        Assert.Equal(10, observed.row);
        Assert.True(observed.rows >= 11,
            $"搜索面板 Grid 只有 {observed.rows} 行，Grid.Row=10 会被钳到最后一行");
        Assert.True(observed.btnHeight > 0, "搜索按钮未参与布局（高度为 0）");
        Assert.True(observed.btnTop >= observed.cmbBottom,
            $"搜索按钮顶部 {observed.btnTop:F1} 未落在绩效下拉底部 {observed.cmbBottom:F1} 之下（重合）");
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
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                done.Set();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();

        if (!done.Wait(StaTimeout))
            throw new TimeoutException($"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成");
        if (error != null)
            throw new InvalidOperationException("STA 线程执行失败：" + error.Message, error);
        return result;
    }
}
