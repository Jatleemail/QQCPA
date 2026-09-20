# 项目列表页右列（群聊 + 文件管理）— 设计文档

> 本文档是本次需求的约束性设计。它是前一份 spec（`2026-09-19-project-chat-in-window-design.md`）的**增量**：
> 那一份把群聊搬进项目编辑窗、把聊天文件并入文件管理面板；这一份把同一套右列接到项目**列表页**上。
> 两者落在同一分支 `feat/project-chat-in-window`（理由是 §11.4），共用同一套面板与同一条权限规则。

## 1. 目标与现状

### 1.1 本次需求

> 当用户在「项目信息」页面中，点击其中一行项目的时候，项目信息列表的右边也要出现被选中项目「群聊」和「文件管理」两个 tab；也就是说当项目信息列表中的一个项目被选中，那么在列表右边能看到该项目的群聊和该项目的文件管理。

### 1.2 现状（2026-09-19 实测）

- `ProjectListPage.xaml:27-32`：`RootGrid` 只有 3 列（`Auto, Auto, *`）——搜索面板 | 分隔条 | 表格，表格占满剩余宽度，**右列不存在**。
- `ProjectListPage.xaml.cs` 全文没有右列驱动代码；`ProjectGrid_MouseDoubleClick`（`:713`）双击打开编辑窗。
- 上一份 spec §5.4 曾**主动删除**列表页的群聊面板（`ProjectChatPanel` 与 `CurrentItemChanged` 订阅）。本次需求把它以「双页签右列」的形态请回来，因此 §5.4 的那条删除决定**在本次被取代**，其余决定不受影响。注意被取代的只是「列表页有没有群聊」，删除的**理由**（见 §3.2 依赖方向与 §12 代价）依然成立，故本次是带约束的请回：右列必须与编辑窗共用同一套实现（D3）。
- `ProjectWindow.xaml:564-581` 已经是需求描述的那个形状：`DXTabControl`（群聊页签 = `ChatNotSavedHint` + `ChatPanel`；文件管理页签 = `FilePanel`）。

### 1.3 关键事实（设计前提，均已核实）

| # | 事实 | 依据 |
|---|---|---|
| F1 | `ProjectListRow` 自身带 `ProjectId` / `Name` / `Status`（short） / `TransationGuid`；`Model` 是**懒加载**字段（`null!`，靠 `??=` 才落库查） | `ProjectListPage.xaml.cs:786-815`，`:728`，`:747` |
| F2 | 右列文件面板的写权限只看「项目状态 + 模块权限 + 特权用户」，**不看** `Model` 的其它字段 → 用行上已有的 `Status` 即可，无需为右列触发 `Model` 懒加载 | `ProjectWindow.xaml.cs:594-615` |
| F3 | `OpenProjectAsync` **已经**能处理 A→B 换项目：`ChatService.JoinProjectAsync` 内部会先离开旧组 | `ProjectChatPanel.xaml.cs:92-124`；`ChatService.cs:64-72` |
| F4 | 每个 `ProjectChatPanel` 持有**自己的** `ChatService` 实例（各自一条 `HubConnection`）→ 列表页面板与编辑窗面板互相独立，不存在「谁退了订阅」的串扰 | `ProjectChatPanel.xaml.cs:58` |
| F5 | `ChatService.JoinProjectAsync` 在未连接时 `return` **早于** `_currentProjectId = projectId`；而 `Reconnected` 处理器按 `_currentProjectId` 重新入组 → 断线期间换项目，重连后会加入**旧组** | `ChatService.cs:64-72` 与 `:43-50` |
| F6 | 文件面板的公开面已经够用：`LoadAsync(projectId)` / `RefreshAsync()` / `RefreshPermissions()` / `ShowNotSavedHint()` / `CanManageResolver` | `ProjectFilePanel.xaml.cs:92-167` |
| F7 | `LeaveProjectAsync` 已是 `virtual`（为直测可观察而开），`MarkReadAsync` 不是 | `ChatService.cs:75`，`:212` |
| F8 | `LoadData()` 会整体替换 `ProjectGrid.ItemsSource`（空结果时置 `null`），且**不**设置 `FocusedRowHandle` | `ProjectListPage.xaml.cs:258`，`:295` |
| F9 | 编辑窗关闭后列表页必然 `LoadData()`（`ShowDialog()==true` 分支） | `ProjectListPage.xaml.cs:730-733` |
| F10 | `ChatFileService` 已有 `serverUrl` 注入重载 → 给 `ChatService` 加同样的重载是本仓既有习惯，不是新发明 | `ChatFileService.cs:30-40` |

