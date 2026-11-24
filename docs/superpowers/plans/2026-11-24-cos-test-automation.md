# COS 测试自动化（L2 UI E2E + L3 迁移对账）Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 建立两块独立于 COS 功能实现的测试资产：L2 UI E2E 用例（FlaUI，COS 功能落地后跑）与 L3 迁移对账工具（现在就能跑，回答「老文件迁移到 `QQCPA/` 成没成、还差哪些」）。

**Architecture:** 三层测试塔中的两层。L3 是对生产桶**只读**的 xUnit 集成测试：全量列举源前缀 `Oldsagelight/全企新系统/Upload/` 与目标前缀 `QQCPA/`，用老库（oldsagelightdb）三张表逐条推期望目标键核对，产出 CSV 对账报告。L2 是 FlaUI UI E2E 用例骨架，含控件可点性探针与降级策略，依赖 COS 功能（2026-11-23 计划 Task 1~8）落地后才有意义，先写成带守卫的跳过形态。

**Tech Stack:** xUnit 2.9.3、Tencent.QCloud.Cos.Sdk 5.4.51（netstandard2.0 资产，Task 0 spike 验证）、Microsoft.Data.SqlClient、FlaUI 5.0（L2）。

**Spec:** `docs/superpowers/specs/2026-11-24-cos-test-automation-design.md`

## Global Constraints

- 桶 `qqcpa-1253429497`、Region `ap-beijing`；凭据从 `QQCPA.FileServer/appsettings.local.json` 的 `Cos:*` 节读取，测试内相对路径定位：`Path.Combine(AppContext.BaseDirectory, "../../../../../QQCPA.FileServer/appsettings.local.json")`；读不到时**测试失败并输出清晰提示**（沿用 RequireServer 守卫模式，不用运行时 Skip，不引入 SkippableFact）。
- L3 对生产桶**零写入**（只 Head/List/Copy 不调，绝不 Put/Delete）。L2/L1 功能测试一律用 `QQCPA/_test/` 前缀并在 Dispose 清理。
- L3 的 DB 核对标准是**老库 oldsagelightdb**（连接串从 `QQCPA.MigrationTool` 现有配置/代码取用方式一致——见 Task 3），旧 mr-*.csv 报告不作为输入。
- 服务端代码与注释使用中文（对齐现有代码风格）。
- 构建前停 FileServer（锁自身 exe）；跑 UI 测试前不能有 QQCPA.exe 在跑；端点/UI E2E 测试需要外部 FileServer 已启动（http://localhost:5000，RequireServer 守卫）。
- 测试工程沿用 xUnit，不引入 NUnit。

## Review Focus

1. **SDK 在 net9.0-windows 测试工程可用性未证实**（QQCPA.csproj 装了包但从未真用过）→ Task 0 spike 先行，后续任务全部依赖。
2. **老库连接串来源**（sa 密码硬编码先例在 MigrationTool）→ Task 3 显式取用。
3. **中文键全链路**（列举、Head、CSV 输出编码）→ Task 2/3 测试用中文文件名对象；CSV 用 UTF-8（带 BOM，见记忆：无 BOM 会被 GBK 解码）。
4. **ListObjects 翻页**（源前缀数千对象，单页 1000 上限）→ Task 2 必须翻页聚合，测试用 marker 逻辑覆盖。
5. **散置根对象（~388 个）不误报为 missing**（它们是 report-only，不是迁移失败）→ Task 3 分类逻辑。

---

### Task 0: SDK 可用性 spike

**Files:**
- Modify: `QQCPA.UITests/QQCPA.UITests.csproj`（加 `<PackageReference Include="Tencent.QCloud.Cos.Sdk" Version="5.4.51" />`）
- Create: `QQCPA.UITests/CosSdkSpikeTests.cs`
- Create: `QQCPA.UITests/CosTestConfig.cs`

**Interfaces:**
- Produces（后续所有任务依赖）:

