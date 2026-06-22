using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;

namespace QQCPA.Controls;

/// <summary>
/// 可复用附件面板，移植自老系统 SageLightApplication.Controls.FileBox。
/// 绑定实体 ID + 文件夹根（如 "/Customer/Cust"），实际路径 = root + ownerId。
/// 上传/下载/删除走 FileService（FTP），列表查 FileManagement.Path 前缀。
/// 后续 Contract/SalesChannel 复用本控件。
/// </summary>
public partial class FilePanel : UserControl
{
    private int _ownerId;
    private string _folderRoot = "";
    private readonly FileService _fileService = new();

    public FilePanel()
    {
        InitializeComponent();
    }

    private string FolderPath => $"{_folderRoot}{_ownerId}";

    /// <summary>绑定实体 ID 与文件夹根。实际路径 = folderRoot + ownerId。</summary>
    public void Bind(int ownerId, string folderRoot)
    {
        _ownerId = ownerId;
        _folderRoot = folderRoot;
        Reload();
    }

    /// <summary>
    /// 列出指定文件夹的文件记录。静态：不依赖 UI 实例，公开供后端直测。
    /// </summary>
    public static List<FileManagement> ListFiles(string folderRoot, int ownerId)
    {
        var prefix = $"{folderRoot}{ownerId}";
        using var db = new SageLightDbContext();
        return db.FileManagements
            .Where(f => f.Path != null && f.Path.StartsWith(prefix))
            .OrderByDescending(f => f.CreateTime)
            .ToList();
    }

    private void Reload()
    {
        gridFiles.ItemsSource = ListFiles(_folderRoot, _ownerId);
    }

    private async void BtnUpload_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Multiselect = true };
        if (dlg.ShowDialog() != true) return;
        foreach (var file in dlg.FileNames)
        {
            using var stream = File.OpenRead(file);
            var fileName = Path.GetFileName(file);
            await _fileService.UploadToFolderAsync(stream, FolderPath, fileName, 0);
        }
        Reload();
    }

    private async void BtnDownload_Click(object sender, RoutedEventArgs e)
    {
        if (gridFiles.GetFocusedRow() is not FileManagement file) return;
        var dlg = new SaveFileDialog { FileName = file.Name };
        if (dlg.ShowDialog() != true) return;
        await _fileService.DownloadFileAsync(file.FileId, dlg.FileName);
    }

    private async void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (gridFiles.GetFocusedRow() is not FileManagement file) return;
        if (MessageBox.Show($"确定删除「{file.Name}」？", "确认", MessageBoxButton.YesNo)
            != MessageBoxResult.Yes) return;
        await _fileService.DeleteFileAsync(file.FileId);
        Reload();
    }
}
