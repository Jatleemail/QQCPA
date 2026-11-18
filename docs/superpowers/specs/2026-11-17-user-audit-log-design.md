# 用户日志（操作审计）设计文档

日期：2026-11-17
状态：已批准（2026-11-18）

## 意图与背景

系统管理下需要一个**用户日志**二级页面，用于内部审计：谁、什么时间、在哪个功能模块、做了哪条数据的增删改、大致改了什么。

现状：

- `Sys_UserLog` 表已存在（约 2.3 万行，几乎全是 `WorkType='Login'` 的英文登录日志）。
- 已有一个隐藏的“日志管理”页（模块 `008009`，`IsListMenu=0`，页面 `Views/SystemManagement/LogPage.xaml`），已支持按用户/内容过滤和导出，但菜单不可见。
- 增删改分散在约 80 个文件、187 处 `SaveChanges`，逐页手工埋点必然遗漏。
- `WorkContent` 当前为 `nvarchar(100)`，存不下“字段旧值→新值”的概要。

## 目标

- 在“系统管理”下新增可见的二级菜单 **用户日志**（默认只有 admin 可见，可通过现有“角色→模块”权限授权给角色）。
- 记录登录/退出。
- 自动记录各页面数据的**新增、修改、删除**，一条业务保存产生一至数条摘要日志（不是每个字段一条）。
- 列表列：**时间、用户、功能模块、操作类型、操作内容**。
- 支持按**用户**和**操作内容关键字**过滤；另提供功能模块、操作类型、日期范围过滤。
- 排除群聊、文件管理/上传，以及消息已读状态、导入批次明细等系统噪声。

## 非目标

- 不记录查询/打开页面/查看详情（只记增删改）。
- 不做用户级直接授权（本期沿用角色授权；给个人授权 = 建专用角色再分配）。
- 不记录登录失败（本期只记成功登录/退出）。
- 不做日志自动清理/归档/分区（保留策略后续再定）。
- 不做数据库触发器级不可篡改；应用层只读展示。
- 不记录文件上传/下载、聊天消息、已读状态、钉钉同步、编号序列生成等噪声。
- 不改变任何业务表的字段语义或现有权限闸门。

## 反目标

- 日志写入失败**不能**影响业务保存成功；不能因为日志超长/数据库异常让用户保存失败。
- 不能递归记录日志自身（写 `Sys_UserLog` 时不能再产生日志）。
- 不能在日志里记录明文密码、Token、密钥等敏感值。
- 不能把群聊/文件管理的高频写入灌进日志，导致页面不可用或日志表爆炸。
- 不能重复记录登录（`AuthService` 已写一条，拦截器不得再写）。

## 约束

- 目标框架 `net9.0-windows`，EF Core 9，WPF + DevExpress 26.1.4。
- 数据库为 DB-first，无 EF Migrations；表结构变更统一放 `database/*.sql`，脚本需 **UTF-8 with BOM**、`SET NOCOUNT ON / XACT_ABORT ON`、事务、可重复执行。
- `Sys_UserLog` 现有列：`UserLogID, UserID, OrganizationID, WorkType(nvarchar(50)), WorkContent(nvarchar(100)), BeginTime, EndTime, CreateTime, CreateUserID`。
- 现有权限：`Sys_RoleModule` 按角色授权；`MainWindow` 对 `LoginName == "admin"` 直接放行菜单。
- 应用是多 `DbContext` 实例（每个窗口/服务各自 `new SageLightDbContext()`），拦截必须放在 `SageLightDbContext` 本身。
- `Session.CurrentUser` 是静态登录上下文；后台任务可能在同一进程内运行。
- 部分写库绕过 `SaveChanges`：`ExecuteUpdate`、`ExecuteDelete`、`ExecuteSqlRaw`（详见 §6）。

## 方案选择

**A（选定）：EF Core 保存层统一拦截 + 少量显式补充**

