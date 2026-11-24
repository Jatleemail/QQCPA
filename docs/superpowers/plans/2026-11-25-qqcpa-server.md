# QQCPA.Server（钉钉 H5 四模块）Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在 `QQCPA.Server`（Blazor Web App）中实现钉钉 H5 免登 + 客户/渠道/项目/报告四个模块的列表与增删改查，与 WPF 共用 `sagelightdb`。

**Architecture:** InteractiveServer Blazor + 专属 DbContext（DB-first，只映射用到的表，无迁移）；Cookie 认证（钉钉免登 + 首次绑定）；每个用例一个 `Features/UCxxx_*/` 纵向切片（AIUP 约定），业务规则带 `UC-XXX BR-YYY` 标记；列表一律服务端分页。

**Tech Stack:** .NET 10、DevExpress Blazor **26.1.4（精确版本）**、EF Core SqlServer 10、xUnit + bUnit + Playwright（aiup-blazor-dotnet 插件）、ZeroNews 隧道 `https://d52cfc4844634e23bafb980c3e47c1e9.hn.takin.cc` → `127.0.0.1:5002`。

**Spec:** `docs/superpowers/specs/2026-11-24-qqcpa-server-design.md`（本计划从该设计文档取值；执行者两个都读）。

## Global Constraints

- DevExpress.Blazor 钉死 `26.1.4`，禁止 `26.1.*`；每次 restore 后 `grep -oE '"DevExpress[^"]*/[0-9.]+' QQCPA.Server/obj/project.assets.json | sort -u` 只能出现 26.1.4；构建输出不得有 DX1000/DX1001 告警。
- 只构建 `dotnet build QQCPA.Server/QQCPA.Server.csproj`（全解决方案构建在 FileServer 运行时会因其 exe 被锁而失败）。
- 端口：QQCPA.Server 只用 **5002**（launchSettings `http://localhost:5002`）；5000 属于 FileServer，任何配置不得绑定。
- DB-first：**不跑 `dotnet ef migrations`**；DbContext 只映射既有表。连接串（取自 `QQCPA/App.config` 的 SageLightDb，原样复制）：`Server=localhost;Database=sagelightdb;User Id=sa;Password=1qaz!QAZ;TrustServerCertificate=True;Connect Timeout=30;Command Timeout=120`。
- 机密（DingTalk ClientSecret、COS 密钥）只进 `QQCPA.Server/appsettings.local.json`（gitignored，Task 5 添加 ignore 行）；提交文件只留占位。DingTalk ClientId `dingvinli9yacrtimi9x` 非机密可直接提交；ClientSecret 用用户 2026-11-24 提供且已验证有效的值（gettoken 通过），只写入 local 文件，不进文档/代码/提交。
- 权限模块号（原样使用）：客户 `002001`、渠道 `002004`、项目 `003002`、报告页面可见 `003007`、报告操作 `003002002`。
- 状态码：项目 90=未启动(0 为同义遗留值)/92=进行中/93=审核中/94=已完成/95=已终止/96=已完结；客户新建固定 44；登录拒绝 `Sys_User.Status ∈ (0,29)`；超管角色 {4,5}；项目变更角色 {5,7,10}；业务员角色 45。
- 服务端强制：每个写操作在 handler 内做权限校验；UI 显隐只是体验。无权限记录 = 拒绝。
- E2E/测试新建数据一律 `E2E-` 前缀并按 ID 清理；不修改既有业务行。
- 不改 `QQCPA/`（WPF）、`QQCPA.FileServer/`、`database/` 任何文件。
- UI 中文（沿用 WPF 列名）；触控目标 ≥44px；手机列表 3–4 关键列。
- 提交信息用简洁英文（feat:/test:/docs: 前缀）。

## File Structure

```
QQCPA.Server/
  Components/Pages/            # /login /bind /no-access（M1）
  Components/Layout/           # 手机优先 App Shell（DxDrawer 导航，按权限过滤）
  Features/UCxxx_Name/         # 每用例纵向切片：.razor 页 + Query/Command + Handler + Validator
  Data/SageLightDbContext.cs   # 只映射 21 张表（见 Task 6）
  Data/Entities/*.cs           # 从 QQCPA/Models/*.cs 复制精简
  Services/Auth/DingTalkApiClient.cs / LoginService.cs / UserBinder.cs
  Services/Auth/PermissionService.cs / AuditLogService.cs
QQCPA.Server.Tests/            # xUnit + bUnit；测试类按 UC-XXX 命名空间组织
```

