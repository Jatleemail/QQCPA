# 钉钉集成实施计划（通讯录同步 + 机器人提醒）

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 经 FileServer 代理同步钉钉通讯录到 sys_user 映射表，并在项目群聊/文件管理有新内容时用钉钉机器人提醒其他在职成员。

**Architecture:** FileServer 新增 DingTalkApi（持凭证、token 缓存、部门递归+分页拉取、batchSendOTO）与两个 minimal API 端点；WPF 客户端通过 IDingTalkClient 调这两个端点，匹配/映射表读写/收件人筛选都在客户端（SageLightDbContext）。同步由用户管理页按钮手动触发；提醒为 fire-and-forget、绝不抛异常。

**Tech Stack:** net9.0 WPF（客户端）、ASP.NET minimal API（FileServer）、EF Core（Database-first，手工建表）、xUnit（QQCPA.UITests）。

**Spec:** `docs/superpowers/specs/2026-11-17-dingtalk-integration-design.md`（实现前必读，消息文案、在职定义、通知粒度以 spec 为准）。

## Global Constraints

- `database/*.sql` 必须 **UTF-8 带 BOM**（无 BOM 会被按 GBK 解码，中文注释行静默吞掉下一行）。
- **全解决方案构建前 FileServer 必须停掉**（运行时锁自身 exe）；**跑后端测试前 QQCPA.exe 不得在跑**。
- DevExpress 版本钉死 26.1.4，不得改动任何 PackageReference 版本。
- 钉钉凭证只放 FileServer `appsettings.json`（`DingTalk:ClientId` / `DingTalk:ClientSecret` / `DingTalk:RobotCode`），客户端不持有 secret。
- FileServer 基址沿用客户端现有 `ChatServerUrl`（App.config，默认 http://localhost:5000）。
- 钉钉接口基址：token/通讯录 `https://oapi.dingtalk.com`，机器人 `https://api.dingtalk.com`。
- 钉钉凭证：ClientId=dingvinli9yacrtimi9x，RobotCode=dingvinli9yacrtimi9x；ClientSecret **不写入任何入库文件**，只放在本机 `QQCPA.FileServer/appsettings.local.json`（已在 .gitignore）。**不要把 secret 写进任何提交到 git 的测试或客户端代码。**

## Review Focus

以下输入/边界最可能出问题，均已在所属任务的测试中钉死：

1. **Sys_User.Status 两套编码并存**（老数据 27/28/29，界面新写 0/1）：在职判定 `IsActive = status != 29 && status != 0` → Task 4 测试钉死 27/28 为在职、0/29 不在。
2. **提醒失败拖垮聊天/上传**：所有 Notify* 方法内部 catch-all、绝不抛 → Task 7 用抛异常的 fake IDingTalkClient 验证。
3. **钉钉已离职用户残留旧 auto 映射行**（把项目内容发给已走的人）：全量同步权威删除 → Task 5 的 AutoMapIdsToDelete 测试。
4. **manual 绑定被同步覆盖/删除**：Task 5 的 ManualPreserved 测试。
5. **群成员表重复行、离职成员**导致重发/错发：Task 7 SelectRecipients 测试。

---

### Task 1: 映射表 sys_user_dingtalk + EF 实体

**Files:**
- Create: `database/dingtalk-user-mapping.sql`
- Create: `QQCPA/Models/SysUserDingTalk.cs`
- Modify: `QQCPA/Data/SageLightDbContext.cs`（新增 DbSet，照现有 partial 风格）
- Test: `QQCPA.UITests/DingTalkMappingTableTests.cs`

**Interfaces:**
- Produces: 实体 `SysUserDingTalk`（属性：`int DingTalkMapId`[Key]、`int UserId`、`string DingTalkUserId`(max64)、`string? DingTalkName`(max50)、`string? DingTalkDept`(max200)、`string MatchType`(max10, "auto"/"manual")、`DateTime SyncTime`、`DateTime CreateTime`），`DbSet<SysUserDingTalk> SysUserDingTalks`。

- [ ] **Step 1: 写失败的表结构测试**

照 `ChatUploadEndpointTests.cs` 的 `[Collection("QQCPA Backend")]` + BackendSession 模式：测试新建 SageLightDbContext 查 `SysUserDingTalks`，插入一行（UserId 用库里真实存在的用户，try/finally 删除），断言读回的字段一致，且同 DingTalkUserId 二次插入抛唯一约束异常。

- [ ] **Step 2: 跑测试确认失败**（实体/表不存在，编译失败也算预期失败）