- 在 `SageLightDbContext.SaveChanges/SaveChangesAsync` 保存前抓取 Added/Modified/Deleted 实体，保存成功后写入 `Sys_UserLog`。
- 用实体类型目录（中文模块名/实体名/展示字段/排除名单）生成可读摘要。
- 登录/退出在 `AuthService` 显式记录。
- 对绕过 EF 跟踪的少量写库点（项目批量删除、绩效标记/导入）显式补日志。

B（否决）：逐页面手工埋点。需要改约 40 个文件，未来新页面/新保存路径必然漏记，维护成本高。

C（否决）：数据库触发器。无法拿到当前登录用户和功能模块，且与老系统共用表，风险高于收益。

## 详细设计

### 1. 数据库变更（`database/user-audit-log.sql`）

1. `Sys_UserLog` 增加 `ModuleName NVARCHAR(50) NULL`（功能模块名，如“客户信息”）。
2. `WorkContent` 由 `NVARCHAR(100)` 扩为 `NVARCHAR(500)`（只加宽，老系统兼容）。
3. 增加索引：`IX_Sys_UserLog_CreateTime ON Sys_UserLog(CreateTime DESC) INCLUDE (UserID, WorkType, ModuleName)`。
4. 插入菜单模块（**不插 `Sys_RoleModule`**，默认仅 admin 可见）：

```sql
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_Module WHERE ModuleID = '008014')
    INSERT INTO dbo.Sys_Module
        (ModuleID, ModuleName, ParentModuleID, NavigateUri, isListMenu, isPublic,
         Sort, IconUri, FilePath, isRemoteOpen, CreateTime, CreateUserID)
    VALUES
        ('008014', N'用户日志', '008', 'SystemManagement/LogPage.xaml',
         1, 0, 1014, N'Documents.png', NULL, 0, GETDATE(), 211);
```

5. 兼容存量行（一次性）：`WorkType` 的 `Login→登录`、`Logout→退出`；`ModuleName` 为空的登录/退出行补 `N'系统登录'`。
6. 同步更新 `QQCPA/Models/SysUserLog.cs`：新增 `ModuleName`（`[StringLength(50)]`），`WorkContent` 改为 `[StringLength(500)]`。
7. `CreateTime` 保持 `smalldatetime`（与老系统共用表，不改类型）；列表和“最新一条”判断统一用 `CreateTime DESC, UserLogID DESC` 兜底，测试不要依赖分钟级时间戳的唯一性。

### 2. 日志写入器（新增 `QQCPA/Services/UserAuditLogService.cs`）

职责：

- **抓取**：`Capture(SageLightDbContext db)` 在保存前把跟踪器里的 Added/Modified/Deleted 实体快照成纯数据（类型、状态、展示值、修改字段的原值/新值）。必须在 `base.SaveChanges` 之前完成，因为删除后实体可能分离、新增后主键才生成。
- **过滤**：
  - `Session.CurrentUser == null` → 不记录（后台/未登录）。
  - 排除名单中的实体类型 → 不记录（见 §3）。
  - `SysFileDictionary` 仅记录 `FileType == "ServiceSystem"` 的业务字典；`Folder`（用户目录）不记。
  - `Modified` 且没有任何非系统字段变化 → 不记录。
- **生成**：按 `(ModuleName, EntityName, Operation)` 聚合；一次 `SaveChanges` 中同类同操作多条时合并为一条“共 N 条”。
- **写入**：保存成功后把日志实体加到同一个上下文，用 `base.SaveChanges()` 写库；异常时吞掉并把日志实体 `Detached`，保证业务保存不受影响。
- **显式写入**：`WriteExplicit(string moduleName, string operation, string entityName, string content)`，供绕过 EF 的写库点使用；同样遵守 `Session.CurrentUser == null` 跳过和长度截断。
- **总开关**：`public static bool Enabled { get; set; } = true`。测试引导（`TestConfigBootstrap.Ensure`）默认置 `false`，避免 370+ 处测试 `SaveChanges` 污染真实日志；专门测日志的用例在 `try/finally` 中临时打开再还原。
- **抑制作用域**：`using var scope = UserAuditLogService.Suppress();`。在该作用域内拦截器不自动写日志，由调用方在操作完成后写一条汇总。用于：
  - 实收/实付批量导入（一个批次写一条汇总，而不是每组分一条）；
  - 软删除（用户/客户删除按钮把 `Status` 置 0，应显示“删除”而不是“修改 状态 1→0”）；
  - 其他需要把多次保存合并成一条业务语义日志的路径。

