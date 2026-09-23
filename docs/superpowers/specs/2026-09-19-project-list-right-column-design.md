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

> **第二轮修正（Δ₂，2026-09-21）：D2 修订为「群聊页签**可见**即视为已读」，D1 / D3 不变。**
> 起因是一条新需求：列表页点一行项目要**默认打开「群聊」**（原先默认停在「文件管理」，§5 第 1 条是编辑窗的规则）。
> 页签一旦默认停在群聊，D2 原来的**唯一**触发点（`RightTabControl.SelectionChanged`，即「切页签」）就永不触发了
> ——已经打开过的项目点行不再标已读，未读数会一直留着，看起来像坏了。故把产品规则收敛成一条：
> **「群聊页签可见」是标已读的唯一条件**。
> 落地形态：`ProjectRightColumn.SelectProjectAsync` 在 prepare **成功之后**补一次
> `MarkReadCurrentAsync(projectId)`，判据是 `_chatAvailable && IsChatTabSelected`——**不是** `ShouldPrepareOn()`：
> 列表页 `EagerOnSelect` 下即使用户人在「文件管理」，prepare 照跑（D1），但那份内容他没看见，不得消费未读。
> 传**捕获的** `projectId`（与 `OpenChatOnTabAsync` 同款），面板侧「仍是我的当前项目」守卫继续挡住与切行交叠的那次误标。
> 代价：按住方向键扫行时，扫过的项目也会被标已读——**这正是 D2 当初要避免的那件事**，现已明示接受（用户选定）。
> 编辑窗净变化为零：它默认停在「文件管理」，该条件不成立；且 `MountRightColumn` 只在 `Window_Loaded` 调一次。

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

> **实施期修正（Δ）：列表页的列宽改由页面的 `ColumnDefinition` 拥有（`SetRightColumnVisible` 一起切可见性与列宽）。**
> 初版把 `Width="300" MinWidth="220"` 写在**控件**上、列定义留 `Auto`，违背本节原则；而简单地把宽度搬到列上会**破坏 §6.1**：
> 固定列不因子元素 `Collapsed` 而消失（实测：折叠时列宽仍占 300、表格由 1600 缩到 1300）。
> 故落地形态是「列定义初值 0，展开时置 300/220、折叠时归 0/0」，只在**状态真变化**时写（否则每次换行都会把用户拖出的宽度打回 300）。
> 另一条实测：把控件上的 `Width` 直接删掉（留下 `MinWidth`）并不可行 —— `Auto` 列会取内容宽度 = 407，不是本节要的 300。
> 由 `TC-PLIST-03` 以 `Measure/Arrange` 钉住（本机 RDP 不渲染，但布局可算）；**分隔条的拖拽本身仍不可自动化验证**（需合成鼠标输入），留人工验收。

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
| `void SetProjectIdentity(int projectId, string projectName)` | **终审波次补记**：只记「本列在看哪个项目」这一身份，不加载、不联网、不落库。编辑窗的群聊打开路径依赖这个身份，而它必须在**构造期**就绪（`Window_Loaded` 的加载流程之外），故单独开口（§5 第 5 条）。实施期新增，此前**本节与 §9.1 都没有它** |
| `void SelectFileTabForTest()` | 直测锚点：模拟切到「文件管理」页签。与 `OpenChatTabForTestAsync` 配对，钉住「切走再切回『群聊』要重新标已读」（`TC-PRCOL-03`）；不给这个口，测试只能伸手够控件的私有 XAML 名 |
| `void SelectChatTab()` | **Δ₂ 新增**：把初始页签切到「群聊」。控件构造器仍默认「文件管理」（§5 第 1 条是编辑窗的规则），故「群聊优先」必须由宿主显式声明——与 `ChatLoadMode` 一样是「策略在宿主、机制在控件」。只切页签，不加载、不联网（此刻 `_pendingProjectId` 为 0，`SelectionChanged` 的守卫直接放行）。语义是**初始默认**，**不是**「每次选中项目都切回群聊」：用户手动切到「文件管理」后不再被拽回 |

### 4.3 `ChatLoadMode`：唯一的策略开关

| | 选中行时 | 点开「群聊」页签时 |
|---|---|---|
| `LazyOnTab`（项目编辑窗，默认） | 不动 | `PrepareProjectAsync` + `MarkReadCurrentAsync` |
| `EagerOnSelect`（列表页） | `PrepareProjectAsync` | 仅 `MarkReadCurrentAsync` |

两个取值的差异**只此一处**。`LazyOnTab` 下点页签当且仅当该页签尚未为当前项目 prepare 过才 prepare（已就绪则只标已读，避免重复入群）。

> **Δ₂：本表之外新增一条与页签**可见性**挂钩的标已读规则（§2 的 Δ₂）。** 选中项目时，若群聊页签**此刻可见**
> （`_chatAvailable && IsChatTabSelected`，与 `ChatLoadMode` 无关），prepare 成功后标一次已读。
> 与原有的「切页签标已读」取**并集**：页签从「文件管理」切回「群聊」仍标一次（`TC-PRCOL-03` 不变），
> 而页签**已经**在群聊上时点一行也标（新增，`TC-PRCOL-07`）。列表页默认停在群聊，故常规操作（点行）走的是后者。
> 两条规则的唯一判据都是「群聊此刻可见」——不存在「看不见群聊却被标已读」的路径。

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

本次把 `ProjectWindow` 的右列改成走共用控件。下面 7 条**一律保留**，逐条进测试（验收证据 = 既有 `TC-PFWIN-01..05` 与 `TC-PFWIN-07` 继续全绿——**不含 `TC-PFWIN-06`**：它在实施期被改写为列表页结构断言，见 §10.3 的 Δ）：

1. 构造期 `InitRightColumn`：默认页签 = 文件管理（`ProjectWindow.xaml.cs:112-123`）。**Δ₂：本条不变**——控件构造器仍默认「文件管理」（`TC-PRCOL-01` 钉住）；变的只是**列表页**：`ProjectListPage.InitRightColumn` 显式调 `SelectChatTab()`（§6.7）。
2. `_isNew` → 群聊**面板**折叠 + 「保存项目后可用」提示（同上 `:116-118`；页签本身仍在）。
3. 解析期页签选中不触发加载。
4. `MountRightColumn`：`CanManageResolver` + （有 `ProjectId` 时 `LoadAsync`，否则 `ShowNotSavedHint`）二选一（`:619-626`）。
5. 切到群聊页签才入群（`:1377-1386`）。
6. 窗口 `Closed` → 退群 + 退订（`:1402`）。
7. 三个刷新调用点保持：`BtnRefresh_Click`（`:843-844`）、`SetCurrentUserControl`（`:2081`）、`RefreshProjectFromDb`（`:2293-2294`）。

### 5.1 三处有意变化（净行为不变）

