using Microsoft.Win32;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;

namespace QQCPA.Controls;

/// <summary>群聊气泡模板选择器：IsMine → 自己（右绿泡）/ 他人（左白泡）。</summary>
public class MessageTemplateSelector : DataTemplateSelector
{
    public DataTemplate? Mine { get; set; }
    public DataTemplate? Theirs { get; set; }

    public override DataTemplate SelectTemplate(object item, DependencyObject container) =>
        item is ChatMessageVm vm && vm.IsMine ? Mine! : Theirs!;
}

/// <summary>项目群聊面板：消息列表、文字发送、文件/文件夹上传（拖拽）、断点续传、实时推送。</summary>
public partial class ProjectChatPanel : UserControl
{
    private readonly ChatService _chat;
    private readonly ChatFileService _file = new();
    private readonly ObservableCollection<ChatMessageVm> _messages = new();
    private int _projectId;
    private bool _loadingOlder;
    private bool _canChat;
    private readonly ChatUploadManager _uploads = ChatUploadManager.Instance;
    private readonly ChatFolderDownloader _downloader;
    private CancellationTokenSource? _downloadCts;
    private bool _downloading;
    private int _activeTaskId;
    private bool _renderQueued;
    private int _openedProjectId;      // 幂等守卫：同一项目二次打开直接返回
    private long _loadStamp;           // 加载世代号：每次 Prepare/Close 自增。既供直测判定「是否重载过」，
                                       // 也是 PrepareProjectAsync 丢弃过时续跑的依据（I1）

    /// <summary>系统文件夹通知里的“打开文件夹”：把项目文件管理的相对路径交给宿主右列。
    /// 类型3消息指向 /api/projectfiles，绝不能走聊天域的文件夹下载。</summary>
    public event Action<string>? OpenProjectFolderRequested;

    /// <summary>直测用只读视图：当前挂着的项目（CloseProjectAsync 后为 0）。</summary>
    public int CurrentProjectIdForTest => _projectId;
    /// <summary>直测用只读视图：本次加载的消息条数。</summary>
    public int LoadedMessageCountForTest => _messages.Count;
    /// <summary>直测用只读视图：加载序号（幂等命中时不增长）。</summary>
    public long LoadStampForTest => _loadStamp;
    /// <summary>直测用：输入框与发送按钮（x:Name 字段默认 internal，测试程序集不可见）。
    /// E2E 用例需要以真实处理器路径触发发送（见 DingTalkLijianE2ETests）。</summary>
    public System.Windows.Controls.TextBox MsgInputForTest => MsgInput;
    public System.Windows.Controls.Button SendBtnForTest => SendBtn;

    public ProjectChatPanel() : this(null) { }

    /// <summary>可注入 ChatService：直测需要观察「是否请求退群」，不能依赖真实 hub 连接（spec 2026-09-19 §5.2）。</summary>
    public ProjectChatPanel(ChatService? chat)
    {
        InitializeComponent();
        if (chat is null)
        {
            _chat = new ChatService();
            // 仅为面板自建的实例接线：测试注入的 ChatService 保持 DingTalkNotifier=null。
            _chat.DingTalkNotifier = DingTalkNotifyService.Create();
        }
        else
        {
            _chat = chat;
        }
        _downloader = new ChatFolderDownloader(_file);
        MsgList.ItemsSource = _messages;
        _chat.MessageReceived += OnMessageReceived;
        _chat.ConnectionLost += OnConnectionLost;
        _chat.Reconnected += OnReconnected;
    }

    /// <summary>订阅 Manager 事件要跟着**加载生命周期**走，不能放在构造器里：
    /// 面板每开一次项目编辑窗口都会 new 一个（唯一宿主 ProjectWindow），而 Manager 是进程级单例——
    /// 构造器订阅 + 从不退订会让每个被丢弃的页面（连同 DevExpress 网格）永久挂在单例的事件表上，
    /// 且每个残留面板都会对每次 ProgressChanged 做一次 UI 线程上的 GetTasksFor 查库。
    /// 先退订再订阅，保证重复 Loaded 也不会重复挂接（幂等）。</summary>
    private void Panel_Loaded(object sender, RoutedEventArgs e)
    {
        _uploads.ProgressChanged -= OnUploadProgressChanged;
        _uploads.TaskStateChanged -= OnUploadTaskStateChanged;
        _uploads.ProgressChanged += OnUploadProgressChanged;
        _uploads.TaskStateChanged += OnUploadTaskStateChanged;
        RenderUploadArea();   // 重开面板能接上后台任务
    }

