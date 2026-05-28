using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Linq;
using System.Windows.Controls;

namespace QQCPA.Views.KnowledgeManagement;

public partial class FileSearchPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public FileSearchPage()
    {
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        gridControl.ItemsSource = _db.FileManagements
            .OrderByDescending(f => f.CreateTime)
            .ToList();
    }

    private void BtnSearch_ItemClick(object sender, ItemClickEventArgs e)
    {
        var query = _db.FileManagements.AsQueryable();

        if (!string.IsNullOrWhiteSpace(TxtFileName.Text))
            query = query.Where(f => f.Name != null && f.Name.Contains(TxtFileName.Text));

        if (!string.IsNullOrWhiteSpace(TxtUploader.Text))
        {
            if (int.TryParse(TxtUploader.Text, out int userId))
                query = query.Where(f => f.CreateUserId == userId);
        }

        if (!string.IsNullOrWhiteSpace(TxtFileType.Text))
            query = query.Where(f => f.FileType != null && f.FileType.Contains(TxtFileType.Text));

        if (DtFrom.DateTime != DateTime.MinValue)
            query = query.Where(f => f.CreateTime >= DtFrom.DateTime);

        if (DtTo.DateTime != DateTime.MinValue)
            query = query.Where(f => f.CreateTime <= DtTo.DateTime.AddDays(1));

        gridControl.ItemsSource = query.OrderByDescending(f => f.CreateTime).ToList();
    }

    private void BtnClear_ItemClick(object sender, ItemClickEventArgs e)
    {
        TxtFileName.Text = "";
        TxtUploader.Text = "";
        TxtFileType.Text = "";
        DtFrom.EditValue = null;
        DtTo.EditValue = null;
        LoadData();
    }

    private void TableView_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var file = gridControl.GetFocusedRow() as FileManagement;
        if (file != null)
        {
            var win = new FileInformationWindow(file.FileId);
            win.ShowDialog();
            LoadData();
        }
    }
}