- **接线搬家**：`InitRightColumn` / `MountRightColumn` / `RightTabControl_SelectionChanged` / `Window_Closed` 的方法体改调用共用控件接口，语义不变。
- **面板拆分**：`ProjectChatPanel.OpenProjectAsync` 拆为 `PrepareProjectAsync`（不标已读）+ `MarkReadCurrentAsync`，再由前者组合回原语义 → **`ProjectWindow` 调用点零改动**（签名与成功路径的净结果都不变）。**但这不是纯粹的「净行为相同」**：mark-read 由 Join **之前**移到 Join **之后**，失败路径（Join 抛异常）上两者有别——详见 §7.1 的实施期修正（Δ），且经判定新行为更正确。
- **页签切换现在会重新标已读**（终审波次的 Δ）：改造前 `OpenProjectAsync` 由「本面板是否已打开过该项目」的幂等守卫拦下，同一个项目**再点开页签不会重标**；拆分后「已 prepared」与「已标已读」解耦，切走再切回「群聊」**每次都会重新标一次**已读。这是**有意的**（用户离开页签期间来了新消息，回来时必须重标，否则未读数永远留着），但确实是**第二处**边界行为变化——本节此前声称上述失败路径差异是「**唯一**一处有意的边界行为变化」，**那句是错的**。由 `TC-PRCOL-03` 钉住（切到文件管理再切回 → `MarkReadRequests` 由 1 变 2）。
- **权限规则外提**：`ProjectWindow` 的 `IsSuperUser` / `IsProjectChangeUser` / `CanManageProjectFiles` 三个私有属性改为委托 `ProjectFilePermission`，表达式逐字保留。这是 D3「不重复」的直接后果：列表页要用同一条规则，不能复制第二份。

## 6. 列表页接线

### 6.1 布局与空态

`RootGrid` 3 列 → 5 列：`搜索面板(Auto) | 分隔条(Auto) | 表格(*) | 分隔条(Auto) | 右列(固定，初值 0)`。
末列的列宽归**宿主**（§4.1 的 Δ）：列定义初值 0，由 `SetRightColumnVisible` 只在状态真变化时写成
展开 `300` / `MinWidth 220`、折叠 `0` / `0`——**不是** `Auto` 列，**也不**把宽度写在控件上。

**初始不自动选中任何行 → 右列折叠**（需求原文是「点击一行…右边也要出现」，故不另造空态文案）。

**实施期修正（Δ）：这里的机制句原先只写了「`LoadData()` 完成后显式 `FocusedRowHandle = -1`」——那句把**
**后果当成了机制，实施期实测证伪。** 真正的机制是 `LoadData` 全程把 `ProjectGridView_FocusedRowChanged`
**抑制**掉（`_suppressFocusEvents` 计数自增/自减，窗口 = 整段查询；因为赋值 `ItemsSource` 会让 `DXGrid`
**隐式聚焦首行**，那是加载行为不是用户行为）；`RestoreRightColumnAfterReload` 里的
`FocusedRowHandle = -1` 只是**在抑制窗口之后**把状态**显式**落实的那一步，不是防线本身。删掉抑制、
只留复位，首行的焦点事件在复位之前就已经跑过（实测：稳态下右列直接展开、EagerOnSelect 还会替首行项目入群）；
两者都删则连「谁都没选」也不再是确定状态（实测：句柄停在 0，行看着被选中而右列是折叠的，
由 `TC-PLIST-01` 的 `FocusedRowHandle != 0` 钉住）。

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
| 同项目去重 | `projectId == CurrentProjectId` **且** `projectId == _desired` → 直接返回：不重连群、不重拉清单。**两个条件都必须有**（实施期修正）：只判 `CurrentProjectId` 是错的——当用户选了 B 又立刻选回 A 时，`CurrentProjectId` 仍是 A 而 `_desired` 已是 B，此时必须放行，否则挂起的 B 会照常生效、用户明明选了 A 却停在 B。反过来只判 `_desired` 会连「飞行中重选同一项目」也一并吞掉（该句给出的理由「会失去一条『激活失败后可重选重试』的路」**已被本表下方的 Δ 推翻**：§8 落地后，那条路对同一项目本就不可达）。**「重选飞行中的同一项目」是本表唯一由泵的 `if (target == from) return;` 兜底的场景**（`SelectAsync` 的去重此时不生效），由 `TC-PSWITCH-07` 钉住 |
| 顺序显式化 | `deactivate(旧)` 先于 `activate(新)`，不再只靠 `ChatService` 内部顺手 leave |
| 关窗清 0 | `CloseAsync` → `deactivate(当前)` 且 `CurrentProjectId = 0` |
| **链不可杀**（终审波次补） | `RelayAsync` 必须吞掉前序链的故障（`try { await previous; } catch { }`）。`_chain` 是**单条**接力链：任一次 activate/deactivate 抛异常都会让链带着异常完成，而链上后续的 `await previous` 会**同步**抛出 —— 泵再也跑不到，切换器变成**一次性**的（列表页右列永久不响应选行、`CloseAsync` 也再退不了群）。宿主侧的 activate 是真实会抛的（§7.1 的 Δ：`JoinProjectAsync` 的 `_hub.InvokeAsync` 无 try/catch，且 `IsConnected` 与 invoke 之间不是原子的）。吞掉前序故障不改变调用方看到的错误：异常已在那一次 `SelectAsync` 返回的任务上如实浮出。由 `TC-PSWITCH-08` 钉住（首次 activate 抛异常 → 异常浮出，且后续 `SelectAsync(202)` 仍能到达 `activate(202)`） |

**关于「离组」的边界**：切换器只保证**顺序**；真正把连接从旧组挪走仍由 `ChatService.JoinProjectAsync` 的内部 leave 完成（F3）。显式 `deactivate` 负责面板侧状态（清消息、清进度区、断事件），不负责 hub 协议。

> **实施期修正（Δ，终审波次）：「同项目去重」那一行的后半句（「反过来只判 `_desired` 会失去一条『激活失败后可重选重试』的路」）已不成立——那条路在 §8 的吞异常落地之后是死的。**
> §8 的 Δ 把异常收进共用控件（`ProjectRightColumn.SelectProjectAsync` 是全域 catch），于是**即使里面的
> `PrepareProjectAsync` 抛了**，`activate` 交给切换器的仍是一个**正常完成**的任务，`PumpAsync` 照常执行
> `_current = target`：`_current` 被推进到一个**从未成功加入**的项目上。此后用户再选同一行，
> `SelectAsync` 的 `projectId == _desired && projectId == _current` 直接命中早退，**不会重试**。
> 即：对**同一项目**而言「激活失败 → 重选 → 重试」这条路已经死了；上面那句描述的是「只判 `_desired` 时反而
> **还能**重试」，与现实相反。**该表其余结论不变**：只判 `CurrentProjectId` 仍会选错项目（这是两个合取项
> 真正的理由，也是本行的主句）；「重选飞行中的同一项目由泵尾守卫兜底」仍由 `TC-PSWITCH-07` 钉住。
> **代价**：这条失败路径对用户是静默的（一张空白群聊面板、没有任何提示），已记在 §8 的 Δ 与 §12 第 10 条
> ——§7.1 的 Δ 记的是同一失败路径本身（`JoinProjectAsync` 的 `_hub.InvokeAsync` 无 try/catch），此处不重复记账。
> 让失败可重试（或至少可见）属产品决断，本轮不动代码，只把账改准。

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

### 6.7 两列宽度与默认页签（Δ₂ 新增，2026-09-21）

