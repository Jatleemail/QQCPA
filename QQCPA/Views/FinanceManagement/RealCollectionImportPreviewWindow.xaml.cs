using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.FinanceManagement;

/// <summary>导入预览：逐单显示可导入/失败原因，确认后才写入。</summary>
public partial class RealCollectionImportPreviewWindow : Window
{
    public sealed class PreviewRow
    {
        public string Identifier { get; init; } = "";
        public string StatusText { get; init; } = "";
        public string Title { get; init; } = "";
        public decimal? Amount { get; init; }
        public int DetailCount { get; init; }
        public decimal DetailAmount { get; init; }
        public string Message { get; init; } = "";
    }

    private readonly RealCollectionImportPreview _preview;

    public RealCollectionImportPreviewWindow(RealCollectionImportPreview preview)
    {
        InitializeComponent();
        _preview = preview;

        TxtFileErrors.Text = string.Join(Environment.NewLine, preview.FileErrors);
        TxtFileErrors.Visibility = preview.FileErrors.Count == 0
            ? Visibility.Collapsed
            : Visibility.Visible;

        var failed = preview.Groups.Count - preview.ImportableCount;
        TxtSummary.Text =
            $"共 {preview.Groups.Count} 单，可导入 {preview.ImportableCount} 单，失败 {failed} 单";

        gridPreview.ItemsSource = preview.Groups.Select(g => new PreviewRow
        {
            Identifier = g.Identifier,
            StatusText = g.CanImport ? "可导入" : "失败",
            Title = g.Title,
            Amount = g.Amount,
            DetailCount = g.DetailCount,
            DetailAmount = g.DetailAmount,
            Message = g.Message
        }).ToList();

        BtnConfirm.IsEnabled = preview.ImportableCount > 0;
    }

    public RealCollectionImportPreview PreviewForTest => _preview;

    public IReadOnlyList<PreviewRow> RowsForTest
        => (gridPreview.ItemsSource as IEnumerable<PreviewRow>)?.ToList()
           ?? new List<PreviewRow>();

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
