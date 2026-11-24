# QQCPA.Server 设计文档

- 日期：2026-11-24
- 状态：待评审
- 关联：WPF 项目 `QQCPA`（功能来源）、`QQCPA.FileServer`（钉钉代理/文件服务）、数据库 `sagelightdb`

## 1. 目标与背景

在钉钉 H5 微应用中提供四个模块的手机端能力，与现有 WPF 桌面端共用同一个 `sagelightdb`：

| 模块 | 模块编号 | 用途 |
|---|---|---|
| 客户管理 > 客户信息 | 002001 | 查客户、建档、维护联系人与基本信息 |
| 客户管理 > 销售渠道 | 002004 | 查渠道、维护渠道 |
| 项目管理 > 项目信息 | 003002 | 查项目、建项目、维护项目主档 |
| 项目管理 > 项目报告 | 003007 | 查报告、建报告、维护报告主档 |

**为什么做**：让销售/项目经理在手机上完成"查 + 录"两件高频事，不必回到电脑前。页面以手机单手操作为第一优先，**不做**桌面端功能的等比搬运。

**成功标准**：钉钉内点开即登录；四个模块的列表能按常用条件查；能在手机上完成新建/编辑/删除；权限与 WPF 一致且服务端强制；主流程在 Playwright 下可重复验证。

## 2. 范围

### 2.1 纳入

- 四个模块的列表、搜索、分页、新建、编辑、删除。
- 客户联系人子表的增删改。
- 钉钉免登、未映射账号的首次绑定、模块级权限控制。
- 手机优先的响应式布局；DevExpress Blazor 控件优先。
- 与 WPF 一致的关键业务规则：名称查重、项目自动名称、项目查重、业务员客户归属、自动合同同步、报告名称/编号生成、报告状态锁字段、删除前置校验。

### 2.2 明确不纳入（本期）

- 项目/报告的启动与流转（流程引擎、节点校验、当前处理人）。
- 报告修改历史的增删改（列表仅显示"修改次数"）。
- 文件面板、报告文件夹创建/打开、COS 上传、群聊与站内通知。
- 项目窗口的 5 个子页签（报告/报告修改/交流/总结/项目控制）。
- 合同页签、项目页签（客户窗口）。
- 批量勾选删除、打印预览、Excel 导出。
- 行级数据范围（WPF 也没有；保持"全部可见"）。

### 2.3 反目标

- 不替代 WPF 桌面端；不改变 WPF 的既有界面与流程。
- 不为手机端发明新的审批流或状态机。
- 不把桌面交互（打开资源管理器、桌面打印、拖拽）硬搬到 H5。

## 3. 约束与既有事实

- 数据库：SQL Server `localhost / sagelightdb`，WPF 与 Server 双写；**DB-first，不对共享表做 EF 迁移**。
- 数据量（实测）：客户 6,807、渠道 119、项目 20,626、报告 24,198、签字报告 4,131。列表必须服务端分页。
- 权限源：`Sys_UserRole` → `Sys_RoleModule`（CanLook/CanCreate/CanModify/CanDelete/CanManage），按模块取并集。
- 登录映射：`sys_user_dingtalk` 已存在（UserID / DingTalkUserID 双向唯一），现有 12 条 `auto` 映射；有这四个模块权限的在职用户 29 人 → **17 人尚未映射**。
- 钉钉应用：Client ID `dingvinli9yacrtimi9x`；新 Client Secret 实测 `gettoken` 返回 ok；`QQCPA.FileServer/appsettings.local.json` 里的旧 Secret 已失效，需要更新。
- DevExpress：本机注册 26.1.4；`QQCPA.Server.csproj` 现写 `26.1.*`（已还原到 26.1.6），**必须钉 26.1.4**。
- .NET 10 SDK 10.0.400；WPF 为 `net9.0-windows`，不能直接被 Server 引用。
- 钉钉 H5 需要公网 HTTPS 地址并在钉钉后台登记；开发期用 ZeroNews 隧道。

## 4. 方案选择

### 4.1 范围方案