两条新需求：「列表页点一行项目默认打开『群聊』」（见 §2 的 Δ₂ 与 §4.2 的 `SelectChatTab`）与
「『项目编号』『项目名称』两列要能完全显示所有字符」。

**前一列的诊断**（实测，非推测）：两列原先固定 `Width="130"` / `"200"`，而库里
最长项目编号 20 字符（`京建华信工程[工字][2018]0001`）需 **168.3px**、最长项目名称 71 字需 **534.9px**
——固定宽度对任何长于它的值都只是把截断挪个位置。故两列改 `Width="Auto"`。
老系统那两列**本来就没有**写宽度（`<sdk:DataGridTextColumn Header="项目编号" Binding="{Binding Number}"/>`，
Silverlight DataGrid 默认按内容量），本次是回到同一条路数。

**选定机制**（用户选定）：只用列级 `Width="Auto"`，其余九列一律不动。实测行为：

| 时刻 | 项目编号 | 项目名称 | 其余九列 |
|---|---|---|---|
| 首屏渲染 | 155 | 454 | 不动 |
| 滚到最长名称那一行（71 字，需 534.9） | 155 | **537** ✓ | 不动 |
| 滚到最长编号那一行（需 168.3） | **179** ✓ | 480 | 不动 |

即：按**当前已渲染**的行量宽，滚到更长的一行会随之变宽。**代价**：滚动时列宽会随可见内容变宽/变窄
（454→537→480），即「列宽呼吸」——与老系统同机制。

**被否掉的替代方案**（均实测，留档以免重走）：

| 方案 | 实测结果 | 裁定 |
|---|---|---|
| `Width="Auto"` + `view.BestFitColumn(列)`，`BestFitMode.AllRows` | 一次覆盖全量 20524 行（179 / 694）且不随滚动变化；但**耗时 1415–3481ms/次**（UI 线程），且 694 比实际需要的 534.9 多占约 160px | **否**（用户选定） |
| `TableView.BestFitModeOnSourceChange="AllRows"` | 会把**11 列全部**按内容重排（实测 状态 80→34、项目助理 100→899） | **否**——超出「只动这两列」的授权 |
| 固定宽度（如 170/545，按当前数据量出来） | 覆盖今天的数据，但数据一长就静默失效 | 否 |

**实测到三个「拦不住」的旋钮**（都拦不住列级 auto best-fit，宽度仍是 179/537）：
`MaxWidth="130"`、`AllowBestFit="False"`、`TableView.AutoWidth="True"`。写在这里是为了下一个想「顺手夹一下」的人。

**用例 `TC-PLIST-05` 是全仓第一个建窗的用例**：DXGrid 是虚拟化网格，未 Show 的树上没有实体行，
Auto 列停在 **120 兜底值**（同一批实测：挂进真窗口后才变成 155/454）。故「滚到最长那一行，列宽装得下它」
这条断言必须真渲染（本机 RDP 会话实测可渲染，三次运行数值一致）。
该用例的另一半是**结构断言 + 其余九列逐列等值比对**——后者钉住「只动这两列」这条获批边界。

## 7. `ProjectChatPanel`：Prepare / MarkRead 拆分

### 7.1 拆分契约

| 方法 | 语义 |
|---|---|
| `Task<bool> PrepareProjectAsync(int projectId, string projectName)` | 幂等守卫 → 置 `_projectId` → `EnsureMembersAsync` → 权限判定（无权则提示并返回 `false`）→ `JoinProjectAsync` → 断线横幅 → `LoadInitial` → `RenderUploadArea`。**不标已读** |
| `Task MarkReadCurrentAsync(int projectId)` | 仅当 `projectId > 0 && projectId == _projectId && _canChat` 时 `_chat.MarkReadAsync(projectId)`。**签名为终审波次修正**：原为无参、读 `_projectId`，见下方 Δ |
| `Task OpenProjectAsync(int projectId, string projectName)` | `if (await PrepareProjectAsync(...)) await MarkReadCurrentAsync(projectId);` —— 保留原签名与净语义，**旧调用点零改动** |

> **实施期修正（Δ）：`PrepareProjectAsync` 加了世代守卫，`MarkReadCurrentAsync` 改为显式接收 `projectId`（终审波次）。**
> §7.1 原表只写了幂等守卫（同项目），那只能挡住**同项目**的重入。而本面板有**三条**入口：列表页切行（`SelectProjectAsync`）、
> 点开群聊页签（`OpenChatOnTabAsync`）、关面板；后两条**不经过切换器**，故可以交叠。交叠的后果正是本分支要修的缺陷：
> 切行 A 的调用挂在 `EnsureMembersAsync`（真库查询）里，此时点开页签又发起一次（此刻 `_pendingProjectId` 仍是 A），
> 用户再点行 B → 泵跑完 `activate(B)` 并入组 B；随后最早那次续跑，`JoinProjectAsync(旧项目)` 把 hub 的**意图改回**旧项目，
> `LoadInitial()` 再渲染旧项目的消息 —— **面板显示 B、连接却在 A**。
> 落地修法（不新增控件↔切换器耦合）：`PrepareProjectAsync` 用既有的 `_loadStamp` 作世代号（`var stamp = ++_loadStamp`），
> **每个 await 之后**核对，过时即 `return false` 并丢弃后续动作（不再入群、不渲染消息）；`CloseProjectAsync` 也自增世代号，
> 使 in-flight 的 prepare 不会在关闭后复活群组。同时 `MarkReadCurrentAsync` 改为接收 `projectId` 并核对它**仍是**面板当前项目 ——
> 否则与切行交叠的点页签调用会把**新选中**的项目标成已读，而它的页签从未被点开过。
> **已补测（终审波次，Δ）**：交叠本身原先**没有确定性用例**——要让 `EnsureMembersAsync` 停在指定时刻，得注入替身；
> 当时的裁定是「属为边缘路径扩接口，故不做」，**该裁定已被推翻**：这是**正常用户动作**（加载期间点开群聊页签 / 关面板 /
> 再切行）的失败路径，其失败形态正是本 spec 要杀的缺陷，不是边缘错误路径。故 `EnsureMembersAsync` 已开 `virtual`
> （与既有的 `LeaveProjectAsync`、`MarkReadAsync` 同一路数），并补了三条直测：
> `TC-PCLIFE-09`（切行挂在真库查询里、用户改选另一个项目 → 被取代的那次不得入群，钉住**第一个检查点在入群之前**）、
> `TC-PCLIFE-11`（关面板 → in-flight 的那次不得复活群组，钉住 `CloseProjectAsync` 的世代号自增）、
> 以及 `TC-PCLIFE-10`（同项目重入不得杀掉在飞的那次，钉住幂等早退在世代号自增**之前**）。
> **仍未钉住**：**第二个检查点**（`JoinProjectAsync` 之后、`LoadInitial` 之前那行）——它两侧之间只有 `JoinProjectAsync`
> 一个 await，而那一个仍不是 `virtual`，造不出「Join 中途被取代」的确定性交叠；实测**单独**删掉那一行，全部用例仍绿。
> `MarkReadCurrentAsync` 的显式 `projectId` 这一半有确定性用例（`TC-PCLIFE-08`）。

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
  - **实施期修正（Δ）**：`SetProjectIdentity(int, string)` 与直测锚点 `SelectFileTabForTest()` 是实施期新增的
    公开成员（前者见 §4.2 的补记，后者为 `TC-PRCOL-03` 的页签往返所需），本行原先的「§4.2 全部成员」并未涵盖它们
    ——回填后已涵盖。
