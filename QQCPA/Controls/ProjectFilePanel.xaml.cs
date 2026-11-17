using Microsoft.Win32;
using Microsoft.EntityFrameworkCore;
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace QQCPA.Controls;

/// <summary>文件面板行的存储域（spec 2026-10-04 §7）：决定下钻用哪个服务、能做什么操作。
/// 历史域已退役——老文件迁移后即管理域一等公民，不再单列。</summary>
public enum FileDomain { Managed, Chat }

/// <summary>面板行条目（刷新即整表重建，无需 INotifyPropertyChanged）。</summary>
public class FilePanelItemVm
{
    public string Icon { get; set; } = "📄";
    public string Name { get; set; } = "";
    public bool IsFolder { get; set; }
    /// <summary>来源标注：聊天行（群聊·发送人）有值。</summary>
    public string SourceLabel { get; set; } = "";
    /// <summary>上传用户：聊天行取发送人。
    /// 管理域为空——服务端只存文件本身，不记录上传人；聊天域下钻层同样为空（spec §7.1 不臆造人名）。</summary>
    public string UploaderName { get; set; } = "";
    public string SizeText { get; set; } = "";
    public string MtimeText { get; set; } = "";
    /// <summary>服务端相对路径（管理文件/文件夹、聊天文件/文件夹）。</summary>
    public string RelativePath { get; set; } = "";
    /// <summary>行的存储域（spec 2026-09-19 §6.1）；默认管理域。</summary>
    public FileDomain Domain { get; set; } = FileDomain.Managed;
    public long FileSize { get; set; }
}

/// <summary>面包屑段（XAML 绑定用，ValueTuple 不能绑定）。</summary>
internal sealed record BreadcrumbSegment(string Label, int Index);

/// <summary>项目文件管理面板（spec 2026-09-16）：双 Tab 文件列表合并 + Explorer 式下钻 + 断点续传。
/// 视图 + 发起：传输编排归 ChatUploadManager / ChatFolderDownloader，面板只画与触发。
/// 订阅 Manager 事件跟随 Loaded/Unloaded 生命周期（先退订再订阅，聊天面板同模式）。</summary>
public partial class ProjectFilePanel : UserControl
{
    private readonly ChatFileService _file;
    private readonly ChatFileService _chatFile;
    /// <summary>文件管理域上传完成后的钉钉提醒器（每轮批量一条）。单参构造时为 null：
    /// 直测不接线也不会炸；生产用无参构造注入真实实例。</summary>
    private readonly DingTalkNotifyService? _dingTalkNotifier;
    private readonly ChatUploadManager _uploads = ChatUploadManager.Instance;
    private readonly ChatFolderDownloader _downloader;
    private readonly ChatFolderDownloader _chatDownloader;
    private readonly ObservableCollection<FilePanelItemVm> _items = new();
    /// <summary>面包屑层级（当前目录相对前缀 = string.Join("/", _path.Select(l => l.Name))）。</summary>
    private readonly List<NavLevel> _path = new();
    private CancellationTokenSource? _downloadCts;
    private CancellationTokenSource? _inlineUploadCts;
    private int _projectId;
    private bool _projectLoaded;
    private Func<bool>? _canManage;
    private bool _renderQueued;
    private bool _refreshQueued;
    private bool _inlineUploading;
    /// <summary>群聊可见性缓存：EnsureMembers 是写库，只在 LoadAsync 算一次（spec 2026-09-19 §6.3）。</summary>
    private bool _canSeeChatRows;
    /// <summary>本项目报告/修改文件夹路径（新命名是编号，历史是“报告信息 # ID”）。LoadAsync 时取一次。</summary>
    private HashSet<string> _reportFolderPaths = new(StringComparer.OrdinalIgnoreCase);
    private int _activeTaskId;

    /// <summary>一层导航：名称 + 所属存储域（spec 2026-09-19 §6.1）。</summary>
    private sealed record NavLevel(string Name, FileDomain Domain);

    /// <summary>限定根目录（相对项目根，如“历史文件/报告信息 # 123”）。设置后只在这棵
    /// 目录树内浏览：面包屑顶层变成该文件夹，返回上级/面包屑都不能越过它。
    /// 空 = 项目根（既有行为，ProjectRightColumn 不变）。须在 <see cref="LoadAsync"/> 前设置。</summary>
    public string? ScopeRoot { get; set; }

    private string NormalizedScopeRoot =>
        (ScopeRoot ?? "").Replace('\\', '/').Trim('/');

    /// <summary>限定根目录的层数；0 = 不限。</summary>
    private int ScopeDepth => NormalizedScopeRoot.Length == 0
        ? 0
        : NormalizedScopeRoot.Split('/', StringSplitOptions.RemoveEmptyEntries).Length;

    public ProjectFilePanel() : this(null, null, DingTalkNotifyService.Create()) { }