| | A. 列表 + 主要录入（**采纳**） | B. A + 流程 | C. 全量复刻 |
|---|---|---|---|
| 覆盖 | 四个列表 + 增删改 + 权限 | 再加项目/报告流转、修改历史 | 再加文件/COS、群聊、全部页签、打印导出 |
| 手机适配 | 好 | 中 | 差 |
| 工期 | 基准 | 约 2 倍 | 约 3–4 倍 |

采纳 A：与用户"不照搬 WPF，列表和主要录入即可"的指示一致；流程/文件/群聊依赖 FileServer、SignalR、COS 与桌面交互，属于独立一期。

### 4.2 技术方案

- **采纳**：独立 Blazor Web App（InteractiveServer）+ 专属 DbContext + Cookie 认证 + 路由式页面。
- 未采纳：抽取共享数据类库给 WPF/Server 共用。原因：WPF 是 `net9.0-windows` + EF 9，Server 是 `net10.0` + EF 10，多目标与 EF 版本分叉会把 WPF 构建拖下水；本期不动 WPF。
- 未采纳：Server 直接引用 WPF 项目。原因：WPF 依赖无法在 Linux/浏览器宿主加载。

代价：实体定义在 Server 侧重复一份，存在与 WPF 漂移的风险。缓解：只映射用到的列；关键字段以 `database/*.sql` 与 WPF 模型为准；列表查询尽量用参数化 SQL 保持与 WPF 同源。

## 5. 总体架构

### 5.1 项目结构

```
QQCPA.Server/
  Components/
    App.razor / Routes.razor
    Layout/                 # 手机优先的 App Shell（DxDrawer）
    Pages/                  # 登录、绑定、无权限
    Features/
      UC001_Login/
      UC002_CustomerList/
      UC003_CustomerEdit/
      ...
  Data/
    SageLightDbContext.cs   # 只映射本设计用到的表
    Entities/               # CustOrganization, CustConnectionPerson, CustChannel,
                            # ProjBaseInfo, ProjReportInfo, SysUser, SysRole,
                            # SysRoleModule, SysDictionary, SysFileDictionary,
                            # SysProjectDictionary, SysInstitution, SysOrganization,
                            # SysReferenceNumber, SysUserDingTalk, SysUserLog, ...
  Services/
    Auth/                   # DingTalkAuthService, UserBindingService, PermissionService
    Queries/                # 列表查询（参数化 SQL + 分页）
    Commands/               # 保存/删除（事务 + 业务规则）
  QQCPA.Server.Tests/       # xUnit / bUnit / Playwright（与 AIUP 对齐）
```

每个用例一个 `Features/UCxxx_*/` 纵向切片（AIUP `implement` 约定），业务规则用 `UC-XXX BR-YYY` 标注。

### 5.2 认证与登录

**登录链路**

1. 钉钉容器内打开 `/login`，JSAPI 取免登 code（`dd.requestAuthCode({ clientId })`；若该版本不支持则回退 `dd.getAuthCode({ corpId })`，`corpId` 走配置）。
2. 页面把 code POST 到 `/auth/dingtalk`（MVC 控制器，带防伪令牌）。
3. 服务端用应用凭证换 `access_token`（缓存至过期前 5 分钟），调用钉钉免登接口换取**通讯录 userid**。
4. `sys_user_dingtalk.DingTalkUserID` → `Sys_User`；校验 `Status` 不在 (0, 29)（与钉钉匹配口径一致：其余 1/27/28 均允许，实测覆盖全部 29 个有权限用户）；加载角色与模块权限，写 Cookie 登录态。
5. 未命中映射 → 跳 `/bind`：用户输入一次系统账号密码，验证通过后写入 `manual` 映射（`SyncTime/CreateTime`），随后登录。
6. `/bind` 冲突处理：若该 `UserID` 已绑定到**另一个** DingTalkUserID（唯一约束），拒绝并提示"该账号已绑定其他钉钉账号，请联系管理员解绑"，不做自动替换；管理员清除映射后可重新绑定。被绑定的系统账号同样要求 `Status` 不在 (0, 29)。
7. 无这四个模块任何查看权限 → `/no-access`。

**开发期旁路**：`DevAuth:Enabled=true` 且环境为 Development 时启用 `/dev-login?user=liujw`，仅用于 Playwright/本机调试；生产默认关闭，启动时若生产环境开启则拒绝启动并记录错误。