Run: `dotnet test QQCPA.UITests --filter DingTalkMappingTable`

- [ ] **Step 3: 写 SQL 脚本并建表**

`database/dingtalk-user-mapping.sql`（**保存为 UTF-8 带 BOM**）：照库内其他脚本注释风格，DROP 不做（老库谨慎），`IF NOT EXISTS` 防重跑；列定义见 Interfaces，`UNIQUE(UserID)`、`UNIQUE(DingTalkUserID)`。用 sqlcmd 在本地库执行建表。

- [ ] **Step 4: 写实体 + DbSet，跑测试通过**

实体照 `SysUser.cs` 的 `[Column]`/`[StringLength]` 注解风格；DbContext 照现有 DbSet 加一行。Fluent 配置同表名。

Run: `dotnet test QQCPA.UITests --filter DingTalkMappingTable`
Expected: PASS

- [ ] **Step 5: Commit**

`git add database/dingtalk-user-mapping.sql QQCPA/Models/SysUserDingTalk.cs QQCPA/Data/SageLightDbContext.cs QQCPA.UITests/DingTalkMappingTableTests.cs`，`git commit -m "feat(dingtalk): sys_user_dingtalk 映射表与实体"`

---

### Task 2: FileServer DingTalkApi（token 缓存 + 通讯录拉取 + 机器人发送）+ 端点 + 配置

**Files:**
- Create: `QQCPA.FileServer/DingTalkApi.cs`（含 DTO）
- Modify: `QQCPA.FileServer/Program.cs`（两个端点）
- Modify: `QQCPA.FileServer/appsettings.json`（三个凭证键）
- Modify: `QQCPA.UITests/QQCPA.UITests.csproj`（加 ProjectReference 到 QQCPA.FileServer）
- Test: `QQCPA.UITests/DingTalkApiTests.cs`

**Interfaces:**
- Produces（FileServer 程序集内）：
  - `class DingTalkApi { DingTalkApi(IConfiguration cfg, HttpMessageHandler? handler = null); Task<List<DingTalkContactUser>> GetContactsAsync(); Task<DingTalkSendResult> SendRobotAsync(IReadOnlyList<string> userIds, string content); }`
  - `record DingTalkContactUser(string UserId, string Name, string DeptNames);`（DeptNames = 用户所属部门名逗号分隔，仅展示用）
  - `record DingTalkSendResult(bool Ok, string? Error);`
  - 端点：`GET /api/dingtalk/contacts` → `{ "users": [ {userId, name, deptNames} ] }`；`POST /api/dingtalk/robot/send` body `{ "userIds": [], "content": "" }` → `{ok, error}`。
- Consumes: Task 1 无关；后续 Task 4/5/6/7 的客户端按此响应格式解析。

钉钉接口细节（实现者照此写，参数名固定）：
- token：`GET https://oapi.dingtalk.com/gettoken?appkey={ClientId}&appsecret={ClientSecret}` → `{errcode, access_token, expires_in}`（默认 7200 秒）。**缓存到 expires_in − 300s，过期前直接用缓存**；拿到 errcode!=0 抛异常带 errmsg。
- 部门：`POST /topapi/v2/department/listsub` body `{"dept_id":1}` → `result:[{dept_id,name}]`，从 1 递归全部子部门。
- 用户：`POST /topapi/v2/user/list` body `{"dept_id":X,"cursor":N,"size":100}` → `{result:{next_cursor, list:[{userid,name}]}}`，next_cursor 为空即止；用户可能属于多部门，DeptNames 汇总去重。
- 机器人：`POST https://api.dingtalk.com/v1.0/robot/oToMessages/batchSend`，头 `x-acs-dingtalk-access-token:{token}`，body `{"robotCode":"...","userIds":[...],"msgKey":"sampleText","msgParam":"{\"content\":\"...\"}"}`（msgParam 是**字符串化的 JSON**）。HTTP 非 2xx 或 errcode!=0（如 400354 无效 userid）→ `{Ok:false, Error:...}`，部分成功语义按钉钉返回的 processQueryKey/失败列表原样透出。

- [ ] **Step 1: 写失败测试（fake HttpMessageHandler）**