内容格式（示例）：

- 新增：`新增 客户：名称=张三`
- 修改：`修改 合同：名称 A→B；金额 100000→120000`（最多 3 个字段）
- 删除：`删除 项目：名称=XX`
- 合并：`新增 实收款项 12 条：张三、李四、王五…`
- 仅改密码：`修改 用户：密码已修改`
- 登录：`用户 张三（zhangsan）登录系统`

字段取值规则：

- 展示字段优先从 `Name / ProjectName / ContractName / CustomerName / Title / LoginName / InvoiceNumber / Number / Code / AccountName / Description` 中取第一个非空字符串；没有则取主键值。
- 修改字段只列实际变化的属性（`entry.Properties.Where(p => p.IsModified)`），跳过 `CreateTime/CreateUserId/ModifyTime/ModifyUserId/UpdateTime/UpdateUserId/IsOnline` 等系统字段。
- 属性名转中文用一张常用字段映射表（`Name→名称`、`Status→状态`、`Amount→金额`、`Title→标题`、`Description→说明`、`Sort→排序`、`ParentId→上级ID` 等）；未命中时用原属性名。
- 敏感属性（名称含 `Password/Pwd/Token/Secret`，以及 `EncryptPassword`）**永不记录值**；全部变化都是敏感字段时输出“密码已修改”。
- 每个值截断到 30 字符，整条内容截断到 500 字符（超出加 `…`）。
- `WorkType` 存操作类型：`登录 / 退出 / 新增 / 修改 / 删除`。
- `ModuleName` 存功能模块（页码名称，不是数据库表名）。
- `UserID`/`CreateUserID` 取 `Session.CurrentUser.UserId`；`CreateTime = DateTime.Now`。

### 3. 实体目录与排除名单

在 `UserAuditLogService` 内维护 `Dictionary<Type, (string ModuleName, string EntityName)>`；未命中的实体回退为 `("系统数据", 类型名)`。

| 实体 | 功能模块 | 实体名 |
|---|---|---|
| `CustOrganization` | 客户信息 | 客户 |
| `CustConnectionPerson` | 客户信息 | 联系人 |
| `CustChannel` | 销售渠道 | 销售渠道 |
| `ContractBaseInfo` | 合同信息 | 合同 |
| `ContractPayable` | 合同信息 | 合同应付款 |
| `ContractReceiveable` | 合同信息 | 合同应收款 |
| `ContractNumberRule` | 项目编号 | 合同编号规则 |
| `BankAccount` | 财务总表 | 银行账户 |
| `ProjBaseInfo` | 项目信息 | 项目 |
| `ProjTaskInfo` / `ProjTaskRecord` | 项目信息 | 任务/任务记录 |
| `ProjWorkPlan` | 项目信息 | 工作计划 |
| `ProjReportInfo` | 项目报告 | 报告 |
| `ProjSignReport` | 项目报告 | 签约报告 |
| `ProjNumberRule` | 项目编号 | 项目编号规则 |
| `ProjTaskType` | 任务管理 | 任务类型 |
| `FinaRealCollection` | 收款管理 | 实收款项 |
| `FinaHasReceived` | 收款管理 | 已收记录 |
| `FinaRealPayable` | 付款管理 | 实付款项 |
| `FinaHasPayable` | 付款管理 | 已付记录 |
| `FinaInvoice` / `FinaInvoiceDetail` | 发票管理 | 发票/发票明细 |
| `FinaInvoiceReversal` | 发票冲销 | 冲销记录 |
| `FinaContractAccountReceiveable` | 财务总表 | 合同收款 |
| `FlowBaseInfo` / `FlowFormType` / `FlowNode` / `FlowDealTransation` / `FlowOpinion` | 工作流管理 | 流程/表单/节点/处理/意见 |
| `PersDailyReport` / `PersEmployInfo` / `PersPositionChange` | 人员管理 | 日报/人员信息/职位变迁 |
| `SysInformation` | 通知通告 | 通知 |
| `SysUser` | 用户管理 | 用户 |
| `SysUserRole` | 用户管理 | 用户角色 |
| `SysPosition` | 用户管理 | 职位 |
| `SysRole` | 角色管理 | 角色 |
| `SysRoleModule` | 权限管理 | 角色权限 |
| `SysModule` | 权限管理 | 模块 |
| `SysOrganization` | 部门管理 | 部门 |
| `SysInstitution` | 机构管理 | 机构 |
| `SysDictionary` / `SysProjectDictionary` | 字典管理 | 字典/项目字典 |
| `SysReferenceNumber` | 其他管理 | 文号 |
| `SysFileDictionary` | 服务类型管理 | 服务类型（仅 `ServiceSystem`） |