**登出**：`/auth/logout` 清 Cookie。

### 5.3 权限模型

- 登录时把用户角色 ID 列表、`perm:<ModuleID>`（形如 `LCUDM`）、`super=1`（DataConfig 超级角色 4/5）、`change=1`（项目变更角色 5/7/10）写入 Claims。
- `PermissionService` 提供 `CanLook/CanCreate/CanModify/CanDelete/CanManage(moduleId)`；**没有权限记录一律视为无权限**（修正 WPF"无记录则保持按钮可用"的行为）。
- 超级角色（4/5）在报告页沿用 WPF 的"跳过模块权限位"行为；项目变更角色（5/7/10）用于字段锁豁免。
- UI 只做显隐/禁用；**每个写操作在服务端 handler 里再校验一次**。
- 权限变更需重新登录（Cookie 内是快照），在文档与页面上注明。

| 操作 | 模块号 |
|---|---|
| 客户列表/新建/编辑/删除/联系人 | 002001（联系人沿用客户权限，不再拆 002001002） |
| 销售渠道全部操作 | 002004（统一，修正 WPF 窗口用 002004001 的不一致） |
| 项目列表/新建/编辑/删除 | 003002 |
| 报告页面可见性 | 003007（CanLook） |
| 报告新建/编辑/删除 | 003002002 |

### 5.4 数据访问与分页

- EF Core 10（`Microsoft.EntityFrameworkCore.SqlServer`）+ 只读投影。
- 列表统一走 `LoadData` 服务端分页：`skip/take`、排序字段白名单、关键字参数化。
- 涉及 CSV（`Sales`、`CustomerIDs`、`AssistantUserIDs`）与聚合（联系人姓名、业务员姓名、客户名）的列表，沿用 WPF 的参数化 SQL 思路，改为 `OFFSET/FETCH` 分页；禁止字符串拼接用户输入。
- 报告列表"状态"保留 WPF 的计算口径（最新签字报告 → 流程节点；否则报告状态；空则"完结"）。先按原 SQL 分页实现并压测；若首屏超过 2 秒，降级为"报告状态 + 当前节点列"。

### 5.5 UI 结构

- App Shell：`DxDrawer` 导航（客户/渠道/项目/报告），顶部显示当前用户与登出。
- 路由：
  - `/customers`、`/customers/new`、`/customers/{id}`
  - `/channels`、`/channels/new`、`/channels/{id}`
  - `/projects`、`/projects/new`、`/projects/{id}`
  - `/reports`、`/reports/new`、`/reports/{id}`
- 列表：`DxGrid` + 服务端分页；手机上只显示 3–4 个关键列，其余进详情；行点击进详情，不做双击。
- 表单：独立路由页（非弹窗），`DxFormLayout` + `DxTextBox`/`DxComboBox`/`DxTagBox`/`DxDateEdit`/`DxSpinEdit`；底部固定"保存/取消"操作条，触控目标 ≥ 44px。
- 多选人员/客户用 `DxTagBox`；下拉数据一次加载并缓存于页面生命周期。
- 时间、金额、空值显示统一格式化；错误用页面内提示条，不用浏览器 `alert`。

## 6. 业务设计（逐模块）

### 6.1 客户信息（002001）

**列表**：名称、服务类型、销售渠道、业务人员、联系人、组织形式、所属行业、状态、创建日期。
**搜索**：名称（包含）、服务类型（单选字典 `CustomerType`）、销售渠道（单选 `Cust_Channel`）。
**新建/编辑字段**：名称（必填、同名校验，排除自身）、服务类型、客户类别（`CustomerCategory`）、销售渠道、业务人员（多选，存 CSV ID）、组织形式（`OrganizationalType`）、所属行业（`Industry`）、地址、邮编、说明。
**新建规则**：状态固定为 44（`CustomerStatus/Activity`）；名称 `Trim`；与已有客户（含已停用）同名则拒绝；客户与联系人同一事务保存；失败时不留半条数据。
**联系人子表**：姓名（必填）、性别、部门、职务、手机、办公电话、电子邮件、地址、说明；按 `CustID` 增删改。
**删除**：需 `CanDelete`；存在引用（`Proj_BaseInfo.CustomerIDs` 或 `Contract_BaseInfo.Customers` 的 CSV 包含该 ID）则拒绝；无引用时同一事务删除联系人与客户。