- `QQCPA/Services/ProjectContextSwitcher.cs`：`SelectAsync(int)` / `CloseAsync()` / `CurrentProjectId`；构造器吃 `Func<int,Task> activate, Func<int,Task> deactivate`。

> **实施期修正（Δ）**：本行原先还列了一个 `Generation` 成员——**计划与实现里都没有它**（`grep Generation` 只命中本行），
> 实现也不需要它：串行与末次胜由 `_desired` / `_current` 两个字段加「泵尾守卫」完成（§6.3），没有版本号可言。
> 契约面以代码为准，此处删去该成员。
- `QQCPA/Services/ProjectFilePermission.cs`：`bool CanManage(SageLightDbContext, short? status, string moduleCode)` / `bool IsSuperUser(SageLightDbContext)` / `bool IsProjectChangeUser(SageLightDbContext)`。
- `ProjectChatPanel`：`Task<bool> PrepareProjectAsync(int, string)` / `Task MarkReadCurrentAsync(int projectId)`（`OpenProjectAsync` 保留原签名）。**签名与世代守卫的实施期修正见 §7.1 的 Δ**（原为无参 `MarkReadCurrentAsync()`）。
- `ChatService`：`ChatService()` 与 `ChatService(string? serverUrl)`（前者转发给后者；实施期修正见 §7.2 的 Δ）；`public int CurrentProjectIdForTest`。

### 9.2 修改

- `ChatService.MarkReadAsync` → `virtual`（直测需要；`LeaveProjectAsync` 已开此先例 F7）。
- `ChatService.EnsureMembersAsync` → `virtual`（**终审波次追加**，理由同上一行：§7.1 的 Δ 里那两行世代守卫
  **都**紧跟在这个 await 之后，「一次 prepare 被另一次调用取代」只能在它的中途发生，故要注入替身把它停住；
  由 `TC-PCLIFE-09` / `TC-PCLIFE-10` / `TC-PCLIFE-11` 使用——**终审修正**：原漏列 `TC-PCLIFE-10`，而它才是最依赖该缝的那个（它的飞行窗口**就是**那道闸门）。

### 9.3 零改动

`ProjectFilePanel`（本次不动）、`ProjectChatFiles`、`ProjectChatAccess`、`ChatFileService`、`FolderLevelBuilder`。

## 10. 测试与验证

沿用既有全局约束：后端/DB 测试类标 `[Collection("QQCPA Backend")]`；构造函数调 `TestConfigBootstrap.Ensure()`；探针命名 + `finally` 清理；固定 `ProjectId = 52987`；UI 层不可自动化项**如实 `Skip` 并写明理由**，不假装跑通。

本文所有 TC 编号是**占位意图**，不是最终号：实施期按自适应策略取该前缀下的下一个空闲号（防与既有用例撞号——`TC-PFWIN` 就这么撞过一次），撞号时以 grep 到的实际空闲号为准并回填本节。

### 10.1 直测（无 WPF）

**实施期修正（Δ）：本表已按实施后的实际编号逐条回填**（§10 前言要求的那个动作）。原表有两处系统性偏差：

- **编号互换**：原 `TC-PSWITCH-01..04` 四条与实现的实际编号两两互换（原 01↔04、02↔03）；断言内容本身一字未改。
- **未落地号**：`TC-CHAT-07/08/09` 三个号并未存在——两个意图用例实际落在 `TC-CHAT-01/02`，
  而「把 §7.2 的赋值挪回连通性判断之后」是**变异指令**而非用例（其证据见 §14）。
  实施期按自适应策略在该前缀下取空闲号，落到 `TC-CHAT-01..05`。

| TC | 断言 |
|---|---|
| `TC-PSWITCH-01` | 顺序：A→B 时 `deactivate(A)` 先于 `activate(B)` |
| `TC-PSWITCH-02` | 同项目去重：连选 A→A→A，`activate` 只 1 次 |
| `TC-PSWITCH-03` | 合并末次胜：飞行中连来 B/C/D → `activate` 只多调 1 次且入参是 D |
| `TC-PSWITCH-04` | 严格串行：加载在飞时再来选择，**不并发** |
| `TC-PSWITCH-05` | `CloseAsync`：`deactivate(当前)` 且 `CurrentProjectId == 0` |
| `TC-PSWITCH-06` | 未选任何项目时 `CloseAsync` 是空操作（原表此号写的是变异指令，实施期改用作真实用例） |
| `TC-PSWITCH-07` | 重选「已在飞行中的」项目不产生多余的退/激对（**实施期补的用例**；§6.3 唯一由泵尾守卫兜底的路径） |
| `TC-PSWITCH-08` | activate 首次抛异常：异常浮出，**但切换器不得被永久毒死**（后续 `SelectAsync(202)` 仍须到达 `activate(202)`）。**终审波次补的用例**，钉住 §6.3 新记的「链不可杀」；它对未修复的代码**是会失败的**（实测红：`RelayAsync` 的 `await previous` 同步抛出，泵再也跑不到） |
| `TC-CHAT-01` | 断线 `JoinProjectAsync(B)` 后 `CurrentProjectIdForTest == B`（原表写作 `TC-CHAT-07`） |
| `TC-CHAT-02` | 断线 `LeaveProjectAsync(B)` 后 `CurrentProjectIdForTest == 0`（原表写作 `TC-CHAT-08`） |
| `TC-CHAT-03` | 断线 A→B：意图是 B（重连时加入的是 B 而不是 A） |
| `TC-CHAT-04` | 断线 `Leave` 一个**不是**当前意图的项目：意图不得被清掉 |
| `TC-CHAT-05` | 已连接 A→B：先离开 A（`previous` 快照不可省） |
| `TC-PFP-01` | 未登录（调试/离线）→ `true`，且不受项目状态影响 |
| `TC-PFP-02` | 已登录但无该模块权限记录 → `false` |
| `TC-PFP-03` | Complete/Finish/Abort → `false`（连特权用户也拦：这一条排在特权绕过之前；Theory 3 行） |
| `TC-PFP-04` | 未启动 → 看模块 `CanModify`（真则 `true`、假则 `false`） |
| `TC-PFP-05` | 已启动 + 无项目修改特权 → 状态锁定 `false` |
| `TC-PFP-06` | 已启动 + 有项目修改特权 → 绕过状态锁定，回到 `CanModify` |
| `TC-PFP-07` | 无项目上下文（`status == null`）→ 直接看 `CanModify` |
| `TC-PFP-08` | `moduleCode` 参数真的被用上（传与 `CurrentModuleId + "001"` 不同的码 → `false`） |

