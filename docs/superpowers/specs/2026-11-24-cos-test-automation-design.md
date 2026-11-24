# COS 自动化测试计划设计（2026-11-24）

## 意图与动因

COS 存储迁移（见 `2026-11-22-cos-storage-design.md`、计划 Task 1~8）**尚未开工**——代码库里
目前只有 QQCPA.csproj 装了 COS SDK 包，FileServer 侧零实现。本计划是**测试先行**：为两件事
建立可持续回归的自动化测试资产（xUnit + FlaUI）：

1. **功能验证**：各页面（聊天、项目文件、知识库、个人文件）的文件存储全部落 COS 桶
   `qqcpa-1253429497` 前缀 `QQCPA/`。
2. **迁移验证**：老系统文件（`Oldsagelight/全企新系统/Upload/`）已跑过一次旧
   MigrationTool（本地磁盘时代的 mr-*.csv 报告），需验证其在 COS 上的迁移结果、并对账出
   未迁移清单。

## 用户已确认的决策

1. COS 断言用 **COS 直连核对**（SDK + appsettings.local.json 密钥，真实列举/比对桶内容）。
2. UI 用 **E2E 真实上传**：FlaUI 走真实上传/下载操作并断言 COS 上对象出现/消失（`_test/`
   前缀隔离，测完清理），不是只做冒烟。
3. **测试归属（评审后定）**：L1 用例清单**合并进实施计划 Task 1~8 自带的 TDD 测试**，不另建
   平行套件——本次计划交付的代码资产只有两块：**L2 UI E2E 用例**与 **L3 迁移对账工具**，
   L1 清单作为 Task 1~8 的验收标准（本文件即验收清单）。
4. **个人文件（MyFiles）域暂不纳入**：实施计划 Task 1~8 未接线该域，将来接线后再补用例。
5. **密钥供给**：`Cos:SecretId/SecretKey`（及 Bucket/Region）已写入
   `QQCPA.FileServer/appsettings.local.json`（已在 .gitignore，确认不入库）；测试统一从该文件
   读取（相对路径 `../../../../../QQCPA.FileServer/appsettings.local.json`）。密钥缺失时沿用
   仓库 `RequireServer()` 守卫断言模式：**测试失败并给出清晰提示**（xUnit 2.x 无运行时 Skip，
   不引入 SkippableFact）。

## 关键环境事实（来自记忆与代码勘查）

- **FlaUI 限制**：本机不能真实合成键鼠输入；DevExpress BarButtonItem 的 ItemClick 无法被
  UIA 触发。但**文件域不受此限**：聊天/项目文件/知识库面板的按钮是普通按钮，先例有
  `ChatFolderUploadE2ETests`（真实点击上传成功）。不能点击的路径降级为「FlaUI 导航渲染 +
  BackendSession/HTTP 直测同一代码路径」。
- **平台目标风险（待 spike 证实）**：`Tencent.QCloud.Cos.Sdk` 带 net462/netstandard2.0 程序集。
  netstandard2.0 资产按 NuGet 规则可被 net9.0 消费，「NU1201/加载失败」只是待证实的风险不是
  结论——Task 0 spike 优先验证「UITests 直引包即可用」这条最简路径。QQCPA.csproj 已装包但
  从未真用过，这条路径尚未被任何构建证实过。
- 旧迁移程序是本地磁盘时代产物（目标路径 `C:\QQCPA_ProjectFiles\...` 等），**与 COS 布局无
  从对应**；其 CSV 报告（mr-*.csv：project 14 行、knowledge 389 行、legacy 3 行）不作为 COS
  对账输入，对账以「老库（oldsagelightdb）为核对标准」（设计文档已定）。
- **密钥已就位**（2026-11-24 用户提供，写入 appsettings.local.json，gitignore 已确认）：
  L1/L2/L3 都可真实连桶。
- 密钥现状：`Cos:*` 节（Bucket/Region/SecretId/SecretKey）**已写入**
  `QQCPA.FileServer/appsettings.local.json`（已确认被 .gitignore 忽略，不入库）。