### 6.2 销售渠道（002004）

**列表**：名称、业务人员、状态、组织形式、来源、说明。
**搜索**：名称（包含）、组织形式（多选）、来源（多选）；业务人员筛选仅管理员可见（沿用 WPF）。
**新建/编辑字段**：名称（必填、同名校验）、业务人员（多选 CSV）、状态（`Cust_Channel/Status`）、组织形式、来源（`CustomerSource`）、说明、创建时间（`FoundTime`）。
**权限**：统一按 002004 的模块权限位判定，不移植 WPF 行菜单里"创建人/编辑人或登录名 admin"的旁路规则（与模块权限模型冲突）。
**删除**：需 `CanDelete`；被 `Cust_Organization.Channel`、`Proj_BaseInfo.ChannelID` 或 `Contract_BaseInfo.ChannelID` 引用则拒绝。

### 6.3 项目信息（003002）

**列表**：状态、项目编号、项目名称、业务人员、服务类型、子服务类型、开始日期、项目经理、项目助理、报告修改次数。
**状态口径**：列表显示 `Proj_BaseInfo.Status` 经 `Sys_ProjectDictionary` 映射后的宽状态，`0` 与 `90` 都显示"未启动"（`0` 是 WPF 重写期遗留值，现有 102 条）。不在 M3 复刻 WPF 的流程节点名展示（需要 Flow_DealTransation/Flow_Node 连接，属于流程范围）；筛选选项为 未启动(0/90)、进行中(92)、审核中(93)、已完成(94)、已终止(95)、已完结(96)。
**搜索**：关键字（编号/名称）、机构、年度、服务类型、子服务类型（级联）、状态（上述 6 项）、项目经理、业务人员、开始日期区间。
**新建/编辑字段**：文号（`Sys_ReferenceNumber`）、机构（`Sys_Institution`）、年度、服务类型（`Sys_FileDictionary ServiceSystem` Level 2）、子服务类型（级联）、客户（多选）、部门（`Sys_Organization`）、项目经理、项目助理（多选）、工作方式（`Sys_ProjectDictionary.Service != null`）。
**派生与规则**：
- 项目名称自动生成：第一个客户名 + 年度 + 服务类型名；为空则"未命名项目"。
- 渠道/业务人员为空时，用第一个选中客户的渠道/业务人员兜底（与 WPF `ApplyCustomerDefaults` 一致）。
- 查重：同年度 + 同服务类型 + 同子服务类型（NULL 视为 0）+ 客户集合有交集 → 拒绝。
- 业务员归属：当前用户拥有业务人员角色（RoleID 45）且为新建时，客户必须"自己创建"或 `Sales` 包含自己，否则拒绝（`ProjectCustomerOwnershipService`）。
- 保存事务：插入/更新 → `EnsureContractForProject` 创建或同步自动合同 → 刷新该项目报告名称。
- **新建时写 `CreateUserID`、`CreateTime`、`BeginTime`**。WPF 的"启动"按钮要求 `Status==90 && CreateUserId==当前用户`；不写创建人会让手机建的项目无法被创建人启动。
- **状态写 90（未启动）**，不再沿用 WPF 的 0（见 §13 D3）。
- **编号不在新建时生成**，保持 WPF 流程口径；列表无编号时显示"待编号"（见 §13 D2）。
- **字段锁**：项目状态不是 90 且当前用户不属于项目变更角色（5/7/10，含超管）时，文号/机构/服务类型/子服务类型/年度/部门/项目经理/项目助理/工作方式只读（与 WPF `CanEditThisProject` 一致）。
**删除**：需 `CanDelete`；仅未启动（90）可删；调用现有 `dbo.spDeleteProjectByProjectID`，返回 0 视为"存在关联数据，不能删除"；成功后清理孤立自动合同。

### 6.4 项目报告（页面 003007 / 操作 003002002）