`TC-PFP-*` 同样按实施形态展开：原表 `TC-PFP-01` 一行写的是整张真值表、`TC-PFP-02` 一行写的是特权绕过，
实施期拆成每分支一例——01/02/04/05/07 各一条，`03` 覆盖三条终态，`06` 是特权绕过，`08` 钉住 `moduleCode` 参数——
共 8 条、10 个 xUnit 行（`03` 是 3 行 Theory）。实施期另补三条：`TC-PSWITCH-07`（Task 4 评审暴露的覆盖缺口，
见 §14 #10/#12）与 `TC-CHAT-04/05`（Task 2 修复轮：后者钉住 `previous` 快照，前者钉住 `Leave` 的意图守卫）。

### 10.2 控件级（`RunOnSta`，沿用既有 `ProjectFilePanel` 渲染测试的做法）

| TC | 断言 |
|---|---|
| `TC-PRCOL-01` | `LazyOnTab`：`SelectProjectAsync` 后群聊**未** prepare |
| `TC-PRCOL-02` | `EagerOnSelect`：`SelectProjectAsync` 后群聊**已** prepare，且**未**标已读 |
| `TC-PRCOL-03` | 点开群聊页签 → 标已读；**切到「文件管理」再切回 → 再标一次**（**终审波次改写**：原为「再点一次幂等 → 仍为 1」，那条断言**无法因生产代码而失败**——`OpenChatTabForTestAsync` 把 `SelectedItem` 设成已选中的页签（不触发事件）并返回已完成的任务，唯一能让它变红的是改这个测试助手本身；且「每项目一次」本来就**不是**产品规则，见 §5.1 的 Δ。现断言 `MarkReadRequests` 由 1 变 2） |
| `TC-PRCOL-04` | `SetChatAvailable(false, hint)` → 群聊**面板**折叠 + 提示可见 + **页签仍在**（不注入面板，纯构造期断言，不涉及项目） |
| `TC-PRCOL-05` | 群聊不可用 + `EagerOnSelect`：`SelectProjectAsync` 后**仍不** prepare（原表此号写的是另一件事，见下方 Δ） |
| `TC-PRCOL-06` | `CloseAsync` → `CurrentProjectId == 0` 且群聊面板 `_projectId` 归零（退群**调用**不在此断言，由 `TC-PCLIFE-01` 的 `LeaveRequests == [52987]` 钉住） |
| `TC-PRCOL-07` | **Δ₂ 新增**：群聊页签可见时选中项目即标已读（`SelectChatTab()` → `SelectProjectAsync(52987)` → `MarkReadRequests` 由 0 变 1）；随后切到「文件管理」再选**另一个项目**（`52986`）→ **仍为 1**。会让它红的情形：删掉 `SelectProjectAsync` 里那次 `MarkReadCurrentAsync` 调用（实测 0）；或把条件放宽成「选中就标」（去掉 `IsChatTabSelected`，实测该变 2）。**实施期修正（Δ）**：负向那一半初版用的是**同一个项目**，被面板的幂等早退（返回 `false`，于是 `chatOk == false`）整个掩盖——实测**去掉页签条件它仍然全绿**（不咬，与 §12 第 9 条的「缺席式断言」同型）。改成换项目（`52986`）后，该变异实测红（`Expected: 1 / Actual: 2`）；同时补了一条前置断言：负向那次 `prepare` 真的成功了（入群意图落到 `52986`——`JoinProjectAsync` 排在权限判定**之后**，意图能落到 B 即证明权限判定已过） |
| `TC-PCLIFE-04` | `PrepareProjectAsync` 不标已读（`RecordingChatService.MarkReadRequests.Count == 0`）——**实施期修正**：属性实际名为 `MarkReadRequests`，本文早先误写作 `MarkReadCalls` |
| `TC-PCLIFE-05` | `MarkReadCurrentAsync`：有权且已打开 → 标一次。**实施期修正**：本文早先在此追加的「无权 → 不标」当时**无用例覆盖**——无权时 `MarkReadCurrentAsync` 自身的 `_canChat` 守卫会静默返回，断言不到任何东西 |
| `TC-PCLIFE-07` | `PrepareProjectAsync` 对**无权**项目返回 `false` 且不标已读 —— **实施期补的用例**（原计划只留空号 `TC-PCLIFE-0N`，实施期按自适应策略取到 `07`）。原先 `return false` 的**第二个**分支（无权）无任何覆盖：把它变异成 `return true` 全套装仍绿；而 Task 5 会消费这个 bool（`chatOk`），故必须钉住 |
| `TC-PCLIFE-08` | 标记已读只认「仍是当前项目」的 id：交叠的页签打开不得把新选中的项目标已读。**终审波次补的用例**（§7.1 的 Δ）；会让它红的情形：删掉 `MarkReadCurrentAsync` 里 `projectId != _projectId` 那一项（实测：请求列表变成 `[52988]`） |
| `TC-PCLIFE-06` | `OpenProjectAsync` 净语义不变：有权 → 标了已读 |
| `TC-PCLIFE-09` | 交叠的两次 prepare：一次挂 `EnsureMembersAsync`（真库查询）期间用户改选另一个项目 → 被取代的那次**不得入群**（观察「hub 意图」，`ChatService.CurrentProjectIdForTest`：没请求过 `JoinProjectAsync(旧项目)`）。**终审波次补的用例**（§7.1 的 Δ）。会让它红的情形：**只**删第一个检查点 → 意图被改写回旧项目（实测 `Expected: 52986 / Actual: 52987`）；两个检查点都删 → 它还自报 `true`（实测）。本条同时说明「入群之前必须有一个检查点」：**第二个检查点在也挡不住**意图被改写 |
| `TC-PCLIFE-10` | 飞行中的同项目重入：幂等早退必须在 `var stamp = ++_loadStamp;` **之前**（早退在自增之后，一次多余的同项目重入就会杀掉在飞的那次——它自增后返回，在飞那次核对世代号即作废）。**终审波次补的用例**（评审指出的未钉点）。会让它红的情形：把自增挪到守卫之前 → 四处一起变（实测世代号 2→3、在飞那次被丢弃、hub 意图停在旧项目 52986、面板停在空态 0 条）；把早退的 `return false;` 改成 `return true;` → 红在 `Assert.False(redundantResult)`（实测） |
| `TC-PCLIFE-11` | 关面板时正挂着一次 prepare：`CloseProjectAsync` 的世代号自增必须让那次续跑作废——否则它会在关闭之后重新入群（面板已释放、连接却加入旧项目）。**终审波次补的用例**（§7.1 的 Δ）。会让它红的情形：删掉 `CloseProjectAsync` 里的 `_loadStamp++;` → 实测 `Assert.False(preparedInFlight)` 红（它一路跑到入群），且 hub 意图由 0 变 52987 |
| `TC-PLIST-01` | 列表页构造不抛；**等待 `LoadData` 跑完后的稳态**：右列折叠、`CurrentProjectId == 0`、**群聊未被 prepare**（第三项才是「自动展开」的真正代价所在，前两项各自都可能因瞬时状态而假绿）。**实施期修正**：原写「构造烟测」——那时的断言在构造器返回时就执行，早于 `LoadData` 的续体，故对隐式聚焦首行**结构上失明**；改用会泵消息的 runner 并在断言前等一拍。**终审波次补第四项**：`Assert.NotEqual(0, FocusedRowHandle)`——原先删掉 `RestoreRightColumnAfterReload` 里的 `FocusedRowHandle = -1` 一行，全部用例仍绿，「把谁都没选变成确定状态」这个**声明目的本身**无人守（实测：删掉后句柄变 0，本项红；而同一打印里的 `visibility`/`current`/`群聊已准备` 三项不变，正说明危害只被这一项逮住） |
| `TC-PLIST-02` | 驱动真实的焦点行变化 → 右列指向该行项目并显示（移除 XAML 事件接线即转红）。**实施期修正**：原计划无此用例——没有它，本任务真正的行为无任何可失败断言 |
| `TC-PLIST-03` | 右列**列宽**归宿主：折叠时列宽 0（表格拿满 1600），走真实选中路径后列宽 300（表格让出 300 + 3px 分隔条）。**终审波次补的用例**（§4.1 的 Δ）。用 `Measure/Arrange` 在未 Show 的树上取 `ColumnDefinition.ActualWidth`（本机 RDP 不渲染，但布局可算）：把 XAML 列宽写成 300 → 折叠项红（实测 0→300）；删掉 `SetRightColumnVisible` 的列宽赋值 → 展开项红（实测 300→220）。**分隔条拖拽本身仍不可自动化验证** |
| `TC-PLIST-04` | **Δ₂ 新增**：列表页右列默认停在「群聊」——构造期即为「群聊」，`LoadData` 落地后仍是，且**走真实路径点一行**（设焦点行 → 右列展开）后看到的仍是「群聊」（同时断言点行真的生效：`current == 焦点行项目`、`Visibility == Visible`）。会让它红的情形：删掉 `InitRightColumn` 里的 `SelectChatTab()`（实测红） |
| `TC-PLIST-05` | **Δ₂ 新增（全仓第一个建窗用例）**：项目编号/项目名称两列 `Width.IsAuto == true`、**其余九列逐列等值比对**（`=40，状态=80，节点=100，报告修改=80，业务人员=90，服务类型=100，开始日期=100，项目经理=80，项目助理=100`）、且真渲染后滚到最长的那一行时列宽装得下它的完整文本（实测：编号 179 ≥ 168.3、名称 537 ≥ 534.9）。会让它红的情形：两列写回固定宽 130/200（**结构项与行为项都会红**——实测行为项的失败消息为「项目编号列 130px 装不下…168.3px」，只是平时被结构项抢先短路）；或引入 `BestFitModeOnSourceChange`（九列比对项红）。**诚实记账**：行为项无法被「局部的」变异独立打红——`MaxWidth`、`AllowBestFit="False"`、`AutoWidth="True"` 三个旋钮实测都拦不住列级 auto best-fit（§6.7），故它验证的是「选定机制在本机的真实数据上确实够宽」，不是钉住我自己写的某一行 |