    /// <summary>服务可注入：测试把 ChatFileService 指向死端口构造「服务端不可用」场景
    /// （与 ChatUploadManager 同一做法，spec §11.1 T8）。测试不传 notifier → 保持 null。</summary>
    public ProjectFilePanel(ChatFileService? managedService, ChatFileService? chatService,
        DingTalkNotifyService? dingTalkNotifier = null)
    {
        InitializeComponent();
        _dingTalkNotifier = dingTalkNotifier;
        _file = managedService ?? new ChatFileService(null, "projectfiles");
        _chatFile = chatService ?? new ChatFileService(null, "chat");
        _downloader = new ChatFolderDownloader(_file);
        _chatDownloader = new ChatFolderDownloader(_chatFile);
        FileGrid.ItemsSource = _items;
        RenderBreadcrumb();
    }

    /// <summary>编辑权限判定回调（宿主窗口注入；null 或 false → 只读）。spec §4：
    /// CanEditThisProject 同规则固定 003001 子模块，不要求窗口处于编辑模式。</summary>
    public Func<bool>? CanManageResolver
    {
        get => _canManage;
        set { _canManage = value; ApplyPermission(); }
    }

    /// <summary>当前目录相对前缀（各层名称拼接）。同名跨域是合法的：域由栈顶决定，不靠前缀区分。</summary>
    private string CurrentPrefix => string.Join("/", _path.Select(l => l.Name));

    /// <summary>当前项目状态（宿主注入）。报告/修改文件夹的群成员上传用它判断项目是否已结束。</summary>
    public Func<short?>? ProjectStatusResolver { get; set; }

    /// <summary>报告/修改文件夹：群成员可上传；项目 Complete/Finish/Abort 时禁止。
    /// 群成员判定复用 LoadAsync 已算好的 _canSeeChatRows（admin 或模块 003 + 在群成员表）。</summary>
    private bool CanUploadReportFolder =>
        _projectLoaded && _canSeeChatRows && StatusAllowsReportFolderUpload(ProjectStatusResolver?.Invoke());

    private bool CanUploadHereInstance =>
        CanUploadHere(CanManage, CurrentDomain, CanUploadReportFolder,
            IsReportFolderPathInstance(CurrentPrefix));

    /// <summary>当前浏览域的公开只读视图（spec §6.1）。</summary>
    public FileDomain CurrentDomain => _path.Count == 0 ? FileDomain.Managed : _path[^1].Domain;

    /// <summary>当前层清单该找哪个服务：聊天域走 /api/chat/*，其余走 /api/projectfiles/*。</summary>
    private ChatFileService ActiveFile => CurrentDomain == FileDomain.Chat ? _chatFile : _file;

    private bool CanManage => _projectLoaded && _canManage?.Invoke() == true;

    /// <summary>直测锚点：本次 LoadAsync 是否已返回。右列的加载遮罩要钉「两路都落地才收」，
    /// 就得能区分「文件那路已落地」与「还在飞」——状态栏那句话写在 LoadAsync 返回**之前**
    /// （后面还有 RenderUploadArea 等几步），拿它当落地信号会读到偏早的状态（实测如此）。</summary>
    public bool LoadSettledForTest { get; private set; }

    /// <summary>加载项目（窗口打开时调用）。</summary>
    public async Task LoadAsync(int projectId)
    {
        LoadSettledForTest = false;
        _projectId = projectId;
        _projectLoaded = projectId > 0;
        LoadReportFolderPaths(projectId);
        _path.Clear();
        // 限定根：直接从该目录开始，面包屑/返回上级都被夹在它里面
        if (ScopeDepth > 0)
            foreach (var part in NormalizedScopeRoot.Split('/', StringSplitOptions.RemoveEmptyEntries))
                _path.Add(new NavLevel(part, FileDomain.Managed));
        await LoadChatAccessAsync();
        RenderBreadcrumb();
        await RefreshAsync();
        RenderUploadArea();   // 直测路径无 Loaded 事件，这里补渲染；挂进可视树后 Manager 事件接管
        LoadSettledForTest = true;
    }

    /// <summary>重拉当前层清单（保留导航位置）。</summary>
    public async Task RefreshAsync()
    {
        if (!_projectLoaded) return;
        ApplyPermission();
        try
        {
            var listing = await ActiveFile.ListFolderFilesAsync(_projectId, CurrentPrefix);
            _items.Clear();
            // 管理域消费服务端目录项：新建后尚未上传文件的报告/修改文件夹也要显示。
            // 聊天域仍只按文件推导文件夹（聊天文件夹由上传产生，空目录无意义）。
            var dirs = CurrentDomain == FileDomain.Managed
                ? listing.Directories ?? Array.Empty<ChatFolderDirItem>()
                : Array.Empty<ChatFolderDirItem>();
            foreach (var e in FolderLevelBuilder.Build(listing.Files, dirs, CurrentPrefix))
                _items.Add(VmFromEntry(e));
            AddRootLocalRows();
            RenderEmptyHintText();
            EmptyHint.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            // 聊天域常驻只读提示（spec 2026-09-19 §8）：比改面包屑更能说明「上传按钮为何是灰的」
            var hint = listing.Truncated
                ? "文件超过 5 万个，仅显示前 5 万个"
                : CurrentDomain == FileDomain.Chat ? "群聊文件（只读）" : "";
            ShowStatus(hint);
        }
        catch (Exception ex)
        {
            _items.Clear();
            // 聊天行来自本机 DB（不经文件服务），服务停机时仍要显示
            // （spec 2026-09-19 §14 第 1 条 Δ：两个分支都加「本机 DB 行」，停机只清空管理行）
            AddRootLocalRows();
            // 停机分支也要重设文案（spec §8）：此前 try 分支可能已渲染「拖拽上传」的邀请，
            // 而此刻闸门（CanUploadHere → UploadPathsAsync）会拒绝，留着就是邀请一次注定失败的写操作
            RenderEmptyHintText();
            EmptyHint.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowStatus("文件服务未连接，点击「刷新」重试（" + ChatFileErrorText.ToDisplay(ex) + "）");
        }
    }