## 2. 已确认的产品决策

| # | 决策 | 来源 |
|---|---|---|
| D1 | **选中即加载两者**：选中行时文件清单与群聊内容立即就绪（含入群），点开「群聊」页签不再等待 | 用户选定 |
| D2 | **加载但不标已读**：选中只入群 + 拉消息，「标记已读」推迟到真正点开「群聊」页签 | 用户选定 |
| D3 | **视图 + 调度全抽共用**：把 `ProjectWindow` 右列抽成共用控件，连「何时加载哪个项目」的调度一并进去，`ProjectWindow` 改走共用接口；接受其右列需重新验收 | 用户选定 |

## 3. 总体架构

### 3.1 组件改动表

| 文件 | 动作 | 职责 |
|---|---|---|
| `QQCPA/Controls/ProjectRightColumn.xaml(.cs)` | **新建** | 双页签右列的**视图 + 面板生命周期 + 切换调度**，唯一一份 |
| `QQCPA/Services/ProjectContextSwitcher.cs` | **新建** | 纯类（无 WPF 依赖）：串行、末次胜、同项目去重的切换器 |
| `QQCPA/Services/ProjectFilePermission.cs` | **新建** | 文件面板写权限规则唯一一份（状态锁定 + 特权用户 + 模块权限） |
| `QQCPA/Services/ChatService.cs` | 改 3 处 | 意图记录修复（§7.2）、`MarkReadAsync` 转 `virtual`、加 `serverUrl` 重载与 `CurrentProjectIdForTest` |
| `QQCPA/Controls/ProjectChatPanel.xaml.cs` | 中改 | `OpenProjectAsync` 拆出 `PrepareProjectAsync` / `MarkReadCurrentAsync` |
| `QQCPA/Views/ProjectManagement/ProjectWindow.xaml` | 小改 | 右列 18 行 XAML → `<local:ProjectRightColumn x:Name="RightColumn"/>` |
| `QQCPA/Views/ProjectManagement/ProjectWindow.xaml.cs` | 中改 | 右列接线改走共用控件；权限属性委托给 `ProjectFilePermission` |
| `QQCPA/Views/ProjectManagement/ProjectListPage.xaml` | 中改 | 3 列 → 5 列，新增分隔条与右列，**初始折叠** |
| `QQCPA/Views/ProjectManagement/ProjectListPage.xaml.cs` | 中改 | `FocusedRowChanged` → 切换器；重载恢复；页面级刷新联动 |
| `QQCPA.UITests/*` | 新建/扩 | §10 |

### 3.2 依赖方向

```
ProjectListPage ─┐
                 ├─→ ProjectRightColumn ─→ ProjectChatPanel ─→ ChatService ─→ ChatService 意图
ProjectWindow  ──┘                     └─→ ProjectFilePanel ─→ ProjectFilePermission
                 ProjectContextSwitcher ←（宿主注入 activate/deactivate）
```

规则：**策略在宿主，机制在控件，纯逻辑在 Service。** 控件不认识「项目状态」「模块权限」「_isNew」，宿主也不认识「串行」「末次胜」。

## 4. 共用控件 `ProjectRightColumn`

### 4.1 视图边界

原样搬入 `ProjectWindow.xaml:564-581` 的全部内容：`DXTabControl`（`SelectionChanged`）→ 群聊页签（`Grid`：`ChatNotSavedHint` + `ChatPanel`）→ 文件管理页签（`FilePanel`，`x:Name="FileTabItem"`）。

宽度**不由控件决定**：宿主给列宽（编辑窗 300 固定；列表页 300 + `MinWidth 220` + 可拖拽分隔条）。

### 4.2 对外契约

| 成员 | 说明 |
|---|---|
| `ProjectFilePanel FilePanel` / `ProjectChatPanel ChatPanel` | 只读暴露，供宿主刷新权限与测试断言 |
| `Func<bool>? CanManageResolver` | 透传给 `FilePanel` |
| `void SetChatAvailable(bool available, string hint)` | `false` → **群聊页签内的面板**折叠、`hint` 可见（页签本身**仍存在**，点进去只有提示——与现状逐字一致，见 §5 第 2 条）；且此后**不**为任何项目 prepare（编辑窗的新建态） |
| `ChatLoadMode ChatLoadMode { get; set; }` | 见 §4.3 |
| `Task SelectProjectAsync(int projectId, string projectName)` | 序列化、末次胜、同项目去重（§6.3） |
| `Task CloseAsync()` | 退群 + 退订 + 面板清空 + `CurrentProjectId = 0` |
| `int CurrentProjectId` | 直测锚点（沿用既有 `...ForTest` 命名习惯） |