路由总表（各任务产出）：`/login /bind /no-access /dev-login`；`/auth/dingtalk /auth/bind /auth/logout`；`/customers /customers/new /customers/{id}`；`/channels /channels/new /channels/{id}`；`/projects /projects/new /projects/{id}`；`/reports /reports/new /reports/{id}`。

## Review Focus

1. **无权限记录的模块被默认放行**（WPF 的真实缺陷）：用户带登录态但无该模块 perm 记录时，一切 CanX 必须为 false。→ Task 7 测试 `No_perm_claim_denies_all`；每个 UC handler 测试含「无权限 → 拒绝写入」一条。
2. **钉钉接口错误路径炸 500**：gettoken/getuserinfo 返回 errcode≠0、code 过期。→ Task 8 测试 `Errcode_throws_DingTalkApiException`；Task 10 登录页捕获后显示错误条而非 500。
3. **绑定冲突把已有映射顶掉或撞唯一索引**：账号已绑其他钉钉 / 钉钉号已绑其他账号。→ Task 9 测试 `UserBoundToOtherDingTalk_rejected`、`DingTalkBoundToOtherUser_rejected`（拒绝，不替换）。
4. **报告编号 max+1 并发撞唯一索引**。→ Task 19 测试 `Unique_conflict_retries_once`（预置同前缀编号后保存，走重试拿下一个号）。
5. **全量拉取 2 万行 / CSV 字段解析崩**：列表必须分页（首页 ≤50 行）；`Sales="12,34"`、空值解析不抛。→ Task 11/15/18 handler 测试断言分页行数；Task 13 测试 `Id_12_not_matched_by_123`（CSV 按逗号拆分精确匹配）。

---

## Phase 0 — AIUP 规格产物（用例规格是后续所有任务的规则来源）

### Task 1: 愿景与需求目录

**Files:** Create `docs/vision.md`、`docs/requirements.md`
**Interfaces:** Produces FR/NFR/约束编号（FR-xxx、NFR-xxx、C-xxx），后续 UC 规格逐条链接。

- [ ] 调用 `aiup-core:requirements` skill；输入 = 设计文档 §1–§3（目标、范围、约束）。FR 覆盖：钉钉免登与首次绑定、四模块各自 列表/新建/编辑/删除、客户联系人、权限控制；NFR：列表服务端分页首屏 ≤2s、写操作服务端权限强制、手机单手可用；约束照 Global Constraints 摘录。
- [ ] 自查：设计文档 §2.1 每一项都有 FR；§2.2「不纳入」不得出现在 FR 里。
- [ ] 提交（连同 `docs/superpowers/specs/2026-11-24-qqcpa-server-design.md` 一并入库）。

### Task 2: 实体模型

**Files:** Create `docs/entity_model.md`

- [ ] 调用 `aiup-core:entity-model`；实体 = Task 6 的 21 张表清单（见 Interfaces）；列名以 `QQCPA/Models/*.cs` 为准；标注关系（客户 1—N 联系人、项目 1—N 报告、报告 1—N 签字/修改记录、渠道 1—N 客户）。
- [ ] 提交。

### Task 3: 用例图与 11 个用例规格

**Files:** Create `docs/use_cases.puml`、`docs/use_cases/UC-001-*.md` … `UC-011-*.md`

UC 清单（编号固定，后续任务按号引用）：
`UC-001 钉钉登录与首次绑定`｜`UC-002 客户列表查询`｜`UC-003 客户新建/编辑（含联系人）`｜`UC-004 客户删除`｜`UC-005 渠道维护（列表/新建/编辑/删除）`｜`UC-006 项目列表查询`｜`UC-007 项目新建/编辑`｜`UC-008 项目删除`｜`UC-009 报告列表查询`｜`UC-010 报告新建/编辑`｜`UC-011 报告删除`

- [ ] 调用 `aiup-core:use-case-diagram` 生成图；逐个调用 `aiup-core:use-case-spec` 写 11 份规格。业务规则数值从设计文档 §6 与 Global Constraints 取（模块号、状态码、查重、归属、字段锁等），每条编 BR-YYY。
- [ ] 自查：每份 UC 链接 FR；UC-010 覆盖 92/93 处理人规则与 94 字段锁；UC-007 覆盖自动名称/查重/归属/自动合同；UC-001 覆盖绑定冲突。
- [ ] 提交。

### Task 4: 规格评审

**Files:** Create/Update `docs/open_questions.md`（如有阻塞问题）

