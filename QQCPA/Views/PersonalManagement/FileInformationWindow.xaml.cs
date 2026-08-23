using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.PersonalManagement;

public partial class FileInformationWindow : DXWindow
{
    private readonly FileManagement? _file;
    public FileInformationWindow(int fileId)
    {
        InitializeComponent();
        var db = new SageLightDbContext();
        _file = db.FileManagements.FirstOrDefault(f => f.FileId == fileId);
        if (_file != null)
        {
            TxtFileName.Text = $"文件: {_file.Name}";
            TxtFileSize.Text = $"大小: {Models.FileListRow.FormatSize(_file.FileSize)}";
            TxtUploadTime.Text = $"创建时间: {_file.CreateTime}";
        }
    }

    private async void BtnDownload_Click(object s, RoutedEventArgs e)
    {
        if (_file == null) return;

        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            FileName = _file.Name,
            Title = "保存文件"
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            var fs = new FileService();
            await fs.DownloadFileAsync(_file.FileId, dlg.FileName);
            MessageBox.Show("下载成功", "提示", MessageBoxButton.OK);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"下载失败: {ex.Message}", "错误", MessageBoxButton.OK);
        }
    }

    private void BtnClose_Click(object s, RoutedEventArgs e) => Close();
}