```csharp
public static class CosTestConfig
{
    public static string Bucket { get; }      // "qqcpa-1253429497"
    public static string Region { get; }      // "ap-beijing"
    public static string SecretId { get; }
    public static string SecretKey { get; }
    public static string AppsettingsPath { get; } // 定位到的 appsettings.local.json 绝对路径
    public static bool IsAvailable { get; }   // 文件存在且 Cos 节完整
    public static void RequireCos();          // 不可用时 throw new Xunit.Sdk.XunitException（含提示：往 appsettings.local.json 补 Cos 节）
}
```

- [ ] **Step 1: 写 spike 测试** `CosSdkSpikeTests.Spike_CanHeadKnownKey`：`RequireCos()` → 构造 COSClient（`CosXmlConfig` region + 固定密钥 `QCloudCredentialProvider`）→ 对桶根 HeadObject（或 GetBucket 列 1 条）→ 断言 HTTP 200。测试类标注 `[Trait("Category", "CosSpike")]`。
- [ ] **Step 2: 跑测试** `dotnet test QQCPA.UITests --filter "FullyQualifiedName~CosSdkSpike"`。若 NU1201/运行时 FileNotFoundException：在 csproj 给该包引用加 `<IncludeAssets>all</IncludeAssets>` 无效时，改用直接引用 netstandard2.0 lib 路径或 `PlatformTarget` 方案；仍失败则**停止计划、回报用户**（设计文档已定：不改测试工程 TargetFramework）。
- [ ] **Step 3: 把 COSClient 构造收进 `CosTestConfig.CreateClient()`（返回 COSClient），spike 测试改用它并通过。**
- [x] **Step 4: Commit**：`test: COS SDK spike and test config for QQCPA.UITests`。

### Task 1: COS 测试基座（列表翻页 + 只读断言辅助）

**Files:**
- Create: `QQCPA.UITests/CosReadOnlyAsserts.cs`
- Test: `QQCPA.UITests/CosReadOnlyAssertsTests.cs`

**Interfaces:**
- Consumes: Task 0 的 `CosTestConfig`。
- Produces（L3 与 L2 全用）:

```csharp
public static class CosReadOnlyAsserts
{
    public static List<CosListItem> ListAll(string prefix, string? delimiter = null); // 翻页聚合到尽头（NextMarker 空或 IsTruncated=false）
    public static CosObjectHead? HeadOrNull(string key);
}
public sealed record CosListItem(string Key, long Size);
public sealed record CosObjectHead(long Size, DateTime LastModified);
```

（若 Task 0 后 repo 已有 ICosStorage（2026-11-23 计划 Task 1 落地），改为直用之并删除本类的重复实现——构建者按当时 repo 状态二选一，接口签名保持上述不变。）

- [ ] **Step 1: 写失败测试**（用 `QQCPA/_test/` 前缀写入 ≥1005 个小对象后 ListAll 断言拿全；HeadOrNull 对存在键返回非空、不存在键返回 null。**测试自身可写**——只读约束针对生产前缀，`_test/` 前缀测试数据可写可清理，Dispose 里逐个删除）。注意：>1000 对象是为逼出翻页分支。
- [ ] **Step 2: 跑测试确认失败**（类型不存在，编译失败即可）。
- [ ] **Step 3: 实现**：GetBucketRequest 循环（marker = 上页最后一个 key），COS SDK 异常 404/NoSuchKey → HeadOrNull 返回 null，其余向上抛。
- [ ] **Step 4: 跑测试通过**（确认 `QQCPA/_test/` 已清理：ListAll("QQCPA/_test/") 为空）。
- [x] **Step 5: Commit**：`test: read-only COS assert helpers with pagination`。

### Task 2: KeyMapper 复用确认（迁移键推算）

**Files:**
- Create: `QQCPA.UITests/MigrationKeyMapping.cs`
- Test: `QQCPA.UITests/MigrationKeyMappingTests.cs`

**Interfaces:**
- Consumes: 若 repo 已有 `QQCPA.CosMigrator/KeyMapper.cs`（2026-11-23 计划 Task 8 落地）→ 直接 ProjectReference/复用并**跳过本任务的实现步骤**（只跑测试确认映射一致）；否则本任务自带纯函数实现。
- Produces:

