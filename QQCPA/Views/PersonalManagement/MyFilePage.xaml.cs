using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.PersonalManagement;

public partial class MyFilePage : UserControl
{
    private readonly SageLightDbContext _db = new();
    private readonly FileService _fs = new();

    public MyFilePage()
    {
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        var userId = Session.CurrentUser?.UserId ?? 0;
        gridControl.ItemsSource = _db.FileManagements
            .Where(f => f.CreateUserId == userId)
            .OrderByDescending(f => f.CreateTime)
            .ToList();
    }

    private void BtnUpload_ItemClick(object sender, ItemClickEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "选择文件上传" };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                using var stream = System.IO.File.OpenRead(dlg.FileName);
                var fileName = System.IO.Path.GetFileName(dlg.FileName);
                var remotePath = $"/MyFiles/{Session.CurrentUser?.UserId}/{fileName}";

                _fs.UploadFileAsync(stream, remotePath).GetAwaiter().GetResult();
                LoadData();
                MessageBox.Show($"文件 {fileName} 上传成功", "提示", MessageBoxButton.OK);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"上传失败: {ex.Message}", "错误", MessageBoxButton.OK);
            }
        }
    }

    private void BtnDownload_ItemClick(object sender, ItemClickEventArgs e)
    {
        var file = gridControl.GetFocusedRow() as FileManagement;
        if (file == null) return;

        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            FileName = file.Name,
            Title = "保存文件"
        };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                _fs.DownloadFileAsync(file.FileId, dlg.FileName).GetAwaiter().GetResult();
                MessageBox.Show("下载成功", "提示", MessageBoxButton.OK);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"下载失败: {ex.Message}", "错误", MessageBoxButton.OK);
            }
        }
    }

    private void BtnDelete_ItemClick(object sender, ItemClickEventArgs e)
    {
        var file = gridControl.GetFocusedRow() as FileManagement;
        if (file == null) return;

        if (MessageBox.Show($"确认删除文件 {file.Name}?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            try
            {
                _fs.DeleteFileAsync(file.FileId).GetAwaiter().GetResult();
                LoadData();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"删除失败: {ex.Message}", "错误", MessageBoxButton.OK);
            }
        }
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => LoadData();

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
