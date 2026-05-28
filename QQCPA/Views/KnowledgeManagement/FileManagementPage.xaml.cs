using DevExpress.Xpf.Bars;
using QQCPA.Data;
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
    private int _currentFolderId;

    public FileManagementPage()
    {
        InitializeComponent();
        LoadTree();
        LoadData();
    }

    private void LoadTree()
    {
        treeView.Items.Clear();
        var rootItem = new TreeViewItem { Header = "全部文件", Tag = 0, IsExpanded = true };
        treeView.Items.Add(rootItem);

        var folders = _db.SysFileDictionaries
            .OrderBy(f => f.Sort).ThenBy(f => f.Name)
            .ToList();
        var rootFolders = folders.Where(f => f.ParentId == null || f.ParentId == 0).ToList();

        foreach (var folder in rootFolders)
        {
            var item = CreateTreeItem(folder, folders);
            rootItem.Items.Add(item);
        }
    }

    private TreeViewItem CreateTreeItem(SysFileDictionary folder, List<SysFileDictionary> allFolders)
    {
        var item = new TreeViewItem
        {
            Header = folder.Name,
            Tag = folder.FileDictionaryId,
            IsExpanded = false
        };
        var children = allFolders.Where(f => f.ParentId == folder.FileDictionaryId).ToList();
        foreach (var child in children)
            item.Items.Add(CreateTreeItem(child, allFolders));
        return item;
    }

    private void LoadData()
    {
        var query = _db.FileManagements.AsQueryable();
        if (_currentFolderId > 0)
        {
            var folder = _db.SysFileDictionaries.Find(_currentFolderId);
            if (folder != null && !string.IsNullOrEmpty(folder.Path))
                query = query.Where(f => f.Path != null && f.Path.Contains(folder.Path));
            else
                query = query.Where(f => f.Keyword != null && f.Keyword.Contains($"folderId={_currentFolderId}"));
        }
        gridControl.ItemsSource = query.OrderByDescending(f => f.CreateTime).ToList();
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
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "选择文件上传" };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                var folderPath = _currentFolderId > 0
                    ? _db.SysFileDictionaries.Find(_currentFolderId)?.Path ?? "/Knowledge"
                    : "/Knowledge";

                using var stream = System.IO.File.OpenRead(dlg.FileName);
                var fileName = System.IO.Path.GetFileName(dlg.FileName);
                var remotePath = $"{folderPath}/{fileName}";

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

    private void BtnNewFolder_ItemClick(object sender, ItemClickEventArgs e)
    {
        var folderName = Microsoft.VisualBasic.Interaction.InputBox("输入文件夹名称:", "新建文件夹", "新文件夹");
        if (string.IsNullOrWhiteSpace(folderName)) return;

        var parentId = _currentFolderId > 0 ? _currentFolderId : (int?)null;
        var parentPath = parentId != null
            ? _db.SysFileDictionaries.Find(parentId.Value)?.Path ?? ""
            : "";

        var folder = new SysFileDictionary
        {
            Name = folderName,
            FileType = "Folder",
            ParentId = parentId,
            Level = (byte)(parentId == null ? 0 : 1),
            Path = $"{parentPath}/{folderName}",
            Sort = 99,
            CreateTime = DateTime.Now,
            CreateUserId = Helpers.Session.CurrentUser?.UserId
        };
        _db.SysFileDictionaries.Add(folder);
        _db.SaveChanges();
        LoadTree();
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e)
    {
        LoadTree();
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