> **实施期修正（Δ）**：原表的 `TC-PRCOL-04` 把两件事写在一行（不可用时的折叠 + `EagerOnSelect` 下不 prepare），
> 实施期拆成 04（折叠/提示/页签仍在）与 05（不可用即不 prepare）两条；而原表 `TC-PRCOL-05` 的
> 「构造控件（解析期陷阱）**不**触发 prepare」**没有**对应用例——与 §4.4 的 Δ 一致（该守卫是纵深防御：解析期
> `_pendingProjectId` 必为 0，失败态被第二道判断掩盖）。那条意图里**可测**的一半由 `TC-PRCOL-01` 的
> `defaultIsFileTab` 承担——XAML 里群聊页签声明在前，构造器不显式改回 `FileTabItem` 就会红。

### 10.3 回归（D3 的验收证据）

**实施期修正（Δ）：`TC-PFWIN-06` 已被改写，不再是「编辑窗右列不变」的证据。**
它原本（`ProjectListPage_NoChatPanel`）钉的是**上一份 spec §5.4** 的决定（列表页不放群聊：`RootColumns == 3`、
页面 NameScope 里查不到 `ChatPanel`），而本 spec §1.2 **明文取代**了那条决定，故原断言在新结构下必红。
改写后的 `TC-PFWIN-06` 断言**列表页**的新结构 7 项（5 列 / 第 3 列是 `*` / 右列挂在末列 / 分隔条在第 4 列 /
初始 `Collapsed` / `ChatLoadMode == EagerOnSelect` / 右列已挂载），其中「第 3 列是 `*`」一项已用变异实测咬住（§14）。
不得为让它变绿而保留旧断言。

- 因此「编辑窗右列行为不变」的硬证据是 `TC-PFWIN-01..05` + `TC-PFWIN-07`（6 条，均经 `ColumnOf(window)` 取到共用控件后断言）。
- 既有 `TC-PCACC-*` / `TC-PCFILE-*` / `TC-PFDOM-*` / `TC-PCROWS-*` / `TC-PCNAV-*` / `TC-PCRO-*` / `TC-PCO-*` 全绿。

**基线失败的构成（Task 8 实测，供后续跑套件者对账）**：全量套件在**本机当前环境**下恒定有 37 个失败，
而**净基线**（计划前一步 `3660108`）与**分支**（`627c986`）的失败**逐条相同**——35 条来自共享 `AppFixture`
的登录前置（`前置登录失败：Operation timed out. (0x80131505)`；`QQCPA App` collection 一次登录失败即级联，
单独跑 `TC-LOGIN-01/02` 时 3 次里有 2 次通过，属环境/时序问题），另 2 条是既有库侧缺陷
（`TC-CONFLT-01/02`：`The required column 'IsEditor' was not present in the results of a 'FromSql' operation.`）。
两者都与本计划无关（净基线里同样存在），故本节的验收判据是**净基线与分支的失败集完全一致**，
而**不是**「失败数为 6」：Task 7 报告的 286/6/6/298 与 288/6/6/300 是在更早、未退化的环境里测得的。

> **第二轮修正（Δ₂，2026-09-21）：上面那段对 35 条失败的**根因归因是错的**——不是「环境/时序问题」，是 DevExpress 版本漂移。**
> `QQCPA/QQCPA.csproj` 的 4 条 DevExpress 引用写的是浮动版本 `26.1.*`，会漂到 **26.1.5**，而本机**安装并注册**的是
> **26.1.4**（`C:\Program Files\DevExpress 26.1\Components\DevExpressNETComponentsSetup-26.1.4.exe`），许可文件
> `%AppData%\DevExpress\DevExpress_License.txt` 对 26.1.5 无效 → 构建每次报 `DX1000 / DX1001`「仅供评估、License ID: TRIAL」，
> 而试用态的弹窗**卡住 UI 线程**，`AppFixture` 的前置登录因此超时并级联——那 35 条就是它。
> 这也解释了本节引用的 Task 7 数字（286/6/6/298、288/6/6/300）：**在更早、DevExpress 尚未漂移的环境里，基线本来就是 6**。
> 本次把 4 条引用精确钉到 `26.1.4`（实测 `project.assets.json` 里 **96 条 DevExpress 引用全部落在 26.1.4**，
> 含传递依赖），DX 告警消失，**全量套件：6 失败 / 297 通过 / 6 跳过（309）**，两次运行同值。
> 残留的 6 条与原计划无关，但**构成变了**，据此改准：2 条既有库侧缺陷（`TC-CONFLT-01/02`）
> ＋ **4 条此前被登录级联掩盖的真实缺陷**（`TC-FINNAV-01/02/03`，断言消息为「财务一级页缺少入口按钮『实收管理』」，
> 而它们在 26.1.5 下的失败原因是「前置登录失败」）——这 4 条**是新露出来的账**，不是本次改动引入的，留给后续单独处理。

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
   **Δ₂：本条已被取代**（列表页默认停在「群聊」，点一行即标已读，见 §2 的 Δ₂）。取而代之的**新代价**是它的反面：
   **按住方向键扫行时，扫过的项目都会被标已读**——用户已明示接受。
