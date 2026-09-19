# 项目管理 · 群聊迁入项目编辑窗口 + 聊天文件并入文件管理面板 — 设计文档

日期：2026-09-19
状态：已由用户确认（架构与组件职责 / 交互与数据流 / 契约面·测试·非目标 三节逐一核准）
前置文档：
- `docs/superpowers/specs/2026-08-28-project-chat-design.md`（项目群聊原始设计）
- `docs/superpowers/specs/2026-09-13-chat-folder-upload-design.md`（群聊文件夹上传基建）
- `docs/superpowers/specs/2026-09-16-project-file-manage-design.md`（文件管理面板，本设计的直接底座；其 §11 曾把「聊天文件在面板中显示」列为非目标，**本设计反转该决策**）

## 1. 目标与现状

### 1.1 本次两个需求

1. 把原本挂在 `ProjectListPage`（项目列表页）右侧的群聊面板 `ProjectChatPanel` 迁入 `ProjectWindow`（项目编辑窗口），
   并让「群聊」与「文件管理」通过 **Tab 控件分开放置**。
2. `ProjectWindow` 的文件管理面板要把**项目群聊里发送的文件与文件夹也显示和管理起来**，并在**来源**处注明。

### 1.2 现状（2026-09-19 实测）

| 项 | 现状 |
|---|---|
| `ProjectChatPanel` | 自包含 `UserControl`，唯一公开入口 `public async Task OpenProjectAsync(int projectId, string projectName)`；参数化构造器为空，内部 `new ChatService()` / `new ChatFileService()`；当前用户从全局 `Session.CurrentUser` 读取 |
| 群聊宿主 | `ProjectListPage.xaml:419`，位于第 4 列（`Width=380, MinWidth=300, MaxWidth=700`），XAML 里 `Visibility="Collapsed"`；由 `ProjectGridView_CurrentItemChanged`（`ProjectListPage.xaml.cs:719-737`）显示并 `OpenProjectAsync(row.ProjectId, row.Name)` |
| `ProjectWindow` 右列 | `ProjectWindow.xaml:108-113` Row3 三列：`DXTabControl(*)` + `GridSplitter(3)` + `ProjectFilePanel(300, MinWidth=220)`；窗口已持有 `_project.ProjectId` / `_project.Name` |
| 面板挂载点 | `ProjectWindow.xaml.cs:598-605` `MountFilePanel()`，由 `Window_Loaded` 在 `:112` 调用 |
| 文件面板来源标注 | 只有两类历史标注：`基本信息` / `报告信息·#xx`（`QQCPA/Services/ProjectHistoricalFiles.cs`），UI 上是普通列 `dxg:GridColumn FieldName="SourceLabel" Header="来源" Width="82"`（`ProjectFilePanel.xaml:74`） |
| 两域存储 | 聊天根 `C:\QQCPA_ChatFiles\{projectId}\`（路由组 `/api/chat/*`）；项目根 `C:\QQCPA_ProjectFiles\{projectId}\`（路由组 `/api/projectfiles/*`）。**物理隔离，是 2026-09-16 §2 的有意决策** |
| 聊天文件元数据 | 全在 `Proj_ChatMessage`：`MessageType=2` 文件夹消息（`FilePath` = 文件夹相对前缀、`FileCount`、`FileSize`）、`MessageType=1` 单文件消息（`FilePath` = 聊天根相对路径）、共同带 `SenderName` / `DateTime` |

### 1.3 关键事实（设计前提，均已核实）

1. `ProjectChatPanel.OnMessageReceived`（`:160-170`）**不调用 `MarkReadAsync`**——整个面板只有 `OpenProjectAsync` 内一处标已读（`:97`）。
   因此「切走页签但不 Leave」不会产生错误已读。
2. `ProjectWindow.xaml.cs:1318-1323` 已有解析期守卫 `if (!IsInitialized) return;`——`DXTabControl` 在 `InitializeComponent`
   解析期就会因首个 Tab 被选中而同步触发 `SelectionChanged`，新增的页签分支可直接受益于既有守卫。
3. `DXTabControl` 切换页签时**是否卸载非选中页签的内容**，仓库内没有既有证据可参考
   （`ProjectDetailPage.xaml` 的 tab 内没有依赖 `Unloaded` 的逻辑）。**故本设计不依赖该行为**，见 §5.2。
4. `ChatService.CanAccessProjectChat`（`ChatService.cs:96-104`）是纯 DB 读（admin 直通 / 模块 `003` 权限 / `Proj_GroupMembers` 成员行），
   但成员表靠 `EnsureMembersAsync` 在**群聊面板打开时**才同步——若用户从未打开过群聊，合法的项目成员可能不在表里而被判无权。

## 2. 已确认的产品决策

| 议题 | 决策 | 理由 |
|---|---|---|
| 分栏形态 | `ProjectWindow` Row3 **右列改成双页签 `DXTabControl`**：「群聊」/「文件管理」，各自占满右列，宽度仍可拖 | 改动最小；两个面板都保留原竖向窄条布局（聊天面板在列表页就是这个尺寸） |
| 列表页群聊 | **移除**：`ProjectListPage` 右列整体删掉（列定义 + `GridSplitter` + `ChatPanel`），表格全宽 | 单一入口，避免两个面板同时监听同一 SignalR 群组、重复处理消息与 `LeaveProject` 时序问题 |
| 聊天文件呈现 | **平铺根层 + 可下钻**：聊天文件夹作为根层文件夹行（来源 `群聊·<发送人>`），双击与管理文件夹一样下钻，层级内文件走 `/api/chat/*` 拉清单、可逐个下载；聊天单文件作为根层文件行，双击下载。按首段归并去重 | 与 Explorer 语义一致；下钻逻辑（按前缀派生）本就可复用 |
| 聊天行可做的操作 | **只读**：无删除入口，不能往聊天根上传 | 删除会让消息与落盘脱钩；往聊天根上传会产生聊天里看不见的孤儿文件 |
| 群聊面板加载时机 | **惰性**：打开编辑窗口不碰聊天；用户点「群聊」页签才 `JoinProject` + 拉消息 + `MarkReadAsync`。切回其它页签**不 Leave**、保留已加载内容 | 「看了才算已读」语义最准；打开编辑窗口不产生无谓的 SignalR 连接开销 |
| 聊天文件可见性 | **同群聊权限**：admin 直通，否则需模块 `003` 权限 + `Proj_GroupMembers` 成员行。为绕开 §1.3.4 的陷阱，面板 `LoadAsync` 先跑一次 `EnsureMembers`（幂等） | 「能看群聊的人才能看到群聊文件」；不因「是否开过群聊 tab」产生行为漂移 |

## 3. 总体架构

### 3.1 组件改动表

| 组件 | 类型 | 职责 |
|---|---|---|
| `QQCPA/Services/ProjectChatAccess.cs` | **新增**，静态 | 「谁能看这个项目的群聊」——把 `ChatService.EnsureMembersAsync` / `CanAccessProjectChat` 的业务规则**提取**为接受 `SageLightDbContext` 参数的静态方法。`ChatService` 的同名方法改为委托调用，保证**规则只有一份认知** |
| `QQCPA/Services/ProjectChatFiles.cs` | **新增**，静态纯函数 | 聊天消息 → 根层聊天行的派生（`ProjectHistoricalFiles` 的同构体） |
| `QQCPA/Controls/ProjectChatPanel.xaml(.cs)` | 小改 | ① `Panel_Unloaded` **不再** `LeaveProjectAsync`；② 新增 `CloseProjectAsync()`；③ `OpenProjectAsync` 加同项目幂等守卫 |
| `QQCPA/Controls/ProjectFilePanel.xaml(.cs)` | 大改 | 行域标记、导航栈升级、双 `ChatFileService` 按域路由、聊天行只读门控 |
| `QQCPA/Views/ProjectManagement/ProjectWindow.xaml(.cs)` | 中改 | Row3 右列换成双页签 `DXTabControl`；惰性打开群聊；窗口关闭时 `CloseProjectAsync` |
| `QQCPA/Views/ProjectManagement/ProjectListPage.xaml(.cs)` | 中改 | 删除右列群聊面板及其驱动代码 |
| `ChatFileService` / `ChatUploadManager` / `ChatFolderDownloader` / `QQCPA.FileServer` / `database/*.sql` | **零改动** | 复用既有 `/api/chat/*` 端点与任务队列 |

**本次不新增任何数据库脚本**——聊天文件的元数据已经全部在 `Proj_ChatMessage` 表里。

### 3.2 依赖方向

```
ProjectWindow ──► ProjectChatPanel ──► { ChatService, ChatFileService, ChatUploadManager }
             └─► ProjectFilePanel ──► { ChatFileService(projectfiles), ChatFileService(chat),
                                        ProjectChatAccess, ProjectChatFiles, ChatUploadManager,
                                        ProjectHistoricalFiles, FolderLevelBuilder }
```

`ProjectFilePanel` 通过 `ProjectChatAccess` 用**自己的** `SageLightDbContext` 判定权限，因此无需构造一个带 SignalR `HubConnection` 的 `ChatService`。

## 4. 窗口布局

```
┌ 工具栏(新增/修改/删除/保存/取消/刷新) ─────────────────────┐
├ 项目信息摘要栏 ──────────────────────────────────────────┤
├ 流程进度控件 ────────────────────────────────────────────┤
┌──────────────────────────────┬─┬───────────────────────┐
│ DXTabControl (*)             │分│ DXTabControl (300,可拖) │
│ ┌ 基本信息 ┬ 报告 ┬ 关联 ┬ 流程 ┐ │ │ ┌ 群聊 ┬ 文件管理 ┐     │
│ │                            │隔│ │                    │ │
│ │                            │器│ │  当前页签面板占满    │ │
│ │                            │ │ │                    │ │
│ └──────────────────────────┘ │ │ └──────────────────┘ │
└──────────────────────────────┴─┴───────────────────────┘
```

- `ProjectWindow.xaml:564` 的 `<local:ProjectFilePanel Grid.Column="2" x:Name="FilePanel"/>` 替换为
  `<dx:DXTabControl Grid.Column="2">` 包两个 `DXTabItem`（`Header="群聊"` / `Header="文件管理"`）。
- 「群聊」页签内：`ChatPanel`（`x:Name`）+ 一个兄弟 `TextBlock` 未保存提示（`Visibility` 互斥）。
- 「文件管理」页签内：`FilePanel`（`x:Name` 不变，其余调用点不动）。
- 列宽定义（`300, MinWidth=220`）与 `GridSplitter` 不变。

## 5. 群聊面板搬迁

### 5.1 惰性加载

```
打开编辑窗口（停在「基本信息」）      → 不连 SignalR、不标已读
点「群聊」页签                        → await ChatPanel.OpenProjectAsync(_project.ProjectId, _project.Name)
                                        → EnsureMembers + 权限判定 + Join + MarkRead + 拉最近 50 条
切回「基本信息」                      → 不 Leave、不退订 ChatService 事件，面板内容与实时接收保持
关闭窗口                              → _ = ChatPanel.CloseProjectAsync()   → Leave + 退订（ProjectWindow.Closed）
```

在 `ProjectTabControl_SelectionChanged`（`ProjectWindow.xaml.cs:1318`）中新增 `header == "群聊"` 分支。
该分支与既有的「报告信息 / 基本信息 / 流程明细」分支同处一个 handler，**自动继承** `:1323` 的 `if (!IsInitialized) return;` 解析期守卫。

### 5.2 生命周期从 `Loaded/Unloaded` 搬到显式方法（核心决策）

现有 `ProjectChatPanel.Panel_Unloaded`（`:70-75`）里有 `_ = _chat.LeaveProjectAsync(_projectId)`。一旦它被**页签切换**触发，
后果是：切走再切回，面板已退群、收不到广播、且没有任何代码会重新 Join。

由于 §1.3.3（`DXTabControl` 的卸载行为未知）**不赌这个行为**，改为显式驱动：

| 成员 | 变化 |
|---|---|
| `Panel_Loaded` | **保留**，仍只做 `ChatUploadManager` 事件的先退订再订阅 + `RenderUploadArea()`（切回页签时自动接上后台任务） |
| `Panel_Unloaded` | **只删掉** `LeaveProjectAsync` 一行，退订逻辑保留（切走页签停止刷新进度区是正确且有益的） |
| `public async Task CloseProjectAsync()` | **新增**：退订 `ChatUploadManager` 与 `ChatService` 事件 → `LeaveProjectAsync(_projectId)`。由 `ProjectWindow` 在窗口 `Closed` 事件里以 `_ = ChatPanel.CloseProjectAsync();` 触发（fire-and-forget，与现有 `Panel_Unloaded` 里 `_ = _chat.LeaveProjectAsync(...)` 的写法一致，不依赖窗口既有关闭路径） |
| `OpenProjectAsync` | 加**同项目幂等**守卫：`if (_openedProjectId == projectId && _canChat) return;`。避免每次切回页签都清空消息、重置滚动位置、重复 `MarkReadAsync`。`projectId` 变化时按现有逻辑完整重载 |

### 5.3 新建未保存项目

`_project.ProjectId == 0` 时无法定位群组。做法与文件面板的 `ShowNotSavedHint()` 对称，但**不改 `ProjectChatPanel` 本身**
（聊天面板结构复杂，用同页签内的兄弟元素承载更干净）：

- 「群聊」页签内 `ChatPanel` 折叠，同页签内显示 `TextBlock`「保存项目后可用」。
- 该状态由 `ProjectWindow` 在挂载右列时按 `_isNew` 决定。

### 5.4 列表页清理

`ProjectListPage.xaml`：删除第 4 列定义、`GridSplitter`（`:418`）、`<controls:ProjectChatPanel x:Name="ChatPanel" Grid.Column="4" .../>`（`:419`），
表格列定义相应收窄到实际使用的列。
`ProjectListPage.xaml.cs`：删除构造函数里的 `ProjectGrid.CurrentItemChanged += ProjectGridView_CurrentItemChanged;`（`:45`）
与 handler `ProjectGridView_CurrentItemChanged`（`:719-737`）——该 handler 除驱动聊天外无其它职责。

## 6. 文件管理面板：域路由

### 6.1 导航栈升级（本次最关键的结构改动）

`_path` 从 `List<string>` 变成带域的层级：

```csharp
public enum FileDomain { Managed, Historical, Chat }
private sealed record NavLevel(string Name, FileDomain Domain);

private readonly List<NavLevel> _path = new();
private string CurrentPrefix => string.Join("/", _path.Select(l => l.Name));
private FileDomain CurrentDomain => _path.Count == 0 ? FileDomain.Managed : _path[^1].Domain;
private ChatFileService ActiveFile => CurrentDomain == FileDomain.Chat ? _chatFile : _file;
```

- `_file = new ChatFileService(null, "projectfiles")`（既有）；新增 `_chatFile = new ChatFileService(null, "chat")`。
- **前缀仍是各层名称拼接**——聊天根与管理根**同名同前缀是合法且正常的**，域由栈顶决定，故同名跨域互不干扰（§6.5）。
- `FilePanelItemVm` 增 `Domain` 字段；`IsHistorical` 改为计算属性 `Domain == FileDomain.Historical`，既有判断点一行都不用改。
- 子文件夹行的域**继承当前域**，所以进聊天文件夹后一直走 `/api/chat/*`。

### 6.2 根层清单合成

`RefreshAsync` 只多一处分支：

```
listing = await ActiveFile.ListFolderFilesAsync(_projectId, CurrentPrefix)
→ FolderLevelBuilder.Build(listing.Files, CurrentPrefix) → 每行带 CurrentDomain

if (_path.Count == 0) {
    foreach (var h in _historical) _items.Add(VmFromHistorical(h));        // 域 = Historical，原有行为
    if (_canSeeChatRows) {                                                  // 权限（§6.3）不足时静默不查
        var chatRows = ProjectChatFiles.LoadRootRows(查 Proj_ChatMessage);
        foreach (var c in chatRows) _items.Add(VmFromChat(c));              // 域 = Chat，文件夹在前、名称升序
    }
}
```

聊天行**在根层刷新时重查 DB**（这样别人刚在群里传的文件、或本机刚完成的聊天上传，点一次刷新就能看到）。
历史行维持现状不重查（来自本机 `File_Management`，不在本次改动范围）。

### 6.3 权限与刷新解耦

`ProjectChatAccess.EnsureMembers` 是**写库**操作，不能在 `RefreshAsync` 里跑（该方法会被频繁调用）。
故：

- `LoadAsync` 时执行一次 `EnsureMembers` + `CanAccess`，缓存为 `_canSeeChatRows`；
- `RefreshAsync` 只按该布尔值决定是否查询/显示聊天行。

## 7. 聊天行派生算法（`ProjectChatFiles.LoadRootRows`）

输入：本项目的 `MessageType ∈ {1, 2}` 且 `FilePath` 非空的消息。路径统一做 `Replace('\\','/').Trim('/')`。

```
按首段 segments[0] 分组：

① 组内存在 MessageType=2 且归一化路径 == segments[0]
     → 文件夹行（判重键 GroupID + MessageType=2 + FilePath 保证同前缀只有一条该消息）
        Name         = segments[0]
        SenderName   = 该消息的 SenderName          来源 = "群聊·" + SenderName
        Size         = FileSize
        FileCount    = FileCount
        Time         = DateTime
        RelativePath = segments[0]

② 否则组内存在 segments.Count > 1 的消息（前缀无独立文件夹消息，由路径蕴含）
     → 文件夹行
        Size / FileCount = 留空（下钻后由服务端清单聚合）
        Time             = 组内最新 DateTime（并列取 MessageId 最大）
        来源             = 组内发送人唯一 → "群聊·<name>"；不唯一 → "群聊"

③ 否则（全是单段路径的文件消息）→ 文件行，同 FilePath 取 MessageId 最大的一条
        Name = segments[0]，RelativePath = 归一化 FilePath，IsFolder = false
        Size / Time / 来源取该消息
```

排序：**文件夹在前、名称升序**（与 `FolderLevelBuilder` 同规则）。

三个刻意的诚实取舍：

1. 路径为空/非法的消息**直接跳过**，不抛异常。
2. 来源人名只在消息确实记录了发送人时才显示；下钻层统一显示 `群聊`（见 §7.1）。
3. 文件夹行的大小是**上传时的消息快照**，之后有人往同前缀追加文件不会更新——下钻后以服务端清单为准。

### 7.1 下钻层的来源标注

**根层显示 `群聊·<发送人>`，下钻层统一显示 `群聊`。**

理由：`Proj_ChatMessage` 只记录了文件夹消息的发送人，**文件级的归属在数据模型里不存在**——一个文件夹里的每个文件是谁传的不可知。
下钻层若沿用文件夹发送人就是**臆造**归属。根层行有明确的消息来源，可以带人名。

## 8. 交互与只读门控

| 交互 | 行为 |
|---|---|
| 双击文件夹行 | `_path.Add(new NavLevel(vm.Name, vm.Domain))` → 重渲染面包屑 → `RefreshAsync()` |
| 双击聊天文件行 | `SaveFileDialog` → `_chatFile.DownloadToFileAsync(projectId, vm.RelativePath, savePath)`（Range 断点续传不变） |
| 双击管理文件行 | 走既有 `DownloadManagedAsync` |
| 双击历史文件行 | 走既有 `OpenHistorical`（本地存在则打开，否则提示「仅原上传机器可见」） |
| 工具栏「下载」按钮 | 聊天文件夹行**可用**：`OpenFolderDialog` → 第二个 `ChatFolderDownloader(_chatFile).RunAsync(...)` 整包下载。注意其并发守卫是**静态**的（按 目标目录+前缀），跨域撞同一目标目录仍被拒——这是好事 |
| 上传文件 / 上传文件夹 | `ApplyPermission` 里 `can = CanManage && CurrentDomain != Chat` → 聊天域内按钮禁用 |
| 拖拽 | 聊天域内 `Panel_DragEnter` 置 `e.Effects = None` |
| `UploadPathsAsync` 入口 | 追加拦截：聊天域 → `ShowStatus("群聊文件只读，不能在此上传")` 并 return（防御拖拽旁路） |
| 删除 | `DeleteBtn.IsEnabled = CanManage && vm is { Domain: FileDomain.Managed }` —— **历史行与聊天行都不可删**。注意**未选中**时 `vm` 为 null，属性模式不匹配 → 保持禁用（与既有 `vm is { IsHistorical: false }` 的 null 行为一致） |
| 下载按钮可用性 | `DownloadBtn.IsEnabled = vm is { Domain: not FileDomain.Historical }`（历史行沿用既有只读语义，聊天行可下载）。同样必须用 `is { ... }` 属性模式而非 `is not { ... }`，否则**未选中**时会变成可用 |
| 面包屑 | **文案不改**（根段仍叫「项目根」）。进入聊天域时状态栏常驻显示 `群聊文件（只读）`——比改面包屑更能说明"为什么上传按钮是灰的" |

### 8.1 刷新联动

- `OnUploadEvent`：现在只在 `snap is { Domain: ProjectFiles, Status: Completed }` 时刷新；改为**任一域 `Completed` 都刷新**
  （聊天域完成会产生新的 `MessageType=2` 消息 → 根层要多出一行）。
- 上传进度区**仍只显示 `ProjectFiles` 域**的任务（聊天任务照旧在群聊页签的进度区看），保持既有隔离与既有用例 `TC-PFPANEL-04` 的语义。

## 9. 错误处理

| 情形 | 表现 |
|---|---|
| FileServer 停机 | 根层：管理行清空 + 状态栏「文件服务未连接，点击「刷新」重试」；**聊天行仍然显示**（数据来自 DB，不依赖文件服务）。这是一处**行为改进**，需用例钉住，防将来被当 bug 改掉 |
| 聊天文件已被删（消息在、文件没了） | 行保留可看；下钻/下载时报错 → 状态栏 `ChatFileErrorText.ToDisplay(ex)`；不自动清理消息 |
| 无群聊权限 | **不显示聊天行** + 状态栏一次性提示「无该项目群聊权限，已隐藏群聊文件」 |
| 聊天消息 `FilePath` 为空/非法 | 派生时跳过该条，不抛 |
| `Proj_ChatMessage` 查询失败 | `Debug.WriteLine` + 不显示聊天行（与 `LoadHistorical` 的容错同构） |
| 聊天域内 `GetExistingAsync` / 上传 | 不可达（写路径已在 §8 全部拦掉） |

## 10. 契约面

### 10.1 签名不变（内部语义微调）

| 成员 | 变化 |
|---|---|
| `ProjectFilePanel.LoadAsync / RefreshAsync / RefreshPermissions / ShowNotSavedHint / CanManageResolver` | 签名全不变 |
| `ProjectChatPanel.OpenProjectAsync(int, string)` | 加**同项目幂等** |
| `ChatService.EnsureMembersAsync` / `CanAccessProjectChat` | 改为委托 `ProjectChatAccess`，**行为不变**（同数据集断言必须与改前一致） |

### 10.2 新增

```csharp
// QQCPA/Services/ProjectChatAccess.cs —— 「谁能看这个项目的群聊」，规则唯一一份
static async Task EnsureMembersAsync(SageLightDbContext db, int projectId);  // 幂等补齐成员表（保留 async，避免 UI 线程同步 I/O）
static bool CanAccess(SageLightDbContext db, int projectId);                 // admin 直通 / 模块 003 / 成员表（纯读，同步）

// QQCPA/Services/ProjectChatFiles.cs —— 消息 → 根层聊天行
sealed record ChatFileRowItem(string Name, bool IsFolder, long? Size, int? FileCount,
                              DateTime Time, string SenderName, string RelativePath);
static IReadOnlyList<ChatFileRowItem> LoadRootRows(IReadOnlyList<ProjChatMessage> messages);

// QQCPA/Controls/ProjectChatPanel.xaml.cs
public async Task CloseProjectAsync();   // Leave + 退订（窗口关闭时调用）
```

### 10.3 零改动

`ChatFileService`、`ChatUploadManager`、`ChatFolderDownloader`、`QQCPA.FileServer` 全部、`database/*.sql` 全部、
`Proj_ChatMessage` 表结构。

## 11. 测试与验证

沿用仓库两种手段（后端直测为主战场）。

### 11.1 后端直测（xUnit + `BackendSession`，`QQCPA Backend` 串行集合）

| 用例 | 断言 |
|---|---|
| **T1 派生纯函数** | ① 文件夹消息 → 文件夹行（来源/大小/文件数/时间齐全）② 多段文件消息 → 派生文件夹行且**不额外成行** ③ 单段文件消息 → 文件行 ④ 组内发送人不唯一 → 来源退化为「群聊」⑤ 空/非法 `FilePath` 跳过不抛 ⑥ 文件夹在前、名称升序 |
| **T2 权限提取回归** | admin 直通；有 003 但不在成员表且是项目关联人 → `EnsureMembers` 后为 true；无 003 → false；`ChatService` 两个委托方法在**同一数据集**上返回值与改前一致 |
| **T3 根层合成 E2E** | 真上传「聊天文件夹 + 聊天单文件 + 管理文件夹」→ `LoadAsync` → 根层行数与来源标签逐一断言 |
| **T4 下钻域路由** | 进聊天文件夹 → 清单来自 `/api/chat/*` 且与服务端一致；再下钻子目录仍是 chat 域；返回上级回根层 → 三类行并存 |
| **T5 同名跨域** | 造管理 `Photos` 与聊天 `Photos` → 根层两行同名；**分别下钻，各自清单互不串**（本次最易写错处） |
| **T6 只读门控** | 聊天域：上传/拖拽被拒 + 状态栏提示；选中聊天行：删除禁用、下载可用；选中历史行：删除与文件夹下载均禁用 |
| **T7 刷新联动** | 聊天域任务完成 → 根层自动出现新聊天行（无需手动刷新） |
| **T8 FileServer 停机语义** | 停服 → 管理行清空 + 「文件服务未连接」，**聊天行仍在** |
| **T9 群聊面板回归** | `ProjectChatPanelRenderTests` / `ChatFolderUploadE2ETests` / `ChatFolderDownload*` 全绿；新增「二次 `OpenProjectAsync` 不重置滚动」与「`CloseProjectAsync` 后不再收广播」 |
| **T10 窗口层** | `ProjectWindowFilePanelTests` 更新为双页签；列表页移除 `ChatPanel` 后的断言同步改掉 |

### 11.2 UI 层（FlaUI）— 如实标注盲区

- **可自动化**：右列两个页签存在且标题正确；未保存新项目时群聊页签显示提示且 `ChatPanel` 折叠；无权限态按钮禁用。
- **本机不可自动化（需交互式桌面会话执行）**：切页签驱动惰性加载、双击下钻、拖拽、原生文件/文件夹对话框。
  本机（RDP 会话）`SendInput` 被拒、`SetCursorPos` 返回 False，且折叠的 WPF 容器在 UIA 树中是无子元素的空壳。
  这些写成用例并以 `Skip` + 原因标注，**不假装跑通**。

### 11.3 环境前置（沿用既有三条）

- FileServer 运行时**全解决方案构建必失败**（锁自身 exe）——构建前先停。
- 跑后端测试前不能有 `QQCPA.exe` 在跑。
- 传输类测试前**手动启动** FileServer（应用不会自动拉起）。

## 12. 非目标（YAGNI）

- 从面板**删除**聊天文件/文件夹（会让消息与落盘脱钩，聊天域刻意不做删除）。
- 从面板**往聊天根上传**（会产生聊天里看不见的孤儿文件）。
- 两个存储根的物理合并（`2026-09-16 §2 存储路线` 的有意决策）。
- 聊天单文件的**逐文件发送人归属**（下钻层统一「群聊」）。
- 列表页未读提醒的替代物（右列删掉后不再有未读感知入口，明确接受）。
- 根层聊天大小的实时重算（以消息快照为准，下钻后以服务端为准）。
- 群聊面板既有能力（分页、下载、进度区）的任何行为变更。
- 聊天文件在文件面板中的搜索、按发送人筛选、按来源排序。

## 13. 已知遗留

1. **根层同名跨域两行只靠来源列区分**（管理 `Photos` 与聊天 `Photos`）。行模板加 📁/💬 图标区分可作后续改进，本次不做。
2. 聊天文件夹「大小」是上传时的消息快照，之后追加文件不更新——下钻后以服务端为准。
3. 根层每次刷新重查 `Proj_ChatMessage`（本项目数百行，可接受）。现有 `IX_Proj_ChatMessage_GroupID`（`GroupID, MessageID`）
   已覆盖前缀过滤，不加新索引。
4. 聊天域的行不参与任何写操作，因此面板既有的写路径（删除二次确认、上传任务队列、拖拽）不受影响。
5. 列表页移除群聊后，用户在列表页**无法感知新消息**（无未读徽标）。明确接受，见 §12。

## 14. 实施期修正（Δ）

1. **根层「本机 DB 行」统一在两个分支添加（2026-09-19，Task 4 评审裁定）**：§6.2 只描述了 `try` 分支的根层合成，
   但 §9 的「服务停机」一行要求聊天行仍显示——而该场景走的是 `catch` 分支。实现中把「历史行 + 聊天行」的添加
   抽为 `AddRootLocalRows()`，`try` 与 `catch` 两个分支都调用它。
   由此**历史行现在也能在文件服务停机时存活**：这与 §6.2「历史行维持现状…不在本次改动范围」的措辞有出入，
   故在此明确更正为**有意行为**——历史行与聊天行同为本机数据库派生、不依赖文件服务；停机时清空的只有管理行，
   `EmptyHint` 的可见性按 `_items.Count` 判定（任何分支只要有行就不显示空提示）。
   该行为由 `ProjectChatFileRowsTests` 的 TC-PCROWS-03 钉住（死端口 + 断言历史行仍可见）。