### 4.3 `ChatLoadMode`：唯一的策略开关

| | 选中行时 | 点开「群聊」页签时 |
|---|---|---|
| `LazyOnTab`（项目编辑窗，默认） | 不动 | `PrepareProjectAsync` + `MarkReadCurrentAsync` |
| `EagerOnSelect`（列表页） | `PrepareProjectAsync` | 仅 `MarkReadCurrentAsync` |

两个取值的差异**只此一处**。`LazyOnTab` 下点页签当且仅当该页签尚未为当前项目 prepare 过才 prepare（已就绪则只标已读，避免重复入群）。

### 4.4 解析期陷阱（两条，均有既有先例）

1. `DXTabControl` 在 XAML 解析期因首个页签被选中而**同步**触发 `SelectionChanged`，此刻文档顺序靠后的元素尚未构造。守卫必须是 `if (!IsInitialized) return;`（`ProjectWindow.xaml.cs:1344`、`:1380` 已各有一处）。控件内用**控件自身**的 `IsInitialized`。
2. 宿主在**构造函数**里读控件的子元素是安全的：`DXTabItem.Content` 在 XAML 解析期即构造（仓库内无 `ContentShowMode`）。这条是 `ProjectWindow` 现有 `InitRightColumn` 能在构造期跑的前提，搬迁后必须继续成立。

### 4.5 线程约束（决定切换器能不能是纯类）

`activate` 内部会改**绑定到 UI 的** `ObservableCollection`（`ProjectFilePanel._items`、`ProjectChatPanel._messages`）。跨线程改这类集合会抛 `NotSupportedException`。现有代码之所以合法，是因为 `LoadAsync` 全程**没有 `ConfigureAwait(false)`**，后续 await 都回到 WPF 的 `DispatcherSynchronizationContext`（UI 线程）。

因此切换器必须让「链」跑在**调用方的上下文**里，而不是线程池：

- 链的接力用 `await previous`（**不加** `ConfigureAwait(false)`）+ 紧接着调用 `PumpAsync`，前序已完成时同步续跑 → 首个 `await` 就捕获了调用方（UI）的上下文，此后每个续体都回到 UI 线程。若改用 `ContinueWith(..., TaskScheduler.Default)`，`PumpAsync` 会在线程池上开跑并**丢掉** UI 上下文，`activate` 随即跨线程改集合。
- 这样切换器本身保持**零 WPF 依赖**（它只要求「别丢调用方上下文」，这是普通 `async` 的默认行为），可直测性不受影响；UI 线程这件事由宿主在 `FocusedRowChanged`（本就在 UI 线程）上调用 `SelectAsync` 来保证。
- 两路加载在同一槽位内**并发**（`Task.WhenAll`），跨槽位**串行**——既不让群聊等文件清单，也不让两次切换重叠。

## 5. 项目编辑窗：行为不变清单

本次把 `ProjectWindow` 的右列改成走共用控件。下面 7 条**一律保留**，逐条进测试（验收证据 = 既有 `TC-PFWIN-01..07` 继续全绿）：

1. 构造期 `InitRightColumn`：默认页签 = 文件管理（`ProjectWindow.xaml.cs:112-123`）。
2. `_isNew` → 群聊**面板**折叠 + 「保存项目后可用」提示（同上 `:116-118`；页签本身仍在）。
3. 解析期页签选中不触发加载。
4. `MountRightColumn`：`CanManageResolver` + （有 `ProjectId` 时 `LoadAsync`，否则 `ShowNotSavedHint`）二选一（`:619-626`）。
5. 切到群聊页签才入群（`:1377-1386`）。
6. 窗口 `Closed` → 退群 + 退订（`:1402`）。
7. 三个刷新调用点保持：`BtnRefresh_Click`（`:843-844`）、`SetCurrentUserControl`（`:2081`）、`RefreshProjectFromDb`（`:2293-2294`）。

### 5.1 三处有意变化（净行为不变）