- [ ] 调用 `aiup-core:spec-review`；修到 lint 无错；阻塞问题记录进 open_questions 并向用户要答案，其余自行定。
- [ ] 提交。

---

## Phase 1 — M1 骨架

### Task 5: 项目与构建基线

**Files:**
- Modify `QQCPA.Server/QQCPA.Server.csproj`（钉 26.1.4；加 `Microsoft.EntityFrameworkCore.SqlServer` 10.*）
- Modify `QQCPA.Server/Properties/launchSettings.json`（http profile → `http://localhost:5002`，https profile 删除）
- Modify `QQCPA.Server/appsettings.json`（加 `ConnectionStrings:SageLight`，值=Global Constraints 原样）
- Create `QQCPA.Server/appsettings.local.json`（`DingTalk:ClientId`/`ClientSecret` 真值）+ `.gitignore` 加 `/QQCPA.Server/appsettings.local.json`
- Create `QQCPA.Server.Tests/`（xUnit + bUnit：`xunit`、`xunit.runner.visualstudio`、`Microsoft.NET.Test.Sdk`、`bunit.core`+`bunit.web` 最新稳定版）并 `dotnet sln add`
- Delete 模板残留：`Components/Pages/Counter.razor、Weather.razor、EditableGrid.razor`、`Models/*.cs`、`Services/DataService.cs` 及其 .css

- [ ] 改完后 `dotnet build QQCPA.Server/QQCPA.Server.csproj`：0 error、无 DX1000/DX1001。
- [ ] `dotnet run --project QQCPA.Server`（http profile）→ `curl -s -o /dev/null -w "%{http_code}" http://localhost:5002` 返回 200 后停进程。
- [ ] `grep -oE '"DevExpress[^"]*/[0-9.]+' QQCPA.Server/obj/project.assets.json | sort -u` 全闭包 26.1.4。
- [ ] 提交。

### Task 6: 数据层（21 张表）

**Files:**
- Create `QQCPA.Server/Data/SageLightDbContext.cs`、`QQCPA.Server/Data/Entities/*.cs`
- Test `QQCPA.Server.Tests/Data/SageLightDbContextTests.cs`

**Interfaces:** Produces `SageLightDbContext`（`DbSet` 名与 WPF SageLightDbContext 一致：`CustOrganizations、CustConnectionPeople、CustChannels、ProjBaseInfos、ProjReportInfos、ProjSignReports、ContractBaseInfos、SysUsers、SysUserRoles、SysRoles、SysRoleModules、SysDictionaries、SysFileDictionaries、SysProjectDictionaries、SysInstitutions、SysOrganizations、SysReferenceNumbers、SysUserDingTalks、SysUserLogs、FlowDealTransations、FlowNodes`）。实体从 `QQCPA/Models/<同名>.cs` 复制：保留表名/列名/长度，删本项目用不到的导航集合（保留：CustOrganization→CustConnectionPeople、ProjReportInfo→ProjSignReports、ProjBaseInfo→ProjReportInfos）。

- [ ] **写失败测试**：`Context_maps_shared_tables`（连真实 sagelightdb 只读：SysDictionaries.Any() 为 true、CustChannels.Count()==119 附近 → 断言 >0 即可）。
- [ ] 运行确认失败（context 不存在）→ 复制实体 + 建 context（OnModelCreating 仅做现有映射，无 Fluent 改动）→ 测试通过。
- [ ] 提交。

### Task 7: 权限服务（纯逻辑 TDD）

**Files:**
- Create `QQCPA.Server/Services/Auth/PermissionService.cs`
- Test `QQCPA.Server.Tests/Services/PermissionServiceTests.cs`

**Interfaces:** Produces（后续所有任务经 DI 消费）：
```csharp
public sealed record ModuleAccess(bool CanLook, bool CanCreate, bool CanModify, bool CanDelete, bool CanManage);
public sealed class PermissionService
{
    public static PermissionService FromClaims(ClaimsPrincipal principal);
    public bool CanLook(string moduleId);   // CanCreate/CanModify/CanDelete/CanManage 同型
    public bool IsSuperUser { get; }         // role ∈ {4,5}
    public bool IsProjectChangeUser { get; } // super 或 role ∈ {5,7,10}
}
```
Claims 格式（Task 9 产出方一致）：`perm` claim 值 `"002001:LCUDM"`（moduleId:标志位子集）；`role` claim 每角色一条（值为角色 ID 字符串）；`super` claim 值 `"1"`；`NameIdentifier`=UserID、`Name`=LoginName、`display_name`=姓名。
注册：`services.AddHttpContextAccessor(); services.AddScoped(sp => PermissionService.FromClaims(...));`

