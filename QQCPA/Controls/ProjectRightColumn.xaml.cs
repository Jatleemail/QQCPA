using DevExpress.Xpf.Core;
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Controls;

/// <summary>群聊加载模式（spec 2026-09-19B §4.3）——右列的**唯一**策略开关。</summary>
public enum ChatLoadMode
{
    /// <summary>切到「群聊」页签才准备（项目编辑窗）。</summary>
    LazyOnTab,
    /// <summary>选中项目就准备（列表页，决策 D1）。</summary>
    EagerOnSelect
}

/// <summary>项目右列：群聊 + 文件管理双页签。视图与面板生命周期在此，调度策略由宿主注入（spec §3.2）。</summary>
public partial class ProjectRightColumn : UserControl
{
    private bool _chatAvailable = true;
    private ChatLoadMode _chatMode = ChatLoadMode.LazyOnTab;
    private int _pendingProjectId;            // 当前选中项目（点开页签时要 prepare 的目标）
    private string _pendingProjectName = "";
    private int _preparedProjectId;           // 已 prepare 过的项目（避免重复入群）
    private Task _openOnTabTask = Task.CompletedTask;   // 最近一次由切页签启动的打开流程（供直测锚点等待）

    private readonly ProjectChatPanel _chatPanel;
    private readonly ProjectFilePanel _filePanel;

    public ProjectRightColumn() : this(null, null) { }

    /// <summary>可注入两个面板：直测需要观察「是否 prepare / 是否标已读 / 是否退群」，
    /// 不能依赖真实 hub 连接（与 ProjectChatPanel(ChatService?)、
    /// ProjectFilePanel(ChatFileService?, ChatFileService?) 的既有注入风格一致，spec §4.2）。
    /// 两个面板在此**程序化**加入可视树，而不是写在 XAML 里——这样注入真正替换掉
    /// 可视树中的那一个，而不是只换掉一个字段。</summary>
    public ProjectRightColumn(ProjectChatPanel? chatPanel, ProjectFilePanel? filePanel)
    {
        InitializeComponent();

        // 不要设 Grid.SetRow：ChatHostGrid 自身没有 RowDefinitions（只有一行隐式的 row 0），
        // 把子元素放到 row 1 会落进不存在的行 → 面板高度塌成 0。行位置由外层 Grid 的
        // Grid.Row="1" 决定，那是 ChatHostGrid 自己的属性。
        _chatPanel = chatPanel ?? new ProjectChatPanel();
        ChatHostGrid.Children.Add(_chatPanel);

        _filePanel = filePanel ?? new ProjectFilePanel();
        FileHostGrid.Children.Add(_filePanel);

        RightTabControl.SelectedItem = FileTabItem;   // 默认停在文件管理（spec §5 第 1 条）
    }

    /// <summary>文件面板（宿主刷新权限/重拉清单用）。</summary>
    public ProjectFilePanel FilePanel => _filePanel;

    /// <summary>群聊面板（宿主与测试断言用）。</summary>
    public ProjectChatPanel ChatPanel => _chatPanel;

    /// <summary>文件面板写权限回调，透传。</summary>
    public Func<bool>? CanManageResolver
    {
        get => _filePanel.CanManageResolver;
        set => _filePanel.CanManageResolver = value;
    }

    /// <summary>群聊当前是否是选中的页签。</summary>
    public bool IsChatTabSelected => ReferenceEquals(RightTabControl.SelectedItem, ChatTabItem);

    /// <summary>直测锚点：群聊**页签**的可见性。与 ChatPanel 的可见性刻意分开——
    /// 规格要的是「不可用时折叠页签**内的面板**、页签本身保留」（spec §5 第 2 条）。
    /// 别改回 `ChatTabItem != null`：XAML 生成的字段永不为 null，那种断言恒真、钉不住任何东西。
    /// 而「把页签整个折叠」正是本设计起草阶段差点写错的那一处。</summary>
    public Visibility ChatTabVisibilityForTest => ChatTabItem.Visibility;

    /// <summary>直测锚点：提示文案。</summary>
    public string ChatHintTextForTest => ChatNotSavedHint.Text;

    /// <summary>直测锚点：模拟用户点开「群聊」页签。
    /// 只做「切页签」这一件事——打开流程由 <see cref="RightTabControl_SelectionChanged"/> 启动，
    /// 与真实点击完全同路。这里**不能**再直调一次 <see cref="OpenChatOnTabAsync"/>：实测那样
    /// 第一次调用会标两次已读（切页签触发一次 + 直调一次，TC-PRCOL-03 的 afterOpen 实测为 2），
    /// 把「点开页签只标一次」测成假象。
    /// 前置条件：调用前已 <see cref="SelectProjectAsync"/> 且群聊可用。守卫不满足时切页签
    /// 不产生事件、返回的是上一次（或初始）已完成的任务——此时 TC-PRCOL-03 会以 afterOpen = 0
    /// 变红，不会静默通过。</summary>
    public Task OpenChatTabForTestAsync()
    {
        RightTabControl.SelectedItem = ChatTabItem;   // 已在群聊页签时不会触发事件（与真实点击一致）
        return _openOnTabTask;
    }