- **接线搬家**：`InitRightColumn` / `MountRightColumn` / `RightTabControl_SelectionChanged` / `Window_Closed` 的方法体改调用共用控件接口，语义不变。
- **面板拆分**：`ProjectChatPanel.OpenProjectAsync` 拆为 `PrepareProjectAsync`（不标已读）+ `MarkReadCurrentAsync`，再由前者组合回原语义 → **`ProjectWindow` 调用点零改动**（签名与成功路径的净结果都不变）。**但这不是纯粹的「净行为相同」**：mark-read 由 Join **之前**移到 Join **之后**，失败路径（Join 抛异常）上两者有别——详见 §7.1 的实施期修正（Δ）。这是本节清单里**唯一**一处有意的边界行为变化，且经判定新行为更正确。
- **权限规则外提**：`ProjectWindow` 的 `IsSuperUser` / `IsProjectChangeUser` / `CanManageProjectFiles` 三个私有属性改为委托 `ProjectFilePermission`，表达式逐字保留。这是 D3「不重复」的直接后果：列表页要用同一条规则，不能复制第二份。

## 6. 列表页接线

### 6.1 布局与空态

`RootGrid` 3 列 → 5 列：`搜索面板(Auto) | 分隔条(Auto) | 表格(*) | 分隔条(Auto) | 右列(Auto=300, MinWidth=220)`。

**初始不自动选中任何行 → 右列折叠**（需求原文是「点击一行…右边也要出现」，故不另造空态文案）；`LoadData()` 完成后显式 `FocusedRowHandle = -1`，把「谁都没选」变成确定状态，不依赖 `DXGrid` 是否隐式聚焦首行。

### 6.2 选中信号

`ProjectGridView.FocusedRowChanged` + `IsInitialized` 守卫（解析期陷阱同 §4.4）。

- 跟随**焦点行**，不跟 `IsSelected` 复选框列（批量勾选不改变右列显示的项目）。
- 幂等：重复触发同一行由切换器的同项目去重吸收（§6.3）。

### 6.3 切行调度 `ProjectContextSwitcher`

宿主注入 `activate(projectId)` / `deactivate(projectId)` 两个委托；控件不参与，故**不依赖 WPF，可直测**。

语义（每条进测试）：

| 语义 | 说明 |
|---|---|
| 严格串行 | 同一时刻只有一个项目的加载在飞。杜绝 `Leave(A)/Join(B)/Join(C)` 交叉 |
| 末次胜 + 合并 | 飞行中到来的选择**不排队**，只覆盖待办槽 → 方向键扫 10 行只落 1 次加载 |
| 同项目去重 | `projectId == CurrentProjectId` **且** `projectId == _desired` → 直接返回：不重连群、不重拉清单。**两个条件都必须有**（实施期修正）：只判 `CurrentProjectId` 是错的——当用户选了 B 又立刻选回 A 时，`CurrentProjectId` 仍是 A 而 `_desired` 已是 B，此时必须放行，否则挂起的 B 会照常生效、用户明明选了 A 却停在 B。反过来只判 `_desired` 会连「飞行中重选同一项目」也一并吞掉，从而失去一条「激活失败后可重选重试」的路。**「重选飞行中的同一项目」是本表唯一由泵的 `if (target == from) return;` 兜底的场景**（`SelectAsync` 的去重此时不生效），由 `TC-PSWITCH-07` 钉住 |
| 顺序显式化 | `deactivate(旧)` 先于 `activate(新)`，不再只靠 `ChatService` 内部顺手 leave |
| 关窗清 0 | `CloseAsync` → `deactivate(当前)` 且 `CurrentProjectId = 0` |

**关于「离组」的边界**：切换器只保证**顺序**；真正把连接从旧组挪走仍由 `ChatService.JoinProjectAsync` 的内部 leave 完成（F3）。显式 `deactivate` 负责面板侧状态（清消息、清进度区、断事件），不负责 hub 协议。

### 6.4 重载恢复

`LoadData()` 会重建 `ItemsSource`（F8），而它在**每次**编辑窗关闭后都会跑（F9）。约定：

1. 记住当前右列显示的 `ProjectId`。
2. 重载后该行仍在 → 重新聚焦（同项目走切换器去重 → **零重载、不闪**）。
3. 该行已不在（被删除 / 被搜索条件滤掉）→ `CloseAsync()`。
4. **页面级「刷新」/搜索额外调一次 `FilePanel.RefreshAsync()`**：否则用户按下页面「刷新」而右列文件清单纹丝不动，是明显的期望落差。群聊**不**重连——消息有 SignalR 实时推送。

### 6.5 权限来源与刷新解耦

- 写权限 resolver 用 `row.Status`（F1/F2）+ `Session.CurrentModuleId + "001"`，规则取自 `ProjectFilePermission`（与编辑窗同一份实现）。
- `LoadAsync` 是**唯一**会做 `EnsureMembersAsync` 写库的地方；`RefreshAsync` 只读缓存的 `_canSeeChatRows` 布尔（沿用前一份 spec §6.3）。