排除类型：

- 群聊：`ProjChatMessage`、`ProjGroupMember`、`ProjUploadTask`
- 文件：`FileManagement`、`PersFileDictionary`、`SysFileDictionary` 的 `Folder` 行
- 消息/已读：`SysMessage`、`SysMessageBoard`、`MessageReadStatus`、`ProjMessageReadStatus`、`SysInformationDetail`
- 日志/批次：`SysUserLog`、`SysPerformanceBatchLog`、`SysPerformanceBatchLogDetail`、`SysRealCollectionImportBatch`、`SysRealCollectionImportBatchDetail`、`SysRealPayableImportBatch`、`SysRealPayableImportBatchDetail`、`ProjModifyReportLog`
- 系统/临时：`SysUsbtoken`、`SysUserDingTalk`、`FinNumberSequence`、`TempPay`
- 查询 DTO/视图：所有 `*ListRow`、`View*`、`ProFinanceSummaryRow`（无增删改）

### 4. `SageLightDbContext` 拦截

覆盖 `SaveChanges(bool)`、`SaveChanges()`、`SaveChangesAsync(bool, CancellationToken)`、`SaveChangesAsync(CancellationToken)`：

```csharp
var pending = UserAuditLogService.Capture(this);       // 保存前快照
var result = base.SaveChanges(acceptAllChangesOnSuccess);
UserAuditLogService.Write(this, pending);              // 内部用 base 语义写日志
return result;
```

- `Write` 必须通过 `base.SaveChanges` 的同一实现写日志，**不能**再调用 `this.SaveChanges()`，否则递归。
- 日志写入用独立 try/catch；失败时 `db.Entry(log).State = EntityState.Detached`，不重试、不抛出。
- 若调用方在显式事务中，日志会随业务事务一起提交/回滚，符合审计语义。
- **事务边界取舍（评审后决定）**：审计完整性优先——日志与业务数据同事务，避免“业务回滚了但日志说改过”的假记录。日志插入是单条、已截断的简单 INSERT，普通异常（超长/空值/可控错误）会被捕获并 `Detached`，不影响业务；但事务级致命错误（死锁、连接中断、事务已 doomed）无法单独回滚日志，业务会一起失败。这是已知限制，不采用“独立连接/事务外写日志”的方案（那会在业务回滚后留下假日志）。导入等长事务路径的汇总日志在事务提交**之后**写。
- 登录/退出由 `AuthService` 显式写；`SysUserLog` 在排除名单中，不会二次记录。

### 5. 登录/退出

`AuthService.LogOperation` 改为：

- 登录：`WorkType = "登录"`、`ModuleName = "系统登录"`、`WorkContent = $"用户 {Name}（{LoginName}）登录系统"`。
- 退出：`WorkType = "退出"`、`ModuleName = "系统登录"`、`WorkContent = $"用户 {Name}（{LoginName}）退出系统"`。
- 保持 `UserId/CreateUserId = Session.CurrentUser.UserId`、`CreateTime = DateTime.Now`。

### 6. 绕过 EF 的写库点（显式补日志）

