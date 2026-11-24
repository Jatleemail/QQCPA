using DevExpress.Xpf.Bars;
using DevExpress.Xpf.Grid;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Views.KnowledgeManagement;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 「上传」Tab 的界面断言（2026-10-08 改造：工具栏字号+图标、列表/树的文件与文件夹图标）。
///
/// 为什么这么做而不是点界面：DevExpress BarButtonItem 的 ItemClick 无法被 FlaUI/UIA 触发
/// （本仓已知，见 FileMgmtFtpTests 的说明），而且本机没有可用的合成输入。所以这里在进程内的
/// STA 线程上构造真正的 KnowledgeUploadTab，直接检查**控件树**——验的是用户实际看到的那些
/// 属性，不是复刻一份配置。
///
/// 覆盖不了的部分：FontSize 是否真的被 BarItemLink 继承并画出来、图标 PNG 是否好看，
/// 属视觉判断，需要人眼过一遍（工具栏文字渲染不受这些属性断言保证）。
/// 2026-11-24 更正：本机探针实测 BarButtonItem 的 UIA Invoke 可触发 ItemClick（见 2026-11-24
/// 计划「探针结果」节）；本用例保留控件树断言——字号/图标属性检查比驱动点击更直接稳定，
/// 真实点击路径由 L2 COS E2E（CosUiE2EFacts）承担。
/// </summary>
[Collection("QQCPA Backend")]
public class KnowledgeUploadTabUiTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);

    private readonly ITestOutputHelper _out;
    public KnowledgeUploadTabUiTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-KUPLOADUI-01 工具栏：七个按钮都有图标、加大字号")]
    public void Toolbar_HasGlyphsAndFontSize()
    {
        var state = RunOnSta(() =>
        {
            BackendSession.LoginAsTestUser();
            var tab = new KnowledgeUploadTab();
            var bar = FindDescendant<ToolBarControl>(tab)!;
            var items = FindDescendants<BarButtonItem>(bar).ToList();
            return (
                FontSize: bar.FontSize,
                Items: items.Select(i => new
                {
                    Content = i.Content?.ToString(),
                    HasGlyph = i.Glyph != null,
                    Mode = i.BarItemDisplayMode,
                    GlyphSize = i.GlyphSize
                }).ToList()
            );
        });

        _out.WriteLine($"工具栏 FontSize={state.FontSize}");
        foreach (var i in state.Items)
            _out.WriteLine($"  {i.Content}: Glyph={(i.HasGlyph ? "有" : "无")}, 显示模式={i.Mode}, GlyphSize={i.GlyphSize}");

        Assert.Equal(14, state.FontSize);
        Assert.Equal(
            new[] { "返回", "上传文件", "上传文件夹", "下载", "删除", "新建文件夹", "刷新" },
            state.Items.Select(i => i.Content).ToArray());
        Assert.All(state.Items, i => Assert.True(i.HasGlyph, $"{i.Content} 没有图标"));
        Assert.All(state.Items, i => Assert.Equal(BarItemDisplayMode.ContentAndGlyph, i.Mode));
    }

    [Fact(DisplayName = "TC-KUPLOADUI-02 列表：首列是图标列（CellTemplate + 图片），映射同老系统")]
    public void Grid_FirstColumn_ShowsIcon()
    {
        var state = RunOnSta(() =>
        {
            BackendSession.LoginAsTestUser();
            var tab = new KnowledgeUploadTab();
            var grid = FindDescendant<GridControl>(tab)!;
            var columns = grid.Columns.ToList();
            return (
                ColumnCount: columns.Count,
                FirstWidth: columns[0].Width.Value,
                FirstHasHeader: columns[0].Header != null,
                FirstHasCellTemplate: columns[0].CellTemplate != null,
                SecondField: columns[1].FieldName,
                // 图标列在 GridControl 的第一个（视觉顺序 = Columns 顺序）
                FirstField: columns[0].FieldName
            );
        });

        _out.WriteLine($"列数={state.ColumnCount}, 首列宽度={state.FirstWidth}, " +
                       $"首列 FieldName={(state.FirstField ?? "(空)")}, 次列 FieldName={state.SecondField}");

        Assert.True(state.FirstHasCellTemplate, "首列没有 CellTemplate，图标画不出来");
        Assert.True(string.IsNullOrEmpty(state.FirstField), $"图标列不该绑字段，却是 {state.FirstField}");
        Assert.Equal("Name", state.SecondField);             // 文件名紧随其后
        Assert.True(state.FirstWidth <= 60, $"图标列太宽：{state.FirstWidth}");

        // 映射与老系统一致（老系统 IconPathConverter.GetFileIconSource）
        Assert.Equal("folder.png", FileIconHelper.IconFileOfExtension("folder"));
        Assert.Equal("docx.png", FileIconHelper.IconFileOf("年报.docx"));
        Assert.Equal("xlsx.png", FileIconHelper.IconFileOf("a.XLS"));
        Assert.Equal("jpeg.png", FileIconHelper.IconFileOf("照片.JPG"));
        Assert.Equal("accdb.png", FileIconHelper.IconFileOf("库.mdb"));
        Assert.Equal("file.png", FileIconHelper.IconFileOf("未知.zzz"));
        Assert.Equal("file.png", FileIconHelper.IconFileOf("无扩展名"));

        // 图标真能加载出来（pack URI 有效、不是 null）
        Assert.NotNull(FileIconHelper.IconOf("年报.docx"));
        Assert.NotNull(FileIconHelper.FolderIcon());
    }

    [Fact(DisplayName = "TC-KUPLOADUI-03 目录树：节点带文件夹图标，且 UIA 名字仍是目录名")]
    public void Tree_NodeHeader_HasFolderIcon()
    {
        var state = RunOnSta(() =>
        {
            BackendSession.LoginAsTestUser();
            var tab = new KnowledgeUploadTab();
            var tree = (TreeView)tab.FindName("treeView")!;
            var root = (TreeViewItem)tree.Items[0];

            var header = root.Header as StackPanel;
            var image = header?.Children.OfType<Image>().FirstOrDefault();
            var text = header?.Children.OfType<TextBlock>().FirstOrDefault();

            return (
                HeaderIsPanel: header != null,
                HasImage: image?.Source != null,
                ImageIsFolderIcon: image?.Source == FileIconHelper.FolderIcon(),
                Text: text?.Text,
                AutomationName: System.Windows.Automation.AutomationProperties.GetName(root),
                ChildCount: root.Items.Count
            );
        });

        _out.WriteLine($"根节点：文字='{state.Text}', 有图标={state.HasImage}, " +
                       $"UIA名='{state.AutomationName}', 子节点数={state.ChildCount}");

        Assert.True(state.HeaderIsPanel, "树节点 Header 不是「图标+文字」的 StackPanel");
        Assert.True(state.HasImage, "树节点没有图标");
        Assert.True(state.ImageIsFolderIcon, "树节点图标不是 folder.png");
        Assert.Equal("服务体系", state.Text);
        // UIA 名字必须保住：Header 换成 StackPanel 后若不给 AutomationProperties.Name，
        // 自动化用例就再也按名字找不到节点了
        Assert.Equal("服务体系", state.AutomationName);
    }

    [Fact(DisplayName = "TC-KUPLOADUI-04 列表行图标：按文件名给出对应图标")]
    public void FileListRow_IconSource_MatchesFileName()
    {
        Assert.Equal(FileIconHelper.IconOf("年报.docx"), new FileListRow { Name = "年报.docx" }.IconSource);
        Assert.Equal(FileIconHelper.IconOf("照片.png"), new FileListRow { Name = "照片.png" }.IconSource);
        // 超长扩展名的文件（上传那次踩雷的 .dockerignore）也要有图标，不能抛
        Assert.Equal(FileIconHelper.DefaultIconFile, FileIconHelper.IconFileOf(".dockerignore"));
        Assert.NotNull(new FileListRow { Name = ".dockerignore" }.IconSource);
    }

    [Fact(DisplayName = "TC-KUPLOADUI-06 列表里出现文件夹行（folder.png）与当前位置路径行")]
    public void Grid_ShowsFolderRowsAndPath()
    {
        var state = RunOnSta(() =>
        {
            BackendSession.LoginAsTestUser();
            var tab = new KnowledgeUploadTab();
            var grid = FindDescendant<GridControl>(tab)!;
            var path = (TextBlock)tab.FindName("PathText")!;
            var rows = ((System.Collections.IEnumerable)grid.ItemsSource).Cast<FileListRow>().ToList();
            var folders = rows.Where(r => r.IsFolder).ToList();
            return (
                FolderNames: folders.Select(r => r.Name).ToList(),
                FolderLabels: folders.Select(r => r.FileType).ToList(),
                AllFoldersIconed: folders.All(r => r.IconSource == FileIconHelper.FolderIcon()),
                FileRowCount: rows.Count(r => !r.IsFolder),
                // 2026-10-13 起路径行是 Inlines 面包屑，Text 属性不同步，从内容区间取
                Path: new System.Windows.Documents.TextRange(path.ContentStart, path.ContentEnd).Text
            );
        });

        _out.WriteLine($"文件夹行：{string.Join("、", state.FolderNames)}");
        _out.WriteLine($"类型列：{string.Join("、", state.FolderLabels)}；文件行={state.FileRowCount}；路径='{state.Path}'");

        // 服务体系根下的 4 个一级业务大类应当作为文件夹行出现（可双击下钻）
        Assert.Contains("鉴证业务", state.FolderNames);
        Assert.True(state.AllFoldersIconed, "有文件夹行没拿到 folder.png 图标");
        Assert.All(state.FolderLabels, l => Assert.False(string.IsNullOrWhiteSpace(l)));
        Assert.Equal("/服务体系", state.Path);
    }

    [Fact(DisplayName = "TC-KUPLOADUI-07 类型列文案：业务大类/服务类型/子服务类型/文件夹各归各位")]
    public void ColumnTypeLabel_DistinguishesBusinessNodes()
    {
        Assert.Equal("业务大类", FileDictionaryRules.ColumnTypeLabel(
            new SysFileDictionary { Name = "鉴证业务", FileType = "ServiceSystem", Level = 1 }));
        Assert.Equal("服务类型", FileDictionaryRules.ColumnTypeLabel(
            new SysFileDictionary { Name = "验资", FileType = "ServiceSystem", Level = 2 }));
        Assert.Equal("子服务类型", FileDictionaryRules.ColumnTypeLabel(
            new SysFileDictionary { Name = "清算审计", FileType = "ServiceSystem", Level = 3 }));
        // 库里那 21 行 Level 为空但 ParentID 正常指向服务类型的老数据，按子服务类型显示
        Assert.Equal("子服务类型", FileDictionaryRules.ColumnTypeLabel(
            new SysFileDictionary { Name = "基本建设工程财务决算审计", FileType = "ServiceSystem", Level = null }));
        // 用户目录
        Assert.Equal("文件夹", FileDictionaryRules.ColumnTypeLabel(
            new SysFileDictionary { Name = "AnimeProductionStudio", FileType = "Folder", Level = 3 }));

        Assert.True(FileDictionaryRules.IsBusinessNode(
            new SysFileDictionary { FileType = "ServiceSystem" }));
        Assert.False(FileDictionaryRules.IsBusinessNode(
            new SysFileDictionary { FileType = "Folder" }));
    }

    [Fact(DisplayName = "TC-KUPLOADUI-08 文件夹行的图标与文件行分工明确")]
    public void FileListRow_FolderIcon()
    {
        var folder = new FileListRow { Name = "AnimeProductionStudio", IsFolder = true, FolderId = 42 };
        Assert.Equal(FileIconHelper.FolderIcon(), folder.IconSource);
        Assert.Equal(42, folder.FolderId);

        // 文件行照旧按扩展名，IsFolder 默认 false（搜索页/文件管理页只喂文件行，不受影响）
        var file = new FileListRow { Name = "年报.docx" };
        Assert.False(file.IsFolder);
        Assert.Equal(FileIconHelper.IconOf("年报.docx"), file.IconSource);
    }

    [Fact(DisplayName = "TC-KUPLOADUI-05 渲染成图：工具栏与列表（人工核对字号/图标是否真画出来）")]
    public void ToolbarAndGrid_RenderToPng()
    {
        var paths = RunOnSta(() =>
        {
            BackendSession.LoginAsTestUser();
            var tab = new KnowledgeUploadTab();
            tab.Measure(new Size(1000, 600));
            tab.Arrange(new Rect(0, 0, 1000, 600));
            tab.UpdateLayout();

            var bar = FindDescendant<ToolBarControl>(tab)!;
            var grid = FindDescendant<GridControl>(tab)!;

            // 列表灌几行真实文件名 + 文件夹行，让图标列有东西可画（不依赖库里的数据）
            grid.ItemsSource = new List<FileListRow>
            {
                new() { Name = "验资", FileType = "服务类型", IsFolder = true, FolderId = 27 },
                new() { Name = "AnimeProductionStudio", FileType = "文件夹", IsFolder = true, FolderId = 3200 },
                new() { Name = "验资业务约定书.doc", FileType = "doc", FileSizeText = "24 KB" },
                new() { Name = "营业执照.jpg", FileType = "jpg", FileSizeText = "1.2 MB" },
                new() { Name = "报告.pdf", FileType = "pdf", FileSizeText = "512 KB" },
                new() { Name = ".dockerignore", FileType = "dockerigno", FileSizeText = "422 B" },
                new() { Name = "没有扩展名", FileType = "", FileSizeText = "1 B" },
            };
            grid.UpdateLayout();

            return new[] { Render(bar, "toolbar"), Render(grid, "grid") };
        });

        foreach (var p in paths)
        {
            _out.WriteLine("渲染输出：" + p);
            Assert.True(System.IO.File.Exists(p), $"未生成 {p}");
        }
    }

    /// <summary>把控件量好、排好、画成 PNG（不依赖 Application/主题是否初始化）。</summary>
    private static string Render(FrameworkElement element, string tag)
    {
        element.Measure(new Size(1000, 600));
        element.Arrange(new Rect(0, 0, 1000, 600));
        element.UpdateLayout();

        var w = (int)Math.Max(1, Math.Min(1000, element.ActualWidth));
        var h = (int)Math.Max(1, Math.Min(600, element.ActualHeight));
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(element);

        var dir = TestConfig.ArtifactsDir;
        System.IO.Directory.CreateDirectory(dir);
        var file = System.IO.Path.Combine(dir, $"TC-KUPLOADUI-05_{tag}_{DateTime.Now:HHmmss}.png");
        using var stream = System.IO.File.Create(file);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        encoder.Save(stream);
        return file;
    }

    // ---------- 挂具 ----------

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

    /// <summary>逻辑树查找（程序化加入的面板不在 NameScope 里，FindName 查不到）。</summary>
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