**列表**：状态（计算值）、报告名称、项目名称、子编号、服务子类、报告份数、报告形式、防伪编号、签字人、领取方式、编号、客户名称。
**搜索**：关键字（报告名称/项目名称/子编号/防伪编号/项目编号）。
**新建/编辑字段**：项目（新建时必选；编辑不可改）、服务单位、子编号、服务子类（按项目服务类型级联）、报告份数（非负整数）、报告形式（`ReportType`）、防伪编号、签字人（多选）、领取人、领取方式（`TakenType`）、结束日期、报告日期、开始日期。报告名称、编号、客户只读。
**规则**：
- 报告名称 = 项目名 + "-" + 子服务类名（≤200）。
- 报告编号 = 项目名 + 子服务类名 + 4 位序号（全局按前缀取最大值 +1），一旦生成不可变；在事务内加锁并对唯一索引冲突重试一次（见 §13 D8）。
- 新建即插入 `Status=90`、新 GUID；字段校验失败要回滚刚插入的行。
- **增删改判定照 WPF `ReportPermission.CanCrud`**：必须有 003002002 权限位；项目状态 90/92/93/94 才允许；92/93 还要求当前用户是项目变更角色或当前流程处理人（只读查询 `Flow_DealTransation` 的 open 行，不实现流程引擎）；项目状态 0/空/95/96 一律拒绝。
- 编辑时按项目状态锁字段：项目已完成（94）且当前用户无项目变更权限时，只允许改领取人/领取方式/防伪编号；已结束（95/96）禁止操作。
- 删除：需 `CanDelete` + 上述状态判定；存在签字报告（`Proj_SignReport`）或修改记录则拒绝；物理删除，不清理文件夹（本期不建文件夹）。
**修改次数**：列表显示 `Proj_SignReport` 计数（只读）。

### 6.5 跨模块规则

- 删除前一律做权限 + 引用校验；校验与删除在同一事务。
- 审计口径：登录/登出 + 每次业务写操作（新建/修改/删除）各写**一条汇总** `Sys_UserLog`（模块名、操作类型、内容、当前用户、时间），不移植 WPF 的 EF 逐实体 diff 拦截器；写日志失败不阻断主流程，但记录错误。
- 时间统一服务器本地时间（与 WPF 一致），不做 UTC 转换。

## 7. 钉钉登录与映射可行性

**结论：结构可行，但覆盖率不足，需要首次绑定兜底。**

- 映射链路成立：H5 免登 code → userid → `sys_user_dingtalk` → `Sys_User`；两边都是通讯录 userid。
- 现状：12 条映射 / 29 个有权限的在职用户。若只允许已映射用户登录，17 人会被挡在门外。
- 登录状态口径：`Sys_User.Status` 不在 (0, 29) 即允许（覆盖 1/27/28 共 29 人）；状态 27"潜在"用户也能登录，由模块权限控制其可见范围。
- 采纳"首次绑定"：钉钉认证通过但无映射时，校验一次系统账号密码并写入 `manual` 映射；之后只走钉钉。`manual` 行不会被通讯录同步覆盖或删除。
- 绑定冲突：系统账号已绑定其他钉钉账号时拒绝（不自动替换），由管理员解绑。
- 需要补齐的配置：
  - 钉钉后台 H5 微应用首页地址登记为隧道 HTTPS 地址（加路由，如 `/`）。
  - 企业 `corpId`（若 JSAPI 需要）从钉钉后台获取，放入 `appsettings.local.json`。
  - 修改 `QQCPA.FileServer/appsettings.local.json` 的 ClientSecret 为新值，否则 WPF 通讯录同步/机器人提醒继续报错。
  - 应用权限/配置变更后必须在钉钉后台**重新发布**，否则登录/机器人能力可能不生效。

## 8. 开发与测试规范（AIUP）

已安装 `aiup-core 3.21.4` 与 `aiup-blazor-dotnet 0.12.4`（skills：`implement`、`ef-migration`、`bunit-test`、`dotnet-test`、`playwright-test`）。

约定：
- 先产出 `docs/vision.md`、`docs/requirements.md`、`docs/entity_model.md`、`docs/use_cases/UC-*.md`；本设计文档作为输入。
- 每个用例一个纵向切片 `Features/UCxxx_*/`；业务规则用 `UC-XXX BR-YYY` 注释。
- 不引入 EF 迁移（DB-first，共享库不可迁移）；`ef-migration` 仅用于 Server 自有表（本期没有）。
- 提交前跑 `dotnet build` + 相关测试；不碰 WPF 项目的构建产物。