### 6.6 生命周期：什么时候退群（R1）

退群只发生在**三处**，`Unloaded` **不在其中**：

1. 选中行消失（被删除 / 被搜索滤掉）→ 切换器 `CloseAsync`。
2. 切到别的项目 → 切换器先 `deactivate(旧)`。
3. 宿主窗口关闭 → 页面随窗口一起销毁。

**裁定 R1：不把 `CloseAsync` 挂到 `Page_Unloaded`。** 依据：`DXTabControl` 切页签会卸载内容，把生命周期挂到 `Unloaded` 会在模块内切页签时反复入群退群——前一份 spec §5.2 正是踩过这个坑才把群聊生命周期从 `Loaded/Unloaded` 搬到显式方法。代价与「判断错了怎么改」见 §12 R1。

对应地，`Page_Loaded` 重新按记住的 `ProjectId` 走一次 `SelectAsync`（同项目被去重吸收，不重载、不闪），使「被卸载又重新可见」的页面保持一致。

## 7. `ProjectChatPanel`：Prepare / MarkRead 拆分

### 7.1 拆分契约

| 方法 | 语义 |
|---|---|
| `Task<bool> PrepareProjectAsync(int projectId, string projectName)` | 幂等守卫 → 置 `_projectId` → `EnsureMembersAsync` → 权限判定（无权则提示并返回 `false`）→ `JoinProjectAsync` → 断线横幅 → `LoadInitial` → `RenderUploadArea`。**不标已读** |
| `Task MarkReadCurrentAsync()` | 仅当 `_projectId > 0 && _canChat` 时 `_chat.MarkReadAsync(_projectId)` |
| `Task OpenProjectAsync(int projectId, string projectName)` | `if (await PrepareProjectAsync(...)) await MarkReadCurrentAsync();` —— 保留原签名与净语义，**旧调用点零改动** |

**顺序**：既有实现是 `MarkReadAsync`（`:117`）在 `JoinProjectAsync`（`:118`）**之前**。`OpenProjectAsync` 的组合把 `MarkReadCurrentAsync` 放到 `PrepareProjectAsync` 之后，即 MarkRead 从 Join 前移到 Join 后。两者都是「本机写 `Proj_MessageReadStatus` 表」；此顺序变化在 §5.1 记为有意变化。钉住的范围仅限**成功路径**：`TC-PCLIFE-06` 断言「有权 → 标了已读、且重复打开不重复标」。（早先此处曾声称也钉住「无权 → 没标」——**那句是错的**，无权路径的返回值当时无测试覆盖，见 §10.2 的更正。）

> **实施期修正（Δ）：`JoinProjectAsync` 抛异常时两者不等价——新行为更好，接受并记录。**
> 前文曾断言两者「与 hub 连接状态无关、无因果依赖」，**这句是错的**：`ChatService.JoinProjectAsync` 末尾的 `_hub.InvokeAsync("JoinProject", …)` **没有 try/catch**（`ChatService.cs:84`），连接中途断开或服务端方法抛错时它会向外抛。
> - **旧顺序**：Join 抛之前已标已读 → 群聊打开失败，未读却被消费掉了。
> - **新顺序**：Join 抛 → `PrepareProjectAsync` 向外抛 → `MarkReadCurrentAsync` 根本不执行 → 未读保留。
> 新行为**在失败路径上更正确**（打开失败不该消耗未读），且是 §7.1 拆分契约的必然结果（Prepare 不得标已读）。代价：这一失败路径**无测试**——要让 Join 确定性地抛，得把 `JoinProjectAsync` 也改成 `virtual` 再注入替身，属为边缘路径扩接口，本轮不做；记为已知遗留（§12）。

### 7.2 `ChatService` 意图记录修复（F5 的缺陷）

**缺陷**：断线时 `JoinProjectAsync(B)` 在 `if (!IsConnected) return;` 处返回，`_currentProjectId` 仍是旧值 A；重连后 `Reconnected` 处理器按 `_currentProjectId` 重新入组 → **加入 A，而面板显示的是 B**：静默接错群。

**修复**：`_currentProjectId` 的语义从「当前已加入的组」改为「**本面板意图所在的组**」，赋值移到连通性判断之前。`LeaveProjectAsync` 同理（未连接也要把意图清 0，否则已关闭的群会在重连时复活）。

