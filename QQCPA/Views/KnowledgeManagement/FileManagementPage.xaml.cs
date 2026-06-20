using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.KnowledgeManagement;

public partial class FileManagementPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    private readonly FileService _fs = new();
    private readonly FileDictionaryService _dict = new();
    private int _currentFolderId;

    public FileManagementPage()
    {
        InitializeComponent();
        ApplyPermissions();
        LoadTree();
        LoadData();
    }

    /// <summary>按当前模块权限控制工具栏按钮的可见性（对齐老系统下载/上传/修改/删除四项权限）。</summary>
    private void ApplyPermissions()
    {
        var moduleId = Session.CurrentModuleId;
        // CurrentModuleId 为空时（独立窗口打开）默认全部可见，避免误隐藏
        if (string.IsNullOrEmpty(moduleId)) return;

        BtnUpload.IsVisible = Session.CanCreate(moduleId);
        BtnNewFolder.IsVisible = Session.CanCreate(moduleId);
        BtnModify.IsVisible = Session.CanModify(moduleId);
        BtnDelete.IsVisible = Session.CanDelete(moduleId);
        // 下载默认开放（老系统下载对应权限位[0]，此处复用 CanLook）
        BtnDownload.IsVisible = Session.HasPermission(moduleId);
    }

    private void LoadTree()
    {
        treeView.Items.Clear();
        var rootItem = new TreeViewItem { Header = "服务体系", Tag = 0, IsExpanded = true };
        treeView.Items.Add(rootItem);

        var folders = _dict.GetAll();
        var rootFolders = folders.Where(f => f.ParentId == null || f.ParentId == 0).ToList();

        foreach (var folder in rootFolders)
            rootItem.Items.Add(CreateTreeItem(folder, folders));
    }

    private TreeViewItem CreateTreeItem(SysFileDictionary folder, List<SysFileDictionary> allFolders)
    {
        var item = new TreeViewItem
        {
            Header = folder.Name,
            Tag = folder.FileDictionaryId,
            IsExpanded = false
        };
        foreach (var child in allFolders.Where(f => f.ParentId == folder.FileDictionaryId))
            item.Items.Add(CreateTreeItem(child, allFolders));
        return item;
    }

    private void LoadData()
    {
        // 当前目录的 FTP 路径（路径段为 FileDictionaryID 数字），精确匹配，避免列出子目录文件
        var dir = _fs.BuildFolderPath(_currentFolderId);

        var files = _db.FileManagements
            .Where(f => f.Path == dir)
            .OrderByDescending(f => f.CreateTime)
            .ToList();

        // join Sys_User 取上传人姓名
        var userIds = files.Select(f => f.CreateUserId).Distinct().ToList();
        var userMap = _db.SysUsers
            .Where(u => userIds.Contains(u.UserId))
            .ToDictionary(u => u.UserId, u => u.Name);

        gridControl.ItemsSource = files.Select(f => new FileListRow
        {
            FileId = f.FileId,
            Name = f.Name,
            FileType = f.FileType,
            FileSize = f.FileSize,
            FileSizeText = FileListRow.FormatSize(f.FileSize),
            CreateTime = f.CreateTime,
            UploaderName = userMap.TryGetValue(f.CreateUserId, out var n) ? n : f.CreateUserId.ToString(),
            Path = f.Path,
            Keyword = f.Keyword
        }).ToList();
    }

    private void TreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is TreeViewItem item && item.Tag is int folderId)
        {
            _currentFolderId = folderId;
            LoadData();
        }
    }

    private void BtnUpload_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (!string.IsNullOrEmpty(Session.CurrentModuleId) && !Session.CanCreate(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有上传文件的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "选择文件上传" };
        if (dlg.ShowDialog() != true) return;

        try
        {
            var dir = _fs.BuildFolderPath(_currentFolderId);
            var fileName = System.IO.Path.GetFileName(dlg.FileName);

            using var stream = System.IO.File.OpenRead(dlg.FileName);
            var record = _fs.UploadToFolderAsync(stream, dir, fileName, _currentFolderId)
                .GetAwaiter().GetResult();

            LoadData();

            var msg = record.Name == fileName
                ? $"文件 {fileName} 上传成功"
                : $"已存在同名文件，已重命名为 {record.Name} 上传成功";
            MessageBox.Show(msg, "提示", MessageBoxButton.OK);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"上传失败: {ex.Message}", "错误", MessageBoxButton.OK);
        }
    }

    private void BtnDownload_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not FileListRow row) return;

        var dlg = new Microsoft.Win32.SaveFileDialog { FileName = row.Name, Title = "保存文件" };
        if (dlg.ShowDialog() != true) return;

        try
        {
            _fs.DownloadFileAsync(row.FileId, dlg.FileName).GetAwaiter().GetResult();
            MessageBox.Show("下载成功", "提示", MessageBoxButton.OK);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"下载失败: {ex.Message}", "错误", MessageBoxButton.OK);
        }
    }

    private void BtnDelete_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (!string.IsNullOrEmpty(Session.CurrentModuleId) && !Session.CanDelete(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有删除文件的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (gridControl.GetFocusedRow() is not FileListRow row) return;

        if (MessageBox.Show($"确认删除文件 {row.Name}?", "确认", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            return;

        try
        {
            _fs.DeleteFileAsync(row.FileId).GetAwaiter().GetResult();
            LoadData();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"删除失败: {ex.Message}", "错误", MessageBoxButton.OK);
        }
    }

    private void BtnNewFolder_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (!string.IsNullOrEmpty(Session.CurrentModuleId) && !Session.CanCreate(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有新建文件夹的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var folderName = Microsoft.VisualBasic.Interaction.InputBox("输入文件夹名称:", "新建文件夹", "新文件夹");
        if (string.IsNullOrWhiteSpace(folderName)) return;

        try
        {
            var parentId = _currentFolderId > 0 ? _currentFolderId : (int?)null;
            // 先写库拿到 ID（ID 即物理目录名），再建 FTP 目录
            var newId = _dict.CreateFolder(folderName, parentId);
            var newDir = _fs.BuildFolderPath(newId);
            _fs.CreateDirectoryAsync(newDir).GetAwaiter().GetResult();
            LoadTree();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"新建文件夹失败: {ex.Message}", "错误", MessageBoxButton.OK);
        }
    }

    private void BtnModify_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (!string.IsNullOrEmpty(Session.CurrentModuleId) && !Session.CanModify(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有修改的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (gridControl.GetFocusedRow() is not FileListRow row) return;
        var win = new FileInformationWindow(row.FileId);
        win.ShowDialog();
        LoadData();
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e)
    {
        LoadTree();
        LoadData();
    }

    private void TableView_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not FileListRow row) return;
        var win = new FileInformationWindow(row.FileId);
        win.ShowDialog();
        LoadData();
    }
}
