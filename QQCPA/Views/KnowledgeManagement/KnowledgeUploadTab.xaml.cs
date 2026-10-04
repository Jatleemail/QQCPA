using DevExpress.Xpf.Bars;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.KnowledgeManagement;

/// <summary>FileSearchPage「上传」Tab（spec 2026-10-04 §6.1）：字典树 + 文件区。
/// 上传走 /api/knowledge/* 分块通道（大文件续传），下载/删除/新建文件夹沿用 FileManagementPage 的 FTP 模式；
/// 文件夹上传 = 逐级建字典节点（同名复用）+ 文件落节点物理目录。</summary>
public partial class KnowledgeUploadTab : UserControl
{
    private readonly SageLightDbContext _db = new();
    private readonly FileService _fs = new();
    private readonly FileDictionaryService _dict = new();
    private readonly KnowledgeFileService _http = new();
    private int _currentFolderId;

    public KnowledgeUploadTab()
    {
        InitializeComponent();
        LoadTree();
        LoadData();
    }

    // ---------- 树与列表（与 FileManagementPage 同构） ----------

    private void LoadTree()
    {
        treeView.Items.Clear();
        var rootItem = new TreeViewItem { Header = "服务体系", Tag = 0, IsExpanded = true };
        treeView.Items.Add(rootItem);
        var folders = _dict.GetAll();
        foreach (var folder in folders.Where(f => f.ParentId == null || f.ParentId == 0))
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
        var dir = _fs.BuildFolderPath(_currentFolderId);
        var files = _db.FileManagements
            .Where(f => f.Path == dir)
            .OrderByDescending(f => f.CreateTime)
            .ToList();
        var userIds = files.Select(f => f.CreateUserId).Distinct().ToList();
        var userMap = _db.SysUsers.Where(u => userIds.Contains(u.UserId))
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

    // ---------- 上传（spec 2026-10-04 §6.1） ----------

    private async void BtnUploadFile_ItemClick(object sender, ItemClickEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "选择文件上传", Multiselect = true };
        if (dlg.ShowDialog() != true) return;
        await UploadFilesAsync(dlg.FileNames.ToList());
    }

    private async void BtnUploadFolder_ItemClick(object sender, ItemClickEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "选择要上传的文件夹" };
        if (dlg.ShowDialog() != true) return;
        await UploadFolderAsync(dlg.FolderName);
    }

    internal async Task UploadFilesAsync(List<string> files)
    {
        if (files.Count == 0) return;
        try
        {
            var dir = _fs.BuildFolderPath(_currentFolderId);
            var relDir = dir.TrimStart('/');
            var rels = files.Select(f => relDir + "/" + Path.GetFileName(f)).ToList();

            // 判存跳过已传字节；已存在的文件也补记录（治「文件在、记录缺」）
            var existing = await _http.GetExistingAsync(rels);
            var done = 0;
            foreach (var (file, rel) in files.Zip(rels))
            {
                if (!existing.Existing.Contains(rel))
                    await _http.UploadFileAsync(rel, file);
                KnowledgeFileRecords.UpsertRecord(_db, dir, Path.GetFileName(file),
                    new FileInfo(file).Length, Session.CurrentUser?.UserId ?? 0);
                StatusText.Text = $"上传中… {++done}/{files.Count}";
            }
            StatusText.Text = $"上传完成：{files.Count} 个文件";
            LoadTree();
            LoadData();
        }
        catch (Exception ex)
        {
            MessageBox.Show("上传失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    internal async Task UploadFolderAsync(string folderPath)
    {
        var files = Directory.EnumerateFiles(folderPath, "*", SearchOption.AllDirectories).ToList();
        if (files.Count == 0)
        {
            MessageBox.Show("文件夹为空，无可上传文件", "提示", MessageBoxButton.OK);
            return;
        }
        try
        {
            var done = 0;
            foreach (var file in files)
            {
                var relDir = Path.GetRelativePath(folderPath, Path.GetDirectoryName(file)!).Replace('\\', '/');
                var nodeId = relDir == "." ? _currentFolderId : EnsureChildNodes(_currentFolderId, relDir.Split('/'));
                var dir = _fs.BuildFolderPath(nodeId);
                var rel = dir.TrimStart('/') + "/" + Path.GetFileName(file);
                await _http.UploadFileAsync(rel, file);
                KnowledgeFileRecords.UpsertRecord(_db, dir, Path.GetFileName(file),
                    new FileInfo(file).Length, Session.CurrentUser?.UserId ?? 0);
                StatusText.Text = $"上传中… {++done}/{files.Count}";
            }
            StatusText.Text = $"上传完成：{files.Count} 个文件";
            LoadTree();
            LoadData();
        }
        catch (Exception ex)
        {
            MessageBox.Show("上传失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>沿相对段逐级取/建字典节点（同名复用），返回叶节点 ID。
    /// 根查询注意 ParentId 语义：根节点 ParentId 为 null 或 0，两种都要匹配。</summary>
    private int EnsureChildNodes(int rootId, string[] segments)
    {
        var parentId = rootId;
        foreach (var name in segments)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            var existing = _db.SysFileDictionaries.AsNoTracking().FirstOrDefault(f =>
                (f.ParentId == parentId ||
                 (parentId == 0 && (f.ParentId == null || f.ParentId == 0))) &&
                f.Name == name);
            parentId = existing?.FileDictionaryId
                       ?? _dict.CreateFolder(name, parentId == 0 ? (int?)null : parentId);
        }
        return parentId;
    }

    // ---------- 下载/删除/新建文件夹/刷新（FTP 模式，与 FileManagementPage 同构） ----------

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
            MessageBox.Show("下载失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnDelete_ItemClick(object sender, ItemClickEventArgs e)
    {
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
            MessageBox.Show("删除失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnNewFolder_ItemClick(object sender, ItemClickEventArgs e)
    {
        var folderName = Microsoft.VisualBasic.Interaction.InputBox("输入文件夹名称:", "新建文件夹", "新文件夹");
        if (string.IsNullOrWhiteSpace(folderName)) return;
        try
        {
            var parentId = _currentFolderId > 0 ? _currentFolderId : (int?)null;
            var newId = _dict.CreateFolder(folderName, parentId);
            _fs.CreateDirectoryAsync(_fs.BuildFolderPath(newId)).GetAwaiter().GetResult();
            LoadTree();
        }
        catch (Exception ex)
        {
            MessageBox.Show("新建文件夹失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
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