    /// <summary>权限变化（流程状态/编辑态切换）时只更新按钮，不重拉清单。</summary>
    public void RefreshPermissions() => ApplyPermission();

    /// <summary>项目尚未保存（新建窗口）：面板只读并提示（spec §4）。</summary>
    public void ShowNotSavedHint()
    {
        _projectLoaded = false;
        _items.Clear();
        EmptyHint.Text = "保存项目后可管理文件";
        EmptyHint.Visibility = Visibility.Visible;
        ApplyPermission();
    }

    /// <summary>群聊可见性判定：先幂等补齐成员表再查（spec 2026-09-19 §6.3）。
    /// EnsureMembers 是写库，故只在 LoadAsync 跑一次，RefreshAsync 只读这个缓存布尔。</summary>
    private async Task LoadChatAccessAsync()
    {
        _canSeeChatRows = false;
        if (_projectId <= 0) return;
        try
        {
            using var db = new SageLightDbContext();
            await ProjectChatAccess.EnsureMembersAsync(db, _projectId);
            _canSeeChatRows = ProjectChatAccess.CanAccess(db, _projectId);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"加载群聊文件权限失败: {ex.Message}");
        }
    }

    /// <summary>根层聊天行：每次根层刷新重查 DB（别人刚在群里传的文件点刷新即可见，spec §6.2）。</summary>
    private List<ChatFileRowItem> LoadChatRows()
    {
        try
        {
            using var db = new SageLightDbContext();
            var msgs = db.ProjChatMessages.AsNoTracking()
                .Where(m => m.GroupId == _projectId && (m.MessageType == 1 || m.MessageType == 2))
                .ToList();
            return ProjectChatFiles.LoadRootRows(msgs).ToList();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"加载群聊文件失败: {ex.Message}");
            return new List<ChatFileRowItem>();
        }
    }

    /// <summary>根层独有、且不依赖文件服务的本机 DB 行（聊天行）。
    /// 下钻层只有服务端清单，所以非根层直接返回。</summary>
    private void AddRootLocalRows()
    {
        if (_path.Count != 0) return;
        if (_canSeeChatRows)
            foreach (var c in LoadChatRows())
                _items.Add(VmFromChat(c));
    }

    // ---------- 权限 ----------

    /// <summary>行级规则（公开静态，便于无 UI 直测；spec 2026-10-04 §7）。
    /// 历史域退役后凡选中项即可下载；未选中时 vm 为 null → 保持禁用。</summary>
    public static bool CanDownloadRow(FilePanelItemVm? vm) => vm is not null;

    public static bool CanDeleteRow(FilePanelItemVm? vm, bool canManage) =>
        canManage && vm is { Domain: FileDomain.Managed };

    /// <summary>上传门控：聊天域只读，不允许往聊天根上传（会产生聊天里看不见的孤儿文件）。
    /// 全部写入口共用此谓词（spec §8）：ApplyPermission（按钮）、Panel_DragEnter（拖拽光标）、
    /// UploadPathsAsync（三个入口的公共落点，含防御拖拽旁路）。</summary>
    public static bool CanUploadHere(bool canManage, FileDomain domain) =>
        CanUploadHere(canManage, domain, false, false);

    /// <summary>报告/修改文件夹路径（迁移落点）：历史文件/报告信息 # …、历史文件/报告修改 # …。
    /// 只有这两类路径允许群成员上传，其他项目文件仍看 CanManage。</summary>
    public static bool IsReportFolderPath(string? prefix)
    {
        var p = (prefix ?? "").Replace('\\', '/').Trim('/');
        return p.StartsWith($"{ProjectFileLayout.HistoryRoot}/{ProjectFileLayout.ReportCategoryPrefix}",
                   StringComparison.OrdinalIgnoreCase)
            || p.StartsWith($"{ProjectFileLayout.HistoryRoot}/{ProjectFileLayout.ReportModCategoryPrefix}",
                   StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>新命名（编号）的报告/修改文件夹不在旧前缀里，按本项目已知路径集合匹配。</summary>
    public static bool IsReportFolderPath(string? prefix, IReadOnlyCollection<string> knownPaths)
    {
        var p = (prefix ?? "").Replace('\\', '/').Trim('/');
        if (IsReportFolderPath(p)) return true;
        if (knownPaths == null) return false;
        return knownPaths.Any(k =>
            p.Equals(k, StringComparison.OrdinalIgnoreCase)
            || p.StartsWith(k + "/", StringComparison.OrdinalIgnoreCase));
    }

    private bool IsReportFolderPathInstance(string? prefix) =>
        IsReportFolderPath(prefix, _reportFolderPaths);

    private void LoadReportFolderPaths(int projectId)
    {
        try
        {
            using var db = new SageLightDbContext();
            _reportFolderPaths = ReportFolderNaming.LoadFolderPaths(db, projectId);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"加载报告文件夹名失败: {ex.Message}");
            _reportFolderPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>上传门控的纯函数版本：管理域 +（CanManage 或 报告文件夹且群成员可传）。</summary>
    public static bool CanUploadHere(bool canManage, FileDomain domain,
        bool canUploadReportFolder, bool isReportFolderPath) =>
        domain == FileDomain.Managed && (canManage || (canUploadReportFolder && isReportFolderPath));

    /// <summary>报告文件夹上传的项目状态约束：Complete/Finish/Abort 一律禁止；无项目上下文也禁止。</summary>
    public static bool StatusAllowsReportFolderUpload(short? status)
    {
        if (status == null) return false;
        var ps = DataConfigModel.Instance.ProjectStatus;
        return status != ps.GetValueOrDefault("Complete")?.DatabaseValue
            && status != ps.GetValueOrDefault("Finish")?.DatabaseValue
            && status != ps.GetValueOrDefault("Abort")?.DatabaseValue;
    }

    private void ApplyPermission()
    {
        var can = CanUploadHereInstance;
        UploadFileBtn.IsEnabled = can;
        UploadFolderBtn.IsEnabled = can;
        ApplySelectionPermission();
    }

    private void ApplySelectionPermission()
    {
        var vm = FileGrid.GetFocusedRow() as FilePanelItemVm;
        DownloadBtn.IsEnabled = CanDownloadRow(vm);
        DeleteBtn.IsEnabled = CanDeleteRow(vm, CanManage);
    }

    // ---------- 导航 ----------

    private void RenderBreadcrumb()
    {
        // 限定根生效时，面包屑顶层就是那个文件夹（Tag = 它所在下标），不再出现“项目根”。
        var depth = Math.Min(ScopeDepth, _path.Count);
        var segments = depth == 0
            ? new List<BreadcrumbSegment> { new("项目根", -1) }
            : new List<BreadcrumbSegment> { new(_path[depth - 1].Name, depth - 1) };
        for (var i = depth; i < _path.Count; i++)
            segments.Add(new BreadcrumbSegment(_path[i].Name, i));
        Breadcrumb.ItemsSource = segments;
        UpBtn.IsEnabled = _path.Count > depth;
    }

    /// <summary>直接下钻到指定相对路径（报告/修改文件夹通知与报告页“打开文件夹”用）。
    /// 只接受管理域相对路径；路径不存在时显示空清单，便于先建目录后上传。</summary>
    public async Task NavigateToPathAsync(string relativePath)
    {
        _path.Clear();
        var parts = (relativePath ?? "").Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries);
        // 限定根面板不接受越界路径：外部若传了报告目录之外的位置，落回限定根
        if (ScopeDepth > 0 && !IsWithinScope(parts))
            parts = NormalizedScopeRoot.Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
            _path.Add(new NavLevel(part, FileDomain.Managed));
        RenderBreadcrumb();
        await RefreshAsync();
    }

    /// <summary>目标路径是否位于限定根之内（前缀逐段比较，忽略大小写）。</summary>
    private bool IsWithinScope(string[] parts)
    {
        var scope = NormalizedScopeRoot.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < scope.Length) return false;
        for (var i = 0; i < scope.Length; i++)
            if (!string.Equals(parts[i], scope[i], StringComparison.OrdinalIgnoreCase))
                return false;
        return true;
    }

    /// <summary>下钻一层（双击文件夹行的逻辑，抽为公开方法以便无窗口直测，spec §11.1 T4/T5）。</summary>
    public async Task NavigateIntoAsync(FilePanelItemVm vm)
    {
        if (!vm.IsFolder) return;
        _path.Add(new NavLevel(vm.Name, vm.Domain));   // 子层继承父层域
        RenderBreadcrumb();
        await RefreshAsync();
    }

    /// <summary>返回上级。</summary>
    public async Task GoUpAsync()
    {
        // 限定根那一层是地板：再往上就出了本报告/本目录的范围
        if (_path.Count <= ScopeDepth) return;
        _path.RemoveAt(_path.Count - 1);
        RenderBreadcrumb();
        await RefreshAsync();
    }

    /// <summary>跳回面包屑第 index 段（-1 = 项目根）。限定根生效时最低只能回到限定根那一格。</summary>
    public async Task GoToAsync(int index)
    {
        if (ScopeDepth > 0 && index < ScopeDepth - 1) index = ScopeDepth - 1;
        if (index < 0) _path.Clear();
        else if (index < _path.Count) _path.RemoveRange(index + 1, _path.Count - index - 1);
        RenderBreadcrumb();
        await RefreshAsync();
    }

    private void UpBtn_Click(object sender, RoutedEventArgs e) => _ = GoUpAsync();

    private void BreadcrumbSegment_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not int index) return;
        _ = GoToAsync(index);
    }

    private void FileGrid_SelectionChanged(object sender, RoutedEventArgs e) => ApplySelectionPermission();

    private void FileGridView_RowDoubleClick(object sender, DevExpress.Xpf.Grid.RowDoubleClickEventArgs e)
    {
        if (FileGrid.SelectedItem is not FilePanelItemVm vm) return;
        if (vm.IsFolder)
        {
            _ = NavigateIntoAsync(vm);
        }
        else
        {
            _ = DownloadSingleAsync(vm);   // 管理与聊天都走单文件下载，内部按行的域选服务
        }
    }

    private void RefreshBtn_Click(object sender, RoutedEventArgs e) => _ = RefreshAsync();

    // ---------- 拖拽上传（spec §3） ----------

    /// <summary>拖拽提示与落点门控（spec 2026-09-19 §8）：聊天域内不给「可复制」光标。
    /// DragEventArgs 无法在本环境合成，故此处刻意复用与上传入口同一谓词 CanUploadHere——
    /// 拖拽路径没有测试证据，只有「与可测路径同规则」这一条保障。</summary>
    private void Panel_DragEnter(object sender, DragEventArgs e)
    {
        var allowed = e.Data.GetDataPresent(DataFormats.FileDrop)
                      && CanUploadHereInstance;
        e.Effects = allowed ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Panel_DragOver(object sender, DragEventArgs e) => Panel_DragEnter(sender, e);

    private async void Panel_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var items = (string[]?)e.Data.GetData(DataFormats.FileDrop) ?? Array.Empty<string>();
        await UploadPathsAsync(items.ToList());
    }

    // ---------- 粘贴上传 ----------

    /// <summary>Ctrl+V：把剪贴板里的文件/文件夹/图片传到**当前浏览目录**。
    /// PreviewKeyDown 从焦点子控件隧道到本控件，因此「只有焦点落在面板内才触发」由 WPF 路由保证；
    /// 页签头、左侧窗口或另一个面板有焦点时收不到。纯文本不接管——群聊输入框的 Ctrl+V 仍是系统粘贴。</summary>
    private void Panel_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.V || Keyboard.Modifiers != ModifierKeys.Control) return;
        if (!ClipboardUploadHelper.TryReadClipboard(out var paths, out var temps)) return;
        e.Handled = true;
        _ = UploadPastedAsync(paths, temps);
    }

    /// <summary>直测缝：等价于在面板内按 Ctrl+V（不依赖合成按键/真实焦点），返回是否接管本次粘贴。</summary>
    public Task<bool> PasteFromClipboardForTestAsync() => PasteFromClipboardAsync();

    private async Task<bool> PasteFromClipboardAsync()
    {
        if (!ClipboardUploadHelper.TryReadClipboard(out var paths, out var temps)) return false;
        await UploadPastedAsync(paths, temps);
        return true;
    }

    /// <summary>与拖拽/按钮上传共用 <see cref="UploadPathsAsync"/>（同一道权限闸门）。
    /// 临时图片必须在传完之后才删——上传是异步的，提前删会让服务端读到空文件。</summary>
    private async Task UploadPastedAsync(List<string> paths, List<string> tempFiles)
    {
        try { await UploadPathsAsync(paths); }
        finally { ClipboardUploadHelper.DeleteTemps(tempFiles); }
    }

    // ---------- 上传 ----------

    private async void UploadFileBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Multiselect = true, Title = "选择要上传的文件" };
        if (dlg.ShowDialog() != true) return;
        await UploadPathsAsync(dlg.FileNames.ToList());
    }

    private async void UploadFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "选择要上传的文件夹" };
        if (dlg.ShowDialog() != true) return;
        await UploadPathsAsync(new List<string> { dlg.FolderName });
    }

    /// <summary>混合路由（spec §4）：目录 → 任务队列（跨重启续传，落点 = 当前浏览目录）；
    /// 文件 → exists 判存后逐个内联传（分块级续传）。</summary>
    private async Task UploadPathsAsync(List<string> paths)
    {
        if (paths.Count == 0) return;
        if (_projectId <= 0 || !_projectLoaded) return;
        // 写入口的唯一闸门（spec 2026-09-19 §8）：三个入口（拖拽 / 上传文件 / 上传文件夹）
        // 都汇到这里，故门控只此一处；拖拽无法被测试合成，靠共享同一谓词 CanUploadHere 兜底。
        if (!CanUploadHereInstance)
        {
            ShowStatus(CurrentDomain == FileDomain.Chat ? "群聊文件只读，不能在此上传" : "无编辑权限，不能上传");
            return;
        }
        var files = new List<string>();
        foreach (var p in paths)
        {
            if (Directory.Exists(p))
            {
                try
                {
                    _uploads.Enqueue(_projectId, p, UploadTaskDomain.ProjectFiles,
                        _path.Count == 0 ? null : CurrentPrefix);
                    RenderUploadArea();
                }
                catch (Exception ex)
                {
                    ShowStatus("上传失败: " + ChatFileErrorText.ToDisplay(ex));
                }
            }
            else if (File.Exists(p))
            {
                files.Add(p);
            }
        }
        if (files.Count > 0)
            await UploadFilesInlineAsync(files);
    }

    /// <summary>单文件批量：exists 判存跳过已有 → 逐个传（分块级续传）。不建任务行——
    /// 跨重启自动续传仅文件夹任务有（与聊天侧同一取舍，spec §11）。</summary>
    private async Task UploadFilesInlineAsync(List<string> files)
    {
        // 上传循环里多次 await：先捕获项目/发送者，提醒必须用本轮开始时的上下文。
        var projectId = _projectId;
        var senderId = Session.CurrentUser?.UserId ?? 0;
        var rels = files.Select(f => FolderLevelBuilder.CombineRelative(CurrentPrefix, Path.GetFileName(f))).ToList();

        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            for (var i = 0; i < rels.Count; i += 5000)
            {
                var batch = rels.Skip(i).Take(5000).ToList();
                var part = await _file.GetExistingAsync(_projectId, batch);
                existing.UnionWith(part.Existing);
            }
        }
        catch (Exception ex)
        {
            ShowStatus("上传失败: " + ChatFileErrorText.ToDisplay(ex));
            return;
        }

        var pending = new List<(string Local, string Rel)>();
        for (var i = 0; i < files.Count; i++)
            if (!existing.Contains(rels[i]))
                pending.Add((files[i], rels[i]));
        if (pending.Count == 0)
        {
            ShowStatus($"全部 {files.Count} 个文件已存在，已跳过");
            return;
        }

        _inlineUploadCts = new CancellationTokenSource();
        _inlineUploading = true;
        UploadPanel.Visibility = Visibility.Visible;
        UploadProgress.Value = 0;
        var done = 0;
        var uploadedNames = new List<string>();
        try
        {
            foreach (var (local, rel) in pending)
            {
                _inlineUploadCts.Token.ThrowIfCancellationRequested();
                UploadText.Text = $"{Path.GetFileName(rel)} · {done + 1}/{pending.Count}";
                var progress = new Progress<double>(frac => UploadProgress.Value = frac * 100);
                await _file.UploadFileAsync(_projectId, rel, local, progress, _inlineUploadCts.Token);
                done++;
                uploadedNames.Add(Path.GetFileName(rel));
                UploadProgress.Value = 100;
            }
            ShowStatus($"上传完成：{done} 个文件（已存在跳过 {files.Count - done} 个）");

            // 一次多选上传只发一条提醒；取消/全部已存在跳过时不发（uploadedNames 为空）。
            // sender 未知（0）时不发，避免用 0 发一条无主提醒。
            if (uploadedNames.Count > 0 && senderId > 0)
            {
                _ = _dingTalkNotifier?.NotifyUploadAsync(
                    projectId, senderId, uploadedNames, UploadTaskDomain.ProjectFiles);
            }
        }
        catch (OperationCanceledException)
        {
            ShowStatus("已取消上传：已传文件保留，重新上传会自动跳过");
        }
        catch (Exception ex)
        {
            ShowStatus("上传失败: " + ChatFileErrorText.ToDisplay(ex));
        }
        finally
        {
            _inlineUploading = false;
            _inlineUploadCts?.Dispose();
            _inlineUploadCts = null;
            UploadPanel.Visibility = Visibility.Collapsed;
            await RefreshAsync();
        }
    }

    // ---------- 上传进度区（文件夹任务：Manager 事件驱动） ----------

    private void Panel_Loaded(object sender, RoutedEventArgs e)
    {
        _uploads.ProgressChanged -= OnUploadEvent;
        _uploads.TaskStateChanged -= OnUploadEvent;
        _uploads.ProgressChanged += OnUploadEvent;
        _uploads.TaskStateChanged += OnUploadEvent;
        RenderUploadArea();   // 重开面板能接上后台任务
    }

    private void Panel_Unloaded(object sender, RoutedEventArgs e)
    {
        _uploads.ProgressChanged -= OnUploadEvent;
        _uploads.TaskStateChanged -= OnUploadEvent;
    }

    private void OnUploadEvent(int taskId)
    {
        var snap = _uploads.GetSnapshot(taskId);
        // 任一域的本项目任务完成 → 重拉清单：
        // 文件管理域完成要出现新文件；聊天域完成会产生新的 MessageType=2 消息，根层要多出一行（spec §8.1）
        if (snap is { Status: UploadTaskStatus.Completed } && snap.ProjectId == _projectId)
            QueueRefresh();
        QueueRender();
    }

    /// <summary>事件来自后台线程且每 4MB 一次；合并成一次 BeginInvoke，避免刷爆 UI 线程（聊天面板同模式）。</summary>
    private void QueueRender()
    {
        if (_renderQueued) return;
        _renderQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            _renderQueued = false;
            RenderUploadArea();
        }));
    }

    private void QueueRefresh()
    {
        if (_refreshQueued) return;
        _refreshQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(async () =>
        {
            _refreshQueued = false;
            await RefreshAsync();
        }));
    }

    /// <summary>进度区显示本项目文件管理域第一个需要 UI 的任务（全局串行 ⇒ 最多一个在跑）；
    /// 内联单文件批量上传时显示批量进度。四态判据沿用聊天面板 NeedsUi。</summary>
    private void RenderUploadArea()
    {
        if (_inlineUploading) return;   // 内联批量自己占着进度区

        if (_projectId <= 0 || !_projectLoaded)
        {
            UploadPanel.Visibility = Visibility.Collapsed;
            _activeTaskId = 0;
            return;
        }

        var task = _uploads.GetTasksFor(_projectId, UploadTaskDomain.ProjectFiles).FirstOrDefault(NeedsUi);
        if (task is null)
        {
            UploadPanel.Visibility = Visibility.Collapsed;
            _activeTaskId = 0;
            return;
        }

        _activeTaskId = task.TaskId;
        UploadPanel.Visibility = Visibility.Visible;
        UploadText.Text = task.DisplayText;
        UploadProgress.Value = task.Percent100;

        UploadPauseBtn.Visibility = task.Status == UploadTaskStatus.Uploading ? Visibility.Visible : Visibility.Collapsed;
        UploadResumeBtn.Visibility = task.Status == UploadTaskStatus.Paused ? Visibility.Visible : Visibility.Collapsed;
        UploadRetryBtn.Visibility = task.Status == UploadTaskStatus.Failed ? Visibility.Visible : Visibility.Collapsed;
        UploadCancelBtn.Visibility = Visibility.Visible;
    }

    private static bool NeedsUi(UploadTaskSnapshot t) =>
        t.Status is UploadTaskStatus.Uploading or UploadTaskStatus.Pending
            or UploadTaskStatus.Paused or UploadTaskStatus.Failed;

    private void UploadPauseBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTaskId > 0) _uploads.Pause(_activeTaskId);
        RenderUploadArea();
    }

    private void UploadResumeBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTaskId > 0) _uploads.Resume(_activeTaskId);
        RenderUploadArea();
    }

    private void UploadRetryBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTaskId > 0) _uploads.Retry(_activeTaskId);
        RenderUploadArea();
    }

    private void UploadCancelBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_inlineUploading)
            _inlineUploadCts?.Cancel();
        else if (_activeTaskId > 0)
            _uploads.Cancel(_activeTaskId);
        RenderUploadArea();
    }

    // ---------- 下载 ----------

    private async void DownloadBtn_Click(object sender, RoutedEventArgs e)
    {
        if (FileGrid.SelectedItem is not FilePanelItemVm vm) return;
        if (vm.IsFolder) await DownloadFolderAsync(vm);
        else await DownloadSingleAsync(vm);
    }

    /// <summary>单文件：.part + Range 续传，长度与清单校验一致后原子改名就位（spec 2026-09-16 §4）。
    /// 服务按**行的域**选，而不是当前浏览域——根层点一个聊天文件时两者不同（spec 2026-09-19 §8）。</summary>
    private async Task DownloadSingleAsync(FilePanelItemVm vm)
    {
        var svc = vm.Domain == FileDomain.Chat ? _chatFile : _file;

        var dlg = new SaveFileDialog { FileName = vm.Name };
        if (dlg.ShowDialog() != true) return;

        _downloadCts = new CancellationTokenSource();
        DownloadPanel.Visibility = Visibility.Visible;
        DownloadProgress.Value = 0;
        DownloadText.Text = $"{vm.Name} · 下载中…";
        var progress = new Progress<long>(written =>
        {
            DownloadProgress.Value = vm.FileSize > 0 ? written * 100 / vm.FileSize : 0;
            DownloadText.Text = $"{vm.Name} · {SizeText.Format(written)}/{SizeText.Format(vm.FileSize)}";
        });

        try
        {
            var part = dlg.FileName + ChatFolderDownloader.PartSuffix;
            var n = await svc.DownloadToFileAsync(_projectId, vm.RelativePath, part, progress, _downloadCts.Token);
            if (n != vm.FileSize)
            {
                TryDelete(part);
                throw new IOException($"长度不一致（期望 {vm.FileSize}，实际 {n}），已重置，请重试");
            }
            File.Move(part, dlg.FileName, true);
            MessageBox.Show("下载完成", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (OperationCanceledException)
        {
            ShowStatus("已取消下载：再点一次「下载」选同一位置即续传");
        }
        catch (Exception ex)
        {
            MessageBox.Show("下载失败: " + ChatFileErrorText.ToDisplay(ex), "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _downloadCts?.Dispose();
            _downloadCts = null;
            DownloadPanel.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>文件夹整包下载：保留相对路径结构、文件级跳过 + 文件内续传（ChatFolderDownloader，spec §4）。</summary>
    private async Task DownloadFolderAsync(FilePanelItemVm vm)
    {
        var dlg = new OpenFolderDialog { Title = "选择保存位置（同名文件存在则跳过并续传）" };
        if (dlg.ShowDialog() != true) return;

        var targetRoot = Path.Combine(dlg.FolderName, vm.Name);
        _downloadCts = new CancellationTokenSource();
        DownloadPanel.Visibility = Visibility.Visible;
        DownloadProgress.Value = 0;
        DownloadText.Text = $"{vm.Name} · 正在读取清单…";
        var progress = new Progress<FolderDownloadProgress>(p =>
        {
            var percent = p.TotalBytes > 0 ? (int)(p.DoneBytes * 100 / p.TotalBytes) : 0;
            DownloadProgress.Value = percent;
            DownloadText.Text = $"{vm.Name} · {p.DoneFiles}/{p.TotalFiles} 个文件 · " +
                                $"{SizeText.Format(p.DoneBytes)}/{SizeText.Format(p.TotalBytes)} ({percent}%)";
        });

        try
        {
            var downloader = vm.Domain == FileDomain.Chat ? _chatDownloader : _downloader;
            var res = await downloader.RunAsync(_projectId, vm.RelativePath, targetRoot, progress, _downloadCts.Token);
            var summary = $"「{vm.Name}」下载完成：新下载 {res.Downloaded} 个，已存在跳过 {res.Skipped} 个";
            if (res.FailedPaths.Count > 0)
                summary += $"，失败 {res.FailedPaths.Count} 个（{string.Join("、", res.FailedPaths.Take(3))}" +
                           (res.FailedPaths.Count > 3 ? " …" : "") + "）";
            MessageBox.Show(summary + $"\n\n保存位置：{targetRoot}", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (OperationCanceledException)
        {
            ShowStatus($"已取消下载「{vm.Name}」：已下载的文件保留，再点「下载」选同一目录即可续传");
        }
        catch (Exception ex)
        {
            MessageBox.Show("下载失败: " + ChatFileErrorText.ToDisplay(ex), "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _downloadCts?.Dispose();
            _downloadCts = null;
            DownloadPanel.Visibility = Visibility.Collapsed;
        }
    }

    private void DownloadCancelBtn_Click(object sender, RoutedEventArgs e)
    {
        _downloadCts?.Cancel();
        DownloadText.Text = "正在取消…";
    }

    // ---------- 删除 ----------

    private async void DeleteBtn_Click(object sender, RoutedEventArgs e)
    {
        if (FileGrid.SelectedItem is not FilePanelItemVm vm) return;
        if (vm.Domain != FileDomain.Managed) return;   // 聊天行只读（按钮已禁用，防御）
        var kind = vm.IsFolder ? "文件夹（含全部子内容）" : "文件";
        var result = MessageBox.Show($"确认删除{kind} \"{vm.Name}\"？", "确认删除",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;
        try
        {
            await _file.DeleteAsync(_projectId, vm.RelativePath);
            ShowStatus($"已删除 {vm.Name}");
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show("删除失败: " + ChatFileErrorText.ToDisplay(ex), "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ---------- VM 构造与状态条 ----------

    private FilePanelItemVm VmFromEntry(FolderLevelEntry e) => new()
    {
        Name = e.Name,
        IsFolder = e.IsFolder,
        Icon = e.IsFolder ? "📁" : "📄",
        // 聊天域下钻层的来源统一显示「群聊」（spec §7.1）：文件级归属在数据模型里不存在
        // （Proj_ChatMessage 只记文件夹消息的发送人），不臆造人名。
        SourceLabel = CurrentDomain == FileDomain.Chat ? "群聊" : "",
        SizeText = SizeText.Format(e.Size),
        MtimeText = e.Mtime?.ToLocalTime().ToString("MM-dd HH:mm") ?? "",
        RelativePath = e.RelativePath,
        FileSize = e.Size,
        Domain = CurrentDomain,
    };

    private static FilePanelItemVm VmFromChat(ChatFileRowItem c) => new()
    {
        Name = c.Name,
        IsFolder = c.IsFolder,
        Icon = c.IsFolder ? "📁" : "📄",
        SourceLabel = ProjectChatFiles.SourceLabel(c.SenderName),
        // SenderName 空串 = 组内发送人不唯一（ProjectChatFiles 既有语义）→ 列留空，不臆造
        UploaderName = c.SenderName,
        SizeText = c.Size.HasValue ? SizeText.Format(c.Size) : "",
        MtimeText = c.Time?.ToString("MM-dd HH:mm") ?? "",
        RelativePath = c.RelativePath,
        FileSize = c.Size ?? 0,
        Domain = FileDomain.Chat,
    };

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { }
    }

    /// <summary>空清单提示文案：与写入口共用 CanUploadHere（spec §8），
    /// 聊天域 / 无权限 / 服务停机时不得邀请一次注定被 UploadPathsAsync 拦掉的拖拽上传。
    /// try 分支与 catch 分支都要调，否则停机后会残留上一次的「拖拽上传」邀请。</summary>
    private void RenderEmptyHintText() =>
        EmptyHint.Text = CanUploadHere(CanManage, CurrentDomain)
            ? "暂无文件。拖拽文件/文件夹到此处上传"
            : "暂无文件";

    private void ShowStatus(string text)
    {
        StatusText.Text = text;
        StatusBar.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }
}