测试类用可编程 `FakeHandler : HttpMessageHandler`（队列式返回预设响应，记录收到的请求）。用例：
1. `GetContactsAsync` 一次调用只发起 **1 次** gettoken（缓存生效：连调两次 GetContactsAsync，token 请求仅 1）；部门递归（根下有 1→2,3，2 下有 4）；分页（cursor 0 返回 next_cursor=100）；多部门用户 DeptNames 去重逗号连接。
2. `SendRobotAsync` 断言请求路径/robotCode/msgKey/msgParam（content 里的双引号被转义）；errcode!=0 → Ok=false。
3. **token 失效重试**：第一次业务调用返回 errcode 40001（或 HTTP 401）→ 刷 token 重试一次成功。
4. 全部用 fake 配置（IConfiguration 用内存字典，含三个 DingTalk: 键），不触网。

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests --filter DingTalkApi`

- [ ] **Step 3: 实现 DingTalkApi + 端点 + appsettings.json**

Program.cs 端点从 DI 取 DingTalkApi 单例（`builder.Services.AddSingleton<DingTalkApi>()`）；robot/send 失败返回 200+`{ok:false,error}`（让客户端记日志而非重试风暴）。appsettings.json 写入三个凭证键（值见 Global Constraints）。

- [ ] **Step 4: 跑测试通过 + 全解决方案构建（先确认 FileServer 未运行）**

Run: `dotnet build QQCPA.sln`，然后 `dotnet test QQCPA.UITests --filter DingTalkApi`
Expected: BUILD OK，PASS

- [ ] **Step 5: Commit**

`git commit -m "feat(dingtalk): FileServer 钉钉代理（token缓存/通讯录拉取/机器人发送）"`（含 csproj 引用，不含任何 secret——appsettings.json 若被 git 跟踪需确认仓库已有提交先例；若属敏感文件则只提交代码、appsettings 改动由用户手抄）

---

### Task 3: 客户端 IDingTalkClient + DingTalkClientService

**Files:**
- Create: `QQCPA/Services/DingTalkClientService.cs`（接口 + 实现 + DTO）
- Test: `QQCPA.UITests/DingTalkClientServiceTests.cs`

**Interfaces:**
- Consumes: Task 2 的端点响应格式。
- Produces（后续所有任务的入口，命名固定）：
  - `interface IDingTalkClient { Task<List<DingTalkContact>> GetContactsAsync(); Task<(bool Ok, string? Error)> SendRobotMessageAsync(IReadOnlyList<string> userIds, string content); }`
  - `record DingTalkContact(string DingTalkUserId, string Name, string DeptNames);`
  - `class DingTalkClientService : IDingTalkClient`，构造 `DingTalkClientService(string? serverUrl = null, HttpMessageHandler? handler = null)`，BaseAddress 取 `ConfigurationManager.AppSettings["ChatServerUrl"]`（照 `ChatFileService.cs:34-42` 模式），**Timeout 15 秒**（不能像 ChatFileService 那样 30 分钟）。

- [ ] **Step 1: 写失败测试**：fake handler 断言 GET /api/dingtalk/contacts 的 JSON 正确解析成 `List<DingTalkContact>`；robot/send 的请求体序列化（userIds/content）与非 2xx/`{ok:false}` 时返回 `(false, error)`；BaseAddress 取 ChatServerUrl。
- [ ] **Step 2: 跑测试确认失败**：`dotnet test QQCPA.UITests --filter DingTalkClientService`
- [ ] **Step 3: 实现**，Step 4: 跑测试 PASS；Step 5: `git commit -m "feat(dingtalk): 客户端钉钉代理服务 IDingTalkClient"`

---

### Task 4: 纯逻辑：IsActive + DingTalkUserMatcher.Match

**Files:**
- Create: `QQCPA/Services/DingTalkUserMatcher.cs`（含 record DingTalkSyncPlan）
- Test: `QQCPA.UITests/DingTalkUserMatcherTests.cs`

**Interfaces:**
- Consumes: Task 3 的 `DingTalkContact`、Task 1 的 `SysUserDingTalk`。
- Produces:
  - `static bool IsActive(short status) => status != 29 && status != 0;`（"在职"定义，spec 用户确认：潜在 27、暂停都算在职）
  - `static DingTalkSyncPlan Match(IReadOnlyList<DingTalkContact> contacts, IReadOnlyList<(int UserId, string Name)> activeUsers, IReadOnlyList<SysUserDingTalk> existingMaps);`
  - `record DingTalkSyncPlan(List<(int UserId, string DingTalkUserId, string DingTalkName, string DingTalkDept)> ToUpsert, List<int> AutoMapIdsToDelete, List<string> Conflicts, List<string> Unmatched, int ManualPreserved);`
- 规则（spec §同步流程 + §映射表生命周期）：唯一同名 → upsert（auto）；任一侧同名多人 → Unmatched/Conflicts 文案；已有 manual 行（同 UserID 或同 DingTalkUserID）→ 不动、计入 ManualPreserved；已有 auto 行同对 → 更新快照（DingTalkName/DingTalkDept/SyncTime）；user 换绑另一钉钉 ID 的冲突 → 进 Conflicts 不自动改；通讯录里消失的 auto 行 DingTalkUserId → 进 AutoMapIdsToDelete。

- [ ] **Step 1: 写失败测试**（纯内存，无 DB、无网络）：覆盖上面每条规则各一个用例 + `IsActive(27)=true, IsActive(28)=true, IsActive(0)=false, IsActive(29)=false`。文案进 Conflicts/Unmatched 的格式：`钉钉用户 {name}({userid}) 在本系统同名多人` / `钉钉用户 {name}({userid}) 在本系统无同名` / `{sys姓名} 已手工绑定 {old}，与本次匹配 {new} 冲突`（实现者可润色，但必须含双方标识，测试断言含关键子串）。
- [ ] **Step 2: 确认失败**：`dotnet test QQCPA.UITests --filter DingTalkUserMatcher`
- [ ] **Step 3: 实现**，**Step 4: PASS**，**Step 5: Commit** `feat(dingtalk): 姓名匹配器（在职判定/同名歧义/生命周期规则）`

---

### Task 5: DingTalkSyncService（同步落库）+ 用户管理"同步钉钉"按钮 + 结果弹窗

**Files:**
- Create: `QQCPA/Services/DingTalkSyncService.cs`
- Modify: `QQCPA/Views/SystemManagement/UserPage.xaml`（RefreshButton 旁加 `SyncDingTalkButton`，样式照现有按钮）
- Modify: `QQCPA/Views/SystemManagement/UserPage.xaml.cs`（Click 处理）
- Test: `QQCPA.UITests/DingTalkSyncServiceTests.cs`

**Interfaces:**
- Consumes: `IDingTalkClient.GetContactsAsync`、`DingTalkUserMatcher.Match`、`IsActive`、DbContext。
- Produces: `class DingTalkSyncService { DingTalkSyncService(SageLightDbContext db, IDingTalkClient dingtalk); Task<DingTalkSyncResult> SyncAsync(); }`、`record DingTalkSyncResult(int Bound, int Updated, int AutoDeleted, int ManualPreserved, List<string> Unmatched, List<string> Conflicts);`

- [ ] **Step 1: 写失败测试**（BackendSession 真库 + fake IDingTalkClient，try/finally 清理）：
  1. 从库里取两个真实在职用户（按 IsActive 过滤查询），构造同姓名的 fake contacts → SyncAsync 后 `SysUserDingTalks` 出现两行 auto；再 SyncAsync 同数据 → Bound=0, Updated=2（幂等）。
  2. fake contacts 换成空列表再同步 → 上面产生的 auto 行被删（AutoDeleted），库里不留测试残留。
  3. 手插一行 MatchType="manual" → 空通讯录同步后 manual 行仍在。
  4. SyncAsync 里拉取的 sys_user 集合：`db.SysUsers.AsNoTracking().Where(u => u.Status != 29 && u.Status != 0)`（用 IsActive 的语义；投影到 (UserId, Name)）。
- [ ] **Step 2: 确认失败**：`dotnet test QQCPA.UITests --filter DingTalkSyncService`
- [ ] **Step 3: 实现 SyncAsync**：拉 contacts → 拉 activeUsers → 拉现有映射（AsNoTracking）→ Match → 按计划 upsert（新 DbContext 写入，DingTalkDept 取 contact.DeptNames 截 200 字符）/删 auto 行 → 组装结果。钉钉 API 异常直接抛给调用方（UI 层弹错误）。
- [ ] **Step 4: 接线 UserPage**：Click → 二次确认弹窗 → `SyncDingTalkButton.IsEnabled=false` → await SyncAsync → 结果弹窗（DevExpress DXMessageBox 或照系统现有弹窗风格：成功 N/更新 M/删除 K，未匹配与冲突列表逐行显示，超长滚动）→ finally 恢复按钮。按钮不做额外权限判断（UserPage 本身已由模块 008003 管住，spec 定的 CanManage 口径=能进本页管理）。
- [ ] **Step 5: 构建通过 + 测试 PASS**（构建前确认 FileServer 未运行）
- [ ] **Step 6: Commit** `feat(dingtalk): 用户管理同步钉钉按钮与同步服务`

---

### Task 6: DingTalkNotifyService（收件人筛选 + 文案 + 发送）

**Files:**
- Create: `QQCPA/Services/DingTalkNotifyService.cs`
- Test: `QQCPA.UITests/DingTalkNotifyServiceTests.cs`

**Interfaces:**
- Consumes: `IDingTalkClient.SendRobotMessageAsync`、`IsActive`、`db.ProjGroupMembers`、`db.ProjBaseInfos`（项目名 = `Name`，`ProjBaseInfo.cs:25`）、`UploadTaskDomain`（QQCPA.Services 现有，Chat=群聊 / ProjectFiles=文件管理）。
- Produces:
  - `class DingTalkNotifyService { DingTalkNotifyService(SageLightDbContext db, IDingTalkClient dingtalk); static DingTalkNotifyService Create(); }`
  - `Task NotifyTextAsync(int projectId, int senderId, string content);`
  - `Task NotifyUploadAsync(int projectId, int senderId, IReadOnlyList<string> fileNames, UploadTaskDomain domain);`
  - `Task NotifyFolderAsync(int projectId, int senderId, string folderName, int fileCount, UploadTaskDomain domain);`
  - **契约：所有 Notify* 内部 catch-all（记到诊断日志/Debug.WriteLine），绝不抛异常；无收件人映射或无收件人时静默跳过。**
  - 静态可测文案/筛选（同文件）：
    - `static string BuildTextMessage(string projectName, string senderName, string content)` → `【QQCPA·{projectName}】{senderName}：{content}`
    - `static string BuildUploadMessage(string projectName, string senderName, IReadOnlyList<string> fileNames, UploadTaskDomain domain)` → `【QQCPA·{项目名}】{姓名} 上传了文件 {f1}、{f2}（{域}）`；>3 个只列前 3 个 + `等 N 个文件`
    - `static string BuildFolderMessage(string projectName, string senderName, string folderName, int fileCount, UploadTaskDomain domain)` → `... 上传了文件夹 {folderName}（{fileCount} 个文件）（{域}）`
    - `static string DomainLabel(UploadTaskDomain d)` → 群聊/文件管理
    - `static List<int> SelectRecipients(IReadOnlyList<(int UserId, short Status)> members, int senderId)` → 排除发送者、排除 IsActive=false、按 UserId 去重
  - `Create()`：`new SageLightDbContext()`（照项目现有无参用法）+ `new DingTalkClientService()`。

- [ ] **Step 1: 写失败测试**：
  1. 文案三函数的精确断言（单文件、3 个、4 个文件、文件夹、两个域的 label）。
  2. SelectRecipients：成员含发送者、离职(29/0)、重复行 → 断言只留其他在职、去重后的 UserID。
  3. NotifyTextAsync 用抛异常的 fake IDingTalkClient + 真库项目 → 不抛、正常返回（catch-all 契约）。
  4. NotifyTextAsync 用记录调用的 fake + 真库项目（BackendSession）→ 断言发给的 userIds 来自成员映射（插临时映射行 try/finally 清理）。
- [ ] **Step 2: 确认失败** → **Step 3: 实现**（查询链：成员→IsActive→去重→映射→钉钉ID；项目名 `db.ProjBaseInfos.Find(projectId).Name`，空项目名兜底"未知项目"）→ **Step 4: PASS** → **Step 5: Commit** `feat(dingtalk): 机器人提醒服务（收件人筛选/文案/发送）`

---

### Task 7: 触发点接线（聊天文字 / 群聊文件 / 文件管理文件 / 文件夹任务）

**Files:**
- Modify: `QQCPA/Services/ChatService.cs`（加 `public DingTalkNotifyService? DingTalkNotifier { get; set; }` 属性，发送逻辑不动）
- Modify: `QQCPA/Services/ChatUploadManager.cs:398`（FinishAsync）
- Modify: `QQCPA/Controls/ProjectChatPanel.xaml.cs:230`（SendTextAsync 成功后）与文件上传完成处（:468 附近）
- Modify: `QQCPA/Controls/ProjectFilePanel.xaml.cs:591`（上传完成后）
- Test: `QQCPA.UITests/DingTalkNotifyWiringTests.cs`

**Interfaces:**
- Consumes: Task 6 全部。触发方式统一为 `_ = notifier.NotifyXAsync(...)`（方法内部已 catch-all，无需再包）。
- Produces: 无新接口。

**规则（spec §通知粒度）：** 一次多选上传 = 一条提醒（面板把本轮真正落库新消息的文件名聚合后调一次 NotifyUploadAsync；全部"已存在跳过"、取消、无任何新文件 → 不调）。文件夹任务：FinishAsync 里 `totalFiles > 0` 时调 NotifyFolderAsync（**两个域都发**，文件管理域原本不写消息，但提醒照发）；用 `task.SenderId`（ProjUploadTask.cs:25）。

- [ ] **Step 1: 写失败测试**：
  1. fake IDingTalkClient + 真 BackendSession：给 ChatService 设 fake notifier（或注入 DingTalkNotifyService(db, fakeClient)），对真实项目调 `SendTextAsync`……不 —— SendTextAsync 不挂通知（挂 UI 层）；改为：构造 ChatUploadManager 完成一个小型文件夹任务（照 ChatUploadManagerTests 的假任务模式），给 `_chat.DingTalkNotifier` 设 fake 记录器，断言 FinishAsync 后收到 NotifyFolderAsync 调用（含 projectId/senderId/fileCount/域）。若 ChatUploadManagerTests 现有假任务模式难以驱动 FinishAsync，允许把它重构为可测的 internal 钩子，但生产行为不变。
  2. 全部已存在（FileMessageExists 命中）→ 不调 NotifyUploadAsync。
  3. DingTalkNotifier=null（未接线/测试环境）→ 各触发点 NullReference 都不炸。
- [ ] **Step 2: 确认失败** → **Step 3: 实现接线**：
  - ProjectChatPanel 构造处 `_chat.DingTalkNotifier = DingTalkNotifyService.Create();`（ChatService 实例创建处）；文字发送成功后 `_ = _chat.DingTalkNotifier?.NotifyTextAsync(_projectId, msg.SenderId, text);`
  - 群聊多文件/单文件：面板已有的批量完成点聚合成一次 NotifyUploadAsync（domain=Chat）
  - ProjectFilePanel 上传完成聚合一次（domain=ProjectFiles）
  - FinishAsync 尾部两个域各调一次 NotifyFolderAsync（Chat 域放现有 if 外、按 TaskType 分域）
  - **Step 4: PASS + 全套件回归**（构建/测试前确认 FileServer、QQCPA.exe 未运行）：`dotnet test QQCPA.UITests`
  - **Step 5: Commit** `feat(dingtalk): 群聊/文件管理/文件夹上传触发机器人提醒`

---

### Task 8: 端到端手动验证

**Files:** 无代码；Modify: `docs/superpowers/specs/2026-11-17-dingtalk-integration-design.md`（追加"验证记录"一节）

- [ ] **Step 1: 全量构建 + 全套件测试通过**（先停 FileServer 构建，再起 FileServer 后端测试；QQCPA.exe 不在跑）。
- [ ] **Step 2: 手动验证清单（需要用户配合，钉钉侧真实收消息）：**
  1. 启动 FileServer（appsettings.json 凭证已就位）→ 启动 QQCPA → 用户管理 → 同步钉钉 → 核对结果弹窗数量与钉钉通讯录人数一致，未匹配清单合理。
  2. 打开某项目 ProjectWindow → 群聊发一句话 → 用另一个钉钉账号确认收到 `【QQCPA·项目名】...` 单聊。
  3. 上传单文件/多选文件/文件夹到群聊与文件管理 → 各收一条提醒；重复上传同一文件 → 不再收提醒。
  4. 拔掉 FileServer（停服务）再发消息 → 聊天/上传不受影响，仅日志有记录。
- [ ] **Step 3: 验证结果记回 spec 文档，Commit** `docs(dingtalk): 记录端到端验证结果`

---

## Self-Review 结论

- Spec 覆盖：同步（Task 1/4/5）、代理与凭证（Task 2）、客户端（Task 3）、三类通知+文件夹（Task 6/7）、结果弹窗（Task 5）、验证（Task 8）✔
- 类型一致性：IDingTalkClient/DingTalkContact（Task 3）在 4/5/6/7 引用一致；SysUserDingTalk（Task 1）在 4/5 引用一致；UploadTaskDomain 复用现有枚举 ✔
- Review Focus 五条分别钉在 Task 5测试1 / Task 6测试3 / Task 4规则 / Task 4规则 / Task 6测试2 ✔（IsActive 编码钉在 Task 4 测试）
- 比例：计划以签名+测试断言为主，未写实现体 ✔
