using DevExpress.Xpf.Grid;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.KnowledgeManagement;

public class ShareItemVm
{
    public string Icon { get; set; } = "📄";
    public string Name { get; set; } = "";
    public bool IsFolder { get; set; }
    public string SizeText { get; set; } = "";
    public string MtimeText { get; set; } = "";
    public string RelPath { get; set; } = "";
    public long FileSize { get; set; }
}

/// <summary>FileSearchPage「共享」Tab（spec 2026-10-04 §6.2）：/Knowledge/Share 物理目录浏览器。
/// 物理结构原样保留（不建字典节点）；上传/下载走 /api/knowledge/*；删除物理走 FTP、记录同步删。</summary>
public partial class KnowledgeShareTab : UserControl
{
    public const string RootPrefix = "Knowledge/Share";   // 相对知识库 HTTP 根

    private readonly KnowledgeFileService _http = new();
    private readonly FileService _ftp = new();
    private readonly SageLightDbContext _db = new();
    private readonly ObservableCollection<ShareItemVm> _items = new();
    /// <summary>Share 以下的导航段（不含 RootPrefix）。</summary>
    private readonly List<string> _path = new();

    public static string RecordDirFor(string prefix) => "/" + prefix;

    private string CurrentPrefix =>
        _path.Count == 0 ? RootPrefix : RootPrefix + "/" + string.Join("/", _path);

    public KnowledgeShareTab()
    {
        InitializeComponent();
        FileGrid.ItemsSource = _items;
        RenderBreadcrumb();
        _ = RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        try
        {
            var listing = await _http.ListFolderFilesAsync(CurrentPrefix);
            _items.Clear();
            foreach (var e in FolderLevelBuilder.Build(listing.Files, CurrentPrefix))
                _items.Add(new ShareItemVm
                {
                    Name = e.Name,
                    IsFolder = e.IsFolder,
                    Icon = e.IsFolder ? "📁" : "📄",
                    SizeText = SizeText.Format(e.Size),
                    MtimeText = e.Mtime?.ToLocalTime().ToString("MM-dd HH:mm") ?? "",
                    RelPath = e.RelativePath,
                    FileSize = e.Size
                });
            EmptyHint.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowStatus(listing.Truncated ? "文件超过 5 万个，仅显示前 5 万个" : "");
        }
        catch (Exception ex)
        {
            _items.Clear();
            EmptyHint.Visibility = Visibility.Collapsed;
            ShowStatus("文件服务未连接，点击「刷新」重试（" + ex.Message + "）");
        }
    }

    // ---------- 导航 ----------

    private void RenderBreadcrumb()
    {
        Breadcrumb.Children.Clear();
        AddCrumb("共享根", -1);
        for (var i = 0; i < _path.Count; i++)
            AddCrumb(_path[i], i);
        UpBtn.IsEnabled = _path.Count > 0;
    }

    private void AddCrumb(string label, int index)
    {
        if (Breadcrumb.Children.Count > 0)
            Breadcrumb.Children.Add(new TextBlock { Text = " › ", VerticalAlignment = VerticalAlignment.Center });
        var btn = new Button { Content = label, Tag = index, Margin = new Thickness(0, 0, 2, 0) };
        btn.Click += Crumb_Click;
        Breadcrumb.Children.Add(btn);
    }

