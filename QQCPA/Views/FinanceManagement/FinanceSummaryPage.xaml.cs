using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Services;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.FinanceManagement;

public partial class FinanceSummaryPage : UserControl
{
    // 权限在登录会话内不变：首次算一次并缓存，避免每次 tab 切换都查库。
    private bool _canBatch;
    private bool _canBatchInitialized;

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
        // 子控件（如下拉框）的 SelectionChanged 也会冒泡到这里；只处理本 TabControl 的事件。
        if (!ReferenceEquals(e.OriginalSource, tabControl)) return;
        UpdateProjectToolsState();
    }

    /// <summary>项目 tab 才启用绩效相关按钮；批处理权限仅财务角色可见。</summary>
    public void UpdateProjectToolsState()
    {
        var onProject = tabProject.IsSelected;
        btnPerformanceExport.IsEnabled = onProject;

        if (!_canBatchInitialized)
        {
            _canBatchInitialized = true;
            using var db = new SageLightDbContext();
            _canBatch = PerformanceBatchService.CanUse(db);
        }

        btnPerformanceImport.IsVisible = _canBatch;
        btnPerformanceLog.IsVisible = _canBatch;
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