```csharp
public static class MigrationKeyMapping
{
    // rel = 源键去掉 "Oldsagelight/全企新系统/Upload/" 后的相对路径
    // 返回期望目标键（QQCPA/ 前缀下）；根散置对象返回 null（report-only）
    public static string? ExpectedDestKey(string rel,
        Func<int, bool> projectExists,          // 老库项目存在性
        Func<int, int?> reportToProject,        // 报告→项目
        Func<int, int?> signReportToReport);    // 签报→报告
}
```

映射规则（与 2026-11-22 设计第 5 节对齐）：`Project/Project/{category}/{id}/...` → resolver 命中 `QQCPA/ProjectFiles/{项目目录}/历史文件/{分类}/...`、未命中 `QQCPA/ProjectFiles/_orphan/{category}/{id}/...`；`Knowledge/...` → `QQCPA/Knowledge/...`；其余 → `QQCPA/Legacy/{rel}`；rel 无 `/` → null。项目目录解析复用 `QQCPA.MigrationTool` 的 `ProjectPathResolver`/`ProjectLookup`（ProjectReference 已存在于 UITests.csproj）。

- [ ] **Step 1: 写失败测试**：六分支各一条（Base 命中、Report 命中带 `报告信息 # {rid}`、Report 解析失败落 _orphan、Knowledge 原样、其他分支落 Legacy、根对象 null）+ id 非数字落 _orphan。中文文件名至少两条。
- [ ] **Step 2: 确认失败。**
- [ ] **Step 3: 实现**（薄封装：解析 rel 前缀分派到 ProjectPathResolver 或直拼；resolver 参数从老库查询注入，纯函数不碰 DB）。
- [ ] **Step 4: 测试通过。**
- [x] **Step 5: Commit**：`test: migration key mapping rules with resolver reuse`。

### Task 3: L3 迁移对账（源全量核对 + 老库三表核对 + CSV 报告）

**Files:**
- Create: `QQCPA.UITests/CosMigrationAuditTests.cs`（xUnit 入口，`[Trait("Category", "CosAudit")]`）
- Create: `QQCPA.UITests/CosMigrationAudit.cs`（核对逻辑，普通类可被测试与将来 CI 复用）
- Test: `QQCPA.UITests/CosMigrationAuditTests.cs`（端到端即测试；CSV 报告断言文件生成且行数=明细数）

**Interfaces:**
- Consumes: Task 1 `CosReadOnlyAsserts`、Task 2 `MigrationKeyMapping`、老库连接串。
- Produces:

```csharp
public sealed class CosMigrationAudit
{
    public CosMigrationAudit(string connString);   // oldsagelightdb
    public MigrationAuditReport Run();             // 全量核对，产报告
}
public sealed record MigrationAuditReport(
    IReadOnlyList<AuditRow> Rows,                  // 逐对象/逐记录明细
    int Copied, int Missing, int SizeMismatch, int ReportOnly, int VerifyHit, int VerifyMiss);
public sealed record AuditRow(string Kind, string Source, string DestKey, long? SourceSize, long? DestSize, string Status);
// Kind=object（源前缀对象）| db-fm（File_Management）| db-mb（Sys_MessageBoard）| db-rmrl（Proj_ModifyReportLog）
// Status=copied / missing / size-mismatch / report-only / verify-hit / verify-miss / unmappable
```

报告输出：`docs/cos-migration-report.csv`（UTF-8 **带 BOM**），汇总打到 ITestOutputHelper。

