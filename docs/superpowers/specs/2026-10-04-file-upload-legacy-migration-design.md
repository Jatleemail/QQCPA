# 文件上传完善 + 老系统 Upload 目录迁移 — 设计文档

日期：2026-10-04
状态：已由用户逐节确认（澄清问题×4、方案选型、§1-§5、错误处理与测试）
前置文档：`2026-09-16-project-file-manage-design.md`（项目文件面板——本设计退役其历史域）
`2026-09-13-chat-folder-upload-design.md`（分块续传基建——本设计复用其传输核心）

## 1. 背景与实证事实

老系统（Silverlight + ASP.NET）全部用户文件在服务端 `Upload\` 一棵树下：
`Upload\{Sys_Module.FilePath}\{业务ID}\原文件名`（文件名不重命名、同名覆盖）。

2026-10-03/04 对本机样例（`OldSageLightApplication\Upload`，140MB/35 文件）与数据库
（sagelightdb，生产级规模）实证：

| 事实 | 数据 |
|---|---|
| `File_Management` 记录 | 389 条，全部为知识库路径（`/Knowledge/File/…`、`/Knowledge/Share/…`） |
| `FullPath` 列 | **全部 NULL** → 新系统 `ProjectHistoricalFiles` 的 `FullPath.Contains` 匹配对老数据永远空结果 |
| 项目/客户/合同/财务/人事/制度模块 | **零 DB 记录**，老系统靠 `HttpFileManageHandler.ashx` 实时扫目录展示 |
| 项目文件归属解析 | `Base\{id}`=项目ID；`Report\{id}`=`Proj_ReportInfo.ReportID`→项目ID；`ReportModification\{id}`=两跳 `Proj_SignReport.SignReportID`→ReportID→项目ID；`Sys_Module` 另有 004=Communication、005=Summary 分支 |
| 数据规模 | Proj_BaseInfo 20524 / Proj_ReportInfo 24197 / Proj_SignReport 4128 |
| `Path` 格式 | 相对 Upload 根、不含文件名、小写、`/` 分隔（个别 `\` 混用，匹配需归一化） |
| 知识库下载路径公式 | FTP 远程路径 = `Path + "/" + Name`（`FileService.cs:253`），FTP 根 = `C:\QQCPA_Files` |

2026-09-16 设计曾明确否决历史文件物理迁移（当时老系统仍在、删历史记录有破坏引用风险）；
本次用户决策一次性切换、老系统退役，该前提不再成立，本设计正式取代之。

## 2. 已确认决策

| 议题 | 决策 |
|---|---|
| 切换策略 | **一次性切换**：迁移可搬走、无增量同步；老系统退役 |
| 项目老文件定位 | **管理域一等公民**：迁入 `C:\QQCPA_ProjectFiles\{项目ID}\历史文件\`，可浏览/下载/按权限删除，面板零特殊分支 |
| 知识库入口 | **FileSearchPage 成统一入口**：三 Tab（搜索+上传+共享），复刻老系统形态；FileManagementPage 保留不动 |
| 迁移范围 | **全量迁移、功能分步**：9 个模块物理全迁；可用性改造先做 Project + Knowledge，其余落 Legacy 暂存后续做 |
| 知识库传输 | **方案 A：HTTP 统一传输**：FileServer 新增 `/api/knowledge/*`，物理根复用 `C:\QQCPA_Files`（与 FTP 同树）；下载/删除/新建文件夹沿用已验证 FTP 模式 |
| 分类命名 | `历史文件\` 下用中文分类名：基本信息 / 报告信息 # {id} / 报告修改 # {id} / 沟通记录 / 总结 |
| 迁移方式 | 默认**拷贝不删源**，幂等可重跑；`verify` 通过后源目录随老服务器退役回收 |
| 权限 | 上传/共享 Tab 与打开页面同权（跟随 Session），不引入细粒度子模块权限 |

## 3. 迁移后存储布局

```
C:\QQCPA_Files\                          ← 知识库物理根（FTP 根 = HTTP knowledge 根，同树）
│  └─ Knowledge\
│       ├─ File\ServiceSystem\{字典ID}…\   ← 知识库文件（老 389 条记录已指向这里）
│       └─ Share\{中文目录}…\            ← 共享区（物理目录树）
│
C:\QQCPA_ProjectFiles\                   ← 项目管理域（现有，不动）
│  ├─ {项目ID}\
│  │    ├─ …（用户新上传，现状）
│  │    └─ 历史文件\                      ← 迁移落点（新增）
│  │         ├─ 基本信息\
│  │         ├─ 报告信息 #53696\
│  │         ├─ 报告修改 #2333\
│  │         ├─ 沟通记录\  └─ 总结\
│  └─ _orphan\{原相对路径}                ← ID 查无业务记录的隔离区
│
C:\QQCPA_LegacyFiles\                    ← 其余模块暂存（原样结构）
   ├─ Customer\…  ├─ Finance\…  ├─ Personnel\…
   ├─ System\…    ├─ PersonalManagement\…
   └─ （ImportExcel/HeadImage 等未识别顶层目录原样落入）
```

**项目文件映射规则**（迁移工具核心）：

| 老路径（Upload 下） | 解析 | 新路径（ProjectFiles 下） |
|---|---|---|
| `Project\Project\Base\{id}\*` | id=项目ID 直查 `Proj_BaseInfo` | `{id}\历史文件\基本信息\` |
| `Project\Project\Report\{id}\*` | `Proj_ReportInfo.ReportID` → ProjectID | `{项目ID}\历史文件\报告信息 # {id}\` |
| `Project\Project\ReportModification\{id}\*` | 两跳：`Proj_SignReport`→`Proj_ReportInfo`→项目 | `{项目ID}\历史文件\报告修改 # {id}\` |
| `Project\Project\Communication\{id}\*` | 按项目ID解析（与 Base 同型） | `{项目ID}\历史文件\沟通记录\` |
| `Project\Project\Summary\{id}\*` | 同上 | `{项目ID}\历史文件\总结\` |
| 任一 `{id}` 查无业务记录 | — | `_orphan\{原相对路径}` + 清单 |

- 解析失败的报告/签发报告（中间记录缺失）同样进 `_orphan`。
- **知识库映射**：`Upload\Knowledge\*` → `C:\QQCPA_Files\Knowledge\*` 原样拷贝；记录与文件即对齐。
- **关键性质：整个迁移零 DB 写入**——项目域清单由服务端文件系统存在性派生（2026-09-16 §5.3），
  知识库记录已存在，`Path+Name` 即物理路径。

## 4. 迁移工具 `QQCPA.MigrationTool`

新增控制台项目（net9.0，加入 QQCPA.sln；只读连 DB 做路径解析，主体是文件操作）。

- **命令**：`migrate-project` / `migrate-knowledge` / `migrate-legacy` / `verify`，可单独跑。
- **幂等**：目标已存在且大小一致 → 跳过（robocopy 语义）；中断重跑只补缺。
- **容错**：单文件失败不中断整体，末尾汇总，有失败则退出码非零。
- **输出**：CSV 迁移清单（每文件：源、目标、大小、解析过程）+ 孤儿清单 +
  知识库一致性报告（「记录有文件缺」与「文件有记录缺」双向都报，**不自动补**，人工决定）。
- **验证**：`verify` 对比源/目标文件数与总字节数，抽查记录↔文件对齐。
- 配置：连接串与三个根路径走命令行参数/配置文件，不与 QQCPA.exe 共享 App.config。

## 5. FileServer：`/api/knowledge/*` 路由组

与 chat/projectfiles 并列的第三组路由，复用分块/续传核心（对 `MapFileTransferEndpoints`
做小重构：抽出无 projectId 的路径解析变体，三组共享核心）：

| 端点 | 说明 |
|---|---|
| `POST /api/knowledge/upload/init?path=&size=` | 确定性 uploadId（scope 固定串 `knowledge`）+ 续传偏移；path 为相对根的完整相对路径 |
| `POST /api/knowledge/upload/chunk?uploadId=&offset=` | 追加分片，offset 不匹配 409（语义同现有） |
| `POST /api/knowledge/upload/complete` | 校验总长后 `.part` 原子落盘 |
| `POST /api/knowledge/upload/exists` | 批量判存（上限同现有 20000） |
| `GET /api/knowledge/folder?prefix=` | 物理目录清单（共享 Tab 浏览；复用清单逻辑，去 projectId 维度；上限/truncated 同现有） |
| `GET /api/knowledge/files/{**path}` | 下载，`enableRangeProcessing` 断点续传 |

- 物理根：新配置键 `Knowledge:RootPath`，默认 `C:\QQCPA_Files`；与 FTP 同树，
  FTP 通道（FileManagementPage 上传、FileInformationWindow 下载）零改动。
- 路径安全：复用 `SanitizeRelativePath`（拒绝 `..`/盘符/NUL/>32767）；中文路径原样支持。
- 并发语义与现状一致：同文件并发写后写者胜（`.part` 原子落盘）。

## 6. FileSearchPage 三 Tab 改造

现有搜索 Tab（条件查询 + 列表 + 双击详情/FTP 下载）保留不动。页面改为 DXTabControl 三页签：

### 6.1 上传 Tab（新增）

- 左：`Sys_FileDictionary` 目录树（复用 FileManagementPage 树模式）；右：选中节点的文件列表
  （按 `Path` 前缀查 `File_Management`，前缀匹配做小写+正反斜杠归一化）；工具栏：上传文件/上传文件夹/下载/删除/新建文件夹。
- **上传文件**：多选 → HTTP 分块上传（`/api/knowledge/upload/*`）到节点物理路径 →
  成功后写 `File_Management`（Path 小写正斜杠、Keyword 默认文件名去扩展名、FileType=扩展名、
  CreateUserID=当前用户——格式与老 389 条完全一致）。
- **上传文件夹**：选目录 → 递归枚举 → **每级文件夹自动建字典节点**（复用
  `FileDictionaryService.CreateFolder`）→ 文件落入对应节点物理路径并写记录；
  内联进度（n/N）。知识库文件体量小，**不引入** `Proj_UploadTask` 任务队列。
- 下载/删除/新建文件夹：复用 FileManagementPage 已验证的 FTP 模式。

### 6.2 共享 Tab（新增）

物理目录浏览器（形态同 ProjectFilePanel：面包屑 + 下钻）：

- 浏览：`GET /api/knowledge/folder?prefix=`，根固定 `/Knowledge/Share`。
- 上传文件/文件夹：HTTP 直传，**物理结构原样保留**（不建字典节点，与老共享区一致）；
  每文件写 `File_Management` 记录（保持可搜索，Path 格式同上）。
- 下载：HTTP Range；删除：物理删除 + 删记录。

## 7. ProjectWindow 面板：历史域退役

- 删除 `ProjectHistoricalFiles` 及 `ProjectFilePanel` 的历史域分支：`LoadHistorical`、
  `FileDomain.Historical`、本地 `Process.Start` 双击分支、「历史文件不存在（仅原上传机器可见）」提示。
- 迁移后的老文件以普通文件夹身份经现有管理域机制自动可见（清单派生/下载/删除/下钻零适配）；
  删除权限沿用 `ProjectFilePermission`（老系统退役后「防破坏老系统引用」的顾虑不复存在）。
- `FileDomain` 收敛为 Managed + Chat 两域。

## 8. 错误处理

- 迁移：见 §4（单文件容错 + 汇总 + 非零退出码 + 幂等重跑）。
- 上传：分片 409 → 整文件重传（现有 ChatFileService 行为）；**先传文件成功再写记录**——
  失败窗口会留下无记录文件（上传 Tab 可见但搜索不到），列为已知取舍，不自动补。
- 中文文件名：URL 编码走 HTTP、UTF-8 走 FTP，现状已有先例（知识库中文文件名在库）。

## 9. 测试策略

- **迁移工具单测**：四类路径解析规则、两跳解析、孤儿判定、幂等重跑、知识库一致性报告。
- **迁移集成验证**：对本机样例 Upload + sagelightdb 实跑，核对目标树与 CSV 清单。
- **FileServer knowledge 端点**：后端测试对照 chat/projectfiles 现有用例
  （上传往返、目录穿越拒绝、续传、Range、exists）。
- **FileSearchPage**：上传/共享逻辑走 BackendSession 后端直测（本机 UIA 折叠容器限制，
  按既有模式）；FlaUI 仅做结构性检查并如实标注盲区。
- 环境前置沿用：FileServer 运行时不可全解决方案构建；后端测试前无 QQCPA.exe 进程。

## 10. 非目标（YAGNI）

- Customer/Finance/Personnel/System 等模块面板的可用性改造（文件已落 Legacy，后续迫加）。
- 迁移自动补知识库缺失记录、自动清理孤儿。
- 知识库上传的任务队列/跨重启续传（文件小，内联即可）。
- FileManagementPage 的改造或退役（保留现状，后续单独决策）。
- FTP 通道下线（继续服务存量下载）。
- 文件预览、版本管理、回收站。

## 11. 已知取舍

1. 先传文件后写记录的失败窗口（§8）。
2. `Communication/Summary` 分支按项目ID直查解析——老系统样例中无此二类文件，若实际含
   报告ID等其他形态，未命中者进 `_orphan` 不丢数据，人工核对后可二次迁移。
3. 知识库上传不进任务队列：大文件上传中途关页即废（重传），与项目面板行为不同——体量决定。
4. 共享区新上传写记录使搜索可见，但物理结构与字典树无关——两 Tab 的「文件夹」语义不同
  （上传 Tab=虚拟字典节点，共享 Tab=物理目录），与老系统一致。
5. 迁移拷贝不删源：切换窗口期磁盘双份占用，退役时回收。