- 构建前置：停 FileServer；跑 UI 测试前不能有 QQCPA.exe 在跑；E2E 下载测试前手动启动
  FileServer（应用不自动拉起）。

## 方案选择

- **A：全后端直测**（放弃 UI）——否决：用户明确要 FlaUI + UI 部分 E2E；且上传按钮真实可点。
- **B（选定）：三层测试塔**：
  - **L0 纯逻辑**（毫秒级，无外部依赖）：键映射等纯函数。
  - **L1 后端 E2E**（xUnit 直测 FileServer HTTP 端点 / 直调服务，真实桶 `_test/` 前缀）：
    覆盖上传→COS、下载 Range、exists、列举、删除、mkdir 全语义。
  - **L2 UI E2E**（FlaUI 真实客户端 + 真实 FileServer + 真实桶 `_test/`）：每个文件域页面
    走一遍用户可见操作，断言 COS 副本。
  - **L3 COS 对账迁移验证**（对生产桶只读）：源 vs 目标逐对象核对 + 老库记录核对，产出
    `cos-migration-report.csv`。
- **C：只写对账脚本**（不进测试套件）——否决：无回归价值，且用户要的是测试计划。

分层理由：功能验证（目标 1）在 COS 功能实现后会持续回归，需要 L0~L2；迁移验证（目标 2）
是一次性对账 + 可重跑，L3 独立成套，不阻塞功能测试。

## 测试范围与用例清单

### 测试域 1：功能验证（COS 功能实现后跑）

**L1 后端 E2E**（即实施计划 Task 1~8 自带的 TDD 测试，本清单为**验收标准**；全部用
`QQCPA/_test/` 前缀，Dispose 清理）：

| 用例 | 断言 |
|---|---|
| PUT/GET/HEAD/DELETE 往返 | 写入→读回字节一致→Head Size 正确→删后再 Head 为 null |
| List + delimiter（目录模拟） | CommonPrefixes 与 Items 正确分桶 |
| Range 读取 | bytes=3-5 读回 3 字节；越界 416 语义 |
| 服务端 Copy | copy 后 dest 可读且内容一致 |
| >5GB 拒绝 | 入口长度检查抛 InvalidOperationException |
| 分块上传 Complete 双写 | COS 有对象 + 本地灾备副本存在 |
| COS 失败 .part 保留 | 注入 Put 失败→complete 5xx→重试成功 |
| exists 批量含坏路径 | 正常命中、`../` 进 invalid、不 500、秒级 |
| mkdir 标记对象不可见 | `dir/` 0 字节对象不出现在 exists/list/下载 |
| 下载端点 Range | 200 全量 / 206 续传 / 416 越界 / 404 / 中文文件名 |
| 删除 file/folder/missing | COS 与本地同步消失、kind 计数正确 |

**L2 UI E2E**（FlaUI，沿用 AppFixture 登录 liujw + **外部** FileServer，`RequireServer()` 守卫）：

> 实现注记（评审修正）：仓库现有「文件上传 E2E」先例（ChatFolderUploadE2ETests 等）实为
> **进程内直调服务层**（BackendSession 登录 + ChatUploadManager 直调），并非 FlaUI 真实点击
> 上传按钮；FlaUI 真实点击的先例只有导航/渲染类（NavigationTests、KnowledgeUploadTabUiTests）。
> 因此 L2 每条用例先做**控件可点性探针**（区分普通按钮与 DevExpress BarButtonItem），
> 不可点的路径降级为「FlaUI 导航渲染断言 + 进程内直调同一处理器代码路径」。