```csharp
public async Task JoinProjectAsync(int projectId)
{
    var previous = _currentProjectId;
    _currentProjectId = projectId;       // 先记意图：断线也要记住「想在 B」
    await ConnectAsync();
    if (!IsConnected) return;
    if (previous > 0 && previous != projectId)
        await LeaveProjectAsync(previous);
    await _hub.InvokeAsync("JoinProject", projectId);
}

public virtual async Task LeaveProjectAsync(int projectId)
{
    if (_currentProjectId == projectId) _currentProjectId = 0;   // 先清意图
    if (!IsConnected) return;
    try { await _hub.InvokeAsync("LeaveProject", projectId); } catch { }
}
```

**可测性**：`ChatService` 加 `public int CurrentProjectIdForTest => _currentProjectId;`，以及承接 `serverUrl` 的构造重载（F10 的既有习惯）——后者让测试指向死端口，**确定性地**处于断线态，从而不依赖 `FileServer` 是否在跑。

> **实施期修正（Δ）**：实际落地为**两个**构造器——`ChatService() : this(null) { }` 转发给 `ChatService(string? serverUrl)`——而不是单构造器 + 默认参数。两者在一切调用点等价（无参形式照常解析），功能无差；此处以实际发布的形状为准。

> **必须是 `public` 而非 `internal`**：本仓**没有** `InternalsVisibleTo`（`RequireNoAppProcess` 虽标 `internal`，但它声明在测试程序集内部，不是跨程序集可见性的证据）。`internal` 的 seam 在 `QQCPA.UITests` 里根本编译不过。既有 `ProjectChatPanel.CurrentProjectIdForTest` 也正是 `public`。

## 8. 错误处理

| 场景 | 行为 |
|---|---|
| 文件服务未连接 | 沿用面板既有分支：清管理行、保留本机 DB 行、提示「文件服务未连接，点击刷新重试」（前一份 spec §6.2 / §14） |
| 群聊服务未连接 | 沿用「聊天服务未连接，仅查看历史消息」横幅；`PrepareProjectAsync` 不抛 |
| 无该项目群聊权限 | 面板内提示「您没有该项目的群聊权限」并禁用输入（既有 `:107-114`），右列与页签**不**折叠——与编辑窗行为一致 |
| `SelectProjectAsync` 期间抛异常 | 控件内吞并落 `Debug.WriteLine`（与 `LoadAsync`/`RefreshAsync` 既有风格一致），**不得**让列表页的选中流程炸掉 |

> **实施期修正（Δ）：本表的「吞进 Debug.WriteLine」对**项目编辑窗**是一次**用户可观察的行为变化**——计划已授权，但必须记账。**
> 改造前，窗口的 `OpenChatAsync`（`ProjectWindow.xaml.cs`，本次删除）在 `OpenProjectAsync` 抛异常时会 `MessageBox.Show("打开群聊失败: …")`；改造后，异常在共用控件内被吞成 `Debug.WriteLine`（`ProjectRightColumn.OpenChatOnTabAsync` 的 catch），**窗口不再有任何错误提示**。
> - **授权依据**：本表的原则是「控件内吞、不让宿主流程炸掉」，而列表页每次换行都弹窗显然更糟，故异常处理统一收进控件。
> - **代价**：`PrepareProjectAsync` 里 `JoinProjectAsync` 的 `_hub.InvokeAsync` 无 try/catch（§7.1 的 Δ），**已连接但该调用失败时**用户会看到一个空白群聊面板且**没有任何解释**——改造前会弹窗。这是「行为不变」清单里**唯一**未覆盖的用户可见差异。
> - **若判断错误**（即产品要求保留窗口的错误提示）：修法很小——控件把失败以事件形式抛给宿主（`public event Action<Exception>? ChatOpenFailed;`），窗口订阅后弹窗、列表页忽略，双方各取所需。已记入 §12 遗留，交终审与用户决定。
| 重载后行消失 | `CloseAsync()`（§6.4 第 3 条） |

## 9. 契约面

### 9.1 新增

- `QQCPA/Controls/ProjectRightColumn.xaml(.cs)`：§4.2 全部成员。
- `QQCPA/Services/ProjectContextSwitcher.cs`：`SelectAsync(int)` / `CloseAsync()` / `CurrentProjectId` / `Generation`；构造器吃 `Func<int,Task> activate, Func<int,Task> deactivate`。
- `QQCPA/Services/ProjectFilePermission.cs`：`bool CanManage(SageLightDbContext, short? status, string moduleCode)` / `bool IsSuperUser(SageLightDbContext)` / `bool IsProjectChangeUser(SageLightDbContext)`。
- `ProjectChatPanel`：`Task<bool> PrepareProjectAsync(int, string)` / `Task MarkReadCurrentAsync()`（`OpenProjectAsync` 保留原签名）。
- `ChatService`：`ChatService()` 与 `ChatService(string? serverUrl)`（前者转发给后者；实施期修正见 §7.2 的 Δ）；`public int CurrentProjectIdForTest`。