| 位置 | 行为 | 补日志 |
|---|---|---|
| `ProjectListPage.DeleteProjects` | 存储过程 `spDeleteProjectByProjectID` 批量删项目 | 成功后 `删除 项目：名称1、名称2（N 个）` |
| `ProFinanceDataSummaryPage.PerformanceCheckBox_Click` | `ExecuteUpdate` 单行改 `IsPerformance` | 成功后 `修改 项目绩效：项目ID=xx，绩效=是/否` |
| `ProFinanceDataSummaryPage.SavePerformanceBatchToDb` | `ExecuteUpdate` 批量改绩效 | 提交后 `修改 项目绩效：N 个项目，绩效=是/否` |
| `PerformanceBatchService.RunImport` | Excel 逐行 `ExecuteSqlRaw` 改绩效 | 批次日志保存成功后 `修改 项目绩效：导入成功 N 个项目（共 M 行）` |
| `RealCollectionImportService.Commit` | 逐组 `SaveChanges` 实际情况收/已收 | 整个导入包在 `Suppress()` 作用域内，循环结束后写一条 `新增 实收款项：导入成功 N 组（共 M 组）` |
| `RealPayableImportService.Commit` | 逐组 `SaveChanges` 实际付款/已付 | 同上，`新增 实付款项：导入成功 N 组（共 M 组）` |
| `CustomerWindow.DeleteBaseInfo` | 软删除：`Status = 0` | 包在 `Suppress()` 中，保存后写 `删除 客户：名称=xx（标记为终止）` |
| `UserPage.DeleteButton_Click` | 软删除：`Status = 0` | 包在 `Suppress()` 中，保存后写 `删除 用户：姓名=xx（标记为离职）` |

其余 `ExecuteUpdate/ExecuteDelete/ExecuteSqlRaw` 均落在已排除的聊天/钉钉/上传/编号生成表，不补。软删除识别以现有删除按钮为准；未来新增的软删除路径应同样使用 `Suppress()` + 显式“删除”日志。

### 7. 菜单与页面

- 模块 `008014`：`ParentModuleID='008'`、`ModuleName=N'用户日志'`、`NavigateUri='SystemManagement/LogPage.xaml'`、`isListMenu=1`、`isPublic=0`、`Sort=1014`、`IconUri='Documents.png'`。
- **不插 `Sys_RoleModule`**：只有 admin 直接可见；其他角色在“权限管理”里勾选该模块后可见。授权粒度沿用现有角色机制。
- `MainWindow.ResolvePage` 已映射 `SystemManagement/LogPage`，无需改动；`ModuleDevExpressIcons` 不新增（走 `IconUri` PNG 回退）。
- `SystemManagement/OverviewPage` 的现有“系统日志”卡片改名“用户日志”，打开标题同步改。
- **卡片与页面也必须做权限闸门**（评审后补）：`008` 根页面会因任一子模块可见而对非 admin 可见，卡片原实现无检查。`OverviewPage` 在 `Page_Loaded` 时，仅当 `LoginName == "admin"` 或 `Session.HasPermission("008014")` 时显示 `BtnLog`，否则 `Collapsed`；`LogPage.Page_Loaded` 同样先校验，无权限时显示“无权限查看用户日志”并停止加载，防止从窗口/其它入口绕过菜单。
- 页面复用 `LogPage`，只改列与筛选：
  - 列：时间（`CreateTime`）、用户（`UserName`）、功能模块（`ModuleName`）、操作（`WorkType`）、操作内容（`WorkContent`）。
  - 筛选：用户下拉（全部/具体人）、功能模块下拉（全部/模块名）、操作类型下拉（全部/登录/退出/新增/修改/删除）、内容关键字（`WorkContent.Contains`）、日期范围（默认近 30 天）。
  - 默认按 `CreateTime DESC, UserLogID DESC` 倒序，最多取 2000 条；只读、可导出（沿用 `GridExportHelper`）。
  - 用户列显示姓名；用户已删除时回退 `#UserID`。
  - **存量兼容**：查询/显示层把 `Login→登录`、`Logout→退出`、登录/退出的空模块名→`系统登录`；操作类型筛选“登录”同时匹配 `登录` 与 `Login`，“退出”同理。这样即使老系统仍在写旧值也不会漏或显示英文。

### 8. 测试