- [ ] **Step 1: 写失败的端到端测试** `Audit_ProducesReport`：`CosTestConfig.RequireCos()` → 构造 audit（连接串与 `QQCPA.MigrationTool` 取老库的方式一致——从其 appsettings/常量中取，构建者先 grep MigrationTool 现有连接串写法）→ `Run()` → 断言：Rows 非空；每个 object 行 Status ∈ 合法枚举；CSV 文件存在、行数 = Rows.Count + 1（表头）；散置根对象全部 report-only；**不抛任何 COS 写操作**（review 时人工核：代码里无 PutObject/DeleteObject/CopyObject 调用）。老库连接串取法：与 `QQCPA.MigrationTool/Program.cs:23` 同款（`Server=localhost;Database=sagelightdb;User Id=sa;Password=...`——注意库名 sagelightdb，写入 `CosMigrationAudit` 的默认值并允许测试覆盖）。
- [ ] **Step 2: 跑测试确认失败**（类型不存在）。
- [ ] **Step 3: 实现 `CosMigrationAudit`**：① `ListAll("Oldsagelight/全企新系统/Upload/")` 全量；② 每对象 `MigrationKeyMapping.ExpectedDestKey`（resolver 委托查老库：`ProjectLookup` + 报告/签报两张关联表）→ null 记 report-only，否则 `HeadOrNull(destKey)` 比对 Size；③ 老库三表全表扫描（`File_Management` 的 Path+Name、`Sys_MessageBoard` 的 FilePath、`Proj_ModifyReportLog` 的 DocPath），逐条推期望键 Head 核对 → verify-hit/verify-miss；Path 与 FullPath 双 NULL 的记 unmappable；④ 写 CSV + 汇总。中文键直接透传（SDK 处理 URL 编码）。
- [ ] **Step 4: 跑测试通过**，人工查看 `docs/cos-migration-report.csv` 汇总：**这就是用户问题 2 的答案**（Missing/VerifyMiss 明细 = 未迁移清单）。把汇总数字回报用户。
- [ ] **Step 5: 确认 `.gitignore` 加 `/docs/cos-migration-report.csv`（运行产物不入库）。**
- [x] **Step 6: Commit**：`test: L3 COS migration audit with CSV report`。

### Task 4: L2 UI E2E 骨架 + 可点性探针

**Files:**
- Create: `QQCPA.UITests/CosUiE2EFacts.cs`（四域用例骨架 + 守卫）
- Create: `QQCPA.UITests/CosUiProbeTests.cs`（探针）
- Test: 同上两文件

**Interfaces:**
- Consumes: Task 0 `CosTestConfig`、Task 1 `CosReadOnlyAsserts`、AppFixture（现有）、`RequireServer`（现有模式）、FileServer 需已切 COS（2026-11-23 计划 Task 1~5 落地）。
- Produces: 七条 `[Fact]`（DisplayName 中文，标注 `[Trait("Category", "CosUiE2E")]`），COS 功能未落地时每条开头守卫 `Assert.Fail("COS 功能未实现（2026-11-23 计划 Task 1~8），实现后启用本用例")` 的占位断言（构建者实现时替换为真实守卫：COS `_test/` 可写 + FileServer /healthz + AppFixture 登录成功）。

用例（探针先行决定「真实点击」还是「导航渲染 + 进程内直调」）：

| Fact | 探针要点 |
|---|---|
| 聊天文件上传落 COS（`QQCPA/_test/Chat/`） | 聊天窗口发送按钮是否普通按钮 |
| 项目文件上传落 COS（`QQCPA/_test/ProjectFiles/`） | 项目文件面板工具栏是否 BarButtonItem |
| 项目文件下载内容一致 | 下载按钮可点性 |
| 知识库上传走 HTTP（`QQCPA/_test/Knowledge/`） | 知识库上传 Tab（有 KnowledgeUploadTab 先例） |
| 文件删除后 COS 消失 | 删除按钮可点性 |
| 新建空文件夹 + `dir/` 标记 | 新建目录入口 |
| 重名自动 (1) | 知识库两次上传 |

- [x] **Step 1: 写探针测试**：AppFixture 启动（liujw 登录）→ 逐面板用 FlaUI 找上传/下载/删除/新建控件 → 输出控件类型到 ITestOutputHelper（AutomationType、ClassName）。探针只导航不点击写操作。
- [x] **Step 2: 跑探针，记录可点性矩阵**（矩阵写进本计划文件末尾的「探针结果」节）。
- [x] **Step 3: 写七条用例骨架**：可点的走真实点击（点击 → `CosReadOnlyAsserts.HeadOrNull` 断言 `QQCPA/_test/...` 出现/消失 → Dispose 清理 `_test/` 前缀）；不可点的写「导航渲染断言 + 直调同一服务层（先例：ChatFolderUploadE2ETests 的进程内 ChatUploadManager 模式）」。COS 未落地前以守卫 Assert.Fail 占位。
- [x] **Step 4: 构建通过**（`dotnet build QQCPA.UITests`，功能未落地时用例不跑真路径）。
- [x] **Step 5: Commit**：`test: L2 COS UI E2E skeletons with clickability probes`。

