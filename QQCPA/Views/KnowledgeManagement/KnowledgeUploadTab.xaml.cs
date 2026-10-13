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
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;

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
        var rootItem = new TreeViewItem
        {
            Header = FolderHeader(FileDictionaryService.RootName),
            Tag = 0,
            IsExpanded = true
        };
        AutomationProperties.SetName(rootItem, FileDictionaryService.RootName);
        treeView.Items.Add(rootItem);
        var folders = _dict.GetAll();
        foreach (var folder in folders.Where(f => f.ParentId == null || f.ParentId == 0))
            rootItem.Items.Add(CreateTreeItem(folder, folders));

        // Items.Clear() 会把 SelectedItem 重置成 null——重建后把选中恢复到当前位置。
        // 刷新/上传文件等路径只调 LoadTree+LoadData，没人恢复选中的话，用户接着点「删除」
        // 时 ResolveDeleteTarget 两个判据全空，只剩「请先选择」（2026-10-13 手测踩过）。
        SelectTreeNode(_currentFolderId);
    }

    private TreeViewItem CreateTreeItem(SysFileDictionary folder, List<SysFileDictionary> allFolders)
    {
        var item = new TreeViewItem
        {
            Header = FolderHeader(folder.Name),
            Tag = folder.FileDictionaryId,
            IsExpanded = false
        };
        // Header 从字符串变成"图标+文字"的 StackPanel 后，UIA 的名字不再天然等于目录名；
        // 显式声明一次，自动化用例照旧按名字找节点。
        AutomationProperties.SetName(item, folder.Name);

        foreach (var child in allFolders.Where(f => f.ParentId == folder.FileDictionaryId))
            item.Items.Add(CreateTreeItem(child, allFolders));
        return item;
    }

    /// <summary>树节点标题：文件夹图标 + 文字（老系统目录树/列表都有文件夹图标）。</summary>
    private static StackPanel FolderHeader(string name) => new()
    {
        Orientation = Orientation.Horizontal,
        Children =
        {
            new Image
            {
                Source = FileIconHelper.FolderIcon(),
                Width = 16,
                Height = 16,
                Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center
            },
            new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center }
        }
    };

    /// <summary>列表 = 当前节点的子节点（文件夹行，排在最前）+ 该目录下的文件。
    ///
    /// 资源管理器式：老系统上传页的浏览列表也是这样把文件夹与文件混在同一个列表里
    /// （老系统 FileManagement.xaml 的 FileList，文件夹靠 UserFile.FileExtension=="folder" 标记），
    /// 双击文件夹下钻、另有「返回」按钮。搜索 Tab 的列表才是纯文件平铺，别混。）
    ///
    /// 文件夹行直接取字典子节点，不是扫物理目录：本系统物理目录名就是节点 ID
    /// （BuildFolderPath 按 ID 拼），字典才是结构本身；老系统那套「扫盘 + 字典补漏」是因为
    /// 它的物理目录由历史上传留下、可能与字典不一致。</summary>
    private void LoadData()
    {
        // 当前节点可能已被删掉（自己删的、或别人删的）——回到根，别停在空目录上
        if (_currentFolderId > 0 && _dict.GetAll().All(f => f.FileDictionaryId != _currentFolderId))
        {
            _currentFolderId = 0;
            SelectTreeNode(0);
        }

        var rows = new List<FileListRow>();
        var allUsers = _db.SysUsers.ToDictionary(u => u.UserId, u => u.Name);

        foreach (var child in _dict.GetChildren(_currentFolderId))
        {
            rows.Add(new FileListRow
            {
                IsFolder = true,
                FolderId = child.FileDictionaryId,
                Name = child.Name,
                FileType = FileDictionaryRules.ColumnTypeLabel(child),
                FileSizeText = "",
                CreateTime = child.CreateTime,   // 可空：库里确有 12 行没有创建时间，留白好过 0001/1/1
                UploaderName = child.CreateUserId is int uid && allUsers.TryGetValue(uid, out var fn)
                    ? fn : "",
                Path = child.Path ?? ""
            });
        }

        var dir = _fs.BuildFolderPath(_currentFolderId);
        var files = _db.FileManagements
            .Where(f => f.Path == dir)
            .OrderByDescending(f => f.CreateTime)
            .ToList();
        rows.AddRange(files.Select(f => new FileListRow
        {
            FileId = f.FileId,
            Name = f.Name,
            FileType = f.FileType,
            FileSize = f.FileSize,
            FileSizeText = FileListRow.FormatSize(f.FileSize),
            CreateTime = f.CreateTime,
            UploaderName = allUsers.TryGetValue(f.CreateUserId, out var n) ? n : f.CreateUserId.ToString(),
            Path = f.Path,
            Keyword = f.Keyword
        }));

        gridControl.ItemsSource = rows;
        RenderBreadcrumb(_dict.BuildBreadcrumb(_currentFolderId));
    }

    /// <summary>把当前位置画成可点击的面包屑：每个祖先段（含根「服务体系」）是 Hyperlink，
    /// 点击跳到那一层；末段（当前所在层）是普通文本。拼接文本与 BuildDisplayPath 一致。</summary>
    private void RenderBreadcrumb(List<(string Name, int FolderId)> segments)
    {
        PathText.Inlines.Clear();
        for (var i = 0; i < segments.Count; i++)
        {
            PathText.Inlines.Add(new Run("/"));
            var (name, id) = segments[i];
            if (i == segments.Count - 1)
            {
                PathText.Inlines.Add(new Run(name) { FontWeight = FontWeights.Bold });
                continue;
            }
            var link = new Hyperlink(new Run(name)) { Tag = id };
            link.Click += (_, _) => NavigateTo(id);
            PathText.Inlines.Add(link);
        }
    }

    private void TreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        // 比一下 ID：NavigateTo 会自己选中树节点（触发本事件）也会自己 LoadData，
        // 不比较就会白查两遍库。
        if (e.NewValue is TreeViewItem item && item.Tag is int folderId && folderId != _currentFolderId)
        {
            _currentFolderId = folderId;
            LoadData();
        }
    }

    /// <summary>下钻/返回共用：切到目标节点，同步左侧树选中与展开，再刷列表。</summary>
    private void NavigateTo(int folderId)
    {
        _currentFolderId = folderId;
        SelectTreeNode(folderId);   // 事件里 ID 相同 → 不重复 LoadData
        LoadData();
    }

    private void BtnUp_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (_currentFolderId <= 0) return;   // 已在树根
        var node = _dict.GetAll().FirstOrDefault(f => f.FileDictionaryId == _currentFolderId);
        NavigateTo(node?.ParentId is int p && p > 0 ? p : 0);
    }

    /// <summary>把左侧树选中到指定节点，并把祖先逐级展开——否则选中的节点藏在折叠的分支里，
    /// 界面上看等于没选。</summary>
    private void SelectTreeNode(int folderId)
    {
        var item = FindTreeItem(treeView.Items, folderId);
        if (item == null) return;
        for (var parent = item.Parent as TreeViewItem; parent != null; parent = parent.Parent as TreeViewItem)
            parent.IsExpanded = true;
        item.IsSelected = true;
    }

    /// <summary>按 Tag（字典节点 ID）在树里找项。树是整棵建好的，与是否展开无关。</summary>
    private static TreeViewItem FindTreeItem(ItemCollection items, int folderId)
    {
        foreach (var obj in items)
        {
            if (obj is not TreeViewItem item) continue;
            if (item.Tag is int id && id == folderId) return item;
            var found = FindTreeItem(item.Items, folderId);
            if (found != null) return found;
        }
        return null;
    }

    // ---------- 上传（spec 2026-10-04 §6.1） ----------

    /// <summary>删除等动作的目标行：优先列表焦点行；列表为空（如新建文件夹后自动下钻进去）
    /// 时回退到树选中节点。必须是 public：本仓没有 InternalsVisibleTo，直测走这里。</summary>
    public FileListRow? ResolveDeleteTarget()
    {
        if (gridControl.GetFocusedRow() is FileListRow row) return row;
        if (treeView.SelectedItem is TreeViewItem item && item.Tag is int id && id > 0)
        {
            var node = _dict.GetAll().FirstOrDefault(f => f.FileDictionaryId == id);
            if (node == null) return null;
            return new FileListRow
            {
                IsFolder = true,
                FolderId = id,
                Name = node.Name,
                FileType = FileDictionaryRules.ColumnTypeLabel(node)
            };
        }
        return null;
    }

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
            await ProgressDialog.RunModalAsync("上传文件", async progress =>
                await UploadFileListAsync(files, progress));
            StatusText.Text = $"上传完成：{files.Count} 个文件";
            LoadTree();
            LoadData();
        }
        catch (Exception ex)
        {
            MessageBox.Show("上传失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>文件上传核心（判存跳过 + 补记录 + 进度上报）。按钮上传与拖放共用。</summary>
    private async Task UploadFileListAsync(List<string> files, ProgressDialog? progress)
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
            progress?.Report(new ProgressState(done, files.Count, Path.GetFileName(file)));
        }
    }

    // ---------- 拖放上传（2026-10-13 用户要求）：文件/文件夹拖到页面即传，落当前目录 ----------

    /// <summary>DragOver 的效果判定。必须是 public：本仓没有 InternalsVisibleTo，直测走这里
    /// （DragEventArgs 的 4 参构造不是 public，测试里合成不了事件参数）。</summary>
    public static DragDropEffects EffectsForDragData(IDataObject data) =>
        data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;

    /// <summary>从拖放数据取路径数组；不是 FileDrop 则为空。同上，public 测试缝。</summary>
    public static IReadOnlyList<string> ExtractDropPaths(IDataObject data) =>
        data.GetData(DataFormats.FileDrop) as string[] ?? Array.Empty<string>();

    private void Tab_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = EffectsForDragData(e.Data);
        e.Handled = true;
    }

    private async void Tab_Drop(object sender, DragEventArgs e)
    {
        var paths = ExtractDropPaths(e.Data);
        if (paths.Count == 0) return;
        e.Handled = true;
        await UploadDroppedItemsAsync(paths);
    }

    /// <summary>拖放上传：文件与文件夹可混合多选，全部落到当前目录（与工具栏上传同一落点）。
    /// public 测试缝（同 ResolveDeleteTarget：无 InternalsVisibleTo）。</summary>
    public async Task UploadDroppedItemsAsync(IReadOnlyList<string> paths)
    {
        var files = paths.Where(p => !Directory.Exists(p)).ToList();
        var folders = paths.Where(Directory.Exists).ToList();
        if (files.Count + folders.Count == 0) return;
        try
        {
            var failures = new List<KnowledgeFolderUploader.Failure>();
            var lastCreatedFolderId = 0;
            await ProgressDialog.RunModalAsync("上传（拖放）", async progress =>
            {
                var done = 0;
                var total = files.Count + folders.Count;
                if (files.Count > 0)
                    await UploadFileListAsync(files, progress);   // 内部按文件粒度上报
                done += files.Count;

                var uploader = new KnowledgeFolderUploader(_db, _fs, _dict, _http);
                foreach (var folder in folders)
                {
                    var name = Path.GetFileName(folder.TrimEnd('\\', '/'));
                    // 文件夹内部按文件粒度上报——大文件夹时进度条才有意义
                    var inner = new Progress<(int Done, int Total)>(p =>
                        progress.Report(new ProgressState(p.Done, p.Total, name)));
                    var result = await uploader.UploadFolderTreeAsync(folder, _currentFolderId, inner);
                    failures.AddRange(result.Failures);
                    var created = _dict.GetChildren(_currentFolderId).FirstOrDefault(f => f.Name == name);
                    if (created != null) lastCreatedFolderId = created.FileDictionaryId;
                    StatusText.Text = $"上传中… {++done}/{total}";
                }
            });

            LoadTree();
            // 拖入了文件夹 → 下钻到最后建的那个（与「上传文件夹」按钮的落点行为一致）
            if (lastCreatedFolderId > 0) NavigateTo(lastCreatedFolderId);
            else LoadData();

            StatusText.Text = $"上传完成：{files.Count} 个文件、{folders.Count} 个文件夹";
            if (failures.Count > 0)
            {
                var lines = failures.Take(10)
                    .Select(f => $"· {Path.GetFileName(f.LocalPath)}：{f.Error}");
                var more = failures.Count > 10 ? $"\n…另有 {failures.Count - 10} 个" : "";
                MessageBox.Show($"有 {failures.Count} 个文件未能上传：\n{string.Join("\n", lines)}{more}",
                    "部分失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("上传失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    internal async Task UploadFolderAsync(string folderPath)
    {
        try
        {
            var uploader = new KnowledgeFolderUploader(_db, _fs, _dict, _http);
            // 模态进度框（2026-10-13 用户要求）：上传文件夹通常文件多、耗时可见。
            // Progress<T> 把回调投回 UI 线程，ProgressDialog.RunModalAsync 的 DispatcherFrame 泵它。
            var result = await ProgressDialog.RunModalAsync("上传文件夹", async dlg =>
            {
                var progress = new Progress<(int Done, int Total)>(p =>
                {
                    StatusText.Text = $"上传中… {p.Done}/{p.Total}";
                    dlg.Report(new ProgressState(p.Done, p.Total));
                });
                // UploadFolderTreeAsync 会先把选中文件夹本身建成目录节点，再把内容传进去；
                // 直接调 UploadAsync 会把内容摊进当前节点（2026-10-08 实测的 bug）。
                return await uploader.UploadFolderTreeAsync(folderPath, _currentFolderId, progress);
            });
            var folderName = Path.GetFileName(folderPath.TrimEnd('\\', '/'));

            LoadTree();
            // 建节点后停在新文件夹里，看得见刚传上去的东西（与「双击文件夹下钻」同一落点）
            var created = _dict.GetChildren(_currentFolderId).FirstOrDefault(f => f.Name == folderName);
            if (created != null) NavigateTo(created.FileDictionaryId);
            else LoadData();

            if (result.Total == 0)
            {
                StatusText.Text = $"已创建文件夹「{folderName}」，其中没有文件";
                return;
            }

            StatusText.Text = result.Success
                ? $"上传完成：{result.Uploaded} 个文件"
                : $"上传完成：成功 {result.Uploaded} 个，失败 {result.Failures.Count} 个";

            // 部分失败要能看见：整批中断改成了逐文件兜底，若只报"完成"会把失败悄悄咽掉
            if (!result.Success)
            {
                var lines = result.Failures.Take(10)
                    .Select(f => $"· {Path.GetFileName(f.LocalPath)}：{f.Error}");
                var more = result.Failures.Count > 10 ? $"\n…另有 {result.Failures.Count - 10} 个" : "";
                MessageBox.Show($"有 {result.Failures.Count} 个文件未能上传：\n{string.Join("\n", lines)}{more}",
                    "部分失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("上传失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ---------- 下载/删除/新建文件夹/刷新（FTP 模式，与 FileManagementPage 同构） ----------

    // 三个工具栏动作都必须是 async void + await：FileService 的方法内部一路 await（EF 查询 +
    // FTP 建连接），且没有 ConfigureAwait(false)，在 UI 线程上 .GetAwaiter().GetResult() 会把
    // 续体投回已被堵死的 Dispatcher —— 硬死锁，界面永久卡住（不是"慢"，只能杀进程）。
    private async void BtnDownload_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not FileListRow row) return;
        var dlg = new Microsoft.Win32.SaveFileDialog { FileName = row.Name, Title = "保存文件" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            await _fs.DownloadFileAsync(row.FileId, dlg.FileName);
            MessageBox.Show("下载成功", "提示", MessageBoxButton.OK);
        }
        catch (Exception ex)
        {
            MessageBox.Show("下载失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void BtnDelete_ItemClick(object sender, ItemClickEventArgs e)
    {
        // 目标 = 列表焦点行，列表为空时回退到树选中节点（新建文件夹后自动下钻进去的场景）
        var row = ResolveDeleteTarget();
        if (row == null)
        {
            MessageBox.Show("请先在列表或目录树中选择要删除的文件或文件夹。", "删除",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (row.IsFolder)
        {
            await DeleteFolderAsync(row);
            return;
        }
        if (MessageBox.Show($"确认删除文件 {row.Name}?", "确认", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            return;
        try
        {
            await _fs.DeleteFileAsync(row.FileId);
            LoadData();
        }
        catch (Exception ex)
        {
            MessageBox.Show("删除失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>删除整个文件夹：字典节点及其子孙 + 各层 File_Management 记录 + FTP 目录，一次删干净。
    ///
    /// 老系统是「删不干净」的：物理目录递归删了，但 File_Management 只删一层直接子文件、
    /// Sys_FileDictionary 只删选中那一个节点（子节点留成孤儿）。这里有意偏离，按用户要求整删。
    ///
    /// 业务字典节点（服务类型/子服务类型）在这里就被拦下——ProjectWindow 的两个下拉读它们。
    /// FileDictionaryService.DeleteFolder 里还有第二道闸门（防别的调用方绕过）。
    /// </summary>
    internal async Task DeleteFolderAsync(FileListRow row)
    {
        var node = _dict.GetAll().FirstOrDefault(f => f.FileDictionaryId == row.FolderId);
        if (node == null) { LoadData(); return; }

        if (FileDictionaryRules.IsBusinessNode(node))
        {
            MessageBox.Show(
                $"「{node.Name}」是业务字典节点（{FileDictionaryRules.ColumnTypeLabel(node)}），不能删除。\n" +
                "项目管理的服务类型/子服务类型下拉读的就是这些节点。",
                "不能删除", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (MessageBox.Show($"确定删除文件夹「{node.Name}」及其中全部内容吗？\n（子文件夹与文件会一起删除）",
                "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        await DeleteFolderConfirmedAsync(row.FolderId);
    }

    /// <summary>用户在确认框点了「是」之后的全部删除逻辑（进度框 + 记录/节点/FTP + 刷新）。
    /// 必须是 public：本仓没有 InternalsVisibleTo，端到端直测从这里开始——
    /// 确认与业务警告是模态 MessageBox，本机没有合成输入点不动（仓内已知限制）。</summary>
    public async Task DeleteFolderConfirmedAsync(int folderId)
    {
        var node = _dict.GetAll().FirstOrDefault(f => f.FileDictionaryId == folderId);
        if (node == null) { LoadData(); return; }
        try
        {
            var selfDir = _fs.BuildFolderPath(node.FileDictionaryId);
            // 物理路径必须在删节点**之前**算好：节点一删，BuildFolderPath 的父链就走不通了
            var dirs = _dict.GetSubtreeIds(node.FileDictionaryId)
                .Select(id => _fs.BuildFolderPath(id)).ToList();

            // 等待框（2026-10-13 用户要求，仅文件夹删除）：FTP 逐目录删除可能慢，
            // 没有反馈会像卡死。单文件删除很快，不弹。
            await ProgressDialog.RunModalAsync("删除文件夹", async progress =>
            {
                progress.Report(new ProgressState(0, dirs.Count));
                // DeleteFolderRecords 按目录段前缀匹配，一次覆盖该目录与其所有子目录
                KnowledgeFileRecords.DeleteFolderRecords(_db, selfDir);
                _dict.DeleteFolder(node.FileDictionaryId);
                var done = 0;
                foreach (var dir in dirs)
                {
                    await _fs.DeleteDirectoryAsync(dir);   // 尽力而为，删不掉不阻断
                    progress.Report(new ProgressState(++done, dirs.Count, dir));
                }
            });

            // 删的可能正是当前所在目录（或其祖先）——退回根，别停在已不存在的节点上
            if (_currentFolderId > 0 && _dict.GetAll().All(f => f.FileDictionaryId != _currentFolderId))
                _currentFolderId = 0;

            LoadTree();
            SelectTreeNode(_currentFolderId);
            LoadData();
        }
        catch (Exception ex)
        {
            MessageBox.Show("删除文件夹失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void BtnNewFolder_ItemClick(object sender, ItemClickEventArgs e)
    {
        var folderName = Microsoft.VisualBasic.Interaction.InputBox("输入文件夹名称:", "新建文件夹", "新文件夹");
        if (string.IsNullOrWhiteSpace(folderName)) return;
        try
        {
            var parentId = _currentFolderId > 0 ? _currentFolderId : (int?)null;
            var newId = _dict.CreateFolder(folderName, parentId);
            await _fs.CreateDirectoryAsync(_fs.BuildFolderPath(newId));
            LoadTree();
            NavigateTo(newId);
        }
        catch (Exception ex)
        {
            MessageBox.Show("新建文件夹失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => Refresh();

    /// <summary>刷新（树 + 列表）。public：本仓没有 InternalsVisibleTo，直测走这里
    /// （验「刷新不丢树选中」，否则删除退化成「请先选择」）。</summary>
    public void Refresh()
    {
        LoadTree();
        LoadData();
    }

    /// <summary>双击：文件夹下钻（资源管理器语义，同老系统 fileBoxDoubleClickHelper_OnDoubleClick 的
    /// `_currentDirectory = Combine(_currentDirectory, uf.FileName)`），文件开信息窗。</summary>
    private void TableView_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not FileListRow row) return;
        if (row.IsFolder)
        {
            NavigateTo(row.FolderId);
            return;
        }
        var win = new FileInformationWindow(row.FileId);
        win.ShowDialog();
        LoadData();
    }
}