- [ ] **失败测试**（纯内存 ClaimsPrincipal）：①多角色并集（A 给 LC，B 给 UM → 五项全真）②**无 perm claim → 全 false** ③super=1 ④role {5,7,10} → IsProjectChangeUser ⑤空 principal → 全 false。
- [ ] 实现 `FromClaims` 解析（OR 合并、缺记录拒绝）→ 通过。
- [ ] 提交。

### Task 8: 钉钉 API 客户端（TDD，不触网）

**Files:**
- Create `QQCPA.Server/Services/Auth/DingTalkApiClient.cs`（含 `DingTalkApiException`）
- Test `QQCPA.Server.Tests/Services/DingTalkApiClientTests.cs`

**Interfaces:** Produces：
```csharp
public DingTalkApiClient(IConfiguration cfg, HttpMessageHandler? handler = null); // 配置 DingTalk:ClientId/ClientSecret
public Task<string> GetAccessTokenAsync();        // GET https://oapi.dingtalk.com/gettoken?appkey=&appsecret=；缓存 expires_in−300s；errcode≠0 → throw DingTalkApiException(errmsg)
public Task<string> GetUseridByCodeAsync(string authCode); // POST https://oapi.dingtalk.com/topapi/v2/user/getuserinfo（form: access_token, code）→ result.userid；errcode≠0 → throw
```

- [ ] **失败测试**（注入 FakeHttpMessageHandler 返回固定 JSON）：①gettoken 成功→token；②二次调用走缓存（仅 1 次请求）；③errcode 40096 → DingTalkApiException 含 errmsg；④getuserinfo 成功→userid；⑤code 无效（errcode≠0）→ throw。
- [ ] 实现（参考 `QQCPA.FileServer/DingTalkApi.cs` 的 token 缓存写法，但只做上述两个端点）→ 通过。
- [ ] 提交。

### Task 9: 登录 / 绑定 / 审计（TDD）

**Files:**
- Create `QQCPA.Server/Services/Auth/LoginService.cs`、`UserBinder.cs`、`AuditLogService.cs`
- Port `QQCPA/Helpers/MD5Helper.cs` → `QQCPA.Server/Services/Auth/MD5Helper.cs`
- Test `QQCPA.Server.Tests/Services/LoginServiceTests.cs`、`UserBinderTests.cs`、`AuditLogServiceTests.cs`

**Interfaces:** Produces：
```csharp
public enum LoginError { None, NotMapped, AccountDisabled, SystemError }
public Task<LoginResult> LoginByDingTalkAsync(string dingTalkUserid); // 查 SysUserDingTalks→SysUsers；Status∈(0,29)→AccountDisabled；无映射→NotMapped
public ClaimsPrincipal BuildPrincipal(SysUser user); // 聚合权限（照抄 QQCPA/Services/AuthService.cs:36-55 的 OR 合并），产出 Task 7 定义的 claims
public enum BindOutcome { Success, UserNotFound, WrongPassword, AccountDisabled, UserBoundToOtherDingTalk, DingTalkBoundToOtherUser }
public Task<BindOutcome> BindAsync(string dingTalkUserid, string loginName, string password); // 成功写 manual 行(SyncTime/CreateTime=now)；冲突一律拒绝不替换；密码=明文或 MD5（AuthService.cs:25-32 语义）
public Task WriteAsync(string moduleName, string workType, string content); // SysUserLog 一行；失败仅记 ILogger.Error 不抛
```

- [ ] **失败测试**：LoginService（已映射→成功+claims 正确；Status=29→AccountDisabled；无映射→NotMapped）用真实库只读；UserBinder（密码明文/MD5 两种都对；错密码；两向冲突各返回拒绝）——纯判定逻辑抽 `Evaluate(...)` 直测，插库走一条用后回滚的集成测试；AuditLog（写入一行；抛异常不冒泡）。
- [ ] 实现至通过。
- [ ] 提交。

### Task 10: 认证端点 + App Shell + 登录/绑定页