3. 编辑窗与列表页同时显示同一项目时，进程内两条 `HubConnection` 加入同一个 SignalR 组。

**裁定**

- **R1（§6.6）**：页面 `Unloaded` 不退群。代价：用户离开列表页后，最后选中的那个项目的群组**仍被加入**，会继续收到该项目的消息推送（面板已不可见，`OnMessageReceived` 的渲染是无害的空转）。判断错误的代价：若产品上要求「离开页面即断」，需补挂 `Unloaded` 并接受切页签时的入退群抖动——是一处独立的小改动，不牵动其它设计。

**已知遗留**

4. §5.1 的权限规则外提会改动 `ProjectWindow` 已验收代码；风险由 `TC-PFWIN-01..05` + `TC-PFWIN-07` 的回归承接（`TC-PFWIN-06` 已被改写为列表页断言，不再覆盖编辑窗——§10.3 的 Δ）。
5. 前一份 spec §13 的遗留项（`EmptyHint.Text` 停机分支文案无测试）保持不变，本次不处理。
6. `ChatService` 的 `_currentProjectId` 语义变更（§7.2）波及两处读它的既有代码：`LeaveCurrentProjectAsync`（`:83-87`）的早退判断与 `Reconnected` 处理器（`:43-50`）的重新入组。两处在新语义下都是**期望行为**（前者此时会真正清一次意图，后者加入的是用户最后选中的项目），故本次一并按新语义审查，但**不**改其代码。
7. **列表页「把谁都没选变成确定状态」的那行复位没有被钉住（Task 7 评审 P10，Minor）——终审波次已闭合**：
   `ProjectListPage.xaml.cs` 的
   `RestoreRightColumnAfterReload` 在「没有记住的项目」分支里写 `ProjectGridView.FocusedRowHandle = -1`，
   其注释宣称这一步把「谁都没选」变成确定状态（§6.1 的原意）。**原先**的缺口是：删掉这一行，`TC-PLIST-01/02`
   与 `TC-PFWIN-06` **全绿**——右列折叠与否只由 `_selectedProjectId` 与可见性决定，网格停在第 0 行并不会翻转
   任何一条断言，于是**本修复的声明目的本身**没有可失败断言。**现已补上**（§10.2 的 `TC-PLIST-01`）：
   `Assert.NotEqual(0, observed.focusedHandle)`——用 `!= 0` 而非 `== -1`，因为 -1 是 DevExpress 的内部哨兵值，
   本仓没有别处依赖它，钉住「不是首行」这个语义即可。实测删掉那一行 → 该用例红（句柄变 0），
   而同一打印里的 `visibility`/`current`/`群聊已准备` 三项不变，正说明危害只被这一项逮住。
8. **焦点事件的抑制是「页面级窗口」（Task 7 评审 P11）**：`_suppressFocusEvents` 在 `LoadData` 开头自增、`finally` 自减，
   而 `LoadData` 覆盖**整段项目表查询**（含全表投影）。窗口期内 `ProjectGridView_FocusedRowChanged` 一律早退，
   因此**刷新途中用户点的行不是「被忽略」，而是随后被覆盖**（`ProjectListPage.xaml.cs` 里该处理器的注释
   在终审波次已据此改准）：那一下点击能改焦点行，却改不了 `_selectedProjectId`（处理器在早退点之后才写它），
   于是 `RestoreRightColumnAfterReload` 随后按 `_selectedProjectId` 重新聚焦 / 关闭右列，把用户那一下**改回去**。
   这是「用显式复位替代 DXGrid 隐式聚焦首行」这一方案的固有代价（抑制边界 = 加载边界），
   **本 spec 没有任何条款覆盖它**，也没有对应用例。
9. **两条缺席式断言在修复后的构建里没有阳性对照（Task 7 评审 P12，覆盖脆弱性）**：`TC-PLIST-01` 的
   「`CurrentProjectId == 0`」与「群聊未被 prepare」是**缺席**断言——继电器链**还没跑到**时它们同样为 0/为假，
   故通过不等于「链跑完且结果正确」。用例靠「门 + 一拍 `await Task.Delay(50)`」的有序性保证与变异运行下的
   非 0 值来补阳性对照；但若 `ProjectContextSwitcher.RelayAsync` 将来在 `activate` **之前**新增 `await`，
   失败形态会是**静默空过**而不是变红。
10. **错误提示的用户可见收窄（Task 6 评审 P16，待用户决断）**：编辑窗不再弹「打开群聊失败」——异常处置统一收进
    共用控件（见 §8 的 Δ，本项即那一处 Δ 声称「已记入 §12」的那条：**Task 8 复核时发现 §12 此前并未真的记入，
    本项是补记**）。它是「行为不变」清单里唯一未覆盖的用户可见差异，且失败路径
    （`JoinProjectAsync` 的 `_hub.InvokeAsync` 无 try/catch，§7.1 的 Δ）**无测试**。
    修法与判错代价见 §8 Δ（控件加 `ChatOpenFailed` 事件，窗口订阅弹窗、列表页忽略）。

## 13. 实施期修正（Δ）：条目分散记于各自章节

本 spec 的实施期修正**不集中成篇**，而是就地记在它所修正的那一节里（沿用本文件既有做法：
§5.1 / §7.1 / §7.2 / §8 / §9.1 / §10.1 / §10.2 / §10.3 各有一处 `Δ`）。集中列一次会与那些就地记录重复，
故本节只做索引——**每一条都在，只是不在同一处**：

| 修正 | 位置 |
|---|---|
| `ProjectChatPanel` 拆分后 mark-read 由 Join **之前**移到**之后**（失败路径上不等价，新行为更好） | §5.1 与 §7.1 的 Δ |
| `ChatService` 实际发布的是**两个构造器**（无参转发），不是单构造器 + 默认参数 | §7.2 的 Δ |
| 「吞进 `Debug.WriteLine`」对编辑窗是**用户可观察**的行为变化（不再弹「打开群聊失败」） | §8 的 Δ（遗留登记见 §12 第 10 条） |
| `ProjectContextSwitcher` 的 `Generation` 成员**未实现**（计划与实现都没有，契约面以代码为准） | §9.1 的 Δ |
| §10 的 TC 编号按实施后的实际号回填（`TC-PSWITCH-01..04` 互换、`TC-CHAT-07/08/09` 未落地、`TC-PFP` 由 2 行展为 8 条） | §10.1 的 Δ |
| `TC-PRCOL-04/05` 的断言按实施形态拆分；原 `TC-PRCOL-05`（构造期不 prepare）无对应用例 | §10.2 的 Δ |
| `TC-PFWIN-06` 由「列表页无群聊」改写为「列表页新结构」；回归基线里恒有 35+2 个既有失败 | §10.3 的 Δ |
| **第二轮（Δ₂，2026-09-21）** | |
| D2 修订为「群聊页签**可见**即视为已读」（列表页默认停在群聊后，原触发点永不触发） | §2 的 Δ₂、§4.3 的 Δ、§12 第 2 条 |
| 新增 `SelectChatTab()`（宿主声明初始页签；控件构造默认不变） | §4.2 的 Δ₂、§5 第 1 条的 Δ₂ |
| 列表页两列改 `Width="Auto"`：诊断、选定机制、被否方案、三个拦不住的旋钮、建窗用例 | §6.7（新增）、§10.2 的 `TC-PLIST-04/05` |