    /// <summary>只退订 Manager 事件。**不退群**：切页签（DXTabControl 可能卸载内容）不应断掉群组，
    /// 退群移交 CloseProjectAsync（spec 2026-09-19 §5.2）。</summary>
    private void Panel_Unloaded(object sender, RoutedEventArgs e)
    {
        _uploads.ProgressChanged -= OnUploadProgressChanged;
        _uploads.TaskStateChanged -= OnUploadTaskStateChanged;
    }

    /// <summary>打开某项目群聊（窗口切到「群聊」页签时调用）。签名与净语义不变（spec 2026-09-19B §7.1）：
    /// 先 Prepare（内含 Join），再标已读。Prepare 返回 false 的两条路径（已打开 / 无权）都不标已读，
    /// 与拆分前那道守卫「不重复标已读」的行为一致。</summary>
    public async Task OpenProjectAsync(int projectId, string projectName)
    {
        if (await PrepareProjectAsync(projectId, projectName))
            await MarkReadCurrentAsync(projectId);
    }

    /// <summary>准备某项目群聊：幂等守卫 → 置上下文 → 补成员表 → 权限判定 → 入群 → 拉消息。
    /// **不标已读**（spec 2026-09-19B §7.1，决策 D2：点开页签才标）。
    /// 返回 true 表示「本次真的打开且用户有权」；返回 false 也包括「本次已被更新的一次调用取代」。
    /// **本方法可被重入**（宿主的调用路径：列表页切行 `SelectProjectAsync`、点开群聊页签
    /// `OpenChatOnTabAsync`、编辑窗 `OpenProjectAsync`；此外关面板会自增世代号），
    /// 故每个 await 之后都要核对世代号。</summary>
    public async Task<bool> PrepareProjectAsync(int projectId, string projectName)
    {
        // 幂等守卫：同一项目已打开且有权 → 直接返回（不清空消息、不重置滚动）。
        // 返回 false 也是 OpenProjectAsync「不重复标已读」的依据（spec 2026-09-19 §5.2）——
        // 本方法自身不标已读，那是 MarkReadCurrentAsync 的事。
        if (_openedProjectId == projectId && _projectId == projectId && _canChat) return false;

        _projectId = projectId;
        _openedProjectId = projectId;
        // 本次调用的世代号（I1）。`_loadStamp` 原本只供直测判定「是否重载过」，这里兼任世代号：
        // 每次真正重载自增一次，任何更晚的调用都会让更早的调用变成「过时」。
        var stamp = ++_loadStamp;

        TitleText.Text = projectName;
        _messages.Clear();
        StatusBar.Visibility = Visibility.Collapsed;

        await _chat.EnsureMembersAsync(projectId);
        // 世代守卫（I1）：本次调用挂在 EnsureMembersAsync（真库查询）期间，宿主完全可能又发起了
        // 另一次 prepare（切到别的行 / 点开页签 / 关面板），那才是用户的最新意图。没有这道守卫，
        // 本次续跑会执行 `JoinProjectAsync(旧项目)`，把 hub 的**意图改回旧项目**，再 LoadInitial()
        // 渲染旧项目的消息 —— 面板显示 B、连接却加入 A，正是本分支要修的缺陷从另一扇门重新进来。
        if (stamp != _loadStamp) return false;

        _canChat = _chat.CanAccessProjectChat(projectId);
        if (!_canChat)
        {
            ShowStatus("您没有该项目的群聊权限");
            SetInputEnabled(false);
            await _chat.LeaveCurrentProjectAsync();
            RenderUploadArea();   // 必须重渲染：否则会残留上一个项目的进度区，按钮还连着别人的任务
            return false;
        }
        SetInputEnabled(true);
        MemberCountText.Text = $"成员 {_chat.MemberCount(projectId)}";
        await _chat.JoinProjectAsync(projectId);
        // Join 期间被取代：入群这一步来不及撤回（它已经发生），但**不得**再往下写面板状态——
        // 尤其是 LoadInitial()，那会把被取代项目的消息渲染成当前项目的消息。
        if (stamp != _loadStamp) return false;

        if (!_chat.IsConnected)
            ShowStatus("聊天服务未连接，仅查看历史消息");

        LoadInitial();
        RenderUploadArea();   // 重开面板能接上后台任务
        return true;
    }