**Files:**
- Create `QQCPA.Server/AuthEndpoints.cs`：`POST /auth/dingtalk`（body `{code}`，带防伪）、`POST /auth/bind`、`GET /auth/logout`、`GET /dev-login?user={loginName}`（仅 Development；生产环境配置开启则启动时抛错拒绝）
- Modify `Program.cs`：`AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie()`、`UseAuthentication/UseAuthorization`；`Routes.razor` 换 `AuthorizeRouteView` + `CascadingAuthenticationState`
- Create `Components/Pages/Login.razor`（引用 dingtalk-jsapi 脚本，`dd.requestAuthCode({clientId, onSuccess})` 取 code 后 fetch `/auth/dingtalk`；真实环境验证留待真机，先实现并留开发旁路入口）、`Bind.razor`（账号/密码表单，错误条显示 BindOutcome 文案）、`NoAccess.razor`
- Modify `Components/Layout/MainLayout.razor`+`NavMenu.razor`：DxDrawer 侧导航（四模块按 CanLook 过滤）+ 顶栏用户名/登出
- Test `QQCPA.Server.Tests/Components/NavMenuTests.cs`（bUnit + TestAuthorizationContext）

- [ ] bUnit：无权限用户 → 导航无模块项；有 002001 → 仅显示客户信息；`Bind.razor` 空账号提交 → 校验提示。
- [ ] `dotnet run` 后用 curl 验证：`/dev-login?user=liujw`（Development）种 Cookie → 访问 `/` 200；未登录访问 `/customers` → 302 到登录。
- [ ] 提交。

---

## Phase 2 — M2 客户 + 渠道（每任务：`aiup-blazor-dotnet:implement` → `bunit-test` → `dotnet-test` → 全量测试+构建 → 提交）

### Task 11: UC-002 客户列表 `/customers`

**Consumes:** PermissionService(002001)、SageLightDbContext。**Produces:** `Features/UC002_CustomerList/`、路由 `/customers`。
规则：名称包含/服务类型(CustomerType 字典)/渠道单选筛选；服务端分页（默认 20 行/页）；列=设计 §6.1 列表清单。
验证必含：分页断言（take 20 → ≤20 行）、无 CanLook → handler 拒绝。

### Task 12: UC-003 客户新建/编辑 `/customers/new`、`/customers/{id}`

规则：名称必填+Trim+同名拒绝（含已停用，排除自身）；新建 Status=44；字段=设计 §6.1；联系人子表（姓名必填）随页维护；新建时客户+联系人同事务。移植源：`QQCPA/Services/CustomerCreateService.cs`。
验证必含：同名拒绝、Status 默认 44、CanCreate/CanModify 服务端校验。

### Task 13: UC-004 客户删除

规则：CanDelete(002001)；被引用拒绝——`Proj_BaseInfo.CustomerIds` 或 `Contract_BaseInfo.Customers` 的 CSV **精确成员匹配**（"12" 不得命中 "123"）；通过则同事务删联系人+客户；审计一行。移植源：删除判定参照 `ProjectDuplicateService` 的 CSV 拆分写法。

### Task 14: UC-005 渠道维护 `/channels*`

规则：列表（名称/组织形式多选/来源多选；业务人员筛选仅 LoginName=admin 可见）；新建/编辑字段=设计 §6.2，同名拒绝；删除被 `Cust_Organization.Channel`、`Proj_BaseInfo.ChannelId`、`Contract_BaseInfo.ChannelId` 引用拒绝。权限统一 002004。
验证必含：三处引用拒绝、admin 专属筛选可见性。

---

## Phase 3 — M3 项目

### Task 15: UC-006 项目列表 `/projects`

规则：宽状态（0/90→未启动，92/93/94/95/96 字典文本）；筛选=设计 §6.3（关键字、机构、年度、服务类型、子服务类型级联、状态、项目经理、业务人员、开始日期区间）；列含「报告修改次数」（Proj_SignReports 计数）与「待编号」显示；服务端分页（2 万行）。
移植源：`QQCPA/Views/ProjectManagement/ProjectListPage.xaml.cs:477-537`（BuildFilterQuery）。

### Task 16: UC-007 项目新建/编辑 `/projects/new`、`/projects/{id}`

规则（移植源括号）：名称自动生成=首客户名+年度+服务类型名，空→未命名项目（`ProjectWindow.xaml.cs:1351-1373`）；渠道/业务员空→首客户兜底（`ApplyCustomerDefaults`）；查重=同年+同服务类型+同子类(NULL==0)+客户交集，排除自身（`ProjectDuplicateService.cs:27-47`）；新建时业务员角色(45)只能用自己客户（`ProjectCustomerOwnershipService.cs:24-52`）；保存：Status=90、CreateUserID/CreateTime/BeginTime=now、TransationGuid=GUID 大写、`EnsureContractForProject` 自动合同、`ReportNameService.RefreshForProject`（均从事务内）；字段锁=状态≠90 且非变更角色时主档只读；**不生成项目编号**。
验证必含：查重拒绝、归属拒绝、状态与创建人落库断言、自动合同创建、字段锁。

