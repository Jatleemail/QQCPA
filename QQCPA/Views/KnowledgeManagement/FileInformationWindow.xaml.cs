using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.KnowledgeManagement;

public partial class FileInformationWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly FileManagement? _file;

    public FileInformationWindow(int fileId)
    {
        InitializeComponent();
        _file = _db.FileManagements.FirstOrDefault(f => f.FileId == fileId);

        if (_file != null)
        {
            TxtFileName.Text = _file.Name;
            TxtFileType.Text = _file.FileType;
            TxtFileSize.Text = FileListRow.FormatSize(_file.FileSize);
            TxtPath.Text = _file.Path ?? _file.FullPath ?? "";
            TxtDescription.Text = "文件说明";
            TxtKeyword.Text = _file.Keyword;

            var uploader = _db.SysUsers.FirstOrDefault(u => u.UserId == _file.CreateUserId);
            TxtUploader.Text = uploader?.Name ?? $"用户ID: {_file.CreateUserId}";
            TxtCreateTime.Text = _file.CreateTime.ToString("yyyy-MM-dd HH:mm:ss");
        }
    }

    private void BtnDownload_Click(object sender, RoutedEventArgs e)
    {
        if (_file == null) return;

        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            FileName = _file.Name,
            Title = "保存文件"
        };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                var fs = new FileService();
                fs.DownloadFileAsync(_file.FileId, dlg.FileName).GetAwaiter().GetResult();
                MessageBox.Show("下载成功", "提示", MessageBoxButton.OK);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"下载失败: {ex.Message}", "错误", MessageBoxButton.OK);
            }
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(Session.CurrentModuleId) && !Session.CanModify(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有修改的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_file != null)
        {
            var file = _db.FileManagements.Find(_file.FileId);
            if (file != null)
            {
                file.Name = TxtFileName.Text;
                file.FileType = TxtFileType.Text;
                file.Keyword = TxtKeyword.Text;
                _db.SaveChanges();
                MessageBox.Show("保存成功", "提示", MessageBoxButton.OK);
                DialogResult = true;
                Close();
            }
        }
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
}