    /// <summary>把 projectId 标记为已读（spec 2026-09-19B §7.1，决策 D2）。
    /// 未打开、无权、或 projectId 已不是本面板当前项目时什么都不做。
    /// **显式接收 projectId 而不再读 `_projectId`**（I1）：点页签与切行可能交叠，读「当前值」
    /// 会把**新选中**的项目标成已读，而它的群聊页签从未被点开过。</summary>
    public async Task MarkReadCurrentAsync(int projectId)
    {
        if (projectId <= 0 || projectId != _projectId || !_canChat) return;
        await _chat.MarkReadAsync(projectId);
    }

    /// <summary>窗口关闭时调用：退订本面板挂在单例/服务上的全部事件并退出群组（spec §5.2）。</summary>
    public async Task CloseProjectAsync()
    {
        _uploads.ProgressChanged -= OnUploadProgressChanged;
        _uploads.TaskStateChanged -= OnUploadTaskStateChanged;
        _chat.MessageReceived -= OnMessageReceived;
        _chat.ConnectionLost -= OnConnectionLost;
        _chat.Reconnected -= OnReconnected;

        var id = _projectId;
        _projectId = 0;
        // 世代号递增（I1）：关闭同样是一次「更新的调用」。否则一个挂在 EnsureMembersAsync 里的
        // in-flight prepare 会在关闭之后续跑，重新入群并把消息渲染回已释放的面板。
        _loadStamp++;
        _openedProjectId = 0;
        _messages.Clear();
        // 必须同步清掉进度区与 _activeTaskId：否则关闭后残留上一个项目的进度区，
        // 而四个按钮的处理器只判 `_activeTaskId > 0`，会去操作别的项目的任务（同 :108 的不变量）。
        _activeTaskId = 0;
        RenderUploadArea();
        if (id > 0) await _chat.LeaveProjectAsync(id);
    }

    private void LoadInitial()
    {
        _loadingOlder = true;
        var rows = _chat.LoadMessages(_projectId, 50);
        _messages.Clear();
        foreach (var r in rows) _messages.Add(ChatMessageVm.From(r, Session.CurrentUser?.UserId));
        _loadingOlder = false;
        MsgScroll.ScrollToEnd();
    }

    private void MsgScroll_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (_loadingOlder || _projectId <= 0 || _messages.Count == 0) return;
        if (e.VerticalOffset > 2) return;