### Task 17: UC-008 项目删除

规则：CanDelete(003002)；仅 Status=90；事务内 `EXEC dbo.spDeleteProjectByProjectID @ProjectID=0,@ProjectIDStr={csv},@Return OUTPUT`（照 `ProjectListPage.xaml.cs:855-899`），返回 0→「存在关联数据不能删除」；成功后 `TryDeleteOrphanAutoContract`（`ProjectContractService.cs:71-92`）；审计。
验证必含：SP 拒绝路径（用 E2E 建的带报告项目）、孤立合同清理断言。

---

## Phase 4 — M4 报告

### Task 18: UC-009 报告列表 `/reports`

规则：端口径 SQL（`ProjectReportListPage.xaml.cs:20-88` 的计算状态）+ `OFFSET/FETCH` 分页，默认 ReportId 倒序；关键字=报告名/项目名/子编号/防伪编号/项目编号 五字段 LIKE；列=设计 §6.4。权限：页面 003007 CanLook。
验证必含：分页、计算状态抽样比对 WPF 同库查询结果一致。

### Task 19: UC-010 报告新建/编辑 `/reports/new`、`/reports/{id}`

规则：新建必选项目，先插行(Status=90+GUID+名称=项目名+"-"+子服务类名，≤200，`ReportNameService.cs:14-45`)，字段校验失败回滚该行；编号=前缀(项目名+子服务类)加 4 位序号 max+1，一旦生成不可变（`ReportNumberService.cs:38-84`）；**唯一索引冲突(2601/2627)重试一次**；编辑权限=003002002 位+状态门（90/92/93/94；92/93 需变更角色或当前处理人——`ReportPermission.cs` + `ReportFlowService.IsCurrentHandler`，FlowDealTransations 只读查询）；94 且非变更角色→仅领取人/领取方式/防伪编号可改；**不做**文件夹/通知副作用。
验证必含：编号重试（Review Focus #4）、92/93 处理人门、94 字段锁、无权限拒绝。

### Task 20: UC-011 报告删除

规则：CanDelete+状态门同上；存在任何 `Proj_SignReport` 行→拒绝；物理删除+审计。
验证必含：签字报告阻塞、正常删除。

---

## Phase 5 — M5 收尾

### Task 21: TC-001 Playwright E2E + Playwright MCP 探索验证

**Files:** Create `docs/test_cases/TC-001-*.md`、`QQCPA.Server.Tests/Playwright/Tc001_JourneyTests.cs`（`Microsoft.Playwright.Xunit` 包）

- [ ] 调用 `aiup-core:test-case` 写 TC-001（旅程：dev-login→建 `E2E-` 客户→建渠道→建项目(选该客户)→建报告→列表可见→按 ID 反向清理）。
- [ ] 调用 `aiup-blazor-dotnet:playwright-test` 实现；对 `dotnet run`（5002）执行，全绿。
- [ ] Playwright MCP（手机视口 390×844）走查四列表+表单，截图留存 `docs/`（用户要求 #6）。
- [ ] 提交。

### Task 22: 手机端 UI 优化（frontend-design）

- [ ] 调用 `frontend-design` skill 对四模块列表+表单过一遍：触控目标 ≥44px、列表手机列裁剪、底部保存条、DxDrawer 交互、空态/错误条统一。
- [ ] Playwright MCP 截图复核；bUnit 快照无回归；提交。

### Task 23: 验收与部署说明

- [ ] 产出验收清单（设计 §10）逐项勾验；`docs/` 写部署说明：ZeroNews 服务化安装（管理员终端三命令）、钉钉后台登记 `https://d52cfc4844634e23bafb980c3e47c1e9.hn.takin.cc/` 与**必须重新发布**、FileServer ClientSecret 更新提醒、正式环境机密与连接串要求。
- [ ] 全量 `dotnet test` + 构建门禁通过；提交。

---

## Execution Order Notes

- 阶段内任务顺序执行；Phase 2 的 Task 11–14 之间、Phase 3/4 各任务之间无横向依赖，但都依赖 Phase 1 接口。
- 每个任务完成即提交；构建门禁（DX 告警=0）在每次提交前跑。