| 用例 | 页面 | 操作 | 断言 |
|---|---|---|---|
| 聊天文件上传落 COS | 聊天窗口 | 发送文件（可点则点击，否则直调 ChatUploadManager） | COS `QQCPA/_test/Chat/...` 有对象、消息气泡出现 |
| 项目文件上传落 COS | 项目文件面板 | 同上探针降级策略 | COS `QQCPA/_test/ProjectFiles/...` 有对象、列表刷新可见 |
| 项目文件下载 | 项目文件面板 | 下载到临时目录 | 文件内容与 COS 读回一致 |
| 知识库上传走 HTTP | 知识库管理 | 同上 | COS `QQCPA/_test/Knowledge/...` 有对象、FTP 通道无流量 |
| 文件删除 COS 消失 | 任一文件面板 | 删除 | COS 对象消失、本地副本消失 |
| 新建空文件夹 | 项目文件面板 | 新建目录 | 面板可见目录、COS 有 `dir/` 标记对象 |
| 重名自动 (1) | 知识库 | 同名文件传两次 | 第二次 COS 键/名称带 (1) |

（断点续传用例归 L1 端点/管理层——ChatFolderDownloadScenarioTests 先例；UI 层中断注入不可
确定性实现，不进 L2。）

### 测试域 2：迁移验证（L3，独立于功能测试）

不对生产桶做任何写操作，全部只读。输入：源前缀 `Oldsagelight/全企新系统/Upload/`、目标前缀
`QQCPA/`、oldsagelightdb 连接串（ProjectPathResolver 映射）。

| 用例 | 输出 |
|---|---|
| 全量源列举 vs 目标核对 | 每对象 copied / missing（含大小比对）|
| 老库 File_Management(Path+Name) 逐条推键核对 | verify-hit / verify-miss |
| Sys_MessageBoard(FilePath) 核对 | verify-hit / verify-miss |
| Proj_ModifyReportLog(DocPath) 核对 | verify-hit / verify-miss |
| 散置根对象（~388 个）单列 | report-only 清单 |
| 汇总报告 | `cos-migration-report.csv`：总数、成功率、未迁移清单 |

报告落在 `docs/` 或仓库根（不入库的运行产物则 .gitignore）。

## 目标 / 非目标 / 反目标

**目标**：两域全覆盖；迁移对账可重跑、幂等；功能测试可持续回归；COS 断言直连真实桶。

**非目标**：不实现 COS 功能本身（功能实现属 2026-11-23 计划 Task 1~8）；L1 测试代码归
Task 1~8 的 TDD 流程（本文件是验收清单，不是第二套代码）；个人文件（MyFiles）域暂不纳入；
不修复迁移缺口（对账报告出来后由用户决策补迁）；不测 COS SDK 内部行为（只测我们的封装
与端到端）。

**反目标**：对生产前缀（`QQCPA/` 非 `_test/`）做任何写操作；密钥出现在任何入库文件。

## 我做的决定（可推翻，评审修正后）

- 测试工程沿用 **xUnit**（现有套件既定），不引入 NUnit——用户提的「NUnit/xUnit」取后者。
- L3 对账工具形态：**xUnit 集成测试 + 守卫断言（密钥/连通性缺失即失败并提示）+ 产 CSV 报告**，
  而非一次性脚本——可重跑，与用户「重新制定自动化测试计划」的诉求一致。
- SDK 平台兼容问题在 **Task 0 用 5 行代码 spike 验证**后再定（netstandard2.0 资产大概率在
  net9.0 下直接可用；若不行再考虑引用技巧，**不改测试工程 TargetFramework**——它引用三个
  net9.* 工程，改不动）。spike 验收标准：UITests 工程能 new COSClient 并对真实桶 Head 一个
  已知键成功。
- UI 测试的 COS 断言不依赖 COS 控制台（人工验收才用控制台）。
- FileServer 生命周期沿用 **外部进程 + RequireServer() 守卫**模式（仓库唯一先例；不新建
  in-process TestServer）。

## 留给构建者的

- Task 0 spike 的具体结论落地方式（直引 netstandard2.0 资产或引用技巧）。
- FlaUI 各面板上传控件的可点性探针结果与降级清单。
- L3 报告的 CSV 列细节与汇总口径。