### Task 5: L1 验收清单挂钩

**Files:**
- Modify: `docs/superpowers/plans/2026-11-23-cos-storage.md`（Task 1~8 各 Step 4 的验证行旁注「L1 验收清单见 docs/superpowers/specs/2026-11-24-cos-test-automation-design.md §测试域 1」）

- [x] **Step 1: 在 2026-11-23 计划的 Global Constraints 区块加一行**：「L1 测试用例清单（验收标准）以 2026-11-24 测试设计文档的 L1 表为准，Task 1~8 的 TDD 测试须覆盖表中对应行」。不改任务结构。
- [x] **Step 2: Commit**：`docs: link L1 acceptance checklist into COS implementation plan`。

---

## 探针结果（Task 4 Step 2，2026-11-24 实测）

运行环境：本机 RDP 会话；`CosUiProbeTests`（`[Trait("Category","CosUiProbe")]`）以 AppFixture 的
liujw 登录后逐面板导航；探针仅导航与判定，不点上传/下载/删除/新建等写操作（唯一字段操作为
「搜索页写哨兵串后点清除」）。明细原文落在 `QQCPA.UITests/bin/.../artifacts/CosUiProbe_*.txt`。

### 结论先行

1. **DevExpress BarButtonItem 的 UIA Invoke 在本机确实会触发 ItemClick**：
   知识库搜索页把 `TxtFileName` 写成 `COS-Probe-Sentinel` 后 Invoke「清除」，输入框被清空
   → 判定 `ItemClick 触发`。这**修正**了「BarButtonItem 一律不可点」的旧结论；知识库「上传」
   Tab 与「文件管理」窗口的工具栏均可走真实点击（配合 `UiHelpers.DriveFileDialog`）。
2. **项目列表页的 DevExpress 网格对 UIA 不暴露可选中行**：`DataGrid` 的 `GridPattern`
   能报 `RowCount=20626`，但 `Grid.Select(0)` / `GetRowByIndex(0)` 抛
   `NullReferenceException`；`DataItem` 只是编辑器/表头的 `ButtonInfo`/`HeaderItemControl`
   （`SelectionItem=False`）。因此右列（群聊 + 文件管理）**无法经 UIA 展开**。
3. 替代入口「项目列表 → 新增」：`CreateButton` 确为普通 WPF Button（`invoke=True`、
   `IsEnabled=True`），Invoke 后 UI 线程仍响应（同窗「搜索面板」按钮 Name 仍能变化），
   但 15s 内未出现「新增项目」窗 → 该路径本机不可用于探针。
4. 项目文件面板 / 聊天面板的入口控件本身是普通按钮
   （`DevExpress.Xpf.Core.SimpleButton` / `System.Windows.Controls.Button`），
   只是当前 UIA 导航无法到达 → **降级为进程内直调同一服务层**（先例
   `ChatFolderUploadE2ETests` / `ProjectFileManageE2ETests`）。

### 可点性矩阵

| 面板 | 控件 | 类型（UIA 实测） | 可点（UIA） | L2 策略 |
|---|---|---|---|---|
| 知识库上传 Tab（文件搜索窗 → 上传页签） | 上传文件 / 上传文件夹 / 下载 / 删除 / 新建文件夹 / 刷新 / 返回 | Button（`LightweightBarItemLinkControl`），`Invoke=是` | **是**（同型「清除」自证 ItemClick 触发） | 真实点击 + 文件对话框；失败再降级 `KnowledgeFileService` 直调 |
| 知识管理文件管理窗口 | 上传 / 下载 / 删除 / 新建文件夹 / 修改 / 刷新 | Button（`LightweightBarItemLinkControl`），`Invoke=是` | **是**（同上） | 真实点击；删除确认框可用 UIA 点「是」或直调 `FileService` |
| 项目列表右列·文件管理面板 | UploadFileBtn / UploadFolderBtn / DownloadBtn / DeleteBtn / RefreshBtn | 进程内：`DevExpress.Xpf.Core.SimpleButton`；UpBtn 为 WPF `Button` | **UIA 不可达**（网格 0 可选中行；「新增」未开窗） | **降级**：`ChatUploadManager` / `ChatFileService` 进程内直调 |
| 项目列表右列·群聊面板 | UploadFileBtn / UploadFolderBtn / SendBtn / MsgInput | 进程内：WPF `Button` / `TextBox` | **UIA 不可达**（同上） | **降级**：`ChatService` + `ChatFileService` / `ChatUploadManager` 直调 |