        _loadingOlder = true;
        var before = _messages[0].MessageId;
        var older = _chat.LoadOlder(_projectId, before, 50);
        if (older.Count > 0)
        {
            foreach (var r in older.OrderBy(x => x.MessageId))
                _messages.Insert(0, ChatMessageVm.From(r, Session.CurrentUser?.UserId));
            // 尽量保持视口不跳（粗略估算每行高）
            MsgScroll.ScrollToVerticalOffset(e.VerticalOffset + older.Count * 44);
        }
        _loadingOlder = false;
    }

    private async void SendBtn_Click(object sender, RoutedEventArgs e)
    {
        // 项目上下文已被 CloseProjectAsync 清空（或本就无权限）时不得发送：
        // 否则会以 GroupId = 0 写一条无主的消息行（同 UploadPathsAsync 的守卫）。
        if (_projectId <= 0 || !_canChat) return;
        var text = MsgInput.Text?.Trim();
        if (string.IsNullOrEmpty(text)) return;
        // 捕获 await 前的项目/发送者，避免发送期间切换项目或登出后
        // 用改过的 _projectId / Session 去发提醒（提醒发错项目或 sender=0）。
        var projectId = _projectId;
        var senderId = Session.CurrentUser?.UserId ?? 0;
        MsgInput.Clear();
        try
        {
            var msg = await _chat.SendTextAsync(projectId, text);
            Append(msg);
            await _chat.NotifyNewMessageAsync(projectId, msg.MessageId);
            var notifySenderId = msg.SenderId ?? senderId;
            if (notifySenderId > 0)
                _ = _chat.DingTalkNotifier?.NotifyTextAsync(projectId, notifySenderId, text);
        }
        catch (Exception ex)
        {
            ShowStatus("发送失败: " + ex.Message);
        }
    }

    private void MsgInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            e.Handled = true;
            SendBtn_Click(sender, e);
        }
    }

    private void OnMessageReceived(int projectId, int messageId)
    {
        if (projectId != _projectId) return;
        Dispatcher.Invoke(() =>
        {
            if (_messages.Any(m => m.MessageId == messageId)) return; // 去重
            var msg = _chat.GetMessage(messageId);
            if (msg == null) return;
            Append(msg);
        });
    }

    private void OnConnectionLost()
    {
        Dispatcher.Invoke(() =>
        {
            if (!_canChat || _projectId <= 0) return;
            ShowStatus("聊天服务未连接，仅查看历史消息");
            SetUploadEnabled(false);
        });
    }

    private void OnReconnected()
    {
        Dispatcher.Invoke(() =>
        {
            if (!_canChat || _projectId <= 0) return;
            ShowStatus("");
            SetUploadEnabled(true);
            var since = _messages.Count > 0 ? _messages[_messages.Count - 1].MessageId : 0;
            var rows = _chat.LoadNewer(_projectId, since);
            foreach (var r in rows)
            {
                if (_messages.Any(m => m.MessageId == r.MessageId)) continue; // 与实时广播去重
                _messages.Add(ChatMessageVm.From(r, Session.CurrentUser?.UserId));
            }
            if (rows.Count > 0) MsgScroll.ScrollToEnd();
        });
    }

    private void Append(ProjChatMessage msg)
    {
        _messages.Add(ChatMessageVm.From(msg, Session.CurrentUser?.UserId));
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(MsgScroll.ScrollToEnd));
    }

    private void OnUploadProgressChanged(int taskId) => QueueUploadRender();

    private void OnUploadTaskStateChanged(int taskId) => QueueUploadRender();

    /// <summary>上传事件来自后台线程，且每 4MB 会触发一次；合并成一次 BeginInvoke，避免刷爆 UI 线程。</summary>
    private void QueueUploadRender()
    {
        if (_renderQueued) return;
        _renderQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            _renderQueued = false;
            RenderUploadArea();
        }));
    }

    /// <summary>进度区显示本项目第一个**需要 UI** 的任务（全局串行 ⇒ 最多一个在跑）。
    /// 判据是「状态需要展示」而不是「非终态」：Failed 虽是终态（IsTerminal 对任务生命周期而言正确），
    /// 但 spec §9.2/§10 要求失败态显示「上传失败：&lt;LastError&gt;」并给出重试与取消——
    /// 若按 !IsTerminal 取，失败任务永远选不中，整块进度区折叠，重试按钮无处可点、也无从关闭。
    /// 故这里枚举需要 UI 的四种状态：上传中 / 待传 / 暂停 / 失败。</summary>
    private void RenderUploadArea()
    {
        if (_projectId <= 0 || !_canChat)
        {
            UploadPanel.Visibility = Visibility.Collapsed;
            _activeTaskId = 0;
            return;
        }

        var task = _uploads.GetTasksFor(_projectId).FirstOrDefault(NeedsUi);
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

        UploadPauseBtn.Visibility = task.Status == UploadTaskStatus.Uploading
            ? Visibility.Visible : Visibility.Collapsed;
        UploadResumeBtn.Visibility = task.Status == UploadTaskStatus.Paused
            ? Visibility.Visible : Visibility.Collapsed;
        UploadRetryBtn.Visibility = task.Status == UploadTaskStatus.Failed
            ? Visibility.Visible : Visibility.Collapsed;
        // 被选中的状态（上传中/待传/暂停/失败）一律给「取消」，失败态也是：
        // 重试之外必须有出路，且 Cancel 已允许 Failed → Canceled。
        UploadCancelBtn.Visibility = Visibility.Visible;
    }

    /// <summary>该状态是否需要进度区：上传中 / 待传 / 暂停 / 失败。完成与取消不再占用进度区。</summary>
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
        if (_activeTaskId > 0) _uploads.Cancel(_activeTaskId);
        RenderUploadArea();
    }

    private async void UploadFileBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Multiselect = true };
        if (dlg.ShowDialog() != true) return;
        await UploadPathsAsync(dlg.FileNames.ToList());
    }

    private async void UploadFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "选择要上传的文件夹" };
        if (dlg.ShowDialog() != true) return;
        await UploadPathsAsync(new List<string> { dlg.FolderName });
    }

    private void Panel_DragEnter(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Panel_DragOver(object sender, DragEventArgs e) => Panel_DragEnter(sender, e);

    private void Panel_DragLeave(object sender, DragEventArgs e) { }

    private async void Panel_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var items = (string[]?)e.Data.GetData(DataFormats.FileDrop) ?? Array.Empty<string>();
        await UploadPathsAsync(items.ToList());
    }

    /// <summary>Ctrl+V：把剪贴板里的文件/文件夹/图片上传到群聊（与拖拽同一入口）。
    /// PreviewKeyDown 从焦点子控件隧道到本控件，焦点在别的页签/窗口时收不到。
    /// 纯文本不接管：焦点在 MsgInput 时的 Ctrl+V 必须保持系统默认粘贴。</summary>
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

    /// <summary>临时图片要等上传结束（成功或失败）才删——提前删会让服务端读到空文件。</summary>
    private async Task UploadPastedAsync(List<string> paths, List<string> tempFiles)
    {
        try { await UploadPathsAsync(paths); }
        finally { ClipboardUploadHelper.DeleteTemps(tempFiles); }
    }

    private async Task UploadPathsAsync(List<string> paths)
    {
        if (_projectId <= 0 || !_canChat || paths.Count == 0) return;
        // 上传循环里有多次 await：先捕获项目/发送者，提醒必须用本轮开始时的上下文。
        var projectId = _projectId;
        var senderId = Session.CurrentUser?.UserId ?? 0;
        var uploadedNames = new List<string>();
        try
        {
            foreach (var p in paths)
            {
                if (Directory.Exists(p))
                {
                    _uploads.Enqueue(_projectId, p);   // 只写一条任务与一条消息，进度由事件驱动
                    RenderUploadArea();
                }
                else if (File.Exists(p))
                {
                    var name = Path.GetFileName(p);
                    ShowStatus($"上传 {name} ...");
                    if (await UploadSingleAsync(p, name, name))
                        uploadedNames.Add(name);
                }
            }
            ShowStatus("");

            // 一次多选上传只发一条提醒：只统计本轮真正新落库的文件（已存在跳过的已剔除）。
            // sender 未知（0）时不发：钉钉侧无法归属，避免用 0 发一条无主提醒。
            if (uploadedNames.Count > 0 && senderId > 0)
            {
                _ = _chat.DingTalkNotifier?.NotifyUploadAsync(
                    projectId, senderId, uploadedNames, UploadTaskDomain.Chat);
            }
        }
        catch (Exception ex)
        {
            ShowStatus("上传失败: " + ChatFileErrorText.ToDisplay(ex));
        }
    }

    /// <summary>上传单个文件；返回 true 表示本轮确实写了一条新的文件消息（已存在跳过为 false）。</summary>
    private async Task<bool> UploadSingleAsync(string localPath, string displayName, string relativePath)
    {
        if (_chat.FileMessageExists(_projectId, relativePath.Replace('\\', '/')))
            return false; // 已存在，防重复消息
        var (rel, size) = await _file.UploadFileAsync(_projectId, relativePath, localPath);
        await AddFileMessageAsync(displayName, rel, size);
        return true;
    }

    private async Task AddFileMessageAsync(string displayName, string relativePath, long size)
    {
        var msg = await _chat.AddFileMessageAsync(_projectId, displayName, relativePath, size);
        Append(msg);
        await _chat.NotifyNewMessageAsync(_projectId, msg.MessageId);
    }

    private async void DownloadBtn_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not ChatMessageVm vm) return;
        var dlg = new SaveFileDialog { FileName = vm.FileName };
        if (dlg.ShowDialog() != true) return;
        try
        {
            await _file.DownloadAsync(_projectId, vm.FileRelativePath, dlg.FileName);
            MessageBox.Show("下载完成", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("下载失败: " + ChatFileErrorText.ToDisplay(ex), "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>展开/收起文件夹清单：首次展开按需拉取一次（服务端上限 5 万条，超出由服务端截断）。</summary>
    private async void FolderToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not ChatMessageVm vm) return;
        if (vm.IsFolderExpanded) { vm.IsFolderExpanded = false; return; }

        if (vm.FolderFiles.Count == 0)
        {
            try
            {
                var res = await _file.ListFolderFilesAsync(_projectId, vm.FileRelativePath);
                foreach (var f in res.Files)
                    vm.FolderFiles.Add(new ChatFileItemVm { RelativePath = f.Path, Size = f.Size });
                if (res.Files.Count == 0)
                    vm.FolderFiles.Add(new ChatFileItemVm { RelativePath = "（服务端无文件）", Size = 0 });
                if (res.Truncated)
                    vm.FolderFiles.Add(new ChatFileItemVm { RelativePath = "（仅显示前 5 万个文件）", Size = 0 });
            }
            catch (Exception ex)
            {
                ShowStatus("拉取文件清单失败: " + ChatFileErrorText.ToDisplay(ex));
                return;
            }
        }
        vm.IsFolderExpanded = true;
    }

    private async void FolderFileDownloadBtn_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not ChatFileItemVm item) return;
        var dlg = new SaveFileDialog { FileName = Path.GetFileName(item.RelativePath) };
        if (dlg.ShowDialog() != true) return;
        try
        {
            await _file.DownloadAsync(_projectId, item.RelativePath, dlg.FileName);
            MessageBox.Show("下载完成", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("下载失败: " + ChatFileErrorText.ToDisplay(ex), "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>文件夹气泡上的「下载」：选一个目标目录整包下载。
    /// 不做暂停/继续、任务不落库——中断后再点一次「下载」选同一目录即续传，
    /// 因为「哪些已完成」由目标目录里的文件长度派生（与上传侧同一哲学）。</summary>
    /// <summary>类型3通知的“打开文件夹”：交给宿主的项目文件面板下钻，不在此直接下载。</summary>
    private void OpenProjectFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is ChatMessageVm vm && !string.IsNullOrWhiteSpace(vm.FileRelativePath))
            OpenProjectFolderRequested?.Invoke(vm.FileRelativePath);
    }

    private async void FolderDownloadBtn_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not ChatMessageVm vm) return;

        if (_downloading)
        {
            ShowStatus("已有文件夹正在下载，请等它结束或先点「取消」");
            return;
        }

        var dlg = new OpenFolderDialog { Title = "选择保存位置（同名文件存在则跳过并续传）" };
        if (dlg.ShowDialog() != true) return;

        var folder = vm.FileName;
        var targetRoot = Path.Combine(dlg.FolderName, folder);
        _downloading = true;
        _downloadCts = new CancellationTokenSource();
        DownloadPanel.Visibility = Visibility.Visible;
        DownloadProgress.Value = 0;
        DownloadText.Text = $"{folder} · 正在读取清单…";

        // Progress<T> 在构造时捕获 UI 同步上下文，回调自动回到 UI 线程
        var progress = new Progress<FolderDownloadProgress>(p =>
        {
            DownloadProgress.Value = p.Percent;
            DownloadText.Text = $"{folder} · {p.DoneFiles}/{p.TotalFiles} 个文件 · " +
                                $"{SizeText.Format(p.DoneBytes)}/{SizeText.Format(p.TotalBytes)} ({p.Percent}%)";
        });

        try
        {
            var res = await _downloader.RunAsync(_projectId, vm.FileRelativePath, targetRoot,
                progress, _downloadCts.Token);

            var summary = $"「{folder}」下载完成：新下载 {res.Downloaded} 个，已存在跳过 {res.Skipped} 个";
            if (res.FailedPaths.Count > 0)
            {
                summary += $"，失败 {res.FailedPaths.Count} 个";
                ShowStatus(summary + "。失败：" + string.Join("、", res.FailedPaths.Take(3)) +
                           (res.FailedPaths.Count > 3 ? " …" : ""));
            }
            MessageBox.Show(summary + $"\n\n保存位置：{targetRoot}", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (OperationCanceledException)
        {
            ShowStatus($"已取消下载「{folder}」：已下载的文件保留，再点「下载」选同一目录即可续传");
        }
        catch (Exception ex)
        {
            MessageBox.Show("下载失败: " + ChatFileErrorText.ToDisplay(ex), "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _downloading = false;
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

    private void ShowStatus(string text)
    {
        StatusText.Text = text;
        StatusBar.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SetInputEnabled(bool enabled)
    {
        UploadFileBtn.IsEnabled = enabled;
        UploadFolderBtn.IsEnabled = enabled;
        SendBtn.IsEnabled = enabled;
        MsgInput.IsEnabled = enabled;
    }

    private void SetUploadEnabled(bool enabled)
    {
        UploadFileBtn.IsEnabled = enabled;
        UploadFolderBtn.IsEnabled = enabled;
    }
}