    private async void Crumb_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not int index) return;
        if (index < 0) _path.Clear();
        else if (index < _path.Count) _path.RemoveRange(index + 1, _path.Count - index - 1);
        RenderBreadcrumb();
        await RefreshAsync();
    }

    private async void UpBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_path.Count == 0) return;
        _path.RemoveAt(_path.Count - 1);
        RenderBreadcrumb();
        await RefreshAsync();
    }

    private async void FileGridView_RowDoubleClick(object sender, RowDoubleClickEventArgs e)
    {
        if (FileGrid.SelectedItem is not ShareItemVm vm) return;
        if (vm.IsFolder)
        {
            _path.Add(vm.Name);
            RenderBreadcrumb();
            await RefreshAsync();
        }
        else
        {
            await DownloadRowAsync(vm);
        }
    }

    // ---------- 上传 ----------

    private async void BtnUploadFile_ItemClick(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "选择文件上传", Multiselect = true };
        if (dlg.ShowDialog() != true) return;
        await UploadFilesAsync(dlg.FileNames.ToList());
    }

    private async void BtnUploadFolder_ItemClick(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "选择要上传的文件夹" };
        if (dlg.ShowDialog() != true) return;
        var files = Directory.EnumerateFiles(dlg.FolderName, "*", SearchOption.AllDirectories).ToList();
        if (files.Count == 0) return;
        var rootName = Path.GetFileName(dlg.FolderName.TrimEnd('\\', '/'));
        var rels = new List<(string Local, string Rel)>();
        foreach (var f in files)
        {
            var relInside = Path.GetRelativePath(dlg.FolderName, f).Replace('\\', '/');
            rels.Add((f, CurrentPrefix + "/" + rootName + "/" + relInside));
        }
        await UploadRelsAsync(rels);
    }

    private async void Panel_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var items = (string[]?)e.Data.GetData(DataFormats.FileDrop) ?? Array.Empty<string>();
        var rels = new List<(string Local, string Rel)>();
        foreach (var p in items)
        {
            if (File.Exists(p))
                rels.Add((p, FolderLevelBuilder.CombineRelative(CurrentPrefix, Path.GetFileName(p))));
            else if (Directory.Exists(p))
                foreach (var f in Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories))
                    rels.Add((f, CurrentPrefix + "/" + Path.GetFileName(p.TrimEnd('\\', '/')) + "/" +
                        Path.GetRelativePath(p, f).Replace('\\', '/')));
        }
        if (rels.Count > 0) await UploadRelsAsync(rels);
    }

    private void Panel_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    internal async Task UploadFilesAsync(List<string> files) =>
        await UploadRelsAsync(files.Select(f =>
            (f, FolderLevelBuilder.CombineRelative(CurrentPrefix, Path.GetFileName(f)))).ToList());

    /// <summary>逐文件 HTTP 上传 + upsert 记录（记录 Path = "/" + 文件所在物理目录）。</summary>
    private async Task UploadRelsAsync(List<(string Local, string Rel)> rels)
    {
        var done = 0;
        try
        {
            foreach (var (local, rel) in rels)
            {
                await _http.UploadFileAsync(rel, local);
                var lastSlash = rel.LastIndexOf('/');
                var dir = RecordDirFor(rel[..lastSlash]);
                KnowledgeFileRecords.UpsertRecord(_db, dir, Path.GetFileName(rel),
                    new FileInfo(local).Length, Helpers.Session.CurrentUser?.UserId ?? 0);
                ShowStatus($"上传中… {++done}/{rels.Count}");
            }
            ShowStatus($"上传完成：{rels.Count} 个文件");
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show("上传失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ---------- 下载/删除 ----------

    private async void BtnDownload_ItemClick(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        if (FileGrid.SelectedItem is not ShareItemVm vm || vm.IsFolder) return;
        await DownloadRowAsync(vm);
    }

    private async Task DownloadRowAsync(ShareItemVm vm)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { FileName = vm.Name, Title = "保存文件" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            // 覆盖保存：不能走 Range 续传（已有文件长度会被当成已下载部分而跳过/拼接损坏）。
            await _http.DownloadToFileAsync(vm.RelPath, dlg.FileName, overwrite: true);
            MessageBox.Show("下载完成", "提示", MessageBoxButton.OK);
        }
        catch (Exception ex)
        {
            MessageBox.Show("下载失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void BtnDelete_ItemClick(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        if (FileGrid.SelectedItem is not ShareItemVm vm) return;
        var kind = vm.IsFolder ? "文件夹（含全部子内容）" : "文件";
        if (MessageBox.Show($"确认删除{kind} \"{vm.Name}\"？", "确认删除",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        try
        {
            if (vm.IsFolder)
            {
                await _ftp.DeleteDirectoryAsync("/" + vm.RelPath);
                KnowledgeFileRecords.DeleteFolderRecords(_db, RecordDirFor(vm.RelPath));
            }
            else
            {
                await _ftp.DeleteFileAsync("/" + vm.RelPath);
                var lastSlash = vm.RelPath.LastIndexOf('/');
                KnowledgeFileRecords.DeleteFileRecord(_db, RecordDirFor(vm.RelPath[..lastSlash]), vm.Name);
            }
            ShowStatus($"已删除 {vm.Name}");
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show("删除失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void BtnRefresh_ItemClick(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e) => await RefreshAsync();

    private void ShowStatus(string text)
    {
        StatusText.Text = text;
        StatusPanel.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }
}
