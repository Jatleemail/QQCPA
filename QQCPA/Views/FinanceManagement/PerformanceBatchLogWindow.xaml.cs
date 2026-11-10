using DevExpress.Xpf.Grid;
using Microsoft.Win32;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.FinanceManagement;

/// <summary>批处理日志：上方批次历史、下方选中批次明细，可下载明细 Excel。</summary>
public partial class PerformanceBatchLogWindow : Window
{
    // 程序化设置 SelectedItem 期间抑制 CurrentItemChanged，避免同一批次明细加载两次。
    private bool _suppressDetailLoad;

    public PerformanceBatchLogWindow() : this(null) { }

    public PerformanceBatchLogWindow(int? initialBatchId)
    {
        InitializeComponent();
        LoadBatches(initialBatchId);
    }

    public void LoadBatches(int? selectBatchId = null)
    {
        var batches = PerformanceBatchService.LoadBatches();
        gridBatches.ItemsSource = batches;

        // 指定的批次不存在时回落到第一条，而不是清空明细。
        var target = selectBatchId.HasValue
            ? batches.FirstOrDefault(b => b.BatchId == selectBatchId.Value)
            : null;
        target ??= batches.FirstOrDefault();
        if (target == null)
        {
            gridDetails.ItemsSource = null;
            return;
        }

        _suppressDetailLoad = true;
        try
        {
            gridBatches.SelectedItem = target;
        }
        finally
        {
            _suppressDetailLoad = false;
        }

        // 显式加载一次明细：抑制了 CurrentItemChanged 后不能依赖事件。
        gridDetails.ItemsSource = PerformanceBatchService.LoadDetails(target.BatchId);
    }

    private void GridBatches_CurrentItemChanged(object sender, CurrentItemChangedEventArgs e)
    {
        if (_suppressDetailLoad) return;
        gridDetails.ItemsSource = e.NewItem is SysPerformanceBatchLog batch
            ? PerformanceBatchService.LoadDetails(batch.BatchId)
            : null;
    }

    public void DownloadLog()
    {
        var batch = gridBatches.SelectedItem as SysPerformanceBatchLog;
        if (batch == null)
        {
            MessageBox.Show("请先选择一个批次", "提示");
            return;
        }

        var dialog = new SaveFileDialog
        {
            Filter = "Excel Files (*.xlsx)|*.xlsx",
            FileName = $"绩效批处理日志_{batch.BatchId}_{batch.CreateTime:yyyyMMddHHmm}.xlsx"
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            PerformanceBatchService.ExportBatchLog(batch.BatchId, dialog.FileName);
            MessageBox.Show("导出成功", "提示");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导出失败：{ex.Message}", "提示");
        }
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e)
        => LoadBatches((gridBatches.SelectedItem as SysPerformanceBatchLog)?.BatchId);

    private void BtnDownload_Click(object sender, RoutedEventArgs e) => DownloadLog();

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    // ---- 直测钩子 ----
    public IEnumerable BatchItemsForTest => gridBatches.ItemsSource as IEnumerable;
    public IEnumerable DetailItemsForTest => gridDetails.ItemsSource as IEnumerable;
    public SysPerformanceBatchLog SelectedBatchForTest
        => gridBatches.SelectedItem as SysPerformanceBatchLog;
}