新增 `QQCPA.UITests/UserAuditLogTests.cs`（后端直测，使用真实测试库）。`TestConfigBootstrap.Ensure` 默认把 `UserAuditLogService.Enabled=false`，避免全量测试的数百次保存污染真实日志；本文件的用例在 `try/finally` 中临时开启，结束按 `Prefix` 清理业务行与 `Sys_UserLog` 行：

1. 新增/修改/删除 `CustOrganization` → 分别产生 `新增/修改/删除` 日志，`ModuleName=客户信息`，内容含名称与字段变化。
2. 排除验证：保存 `FileManagement`、`ProjUploadTask`、`Folder` 型 `SysFileDictionary` → 不产生日志；保存 `ServiceSystem` 型 `SysFileDictionary` → 产生“服务类型管理”日志。
3. 敏感字段：修改 `SysUser.EncryptPassword` → 内容为“密码已修改”，不含明文。
4. 合并：一次保存多条同类实体 → 一条“共 N 条”日志。
5. 登录：`AuthService.Login(liujw, 961217)` → 最新日志 `WorkType=登录`、`ModuleName=系统登录`。
6. 菜单：`Sys_Module` 存在 `008014`，`isListMenu=1`、`NavigateUri` 正确；`Sys_RoleModule` 无该模块授权（默认仅 admin）。
7. 页面：`LogPage` 视图暴露上述 5 列（更新 `GridExportHelperTests.LogPage_View_ExposesColumns`）。
8. 权限：非 admin 且无 `008014` 权限时，`OverviewPage.BtnLog` 不可见、`LogPage` 拒绝加载；授予角色权限后可见。
9. 存量兼容：手工插入 `WorkType='Login'` / `ModuleName=NULL` 的行，列表显示“登录 / 系统登录”，操作类型筛选“登录”能命中。
10. 软删除：用户删除/客户删除写入一条 `删除` 日志，而不是 `修改 状态`。
11. 导入汇总：实收/实付导入成功后只新增一条“导入成功 N 组”日志（复用现有导入测试或构造小样本）。
12. 抑制作用域：`Suppress()` 内的保存不产生自动日志，作用域外恢复正常。
13. 回归：现有 `TC-SYS-LOG-01` 及系统管理 CRUD 套件保持通过。

测试数据统一用 `Prefix + Guid` 命名，测试结束按前缀清理业务行与 `Sys_UserLog` 行；避免污染真实日志。

## 验收口径

- 管理员登录后，左侧“系统管理”下出现“用户日志”二级菜单；非 admin 未授权时菜单与概览卡片均不可见，直接构造页面也会被拒绝。
- 登录/退出产生 `登录/退出` 日志；历史 `Login/Logout` 行显示为中文且能被“登录/退出”筛选命中。
- 在客户、合同、项目、财务、人事、系统管理等页面做一次新增/修改/删除，用户日志页面能在对应时间看到：用户、功能模块、操作类型、内容摘要。
- 群聊、文件管理/上传、消息已读、导入批次明细不产生日志。
- 修改用户密码不泄露密码值。
- 一次导入/批量新增显示为一条“共 N 条/导入成功 N 组”，不会每个实体一行。
- 用户/客户的软删除显示为“删除”，而不是“修改 状态 1→0”。
- 日志按用户 + 内容关键字可命中；日期/模块/操作筛选有效。
- 日志写入异常不影响业务保存（可通过超长/异常注入验证）。
- 现有测试无回归（注意 FileServer/QQCPA.exe 进程前置条件）。

## 留给实施的细节

- 中文实体名/模块名的完整映射以本文 §3 为基础，实施时可补齐遗漏类型；未映射类型回退为类型名。
- 常用字段中文名映射表的具体条目（先覆盖 Name/Title/Status/Amount/Description/BeginTime/EndTime 等高频字段）。
- 页面筛选栏的具体宽度/布局（沿用现有 `LogPage` 的 Border + StackPanel 风格）。
- 测试数据的清理顺序（先删日志，再删业务行，避免外键）。
- 显式补日志的具体文案（保持与自动摘要同一风格）。