## 9. 环境准备结果（2026-11-24）

**AIUP 插件**
- marketplace：`ai-unified-process-marketplace`（GitHub `AI-Unified-Process/marketplace`）
- `aiup-core@3.21.4`、`aiup-blazor-dotnet@0.12.4`（user scope）
- 附带 MCP：MicrosoftLearn、context7、playwright

**ZeroNews（开发期内网穿透）**
- 客户端：`C:\zeronews\zeronews.exe` v4.1.0；配置 `C:\zeronews\config.yml`
- client_id：`a23537e118c74c7296856580a0b668f7`；云端 `zns1012.fzv2.zeronews.cc:7000`
- 隧道：`666f760f498349dcb1a7575cf0921479`，HTTPS，`127.0.0.1:5002`，带宽 1 Mbps（免费版）
- 公网地址：`https://d52cfc4844634e23bafb980c3e47c1e9.hn.takin.cc`
- 已用临时 HTTP 服务端到端验证（返回 `zeronews-5002-ok`），端口随后释放
- 旧的 5000 隧道 `fb6a554520894dba9f99aa29825eb230` 已禁用（保留，未删除）
- 运行方式：前台进程（本会话后台启动）；会话结束/进程退出即断开。需要长期在线时，用管理员终端执行 `cd C:\zeronews` + `.\zeronews.exe service install` + `.\zeronews.exe service start`
- 映射前提：`QQCPA.Server` 的 `launchSettings.json` 改为 `http://localhost:5002`（实现阶段第一件事）；VS 使用 `http` 启动配置。`5000` 留给 `QQCPA.FileServer`。

**安全提醒**
- 隧道是公网可达的进入点；钉钉登录完成前，VS 调试站不要加载真实业务数据，也不要长期挂着。
- 该 URL 是随机子域名，不构成访问控制；访问控制必须由应用自身（认证 + 权限）承担。

## 10. 测试策略

| 层 | 工具 | 覆盖 |
|---|---|---|
| 纯逻辑 | xUnit（`dotnet-test`） | 项目查重、名称生成、业务员归属、权限判定、报告名称/编号规则 |
| 组件 | bUnit（`bunit-test`） | 列表渲染、表单校验提示、权限按钮显隐、状态锁字段 |
| 端到端 | Playwright（`playwright-test`） | 每个用例一条主流程 + 关键异常流；手机视口；`[UseCase]` 标注 |
| 探索式 | Playwright MCP | 开发过程中人工/代理交互验证、截图检查 |

测试数据：
- 不修改既有业务数据；E2E 新建的记录统一用 `E2E-` 前缀，测试结束按 ID 清理。
- 数据库集成测试使用独立测试库（如 `sagelightdb_test`）；本期若未准备，则纯逻辑测试不触库，E2E 只做可清理的写入。

验收清单：登录/绑定/无权限；四模块列表搜索分页；新建必填与查重；编辑；删除与拒绝提示；权限按钮；手机端单手可完成新建。

## 11. 里程碑

1. **M1 骨架**：项目配置（钉 26.1.4、launchSettings 改 5002）、DbContext、Cookie + 钉钉登录、首次绑定、权限服务（含角色 Claims）、App Shell、开发登录旁路。
2. **M2 客户 + 渠道**：列表/搜索/分页、新建/编辑、联系人、删除校验、权限。
3. **M3 项目**：列表/搜索、新建/编辑（名称、查重、归属、自动合同）、删除（存储过程）。
4. **M4 报告**：列表（计算状态）、新建/编辑（编号、状态锁）、删除校验、修改次数。
5. **M5 收尾**：Playwright 套件、手机端打磨（frontend-design）、验收、部署说明。

每个里程碑结束跑构建 + 对应测试，并向用户演示。

## 12. 风险

