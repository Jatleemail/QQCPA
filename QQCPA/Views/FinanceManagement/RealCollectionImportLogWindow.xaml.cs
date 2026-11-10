using DevExpress.Xpf.Grid;
using Microsoft.Win32;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.FinanceManagement;

/// <summary>实收导入日志：上方批次历史、下方选中批次明细；支持本次结果的兜底展示。</summary>
public partial class RealCollectionImportLogWindow : Window
{
    private bool _suppressDetailLoad;
    private readonly RealCollectionImportResult? _fallbackResult;
    private readonly string _fallbackFileName = "";

    public RealCollectionImportLogWindow() : this(null) { }

    public RealCollectionImportLogWindow(int? initialBatchId)
    {
        InitializeComponent();
        LoadBatches(initialBatchId);
    }

    public RealCollectionImportLogWindow(RealCollectionImportResult result, string fileName)
    {
        InitializeComponent();
        _fallbackResult = result;
        _fallbackFileName = fileName;
        BtnRefresh.IsEnabled = false;

        gridBatches.ItemsSource = new[]
        {
            new SysRealCollectionImportBatch
            {
                BatchId = 0,
                CreateTime = DateTime.Now,
                FileName = fileName,
                TotalCount = result.Total,
                SuccessCount = result.Success,
                FailCount = result.Fail
            }
        };
        gridDetails.ItemsSource = result.Rows.Select(r => new SysRealCollectionImportBatchDetail
        {
            Identifier = r.Identifier,
            Title = r.Title,
            Amount = r.Amount,
            DetailCount = r.DetailCount,
            DetailAmount = r.DetailAmount,
            RealCollectionId = r.RealCollectionId,
            IsSuccess = r.IsSuccess,
            Message = r.Message
        }).ToList();
    }

    public void LoadBatches(int? selectBatchId = null)
    {
        var batches = RealCollectionImportLogService.LoadBatches();
        gridBatches.ItemsSource = batches;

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
        try { gridBatches.SelectedItem = target; }
        finally { _suppressDetailLoad = false; }

        gridDetails.ItemsSource = RealCollectionImportLogService.LoadDetails(target.BatchId);
    }

    private void GridBatches_CurrentItemChanged(object sender, CurrentItemChangedEventArgs e)
    {
        if (_suppressDetailLoad || _fallbackResult != null) return;
        gridDetails.ItemsSource = e.NewItem is SysRealCollectionImportBatch batch
            ? RealCollectionImportLogService.LoadDetails(batch.BatchId)
            : null;
    }

    public void DownloadLog()
    {
        var dialog = new SaveFileDialog
        {
            Filter = "Excel Files (*.xlsx)|*.xlsx",
            FileName = _fallbackResult != null
                ? $"实收导入日志_本次_{DateTime.Now:yyyyMMddHHmm}.xlsx"
                : $"实收导入日志_{((gridBatches.SelectedItem as SysRealCollectionImportBatch)?.BatchId ?? 0)}_{DateTime.Now:yyyyMMddHHmm}.xlsx"
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            if (_fallbackResult != null)
            {
                RealCollectionImportLogService.ExportResult(
                    _fallbackResult, _fallbackFileName, dialog.FileName);
            }
            else if (gridBatches.SelectedItem is SysRealCollectionImportBatch batch)
            {
                RealCollectionImportLogService.ExportBatch(batch.BatchId, dialog.FileName);
            }
            else
            {
                MessageBox.Show("请先选择一个批次", "提示");
                return;
            }

            MessageBox.Show("导出成功", "提示");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导出失败：{ex.Message}", "提示");
        }
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e)
        => LoadBatches((gridBatches.SelectedItem as SysRealCollectionImportBatch)?.BatchId);

    private void BtnDownload_Click(object sender, RoutedEventArgs e) => DownloadLog();

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    public IEnumerable BatchItemsForTest => gridBatches.ItemsSource as IEnumerable;

    public IEnumerable DetailItemsForTest => gridDetails.ItemsSource as IEnumerable;

    public SysRealCollectionImportBatch? SelectedBatchForTest
        => gridBatches.SelectedItem as SysRealCollectionImportBatch;
}