    /// <summary>只记录「本列在看哪个项目」这个身份，不加载、不联网、不落库——故可在构造期调用
    /// （与 InitRightColumn「纯视图默认态」同一原则）。群聊页签的打开路径依赖这个身份，
    /// 因此它必须在构造期就绪，而不能等 Window_Loaded 的加载流程（spec 2026-09-19B §5 第 5 条）。
    /// SelectProjectAsync 之后会用同样的值再写一次，两者不冲突。</summary>
    public void SetProjectIdentity(int projectId, string projectName)
    {
        _pendingProjectId = projectId;
        _pendingProjectName = projectName ?? "";
    }

    /// <summary>群聊可用性（项目编辑窗的新建态传 false）。
    /// false 时**页签仍在**，只折叠页签内的面板并显示提示（spec §4.2 / §5 第 2 条）。</summary>
    public void SetChatAvailable(bool available, string hint)
    {
        _chatAvailable = available;
        ChatNotSavedHint.Text = hint;
        ChatNotSavedHint.Visibility = available ? Visibility.Collapsed : Visibility.Visible;
        _chatPanel.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>群聊加载模式（spec §4.3）。</summary>
    public ChatLoadMode ChatLoadMode
    {
        get => _chatMode;
        set => _chatMode = value;
    }

    /// <summary>当前项目（0 = 无）。</summary>
    public int CurrentProjectId => _pendingProjectId;

    /// <summary>项目尚未保存（新建窗口）：文件面板只读并提示（spec §4.2 透传）。</summary>
    public void ShowNotSavedHint() => _filePanel.ShowNotSavedHint();

    /// <summary>切换到某项目：文件清单与群聊在**同一槽位内并发**，跨槽位由宿主用
    /// ProjectContextSwitcher 串行（spec §4.5）。projectId &lt;= 0 等价于 CloseAsync。</summary>
    public async Task SelectProjectAsync(int projectId, string projectName)
    {
        if (projectId <= 0)
        {
            await CloseAsync();
            return;
        }

        _pendingProjectId = projectId;
        _pendingProjectName = projectName;

        var fileTask = _filePanel.LoadAsync(projectId);   // 先起：与群聊并发
        var chatOk = false;
        try
        {
            if (ShouldPrepareOn())
                chatOk = await _chatPanel.PrepareProjectAsync(projectId, projectName);
        }
        finally
        {
            await fileTask;   // 无论群聊成败都等文件清单落地（也避免未观察的异常）
        }
        if (chatOk) _preparedProjectId = projectId;
    }

    /// <summary>释放当前项目：退群 + 退订 + 面板清空（spec §4.2 / §6.6）。</summary>
    public async Task CloseAsync()
    {
        _pendingProjectId = 0;
        _pendingProjectName = "";
        _preparedProjectId = 0;
        await _chatPanel.CloseProjectAsync();
    }

    /// <summary>此刻该不该 prepare：EagerOnSelect 一律；LazyOnTab 仅在群聊页签已被选中时
    /// （否则「停在群聊页签上切行」会因为 SelectionChanged 不再触发而永不 prepare）。</summary>
    private bool ShouldPrepareOn() =>
        _chatAvailable && (_chatMode == ChatLoadMode.EagerOnSelect || IsChatTabSelected);

    private void RightTabControl_SelectionChanged(object sender, TabControlSelectionChangedEventArgs e)
    {
        // 解析期首选不是用户行为（spec §4.4），控件自身的 IsInitialized 即可判定
        if (!IsInitialized) return;
        if (!_chatAvailable) return;
        if (!IsChatTabSelected) return;
        if (_pendingProjectId <= 0) return;
        _openOnTabTask = OpenChatOnTabAsync();
    }

    /// <summary>点开「群聊」页签：必要时此刻才 prepare（LazyOnTab），然后标已读（决策 D2，spec §7.1）。</summary>
    private async Task OpenChatOnTabAsync()
    {
        var projectId = _pendingProjectId;
        var projectName = _pendingProjectName;
        try
        {
            if (_preparedProjectId != projectId)
            {
                if (!await _chatPanel.PrepareProjectAsync(projectId, projectName)) return;
                _preparedProjectId = projectId;
            }
            await _chatPanel.MarkReadCurrentAsync();
        }
        catch (Exception ex)
        {
            // spec §8：不得让页签切换炸掉
            Debug.WriteLine($"打开群聊失败: {ex.Message}");
        }
    }
}