| 风险 | 影响 | 应对 |
|---|---|---|
| 钉钉 JSAPI 版本/接口差异（`requestAuthCode` vs `getAuthCode`、corpId） | 登录不通 | 真机联调；保留 corpId 配置与回退路径；先用 Dev 旁路把业务跑通 |
| 映射覆盖率低（12/29） | 用户被挡 | 首次绑定 + 修复 Secret 后重跑同步 + 管理员补绑 |
| 钉钉 H5 需重新发布/登记域名 | 真机打不开 | 上线前按后台清单核对并发布 |
| 共享库写入影响 WPF | 状态/编号口径分叉 | 本期只做"安全"写入：状态 90、不自动编号、不做破坏性删除；改前在测试库验证 |
| 报告计算状态 SQL 慢 | 列表首屏慢 | 索引核对 + 压测；必要时降级展示 |
| 92/93 报告处理人查询 | 报告权限判断变慢 | 只查 `Flow_DealTransation` 的 open 行并加索引；结果按报告 ID 缓存于单次请求 |
| 权限快照过期 | 角色调整后不生效 | 页面提示；重新登录刷新；后续可加入 Cookie 过期时间（如 8 小时） |
| 报告编号 max+1 并发 | 唯一索引冲突 | 事务加锁 + 冲突重试 |
| ZeroNews 免费版 1 Mbps + 前台进程 | 访问慢/断线 | 仅开发用；长期测试改服务模式或换带宽 |
| DevExpress 版本漂移 | 试用弹窗/构建告警 | 钉 26.1.4，构建后检查 `DX1000/DX1001` 与 assets 闭包 |
| 无行级数据范围 | 销售能看到全部客户/项目 | 与 WPF 一致；后续若需收窄，单独立项 |

## 13. 决定记录

**已与用户确认**

- **D1 报告 92/93 权限**：按 WPF 执行——需要 003002002 + 当前流程处理人或项目变更角色；只读查询 `Flow_DealTransation`，不实现流程引擎。
- **D2 登录状态**：`Sys_User.Status` 不在 (0, 29) 即允许登录/绑定（覆盖 1/27/28）。
- **D3 端口**：Blazor Server 使用 5002；FileServer 保持 5000；ZeroNews 隧道已切到 5002。

**我做的决定（可纠正）**

- **D4 登录兜底**：未映射账号走"首次绑定"（钉钉身份 + 一次账号密码校验 → 写 `manual` 映射）；账号已绑定其他钉钉账号时拒绝，不自动替换。
- **D5 项目编号**：**新建不生成编号**，显示"待编号"，由 WPF 流程生成。`GenerateForProject` 会连带生成合同编号并把自动合同置为活动（208），属于流程副作用，手机端不应触发。
- **D6 项目状态**：新建写 `90`（未启动），并写 `CreateUserID`/`CreateTime`/`BeginTime`；不写创建人会让 WPF 的"启动"按钮条件不成立。
- **D7 删除口径**：有引用就拒绝 + 服务端权限校验；不做 WPF 的无校验物理删除。
- **D8 联系人**：客户纳入联系人子表，沿用 002001 权限；渠道不做联系人（WPF 也没有）。
- **D9 数据范围**：不新增行级过滤，与 WPF 一致。
- **D10 项目列表状态**：显示 `Proj_BaseInfo.Status` 的宽状态（0/90=未启动），不复刻流程节点名展示。
- **D11 报告列表状态**：保留 WPF 计算口径；性能不达标再降级。
- **D12 编号并发**：事务内加锁 + 唯一索引冲突重试一次。
- **D13 审计**：登录/登出 + 每次业务写操作写一条汇总 `Sys_UserLog`，不移植逐实体 diff 拦截器。
- **D14 角色口径**：角色 ID 写入 Claims；超管 4/5 跳过模块权限位，项目变更角色 5/7/10 豁免字段锁。
- **D15 测试数据**：E2E 用 `E2E-` 前缀并清理，不改既有数据。

## 14. 留给实现者

- 钉钉免登接口的最终选择（`requestAuthCode`/`getAuthCode`）与 corpId 获取方式，需真机验证后固化。
- 列表 SQL 的索引核对与压测（尤其报告计算状态、项目 CSV 聚合）。
- 移动端列取舍与表单分组，按 frontend-design 评审后定稿。
- 正式部署地址、HTTPS 证书、钉钉后台登记与发布。
- `QQCPA.FileServer` 的 ClientSecret 更新（与本项目无代码耦合，但影响现有钉钉能力）。