### 项目列表网格诊断原文（节选）

```
UIA 控件类型分布：Text×22，Button×15，Custom×13，Image×11，HeaderItem×11，DataItem×4，…，DataGrid×1
UIA DataItem 数=4   → name=DevExpress.Xpf.Editors.ButtonInfo, class=ItemsControlItem, SelectionItem=False
UIA 网格行数=20626（另一轮为 0）
Grid.Select(0) 失败：NullReferenceException / Grid contains only 0 row(s) but index 0 was requested
GetRowByIndex(0) 失败：同上
「新增」按钮：type=Button, class=Button, invoke=True, enabled=True → 15s 内未出现「新增项目」窗
```

### 对七条用例的落地含义

**隔离约束（评审 C1）**：除用例 4（知识库保留真实点击）外，所有上传类用例都不走外部
FileServer 的 `ChatFileService`/`ChatService`，改为在测试进程内按 L1 同一拼装构造服务端服务：
`new ChatUploadService(临时灾备根, ICosStorage, "QQCPA/_test/Chat" | "QQCPA/_test/ProjectFiles")`
（知识库用 `"QQCPA/_test"` + rel 以 `Knowledge/` 开头），再用
`Init / AppendChunkAsync / Complete / CreateDirectory / Delete` 直调，写入只落 `_test` 前缀。
`ICosStorage` 与三参构造器属 2026-11-23 计划 Task 1/2，尚未存在，故骨架只写注释。

**键布局（评审 I1，2026-11-22 设计 §COS 键布局）**：聊天
`QQCPA/Chat/{projectId}/{rel}`、项目文件 `QQCPA/ProjectFiles/{projectId}/{rel}`、
知识库 `QQCPA/Knowledge/...`；测试隔离把首段换成 `QQCPA/_test`。**所有域最终键均待校准**
（以 2026-11-23 实现落地的 `CosKey`/`cosBaseKey` 规则为准）。

**渲染断言的半边（评审 I3）**：项目右列/文件面板的 UIA 导航不可用，渲染断言改引进程内先例
`ProjectChatPanelRenderTests.cs` / `ProjectFilePanelRenderTests.cs`；知识库为
`KnowledgeUploadTabUiTests.cs`。

| Fact | 采用的路径 |
|---|---|
| 聊天文件上传 | 降级：进程内 `ChatUploadService(…, "QQCPA/_test/Chat")` Init/Append/Complete；渲染半边 `ProjectChatPanelRenderTests` |
| 项目文件上传 | 降级：进程内 `ChatUploadService(…, "QQCPA/_test/ProjectFiles")`；渲染半边 `ProjectFilePanelRenderTests` |
| 项目文件下载 | 降级：同一进程内服务先上传 → `ChatUploadService.OpenReadAsync`（Task 5）或 `ICosStorage.GetObjectAsync` 直读比对；渲染半边同上 |
| 知识库上传走 HTTP | **真实点击优先**：BarButtonItem「上传文件」+ `DriveFileDialog`；**前置：FileServer 须先具备 `_test` 前缀覆盖机制（2026-11-23 待办）**；降级仍走进程内 `ChatUploadService(…, "QQCPA/_test")` |
| 文件删除 | 降级：进程内 `ChatUploadService.Delete(projectId, rel)`；渲染半边 `ProjectFilePanelRenderTests` |
| 新建空文件夹 | 降级：进程内 `ChatUploadService.CreateDirectory(projectId, rel)`（客户端 API 为 `ChatFileService.CreateProjectDirectoryAsync`）；项目文件面板无「新建文件夹」按钮 |
| 重名自动 (1) | 进程内 `ChatUploadService(…, "QQCPA/_test")` 同名上传两次；注意当前 Complete 同键覆盖、`KnowledgeUploadTab` 判存跳过，均会阻止 `(1)` 落对象 |