### 9.2 修改

- `ChatService.MarkReadAsync` → `virtual`（直测需要；`LeaveProjectAsync` 已开此先例 F7）。

### 9.3 零改动

`ProjectFilePanel`（本次不动）、`ProjectChatFiles`、`ProjectChatAccess`、`ChatFileService`、`FolderLevelBuilder`。

## 10. 测试与验证

沿用既有全局约束：后端/DB 测试类标 `[Collection("QQCPA Backend")]`；构造函数调 `TestConfigBootstrap.Ensure()`；探针命名 + `finally` 清理；固定 `ProjectId = 52987`；UI 层不可自动化项**如实 `Skip` 并写明理由**，不假装跑通。

本文所有 TC 编号是**占位意图**，不是最终号：实施期按自适应策略取该前缀下的下一个空闲号（防与既有用例撞号——`TC-PFWIN` 就这么撞过一次），撞号时以 grep 到的实际空闲号为准并回填本节。

### 10.1 直测（无 WPF）

| TC | 断言 |
|---|---|
| `TC-PSWITCH-01` | 串行：加载在飞时再来选择，**不并发** |
| `TC-PSWITCH-02` | 合并末次胜：飞行中连来 B/C/D → `activate` 只多调 1 次且入参是 D |
| `TC-PSWITCH-03` | 同项目去重：连选 A→A→A，`activate` 只 1 次 |
| `TC-PSWITCH-04` | 顺序：A→B 时 `deactivate(A)` 先于 `activate(B)` |
| `TC-PSWITCH-05` | `CloseAsync`：`deactivate(当前)` 且 `CurrentProjectId == 0` |
| `TC-PSWITCH-06` | 变异检验：把「末次胜」改成「排队全部执行」→ `TC-PSWITCH-02` 必须失败 |
| `TC-CHAT-07` | 断线 `JoinProjectAsync(B)` 后 `CurrentProjectIdForTest == B` |
| `TC-CHAT-08` | 断线 `LeaveProjectAsync(B)` 后 `CurrentProjectIdForTest == 0` |
| `TC-CHAT-09` | 变异检验：把 §7.2 的赋值挪回连通性判断之后 → 07/08 必须失败 |
| `TC-PFP-01` | `ProjectFilePermission` 真值表：未登录（调试）→ `true`；无模块记录 → `false`；Complete/Finish/Abort → `false`；非 NotStart 且无特权 → `false`；未启动 → 看 `CanModify` |
| `TC-PFP-02` | 特权用户绕过状态锁定（`IsProjectChangeUser` 为真 → 上述两条状态拒绝失效） |

### 10.2 控件级（`RunOnSta`，沿用既有 `ProjectFilePanel` 渲染测试的做法）

| TC | 断言 |
|---|---|
| `TC-PRCOL-01` | `LazyOnTab`：`SelectProjectAsync` 后群聊**未** prepare |
| `TC-PRCOL-02` | `EagerOnSelect`：`SelectProjectAsync` 后群聊**已** prepare，且**未**标已读 |
| `TC-PRCOL-03` | 点开群聊页签 → 标已读，且仅一次 |
| `TC-PRCOL-04` | `SetChatAvailable(false, hint)` → 群聊**面板**折叠 + 提示可见 + **页签仍在**；且 `EagerOnSelect` 下不为项目 prepare |
| `TC-PRCOL-05` | 构造控件（解析期陷阱）**不**触发 prepare |
| `TC-PRCOL-06` | `CloseAsync` → 面板 `_projectId` 归零 + 退群被调用 |
| `TC-PCLIFE-04` | `PrepareProjectAsync` 不标已读（`RecordingChatService.MarkReadRequests.Count == 0`）——**实施期修正**：属性实际名为 `MarkReadRequests`，本文早先误写作 `MarkReadCalls` |
| `TC-PCLIFE-05` | `MarkReadCurrentAsync`：有权且已打开 → 标一次。**实施期修正**：本文早先在此追加的「无权 → 不标」当时**无用例覆盖**——无权时 `MarkReadCurrentAsync` 自身的 `_canChat` 守卫会静默返回，断言不到任何东西 |
| `TC-PCLIFE-0N`（编号按自适应策略取下一个空闲号） | `PrepareProjectAsync` 对**无权**项目返回 `false` 且不标已读 —— **实施期补的用例**。原先 `return false` 的**第二个**分支（无权）无任何覆盖：把它变异成 `return true` 全套装仍绿；而 Task 5 会消费这个 bool（`chatOk`），故必须钉住 |
| `TC-PCLIFE-06` | `OpenProjectAsync` 净语义不变：有权 → 标了已读 |
| `TC-PLIST-01` | 列表页构造不抛；**等待 `LoadData` 跑完后的稳态**：右列折叠、`CurrentProjectId == 0`、**群聊未被 prepare**（第三项才是「自动展开」的真正代价所在，前两项各自都可能因瞬时状态而假绿）。**实施期修正**：原写「构造烟测」——那时的断言在构造器返回时就执行，早于 `LoadData` 的续体，故对隐式聚焦首行**结构上失明**；改用会泵消息的 runner 并在断言前等一拍 |
| `TC-PLIST-02` | 驱动真实的焦点行变化 → 右列指向该行项目并显示（移除 XAML 事件接线即转红）。**实施期修正**：原计划无此用例——没有它，本任务真正的行为无任何可失败断言 |