## 14. 变异检验证据汇总（Task 8 汇集；**未重跑**，逐条摘自各任务报告）

本轮「测试真能失败」的全部证据集中于此（Task 1–7 各自实测、还原后复跑绿；本表只做汇集，不重跑）。
「咬」= 变异下**至少一个**用例翻红。四条「不咬」均在各自报告里如实上报，**没有**任何一条断言被弱化去凑红。

| # | 任务 | 变异（改哪一行） | 结果 | 翻红的用例（实测） |
|---|---|---|---|---|
| 1 | T1 | `CanManage` 删掉 `if (!Session.RolePermissions.ContainsKey(moduleCode)) return false;`（brief 规定） | **不咬——等价变异** | 无（9/9 全绿）。根因：`Session.CanModify` 自身就要求该 key 存在（`Session.cs:31-32`），两条路径结果恒等 |
| 2 | T1 | 同一行守卫极性翻成 `return true`（任务补做的可观测变异） | 咬，恰好 1 例 | `TC-PFP-02` |
| 3 | T1 | 删三条状态规则（登录豁免 / 终态块 / 非未启动锁定） | 咬，恰好 5 例 | `TC-PFP-01`、`TC-PFP-03`×3、`TC-PFP-05`（与被删规则一一对应） |
| 4 | T1 | `CanManage` 把 `moduleCode` 参数换回内部硬拼 `CurrentModuleId + "001"` | 咬，恰好 1 例 | `TC-PFP-08` |
| 5 | T2 | `JoinProjectAsync` 把 `_currentProjectId = projectId` 挪回连通性判断之后 | 咬，2 例 | `TC-CHAT-01`、`TC-CHAT-03` |
| 6 | T2 | `LeaveProjectAsync` 的清 0 挪回连通性判断之后 | 咬，恰好 1 例 | `TC-CHAT-02` |
| 7 | T2 | `LeaveProjectAsync` 无条件 `_currentProjectId = 0`（丢掉「仅当是自己意图」守卫） | 咬，2 例 | `TC-CHAT-04`；**另有** `TC-CHAT-05`（`:43` 的意图断言） |
| 8 | T2 | `previous` 内联（丢掉离开旧组的快照） | 咬，恰好 1 例 | `TC-CHAT-05` |
| 9 | T3 | `OpenProjectAsync` 丢掉幂等 `if` → 重复打开重复标已读 | 咬，恰好 1 例 | `TC-PCLIFE-06`（`afterSecond` 1→2） |
| 10 | T4 | 删泵尾 `if (target == from) return;`（brief 规定） | **不咬** | 无（6/6 全绿）。该守卫与 `SelectAsync` 早退对当时 6 例互为冗余 → 由 #12 闭合 |
| 11 | T4 | 整体删除同项目去重（早退 + 泵尾守卫） | 咬，恰好 1 例 | `TC-PSWITCH-02` |
| 12 | T4 | 删泵尾守卫（**补了 `TC-PSWITCH-07` 之后复跑**） | 咬，恰好 1 例 | `TC-PSWITCH-07`——这正是补该用例的全部意义 |
| 13 | T4 | `deactivate(from)` 移到 `activate(target)` 之后 | 咬，2 例（多于 brief 预期） | `TC-PSWITCH-01`、`TC-PSWITCH-03` |
| 14 | T4 | `RelayAsync` 删 `await previous`（串行性） | **非确定性**：对已提交版本单跑 20 次 = 19 红 1 绿；整类连跑 5 次里有 1 次变异体完全存活 | `TC-PSWITCH-04`（负向断言命中）与 `TC-PSWITCH-07`（整类时的兜底） |
| 15 | T5 | `ShouldPrepareOn()` 去掉 `_chatAvailable &&` | 咬，恰好 1 例 | `TC-PRCOL-05` |
| 16 | T5 | 删 `OpenChatOnTabAsync` 里的 `await _chatPanel.MarkReadCurrentAsync();` | 咬，恰好 1 例 | `TC-PRCOL-03` |
| 17 | T5 | `SetChatAvailable` 的两个三元分支写反 | 咬，恰好 1 例 | `TC-PRCOL-04`。（逐字照 brief 的「两行对调」**不构成变异**：两个赋值互相独立，全绿） |
| 18 | T6 | 删 `FileHostGrid.Children.Add(_filePanel);` | 咬，2 例 | `TC-PFWIN-01`、`TC-PFWIN-03` |
| 19 | T6 | `SetChatAvailable(!hasProject, …)`（可用性取反） | 咬，4 例 | `TC-PFWIN-03`、`04`、`05`、`07` |
| 20 | T6 | 删 `ChatHostGrid.Children.Add(_chatPanel);` | 咬，2 例 | `TC-PFWIN-03`、`TC-PFWIN-07` |
| 21 | T7 | 构造器顺序改成 `LoadData(); InitRightColumn();`（brief 的陷阱 1） | **不咬——本仓不可观测** | 无。`LoadData` 在赋值 `ItemsSource` 之前就 `await`，续体总在构造器返回之后才跑 |
| 22 | T7 | XAML 删掉 `FocusedRowChanged="ProjectGridView_FocusedRowChanged"` | 咬 | `TC-PLIST-02` |
| 23 | T7 | 列表页第 3 列 `*` → `Auto` | 咬 | 改写后的 `TC-PFWIN-06` |
| 24 | T7 | 删 `LoadData` 里的 `_suppressFocusEvents++` | 咬，恰好 1 例 | `TC-PLIST-01`（稳态三项全部变成会咬的值） |

**对四条「不咬」的裁定**：均未用「改断言」去凑红。#1 是语义冗余行（不可观测）；#21 是 brief 把
「异步续体里的赋值」误当成「构造器内的赋值」；#14 在机制上不可确定性检出（无墙钟方案的最优是 19/20，
本项目明确选择不引墙钟），其漏检那一次对应「变异体与正确实现行为等价」的调度，属**正确的通过**而非假绿；
#10 已由 #12 在修复轮补用例闭合。**未发现**任何一条声称咬了却与代码对不上的情形：
本表 #1/#10/#21/#14 四条「不咬」的根因已逐条回代码复核（`Session.CanModify` 确要求 key 存在；
`ProjectContextSwitcher` 的泵尾守卫与 `SelectAsync` 早退确实并存，且泵尾守卫确有 `TC-PSWITCH-07` 钉住；
`LoadData` 的 `await` 确实早于 `ItemsSource` 赋值；`RelayAsync:61` 的 `await previous` 确实是唯一串行点）。
