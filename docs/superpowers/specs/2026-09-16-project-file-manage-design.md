# 项目管理 · 文件管理面板（双 Tab 文件列表合并 + Explorer 式下钻 + 断点续传）— 设计文档

日期：2026-09-16
状态：已由用户确认（根目录布局 / 报告关联 / 权限 / 删除范围 / 存储方案 / 布局与交互 / 数据与服务端 / 测试，逐节核准）
前置文档：`docs/superpowers/specs/2026-09-13-chat-folder-upload-design.md`（群聊文件夹上传基建——本设计的复用底座）

## 1. 目标与现状

现状（2026-09-16）：

- 「基本信息」tab 右侧 `FileListBox`：**只读**，无任何操作按钮，数据来自 `File_Management`
  （`FullPath.Contains(projectId)` 的模糊匹配）。
- 「报告信息」tab 右侧 `ReportFileListBox`：有上传/下载/删除，但文件是**本机拷贝**到
  `App\BaseDir\Reports\{reportId}\`（单机迁移产物，换机器即失效），也记 `File_Management`；
  上传强依赖先选中某条报告。
- 两处文件区夹在 tab 内部，重复且割裂。

本次改动五点：

1. 两处文件列表合并为**一个文件管理面板**，移出 tab，放 `DXTabControl` 右侧。
2. 历史文件带**来源标注**（基本信息 / 报告信息）。
3. 有编辑权限的用户可上传**文件夹与单个文件**，上传与下载均支持**断点续传**
   （机制参照群聊文件夹上传，复用其任务队列与分片/Range 传输）。
4. 支持**拖拽**文件/文件夹到面板区域直接上传。
5. 参照 Windows 资源管理器：**双击文件夹下钻**到下一层，面包屑 + 返回上级导航。

## 2. 已确认的产品决策

| 议题 | 决策 | 理由 |
|---|---|---|
| 根目录组织 | **平铺 + 来源标注**：根目录即项目根，新上传的文件夹/文件与历史文件并列，历史文件带 `[基本信息]` / `[报告信息·#xx]` 徽标；下钻只发生在新上传的文件夹上 | 用户要求「备注来源」；规则最简单，所见即项目全部文件 |
| 报告关联 | 新上传为**纯项目文件**，不与具体报告绑定；报告 tab 的文件区（含上传/下载/删除三按钮）整体移除 | 合并后单一入口；历史报告文件仍可见、带标注 |
| 上传/删除权限 | 复用 `CanEditThisProject` 同规则（模块权限 + 项目状态锁定），**固定用 003001 子模块**判定（面板在 tab 外，不随选中 tab 切换）；**不要求窗口处于编辑模式** | 与现有权限体系一致；上传是后台传输、不弄脏表单（与群聊面板同哲学） |
| 删除范围 | **新上传可删**（需权限，文件夹递归删，二次确认）；**历史文件只读** | 删历史 `File_Management` 记录可能破坏老系统引用，且基本信息文件历史上本就无删除入口 |
| 存储路线 | **方案 1**：复用群聊文件基建，独立存储根 `C:\QQCPA_ProjectFiles\{projectId}\`，新路由组 `/api/projectfiles/*`；聊天存储与行为零改动 | 分片续传/exists 判存/Range 下载整套已验证；两域物理隔离 |
| 面板控件 | `dxg:GridControl` + `TableView`（**不用** ListBoxEdit） | 需要列（来源/大小/时间）、大列表虚拟化、图标行模板；与窗口内 ReportGrid 风格一致 |
| 浏览与下载 | 无需权限，始终可用 | 面板首先是查看工具 |

## 3. 窗口布局

```
┌ 工具栏(新增/修改/删除/保存/取消/刷新) ─────────────────────┐
├ 项目信息摘要栏 ──────────────────────────────────────────┤
├ 流程进度控件 ────────────────────────────────────────────┤
┌──────────────────────────────┬─┬───────────────────────┐
│ DXTabControl (*)             │分│ 文件管理面板 (300,可拖) │
│ ┌ 基本信息 ┬ 报告 ┬ 关联 ┬ 流程 ┐ │ │                       │
│ │ 表单区全宽（去掉右侧文件列）   │隔│ 面包屑 + 返回上级      │
│ │                            │器│ 上传/删除/刷新按钮      │
│ │ 报告tab：去掉右侧文件列，      │ │ 文件列表(GridControl)  │
│ │ 报告表格全宽                │ │ 上传/下载进度区         │
│ └──────────────────────────┘  │ │ 拖拽上传提示           │
└──────────────────────────────┴─┴───────────────────────┘
```

- `ProjectWindow.xaml` Row 3 改为两列：`DXTabControl(*) + GridSplitter(3) + ProjectFilePanel(初始 300，可拖宽)`。
- **基本信息 tab**：删除右侧文件列（`FileListBox` + 分隔条 + 【基本信息】标题），表单全宽。
- **报告信息 tab**：删除右侧文件列（`ReportFileListBox` + `UploadReportFileBtn`/`DownloadReportFileBtn`/`DeleteReportFileBtn` + 分隔条 + 【报告信息】标题），报告表格全宽，底部报告编辑表单不动；`ReportGrid_SelectionChanged` 不再联动文件列表。
- 面板为独立 UserControl `QQCPA/Controls/ProjectFilePanel.xaml(.cs)`——`ProjectWindow.xaml.cs` 已 2494 行，不再往里塞；窗口只负责挂载与刷新时机。

## 4. 面板结构与交互

```
┌ 文件管理 ──────────────────────────┐
│ [↩ 返回上级]  项目根 > 2026审计底稿   │
│ [上传文件] [上传文件夹] [删除] [刷新] │  ← 无编辑权限时禁用
│ 名称        │来源     │大小  │时间    │
│ 📁 底稿2026 │        │2 MB │09-15  │
│ 📄 合同.docx│[基本信息]│35 KB│09-10  │
│ 📄 报告.pdf │[报告·#35]│1 MB│09-08  │
│ ── 上传进度区（有任务时显示）──       │
│ ── 下载进度区（下载时显示）──        │
│  拖拽文件/文件夹到此处上传            │  ← 列表空时居中提示
└──────────────────────────────────┘
```

- **列表**：`GridControl` + `TableView`，`AllowEditing=False`、`NavigationStyle=Row`、
  `AllowPerPixelScrolling=True`。列：名称（图标行模板：📁 文件夹 / 📄 文件）、来源（仅历史文件有值，
  其余留空）、大小（`SizeText`，文件夹 = 子树聚合）、时间（新文件 = 服务端 `mtime`，历史 = `CreateTime`）。
  排序：文件夹在前、名称升序（Explorer 默认）。
- **导航**：双击文件夹下钻；「返回上级」+ 面包屑（各段可点回跳）；根层显示「项目根」。
- **双击文件**：管理文件 → 走下载；历史文件 → 本地存在则 `Process.Start` 打开（与现状一致），
  不存在则提示「历史文件仅原上传机器可见」。
- **上传文件**（多选）：`exists` 批量判存跳过已有 → 剩余文件逐个内联上传（分块级续传，
  进度区显示 `n/N + 当前文件进度 + 取消`）。不建任务行——跨重启自动续传仅文件夹任务有（与聊天侧同一取舍）。
- **上传文件夹**：`OpenFolderDialog` → `ChatUploadManager.Enqueue(projectId, path, TaskType=文件管理)`
  → 走既有任务队列：跨重启续传、暂停/继续/重试/取消、网络停靠自动恢复，进度区与群聊面板同构。
- **拖拽**：`AllowDrop` 覆盖整个面板；Drop 后按路径类型混合路由（目录 → 队列，文件 → 批量内联）。
- **下载**：单文件 → `SaveFileDialog` → 下载到 `<目标>.part`（HTTP Range 续传）→ 长度与清单校验
  一致后原子改名就位；文件夹 → `OpenFolderDialog` 选目标目录 → `ChatFolderDownloader.RunAsync`
  整包下载（保留相对路径结构、文件级跳过 + 文件内续传、带取消；中断后再点选同目录即续传）。
- **删除**：选中管理文件/文件夹 → 二次确认 → `POST /api/projectfiles/delete` → 刷新。
  文件夹递归删除。历史条目删除按钮不可用（选中历史条目时禁用）。
- **权限**：面板私有属性 `CanManageProjectFiles`——与 `CanEditThisProject` 同规则
  （状态锁定 + 特权用户绕过），模块码固定 `Session.CurrentModuleId + "001"`。
  门控：上传文件/上传文件夹/删除按钮、拖拽接受（无权限时 Drop 提示且不排队）。
- **新建项目**（`_isNew`）：面板显示但禁用操作，提示「保存项目后可用」；保存成功拿到
  `ProjectId` 后激活并加载。
- **刷新时机**：上传任务完成事件（TaskType=1 且本项目）、删除完成后、窗口「刷新」按钮、
  保存成功后。

## 5. 数据模型

### 5.1 存储布局

```
C:\QQCPA_ProjectFiles\{projectId}\{相对路径，含子目录层级}
```

FileServer `appsettings.json` 新增 `"ProjectFiles": { "RootPath": "C:\\QQCPA_ProjectFiles" }`。
临时分片沿用 `{root}\_temp\{uploadId}.part`（与聊天同机制）。

### 5.2 数据库（`database/project-file-manage.sql`，UTF-8 BOM，幂等）

```sql
-- Proj_UploadTask 加任务域列：0=聊天文件夹 1=文件管理文件夹
IF COL_LENGTH(N'dbo.Proj_UploadTask', N'TaskType') IS NULL
    ALTER TABLE dbo.Proj_UploadTask ADD TaskType INT NOT NULL
        CONSTRAINT DF_Proj_UploadTask_TaskType DEFAULT(0);
GO
```

### 5.3 File_Management 的角色

- **新上传不写** `File_Management`（与聊天侧决策一致：清单由服务端存在性派生）。
- 该表只承载**历史数据**，加载规则沿用现状的模糊匹配，report 匹配优先于 project 匹配：
  1. `FullPath` 含本项目某报告的 `reportId` → `[报告信息·#报告Id]`（可解析时附子编号）；
  2. 否则含 `projectId` → `[基本信息]`；
  3. 都不匹配 → 不显示（属其他模块的行）。
  `File_Management` 全表仅数百行，内存过滤即可。

## 6. 服务端（QQCPA.FileServer）

`Program.cs` 实例化**第二个** `ChatUploadService(projectRoot)`（该类本就按根路径参数化），
挂新路由组 `/api/projectfiles/*`。路由体提取为以 `svc` 为参数的共享方法，聊天组与新组各挂一次，
**聊天行为零改动**。

| 端点 | 请求 | 响应 | 说明 |
|---|---|---|---|
| `POST /api/projectfiles/upload/init` | 同聊天 | 同聊天 | 分片上传初始化，指向新根 |
| `GET /api/projectfiles/upload/status` | 同聊天 | 同聊天 | 断点续传偏移 |
| `POST /api/projectfiles/upload/chunk` | 同聊天 | 同聊天 | 追加分片（offset 校验） |
| `POST /api/projectfiles/upload/complete` | 同聊天 | 同聊天 | 校验长度后落位 |
| `POST /api/projectfiles/upload/exists` | 同聊天 | 同聊天 | 批量判存（续传真相源，5000/批） |
| `GET /api/projectfiles/upload/folder?projectId=&prefix=` | — | `{ files: [{ path, size, mtime }], truncated }` | 递归清单；**`mtime` 为新增字段**（聊天端点同步加上、聊天 UI 不消费——加字段向后兼容，避免两份清单代码分叉） |
| `GET /api/projectfiles/files/{projectId}/{**path}` | — | 文件流 | 下载，`enableRangeProcessing: true` |
| `POST /api/projectfiles/delete` | `{ projectId, relativePath }` | `{ deleted, kind }` | **新增能力**（聊天侧刻意不做删除，文件管理需要）：单文件或递归删文件夹；复用 `SanitizeRelativePath` + `ResolveWithinProject` 防目录穿越 |

无鉴权（与聊天端点一致：LAN 内服务，权限由客户端执行）。

## 7. 客户端服务改造

| 组件 | 改动 |
|---|---|
| `ChatFileService` | 构造器加 `string routePrefix = "chat"`，URL 模板统一 `/api/{prefix}/...`；新增 `DeleteAsync(projectId, relPath)`；清单记录 `ChatFolderFileItem` 加可空 `Mtime`（聊天用法不受影响） |
| `ChatUploadManager` | `ProjUploadTask` 模型 + `TaskType` 列；`Enqueue(projectId, sourcePath, taskType)`，去重键 `(ProjectID, SenderID, FolderName, TaskType)`；`FinishAsync` 按域分支——文件管理域完成时**不写聊天消息**，只落完成态；`GetTasksFor(projectId, taskType)` 按域过滤；`UploadTaskSnapshot` 带 `TaskType`；全局串行 worker / 暂停 / 继续 / 取消 / 重试 / 网络停靠机制**共享不动** |
| `ChatFolderDownloader` | **零改动**（构造器吃任意 `ChatFileService` 实例，传入指向新路由的实例即可） |
| `ProjectFilePanel`（新增） | 唯一懂「面板怎么画、怎么导航」的地方；订阅 Manager 事件按 `(projectId, TaskType=1)` 过滤（沿用聊天面板的先退订再订阅幂等模式） |

## 8. 清单派生算法（下钻的核心）

一次拉取当前前缀的**递归**清单（上限 5 万条，截断时状态栏提示「仅显示前 5 万个文件」），
客户端派生当前层：

1. 清单中相对路径去掉当前前缀后剩余段的首段去重 = **子文件夹**（大小/文件数 = 子树聚合，显示用）；
2. 无剩余段的 = **当前层文件**（名称、大小、mtime 直接可用）；
3. 根层额外并列**历史文件**（`File_Management` 标注映射，见 §5.3），不参与派生。

空文件夹因递归清单不含目录项而**不显示**（与聊天侧同一取舍）。

## 9. 错误处理（沿用聊天侧已验证的策略）

| 情形 | 表现 |
|---|---|
| FileServer 不可用 | 列表加载失败 → 状态栏「文件服务未连接」+ 刷新可重试；队列任务自动网络停靠，恢复后自动续传；内联单文件上传失败 → 状态栏显示原因 |
| 上传任务失败 | 进度区显示 `上传失败：<LastError>` + 重试/取消 |
| 下载中断 | `.part` 保留在目标目录，再点一次下载选同目录即续传 |
| 同名文件夹再次上传 | 服务端按前缀**合并**（聊天侧 §14.4 同一取舍）；同名文件覆盖 |
| 历史文件本地不存在 | 条目保留可看，操作时提示「历史文件仅原上传机器可见」 |
| 删除与上传任务冲突 | fail-forward：任务下一轮由存在性派生自然收敛 |
| 窗口关闭/面板卸载 | 任务不中断（Manager 是进程级单例）；面板 Unloaded 退订事件（聊天面板同模式） |

## 10. 测试与验证

沿用仓库两种手段（后端直测为主战场）。

### 10.1 后端直测（xUnit + `BackendSession`，`QQCPA Backend` 串行集合）

| 用例 | 断言 |
|---|---|
| T1 文件夹上传 E2E | 新根逐字节与源一致；**零聊天消息**产生；任务终态=完成 |
| T2 续传 | 中途 `Pause` → `DoneFiles` 落盘 → `Resume` → 完成；已传文件未重传（LastWriteTime 未变） |
| T3 任务域隔离 | 同项目同名文件夹，chat 任务与 manage 任务并存、互不误判重 |
| T4 聊天回归 | 默认 `TaskType=0`，聊天上传仍写 `MessageType=2` 文件夹消息 |
| T5 下载续传 | 半截 `.part` → Range 续传 → 长度校验后改名就位；416 分支（本地不短于服务端）不重下 |
| T6 删除 | 单文件 / 递归文件夹删除生效；`..`、盘符、越界路径拒绝 |
| T7 清单派生 | 纯函数单测：递归清单 → 各层 children 分组、文件夹聚合大小正确 |
| T8 历史标注 | 造 basic / report / 无关三类 `File_Management` 行 → 标注映射正确 |

### 10.2 UI 层（FlaUI）— 如实标注盲区

- 可自动化：面板挂载后元素可查、无权限态按钮禁用、列头存在。
- 本机不可自动化（RDP 限制）：拖拽、原生文件/文件夹对话框、双击下钻——写 Skip 用例 + 原因。

### 10.3 环境前置

- FileServer 运行时**全解决方案构建必失败**（锁自身 exe）——构建前先停。
- 跑后端测试前不能有 `QQCPA.exe` 在跑。
- 传输类测试前**手动启动** FileServer（应用不会自动拉起）。

## 11. 非目标（YAGNI）

- 文件/文件夹的重命名、移动。
- 历史文件物理迁移入新存储树（明确否决，风险见 §2 决策）。
- 版本管理、回收站、删除撤销。
- 聊天文件在面板中显示（两域隔离是有意为之）。
- 上传限速、优先级、分片过期清理。
- 多用户协作锁（同一文件夹两人同时上传 → 服务端按前缀合并，同聊天侧行为）。
- 单文件上传的任务行/跨重启自动续传（内联 + 分块级续传已够；跨重启自动续传仅文件夹任务）。

## 12. 已知取舍

1. **同名文件夹合并、第二个同名文件夹无独立入口**：与聊天侧 §14.4 同根源（服务端按前缀存盘），
   判重键含 `TaskType` 但不含「这次拖的是另一个源路径」；需要在 UI 上规避时先给源文件夹改名。
2. **`FullPath.Contains` 模糊匹配沿用**：历史标注不收紧也不放宽（报告优先于项目判定），子串碰撞
   （如项目 528 与报告 528）为存量行为，不在本次修复范围。
3. **空文件夹不显示**：递归清单只含文件；上传时空目录也被跳过（聊天侧同一行为）。
4. **`.part` 残留不自动清理**：上传侧 `_temp`、下载侧目标目录同聊天侧遗留问题。
5. **FileServer 端点无鉴权**：LAN 部署模型下的既有决策，权限在客户端执行（与聊天端点一致）。
6. **下载「已完成」只比长度不比内容哈希**：同聊天侧 §14.5。

## 13. 实施期决策追记（2026-09-17）

1. **上传落点 = 当前浏览目录**（§4 未明说，按 Explorer 语义落地）：单文件相对路径 =
   `CombineRelative(当前前缀, 文件名)`；文件夹任务的 `targetPrefix` = 面包屑前缀，服务端
   前缀 = `targetPrefix/文件夹名`。根层上传即落项目根。
2. **工具栏新增「下载」按钮**：§4 只写了文件双击即下载，文件夹整包下载需要显式入口；
   选中行是文件夹 → 选目录整包下载，是文件 → SaveFileDialog 单文件下载。历史条目无此按钮（双击
   打开本地文件不变）。
3. **保存后激活按现实收窄**：`SaveProject()` 成功后窗口即关闭（既有行为），「保存成功拿到
   ProjectId 后激活」无从发生——新建窗口期间面板停留在 `ShowNotSavedHint()` 提示态，
   从列表页重开窗口才加载。
4. **进度区单文件批量形态**：内联单文件上传占同一上传进度区（`n/N` + 当前文件进度 + 取消），
   与文件夹任务互斥显示；完成后自动重拉清单。
5. **ChatUploadManager 按任务域分流传输**（计划缺口，E2E T1 暴露）：原实现 worker 恒用聊天路由
   服务，文件管理域任务落聊天根。修法：manager 持第二个 `ChatFileService(routePrefix:"projectfiles")`，
   `RunPassAsync` 的 exists/分片上传按 `task.TaskType` 选服务——串行 worker / 暂停 / 续传 /
   网络停靠仍全局共享（§7「共享不动」的完整语义即含传输分流）。