### 10.3 回归（D3 的验收证据）

- 既有 `TC-PFWIN-01..07` **必须继续全绿** —— 这是「`ProjectWindow` 右列行为不变」的硬证据。
- 既有 `TC-PCACC-*` / `TC-PCFILE-*` / `TC-PFDOM-*` / `TC-PCROWS-*` / `TC-PCNAV-*` / `TC-PCRO-*` / `TC-PCO-*` 全绿。

### 10.4 环境前置（沿用既有三条）

1. FileServer 运行时全解决方案构建必失败（锁自身 exe）→ 构建前先停。
2. 跑后端测试前不能有 `QQCPA.exe` 在跑。
3. 传输类测试前**手动**启动 FileServer；需要真实服务的测试开头调 `RequireServer()`。

**分支**：本次继续在 `feat/project-chat-in-window` 上做。理由：两个需求改的是同一组文件（`ProjectChatPanel` / `ProjectFilePanel` / `ProjectListPage` / `ProjectWindow` / `ChatService`），拆分支必然冲突；且 §5.1 的面板拆分对编辑窗是净零变化。

## 11. 非目标（YAGNI）

1. 列表页右列**不**提供「未选中」空态文案——未选中即折叠。
2. **不**做右列宽度的记忆/持久化。
3. **不**给 `ProjectWindow` 也改成 `EagerOnSelect`（编辑窗沿用惰性；理由：一次只服务一个项目，没有连点切项目的场景）。
4. **不**做聊天消息的增量预取或缓存（切回旧项目时重新 `LoadMessages`）。
5. **不**改 `BBSButton_Click`（论坛仍不在范围内）。
6. **不**处理「编辑窗与列表页同时显示同一项目」的去重——两条 `HubConnection` 各自独立、`MarkRead` 幂等，无正确性影响（§12 记为代价）。

## 12. 已知遗留与代价

**已知代价（D1/D2 的直接后果，不辩解）**

1. 方向键扫列表会实打实地入群/退群各 N 次（切换器只消除**重复**与**并发**，不消除换项目的语义成本）。
2. 未读小红点保留到真正点开「群聊」页签为止——用户扫过的项目仍显示未读。
3. 编辑窗与列表页同时显示同一项目时，进程内两条 `HubConnection` 加入同一个 SignalR 组。

**裁定**

- **R1（§6.6）**：页面 `Unloaded` 不退群。代价：用户离开列表页后，最后选中的那个项目的群组**仍被加入**，会继续收到该项目的消息推送（面板已不可见，`OnMessageReceived` 的渲染是无害的空转）。判断错误的代价：若产品上要求「离开页面即断」，需补挂 `Unloaded` 并接受切页签时的入退群抖动——是一处独立的小改动，不牵动其它设计。

**已知遗留**

4. §5.1 的权限规则外提会改动 `ProjectWindow` 已验收代码；风险由 `TC-PFWIN-01..07` 回归承接。
5. 前一份 spec §13 的遗留项（`EmptyHint.Text` 停机分支文案无测试）保持不变，本次不处理。
6. `ChatService` 的 `_currentProjectId` 语义变更（§7.2）波及两处读它的既有代码：`LeaveCurrentProjectAsync`（`:83-87`）的早退判断与 `Reconnected` 处理器（`:43-50`）的重新入组。两处在新语义下都是**期望行为**（前者此时会真正清一次意图，后者加入的是用户最后选中的项目），故本次一并按新语义审查，但**不**改其代码。
