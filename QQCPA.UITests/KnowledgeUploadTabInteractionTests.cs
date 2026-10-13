using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.KnowledgeManagement;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 「上传」Tab 交互改造（2026-10-13）的四块：
///
/// 1. 面包屑可点击——PathText 由纯文本换成 Hyperlink 段（含根「服务体系」），点击跳转；
/// 2. 上传/删除文件夹的模态进度框 ProgressDialog（无取消、有进度条）；
/// 3. 删除目标解析 ResolveDeleteTarget——列表无焦点行时回退到树选中节点，
///    修复「新建文件夹后停在里面，点删除无任何反应」的静默 no-op；
/// 4. FileDictionaryService.BuildBreadcrumb——给渲染层提供带 ID 的段链（BuildDisplayPath 只有拼好的串）。
///
/// 测试缝说明：本仓无 InternalsVisibleTo，ResolveDeleteTarget 等必须是 public（同各列表页 *ForTest 缝）。
/// 前置：FileServer 在跑（FTP 21），建 FTP 目录那段要真连。
/// 自清理：用例建的字典节点与 FTP 目录在 Dispose / 用例尾部删除。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class KnowledgeUploadTabInteractionTests : IDisposable
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);

    private readonly ITestOutputHelper _out;
    private readonly SageLightDbContext _db = new();
    private readonly FileService _fs = new();
    private readonly FileDictionaryService _dict = new();
    private readonly KnowledgeFileService _http = new();
    private readonly List<int> _createdFolderIds = new();

    public KnowledgeUploadTabInteractionTests(ITestOutputHelper output)
    {
        TestConfigBootstrap.Ensure();
        _out = output;
    }

    public void Dispose()
    {
        // 与 KnowledgeFolderUploadTests 相同的自清理：先算好物理路径再删节点
        foreach (var id in _createdFolderIds.ToList())
        {
            try
            {
                var dirs = _dict.GetSubtreeIds(id).Select(d => _fs.BuildFolderPath(d)).ToList();
                _dict.DeleteFolder(id);
                foreach (var d in dirs)
                    _fs.DeleteDirectoryAsync(d).GetAwaiter().GetResult();
            }
            catch (Exception ex) { _out.WriteLine($"清理节点 {id} 失败：{ex.Message}"); }
        }
    }

    private string UniqueName(string prefix) => $"{prefix}-{Guid.NewGuid().ToString("N")[..8]}";

    /// <summary>建一个两级用户目录链：根 → parent → child，返回两级 ID。</summary>
    private (int Parent, int Child) CreateFolderChain()
    {
        var parent = _dict.CreateFolder(UniqueName("bcA"), null);
        var child = _dict.CreateFolder(UniqueName("bcB"), parent);
        _createdFolderIds.AddRange(new[] { parent, child });
        _fs.CreateDirectoryAsync(_fs.BuildFolderPath(parent)).GetAwaiter().GetResult();
        _fs.CreateDirectoryAsync(_fs.BuildFolderPath(child)).GetAwaiter().GetResult();
        return (parent, child);
    }

    // ---------- TC-KINT-01 BuildBreadcrumb：根到叶的段链（名称 + ID） ----------

    [Fact]
    public void BuildBreadcrumb_ReturnsRootToLeafChainWithIds()
    {
        var (parent, child) = CreateFolderChain();
        var parentName = _dict.GetFolderName(parent);
        var childName = _dict.GetFolderName(child);

        var segments = _dict.BuildBreadcrumb(child);

        _out.WriteLine("段链：" + string.Join(" / ", segments.Select(s => $"{s.Name}#{s.FolderId}")));
        Assert.Equal(3, segments.Count);
        Assert.Equal(("服务体系", 0), (segments[0].Name, segments[0].FolderId));
        Assert.Equal(parent, segments[1].FolderId);
        Assert.Equal(parentName, segments[1].Name);
        Assert.Equal(child, segments[2].FolderId);
        Assert.Equal(childName, segments[2].Name);

        // 根节点（folderId=0）只有根一段
        Assert.Single(_dict.BuildBreadcrumb(0));
    }

    // ---------- TC-KINT-02 面包屑渲染：非末段是 Hyperlink（Tag=folderId），末段是普通文本 ----------

    [Fact]
    public void PathText_RendersClickableBreadcrumb()
    {
        var (parent, child) = CreateFolderChain();
        var parentName = _dict.GetFolderName(parent);
        var childName = _dict.GetFolderName(child);

        var state = RunOnSta(() =>
        {
            BackendSession.LoginAsTestUser();
            var tab = new KnowledgeUploadTab();
            SelectTreeNode(tab, child);
            var path = (TextBlock)tab.FindName("PathText")!;
            var links = path.Inlines.OfType<Hyperlink>().ToList();
            return (
                // TextBlock.Text 属性在用 Inlines 时不同步，必须从内容区间取
                PlainText: new TextRange(path.ContentStart, path.ContentEnd).Text,
                LinkTargets: links.Select(l => l.Tag).ToList(),
                LinkTexts: links.Select(l => new TextRange(l.ContentStart, l.ContentEnd).Text).ToList()
            );
        });

        _out.WriteLine($"PathText.Text='{state.PlainText}'，链接段：{string.Join(",", state.LinkTexts)}");

        // 拼接文本与 BuildDisplayPath 一致（含首尾斜杠语义）
        Assert.Equal($"/服务体系/{parentName}/{childName}", state.PlainText);
        // 根与父级是链接（可点），末段（当前所在层）不是链接
        Assert.Equal(new object[] { 0, parent }, state.LinkTargets.ToArray());
        Assert.Equal(new[] { "服务体系", parentName }, state.LinkTexts.ToArray());
    }

    // ---------- TC-KINT-03 面包屑点击：点父级段跳转到父目录（树选中与路径行同步） ----------

    [Fact]
    public void BreadcrumbLink_Click_NavigatesToFolder()
    {
        var (parent, child) = CreateFolderChain();

        var state = RunOnSta(() =>
        {
            BackendSession.LoginAsTestUser();
            var tab = new KnowledgeUploadTab();
            var tree = (TreeView)tab.FindName("treeView")!;
            SelectTreeNode(tab, child);

            var path = (TextBlock)tab.FindName("PathText")!;
            var link = path.Inlines.OfType<Hyperlink>()
                .Single(h => h.Tag is int t && t == parent);
            link.RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent));

            var selected = (TreeViewItem)tree.SelectedItem;
            return (SelectedTag: (int)selected.Tag,
                PathText: new TextRange(path.ContentStart, path.ContentEnd).Text);
        });

        _out.WriteLine($"点击后：树选中 Tag={state.SelectedTag}，路径='{state.PathText}'");
        Assert.Equal(parent, state.SelectedTag);
        Assert.EndsWith(_dict.GetFolderName(parent), state.PathText);
    }

    // ---------- TC-KINT-04 删除目标解析：列表无焦点行时回退到树选中节点 ----------
    // 场景即用户报的 bug：新建文件夹后自动下钻进去，列表为空 → 点「删除」应删当前文件夹，
    // 而不是静默无反应。

    [Fact]
    public void ResolveDeleteTarget_FallsBackToTreeSelection()
    {
        var (parent, child) = CreateFolderChain();

        var state = RunOnSta(() =>
        {
            BackendSession.LoginAsTestUser();
            var tab = new KnowledgeUploadTab();
            var tree = (TreeView)tab.FindName("treeView")!;
            SelectTreeNode(tab, child);

            var target = tab.ResolveDeleteTarget();
            return (
                HasTarget: target != null,
                IsFolder: target?.IsFolder ?? false,
                FolderId: target?.FolderId ?? 0,
                SelectedTag: ((TreeViewItem)tree.SelectedItem).Tag
            );
        });

        _out.WriteLine($"目标：有={state.HasTarget}, IsFolder={state.IsFolder}, " +
                       $"FolderId={state.FolderId}（树选中={state.SelectedTag}）");
        Assert.True(state.HasTarget, "列表为空时没回退到树选中节点——点删除将无任何反应");
        Assert.True(state.IsFolder);
        Assert.Equal(child, state.FolderId);
    }

    // ---------- TC-KINT-05 ProgressDialog：Report 驱动进度条与文字 ----------

    [Fact]
    public void ProgressDialog_Report_UpdatesBarAndText()
    {
        var state = RunOnSta(() =>
        {
            var dlg = new ProgressDialog { Title = "测试" };
            dlg.Report(new ProgressState(2, 5, "年报.docx"));
            var bar = FindDescendant<System.Windows.Controls.ProgressBar>(dlg)!;
            var texts = FindDescendants<TextBlock>(dlg).Select(t => t.Text).ToList();
            dlg.Report(new ProgressState(5, 5, null));
            return (
                Min: bar.Minimum, Max: bar.Maximum, ValueAfterLast: bar.Value,
                Indeterminate: bar.IsIndeterminate,
                TextsWhenReporting: texts
            );
        });

        _out.WriteLine($"进度条 Min={state.Min} Max={state.Max} Value={state.ValueAfterLast}，" +
                       $"文字=[{string.Join("|", state.TextsWhenReporting)}]");
        Assert.Equal(0, state.Min);
        Assert.Equal(5, state.Max);
        Assert.Equal(5, state.ValueAfterLast);
        Assert.False(state.Indeterminate, "有总数时不该是不确定滚动条");
        Assert.Contains("2/5", state.TextsWhenReporting);
        Assert.Contains("年报.docx", state.TextsWhenReporting);
    }

    // ---------- TC-KINT-06 ProgressDialog.RunModalAsync：完成即关、异常往外抛 ----------

    [Fact]
    public void RunModalAsync_ClosesWhenWorkCompletes_AndPropagatesError()
    {
        var ok = RunOnSta(() =>
        {
            var completed = ProgressDialog.RunModalAsync("上传", async dlg =>
            {
                dlg.Report(new ProgressState(1, 2, "a.txt"));
                await Task.Delay(50);
                dlg.Report(new ProgressState(2, 2, null));
            });
            completed.GetAwaiter().GetResult();   // ShowDialog 泵消息，任务会推进到关窗
            return true;
        });
        Assert.True(ok, "正常工作流没有跑完");

        var thrown = RunOnSta(() =>
        {
            try
            {
                ProgressDialog.RunModalAsync("上传", async _ =>
                {
                    await Task.Delay(30);
                    throw new InvalidOperationException("boom");
                }).GetAwaiter().GetResult();
                return null;
            }
            catch (InvalidOperationException ex) { return ex.Message; }
        });
        Assert.Equal("boom", thrown);
    }

    // ---------- TC-KINT-07 拖放接线：AllowDrop + 效果/路径随 FileDrop 数据变化 ----------

    [Fact]
    public void Drop_Wiring_AllowDropAndEffects()
    {
        var state = RunOnSta(() =>
        {
            BackendSession.LoginAsTestUser();
            var tab = new KnowledgeUploadTab();

            // DragEventArgs 的 4 参构造不是 public，效果判定提取成了静态缝：EffectsForDragData
            var fileData = new System.Windows.DataObject(System.Windows.DataFormats.FileDrop,
                new[] { @"C:\some\a.txt", @"C:\some\dir" });
            var textData = new System.Windows.DataObject(System.Windows.DataFormats.UnicodeText, "文字");
            return (
                AllowDrop: tab.AllowDrop,
                FileDropEffect: KnowledgeUploadTab.EffectsForDragData(fileData),
                TextEffect: KnowledgeUploadTab.EffectsForDragData(textData),
                ExtractedPaths: KnowledgeUploadTab.ExtractDropPaths(fileData).ToArray()
            );
        });

        _out.WriteLine($"AllowDrop={state.AllowDrop}，FileDrop→{state.FileDropEffect}，" +
                       $"Text→{state.TextEffect}，提取路径=[{string.Join(",", state.ExtractedPaths)}]");
        Assert.True(state.AllowDrop, "页面没开 AllowDrop，拖放根本落不下来");
        Assert.Equal(System.Windows.DragDropEffects.Copy, state.FileDropEffect);
        Assert.Equal(System.Windows.DragDropEffects.None, state.TextEffect);
        Assert.Equal(new[] { @"C:\some\a.txt", @"C:\some\dir" }, state.ExtractedPaths);
    }

    // ---------- TC-KINT-08 拖放上传：文件 + 文件夹混合，落到当前目录 ----------
    // 走生产代码本身（与用户从资源管理器拖进来同一入口），真 HTTP/FTP + 真库。

    [Fact]
    public async Task UploadDroppedItemsAsync_UploadsMixedFilesAndFolders()
    {
        // 夹具：1 个文件 + 1 个带子文件的文件夹（唯一命名，自清理）
        var fileName = UniqueName("dropf") + ".docx";
        var folderName = UniqueName("dropdir");
        var innerName = "inner.txt";
        var fixtureDir = Path.Combine(Path.GetTempPath(), "QQCPA_DropUpload",
            Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path.Combine(fixtureDir, folderName));
        await File.WriteAllTextAsync(Path.Combine(fixtureDir, fileName), "drop file body");
        await File.WriteAllTextAsync(Path.Combine(fixtureDir, folderName, innerName), "inner body");

        var rootDir = _fs.BuildFolderPath(0);
        try
        {
            var state = RunOnSta(() =>
            {
                BackendSession.LoginAsTestUser();
                var tab = new KnowledgeUploadTab();
                tab.UploadDroppedItemsAsync(new[] { Path.Combine(fixtureDir, fileName),
                    Path.Combine(fixtureDir, folderName) })
                    .GetAwaiter().GetResult();
                var tree = (TreeView)tab.FindName("treeView")!;
                var selected = (TreeViewItem)tree.SelectedItem;
                return (SelectedTag: (int)selected.Tag,
                    FolderId: _dict.GetChildren(0).First(f => f.Name == folderName).FileDictionaryId);
            });

            _out.WriteLine($"建出的文件夹节点 #{state.FolderId}，上传后树选中 #{state.SelectedTag}");
            Assert.Equal(state.FolderId, state.SelectedTag);   // 落点 = 下钻进新建的文件夹

            // 文件记录：拖入的文件在根目录，文件夹里的子文件在节点目录
            Assert.True(_db.FileManagements.Any(f => f.Path == rootDir && f.Name == fileName),
                "拖入的文件没入库");
            var innerDir = _fs.BuildFolderPath(state.FolderId);
            Assert.True(_db.FileManagements.Any(f => f.Path == innerDir && f.Name == innerName),
                "文件夹里的子文件没入库");

            // 物理字节真落了盘（走 HTTP 通道判存，与上传同一判据）
            var existing = await _http.GetExistingAsync(new[]
            {
                rootDir.TrimStart('/') + "/" + fileName,
                innerDir.TrimStart('/') + "/" + innerName
            });
            Assert.Contains(existing.Existing, s => s.EndsWith("/" + fileName));
            Assert.Contains(existing.Existing, s => s.EndsWith("/" + innerName));
        }
        finally
        {
            // 自清理：两条记录 + 字典节点（Dispose 里按 _createdFolderIds 清节点与 FTP 目录）
            KnowledgeFileRecords.DeleteFileRecord(_db, rootDir, fileName);
            var node = _db.SysFileDictionaries.AsNoTracking()
                .FirstOrDefault(f => f.Name == folderName && (f.ParentId == null || f.ParentId == 0));
            if (node != null)
            {
                KnowledgeFileRecords.DeleteFolderRecords(_db, _fs.BuildFolderPath(node.FileDictionaryId));
                _createdFolderIds.Add(node.FileDictionaryId);
            }
            Directory.Delete(fixtureDir, true);
        }
    }

    // ---------- TC-KINT-09 进度框 Owner 解析：不可见/已关闭的窗口不能当 owner ----------
    // 回归 2026-10-13 手测：删除文件夹弹「无法将 Owner 属性设置为之前未显示的 Window」——
    // Application.MainWindow 指向的是登录后已关闭的 LoginWindow（第一个 Show 的窗口），
    // 不是正在用的 MainWindow。owner 必须从「当前可见」的窗口里挑。

    [Fact]
    public void PickOwnerWindow_SkipsInvisibleWindows()
    {
        var state = RunOnSta(() =>
        {
            var hidden1 = new Window();
            var hidden2 = new Window();

            // 无可见窗口（= 应用里只有已关闭的 LoginWindow 场景）→ 宁可不设 owner 也不能选它
            var noneVisible = ProgressDialog.PickOwnerWindow(new[] { hidden1, hidden2 }) != null;

            // 有可见窗口 → 选它（Show 后用 Dispatcher 泵一拍让 IsVisible 生效）
            var visible = new Window();
            visible.Show();
            Dispatcher.CurrentDispatcher.Invoke(new Action(() => { }),
                System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var picked = ProgressDialog.PickOwnerWindow(new[] { hidden1, visible, hidden2 });
            var visibleIsVisible = visible.IsVisible;
            visible.Close();
            return (NoneVisible: noneVisible, PickedIsVisible: ReferenceEquals(picked, visible),
                VisibleWasVisible: visibleIsVisible);
        });

        _out.WriteLine($"全隐藏→{(state.NoneVisible ? "选中了(错)" : "null(对)")}；" +
                       $"含可见→选中可见窗口={state.PickedIsVisible}(IsVisible={state.VisibleWasVisible})");
        Assert.True(state.VisibleWasVisible, "夹具失败：Show 后窗口仍不可见，用例没测到目标行为");
        Assert.False(state.NoneVisible, "全隐藏时必须返回 null——把不可见窗口交给 Owner setter 就会抛异常");
        Assert.True(state.PickedIsVisible, "有可见窗口时必须选中它");
    }

    // ---------- 挂具 ----------

    /// <summary>选中树节点（展开祖先链再 IsSelected，触发 SelectedItemChanged → LoadData）。</summary>
    private static void SelectTreeNode(KnowledgeUploadTab tab, int folderId)
    {
        var tree = (TreeView)tab.FindName("treeView")!;
        var item = FindTreeItem(tree.Items, folderId)
                   ?? throw new InvalidOperationException($"树里没有节点 {folderId}");
        for (var p = item.Parent as TreeViewItem; p != null; p = p.Parent as TreeViewItem)
            p.IsExpanded = true;
        item.IsSelected = true;
    }

    private static TreeViewItem? FindTreeItem(System.Collections.IEnumerable items, int folderId)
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

    private T RunOnSta<T>(Func<T> action)
    {
        Exception? error = null;
        T result = default!;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
                result = action();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(StaTimeout))
            throw new TimeoutException($"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成");
        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
        => FindDescendants<T>(root).FirstOrDefault();

    private static IEnumerable<T> FindDescendants<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject node) continue;
            if (node is T match) yield return match;
            foreach (var nested in FindDescendants<T>(node))
                yield return nested;
        }
    }
}
