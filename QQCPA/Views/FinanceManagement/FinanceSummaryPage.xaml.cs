using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Services;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.FinanceManagement;

public partial class FinanceSummaryPage : UserControl
{
    public FinanceSummaryPage()
    {
        InitializeComponent();
        Loaded += (_, __) => UpdateProjectToolsState();
    }

    private void BtnRefresh_Click(object s, ItemClickEventArgs e)
    {
        if (tabContract.IsSelected)
            contractPage.LoadData();
        else
            projectPage.LoadData();
    }

    private void BtnExport_Click(object s, ItemClickEventArgs e)
    {
        if (tabContract.IsSelected)
            contractPage.ExportToExcel();
        else
            projectPage.ExportToExcel();
    }

    private void BtnPerformanceExport_Click(object s, ItemClickEventArgs e)
        => projectPage.ExportPerformance();

    private async void BtnPerformanceImport_Click(object s, ItemClickEventArgs e)
        => await projectPage.ImportPerformanceAsync();

    private void BtnPerformanceLog_Click(object s, ItemClickEventArgs e)
        => projectPage.OpenPerformanceBatchLog();

    private void TabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // 不做 OriginalSource 过滤：子控件的选择变化冒泡上来时重算一次也无副作用。
        UpdateProjectToolsState();
    }

    /// <summary>项目 tab 才启用绩效相关按钮；批处理权限仅财务角色可见。</summary>
    public void UpdateProjectToolsState()
    {
        var onProject = tabProject.IsSelected;
        btnPerformanceExport.IsEnabled = onProject;

        using var db = new SageLightDbContext();
        var canBatch = PerformanceBatchService.CanUse(db);
        btnPerformanceImport.IsVisible = canBatch;
        btnPerformanceLog.IsVisible = canBatch;
        btnPerformanceImport.IsEnabled = onProject;
        btnPerformanceLog.IsEnabled = onProject;
    }

    // ---- 直测钩子（本仓无 InternalsVisibleTo） ----
    public BarButtonItem PerformanceExportButtonForTest => btnPerformanceExport;
    public BarButtonItem PerformanceImportButtonForTest => btnPerformanceImport;
    public BarButtonItem PerformanceLogButtonForTest => btnPerformanceLog;
    public TabItem ProjectTabForTest => tabProject;
    public TabItem ContractTabForTest => tabContract;
}
