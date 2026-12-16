# 隐藏人员管理 + 通知钉钉推送 + 我的项目列表重构 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 隐藏「人员管理」菜单；通知新增/编辑按权限门禁并在保存后经 QQCPA 钉钉机器人推送给 ToUser 名单（方案 A）；「我的项目」列表按 ProjectListPage 同款构造并可打开 ProjectWindow。

**Architecture:** 菜单隐藏走 `MainWindow.BuildMenuTree` 代码级过滤；钉钉推送扩展 `DingTalkNotifyService`（纯函数 + fire-and-forget 行为方法，复用 FileServer `/api/dingtalk/robot/send`）；项目行构造从 `ProjectListPage.LoadData` 抽出自包含的 `ProjectListRowBuilder`，两个列表页共用，`ProjectWindow` 内部既有权限判定负责编辑门禁。

**Tech Stack:** WPF + DevExpress 26.1.4、EF Core (SageLightDbContext)、xUnit（QQCPA.UITests：FlaUI 导航用例 + BackendSession 真库直测 + in-proc 页面直测）。

**Spec:** docs/superpowers/specs/2026-12-16-hide-personnel-notice-dingtalk-myprojects-design.md

## Global Constraints

- DevExpress 引用钉 26.1.4，不浮动 26.1.*（浮动会漂到未注册的 26.1.5 → 试用弹窗卡死登录）。
- 构建/跑 QQCPA.UITests 前确认没有 QQCPA.exe 在跑（用户手动调试时先协调关闭）；不要构建全解决方案（FileServer 后台运行会锁自身 exe）。FileServer(5000) 必须在跑，真实钉钉发送才能通。
- 测试命令：`dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~<测试类>"`（真库可用的前提：本机 sagelightdb + 测试账号 liujw/961217）。
- 所有钉钉推送代码 catch-all：异常只写 `Debug`，绝不向调用方抛出、绝不影响保存结果（契约见 DingTalkNotifyService 类注释）。

## Review Focus

- ToUser 名单里含发送者本人/离职(0)/终止(29)用户 → 不得发给他们（Task 2 真库测试覆盖）。
- ToUser 非空但全无钉钉映射 → 静默不发、不报错（Task 2 覆盖）。
- FileServer 挂掉/robot/send 报错 → 保存流程照常完成（Task 2 ThrowOnSendClient + Task 3 fire-and-forget 覆盖）。
- 无 005004 新增/修改权限的用户 → 「新增通知/编辑」按钮禁用，双击不再进编辑（Task 3 in-proc 覆盖）。
- 无 003002 修改权限的账号从「我的项目」打开 ProjectWindow → 表单灰显而非崩溃/可编辑（既有 ProjectWindow 权限测试覆盖，不新写）。

---

### Task 1: 隐藏「人员管理」菜单

**Files:**
- Modify: `QQCPA/MainWindow.xaml.cs`（BuildMenuTree，约 103-145 行）
- Test: `QQCPA.UITests/MenuPersonnelHiddenTests.cs`（新建）

**Interfaces:**
- Produces: `MainWindow.HiddenMenuModuleIds`（`public static readonly HashSet<string>`，含 `"005001"`）。

- [ ] **Step 1: 写失败的 FlaUI 测试**

新建 `QQCPA.UITests/MenuPersonnelHiddenTests.cs`，`[Collection("QQCPA App")]`（AppFixture 登录账号 liujw，该账号在库里有 005001 菜单权限——改动前菜单可见，测试有判别力）：

```csharp
[Fact(DisplayName = "TC-MENU-01 人员管理菜单隐藏：主窗无 Module_005001，通知通告仍在")]
public void TC_MENU_01_PersonnelMenuHidden()
{
    Assert.True(_fx.LoginSucceeded, ...);
    var main = _fx.MainWindow;                    // 同其它 Nav 测试取主窗的方式
    Assert.Empty(main.FindAllDescendants(cf => cf.ByAutomationId("Module_005001")));
    Assert.Single(main.FindAllDescendants(cf => cf.ByAutomationId("Module_005004")));
}
```

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~MenuPersonnelHiddenTests"`
Expected: FAIL——找到 Module_005001。

- [ ] **Step 3: 实现**

`MainWindow` 加字段 + `BuildMenuTree` 里在取 `allModules` 之后过滤：

```csharp
/// <summary>代码级隐藏的菜单模块（暂时不用的功能；要恢复删条目即可，不动数据库）。</summary>
public static readonly HashSet<string> HiddenMenuModuleIds = new() { "005001" }; // 人员管理

var allModules = _db.SysModules
    .Where(m => m.IsListMenu == true)
    .AsEnumerable()   // EF 无法翻译 HashSet.Contains → 内存过滤
    .Where(m => !HiddenMenuModuleIds.Contains(m.ModuleId))
    .OrderBy(m => m.Sort)
    .ToList();
```

注意：根节点 005 有其它可见子节点（005004），父节点保留逻辑无需改动。对 admin 同样生效（需求是全员隐藏）。

- [ ] **Step 4: 跑测试确认通过**（同 Step 2 命令，Expected: PASS）

- [ ] **Step 5: Commit**

```bash
git add QQCPA/MainWindow.xaml.cs QQCPA.UITests/MenuPersonnelHiddenTests.cs
git commit -m "feat: 代码级隐藏人员管理菜单（005001），恢复只需删集合条目"
```

---

### Task 2: DingTalkNotifyService 通知推送

**Files:**
- Modify: `QQCPA/Services/DingTalkNotifyService.cs`
- Test: `QQCPA.UITests/DingTalkNotifyServiceTests.cs`（追加用例，复用该类既有的 RecordingDingTalkClient/SnapshotMappings/InsertMapping 私有助手）

**Interfaces:**
- Produces:
  - `public static List<int> ParseToUserIds(string? toUser)`
  - `public static string BuildInformationMessage(string senderName, string noticeTitle, string noticeContent)` —— 精确模板：`$"【QQCPA·通知】{senderName}：{noticeTitle}\n{noticeContent}"`
  - `public static string BuildInformationTitle(string noticeTitle)` —— `$"QQCPA·{noticeTitle}"`
  - `public Task NotifyInformationAsync(string? toUser, int senderId, string noticeTitle, string noticeContent)`

- [ ] **Step 1: 写失败的纯函数测试**（追加到 DingTalkNotifyServiceTests）

```
ParseToUserIds：null/""/"abc" → 空；"211,290" → [211,290]；" 211 , 290 "（含空格重复）→ [211,290]（Trim、int.TryParse 过滤、Distinct 保序）
BuildInformationMessage("张三","放假通知","明天放假") → "【QQCPA·通知】张三：放假通知\n明天放假"
BuildInformationTitle("放假通知") → "QQCPA·放假通知"
```

- [ ] **Step 2: 跑测试确认失败**（编译错误：成员不存在即算失败信号）

- [ ] **Step 3: 实现纯函数**

`ParseToUserIds`：`Split(new[]{',',';'}, RemoveEmptyEntries)` → `Trim` → `int.TryParse` 收集 → `Distinct()`。`BuildInformationMessage/Title` 按上面精确模板。

- [ ] **Step 4: 跑纯函数测试确认通过**

- [ ] **Step 5: 写失败的行为测试**（真库 + RecordingDingTalkClient，模式抄 TC-DTN-09：`BackendSession.LoginAsTestUser()` + snapshot/RestoreSnapshot）

```
TC-DTN-N1 ToUser="a,b,c"(临时映射 a、b；c 不映射；b=发送者) → 只发给 a 的钉钉 ID；Content 等于 BuildInformationMessage(发送者名, 标题, 内容)；Title 等于 BuildInformationTitle(标题)
TC-DTN-N2 ToUser 为空 → 发给全体在职(≠0/29)、排除发送者、有映射用户的钉钉 ID（用 InsertMapping 保证至少一个）
TC-DTN-N3 ToUser 非空但全无映射 → client.Calls 为空
TC-DTN-N4 robot/send 抛异常（ThrowOnSendClient）→ await 不抛、正常返回
```

- [ ] **Step 6: 实现 `NotifyInformationAsync`**

结构与 `NotifyCoreAsync` 同款（`_sendGate` 串行 + catch-all + Debug.WriteLine）：
1. `ids = ParseToUserIds(toUser)`；空 → recipients = Sys_User 全体在职（`Status != 0 && Status != 29`）排除 senderId；非空 → 查 Sys_User 过滤在职 + 排除 senderId。
2. `LoadDingTalkUserIdsAsync(recipients)`（复用既有方法）；空 → 静默 return。
3. `senderName = LoadSenderNameAsync(senderId)`（复用既有方法）。
4. `SendRobotMessageAsync(dingTalkIds, BuildInformationMessage(senderName, noticeTitle, noticeContent), BuildInformationTitle(noticeTitle))`；失败只 Debug.WriteLine。

- [ ] **Step 7: 跑全部新用例确认通过**

- [ ] **Step 8: Commit**

```bash
git add QQCPA/Services/DingTalkNotifyService.cs QQCPA.UITests/DingTalkNotifyServiceTests.cs
git commit -m "feat: 钉钉机器人通知推送——ToUser 名单解析、空名单广播在职映射用户"
```

---

### Task 3: InfoListPage 权限门禁 + 保存后推送 + PublishTime 列修复

**Files:**
- Modify: `QQCPA/Views/PersonnelManagement/InfoListPage.xaml`（PublishTime→CreateTime）
- Modify: `QQCPA/Views/PersonnelManagement/InfoListPage.xaml.cs`
- Modify: `QQCPA/Views/PersonnelManagement/InfoListEditWindow.xaml.cs`（BtnSave_Click）
- Test: `QQCPA.UITests/InfoListPagePermissionTests.cs`（新建）

**Interfaces:**
- Consumes: Task 2 的 `NotifyInformationAsync`。
- Produces: 无对外接口（页面内私有逻辑 + `BtnSave_Click` 接线）。

- [ ] **Step 1: 写失败的 in-proc 权限测试**

新建 `InfoListPagePermissionTests.cs`，`[Collection("QQCPA Backend")]`，模式抄 ProjectListPageCheckboxTests（in-proc `new InfoListPage()`，不用 FlaUI）：

```
前置：BackendSession.LoginAsTestUser()；finally 里 Session.Clear() 防污染其它用例。
TC-INFO-01 RolePermissions["005004"] = new ModuleAccess(true, false, false, false, false) → new InfoListPage() 后 BtnAdd.IsEnabled == false 且 BtnEdit.IsEnabled == false
TC-INFO-02 同上但 (true, true, true, false, false) → 两者 IsEnabled == true
TC-INFO-03 未登录（Session.Clear 后直接 new InfoListPage()）→ 两者 IsEnabled == true（调试/离线放行，与 ProjectListPage.SetToolbar 同语义）
```

注意：按钮是 `dxb:BarButtonItem`，给 x:Name（BtnAdd/BtnEdit）以便代码后置访问 IsEnabled。

- [ ] **Step 2: 跑测试确认失败**

- [ ] **Step 3: 实现门禁**

`InfoListPage` 加常量 `private const string NoticeModuleId = "005004";` 与 `SetToolbarPermission()`（构造器里 `LoadData()` 前调用）：未登录 return；`Session.RolePermissions.TryGetValue(NoticeModuleId, out var access)` 时 `BtnAdd.IsEnabled = access.CanCreate; BtnEdit.IsEnabled = access.CanModify;`。「删除/查看详情/刷新」不动。`TableView_MouseDoubleClick`：有修改权限走 `InfoListEditWindow`（现行为），无权限改开 `InformationInfoPage` 详情窗（与「查看详情」同款 Window 包装）。

- [ ] **Step 4: 修复 XAML 列**

`InfoListPage.xaml`：`FieldName="PublishTime"` → `FieldName="CreateTime"`（Header 仍「发布时间」；SysInformation 无 PublishTime 字段，该列恒空）。

- [ ] **Step 5: 保存后推送接线**

`InfoListEditWindow.BtnSave_Click` 两个分支 `SaveChanges()` 成功之后、`DialogResult = true` 之前，fire-and-forget（不 await、不影响保存）：

```csharp
_ = DingTalkNotifyService.Create()
    .NotifyInformationAsync(TxtToUser.Text, Session.CurrentUser?.UserId ?? 0,
        TxtTitle.Text, TxtContent.Text);
```

编辑分支与新增分支同样接线（编辑后内容变了也要推送——需求原文含「编辑」）。发送失败被 NotifyInformationAsync 内部吞掉。

- [ ] **Step 6: 跑权限测试确认通过 + 既有套件回归**

- [ ] **Step 7: Commit**

```bash
git add QQCPA/Views/PersonnelManagement QQCPA.UITests/InfoListPagePermissionTests.cs
git commit -m "feat: 通知通告按 005004 权限门禁，保存后钉钉机器人推送 ToUser 名单"
```

---

### Task 4: ProjectListRowBuilder 抽取 + MyProjectListPage 重构

**Files:**
- Create: `QQCPA/Services/ProjectListRowBuilder.cs`
- Modify: `QQCPA/Views/ProjectManagement/ProjectListPage.xaml.cs`（LoadData 行构造改调 builder；私有 LoadNodeNames 删除、导出改调 builder 公有同名方法）
- Modify: `QQCPA/Views/PersonalManagement/MyProjectListPage.xaml` / `.xaml.cs`
- Test: `QQCPA.UITests/MyProjectListPageTests.cs`（新建，in-proc）

**Interfaces:**
- Produces:
  - `ProjectListRowBuilder.BuildAsync(SageLightDbContext db, IQueryable<ProjBaseInfo> filtered) → Task<List<ProjectListRow>>`（行构造完整搬入：查字典 + LoadNodeNames + 报告修改计数 + Row 映射；`ProjectListRow` 仍是 ProjectListPage.xaml.cs 里的 public 类）
  - `ProjectListRowBuilder.LoadNodeNames(IEnumerable<string?> guids) → Dictionary<string,(string? OpenNodeName, bool IsTerminal, bool HasHistory)>`（public static，ProjectListPage 导出路径也改调它）
  - `MyProjectListPage.OpenFocusedProject()`（public，双击与名称格点击共用）
- Consumes: `ProjectWindowLauncher.Open`（既有注入缝 CreateWindow/BeginWaitOverlay）、`FlowStatusResolver`、`ReportModificationService`。

- [ ] **Step 1: 写失败的 in-proc 测试**

新建 `MyProjectListPageTests.cs`，`[Collection("QQCPA Backend")]`（ProjectListPageCheckboxTests 的 WaitForRowsAsync 思路可参考）：

```
TC-MYPROJ-01 new MyProjectListPage() → gridControl.ItemsSource 非空且每行 (SalesUserId == uid || PmuserId == uid)（uid=BackendSession 登录用户）；
TC-MYPROJ-02 列集合断言：gridControl.Columns 按序含 状态/项目编号/项目名称/业务人员/服务类型/子服务类型/开始日期/项目经理/项目助理（9 列，无勾选列）；
TC-MYPROJ-03 OpenFocusedProject 注入 ProjectWindowLauncher.CreateWindow/BeginWaitOverlay 桩（返回固定 Window，不真开 ProjectWindow）：设焦点行后调用 → 桩收到该行的 ProjBaseInfo（懒加载 Model 后传给 CreateWindow 的 project 参数）；桩返回 DialogResult=true 的窗口路径下刷新数据源（可跳过刷新断言，仅断言 CreateWindow 收到正确 project）。
```

- [ ] **Step 2: 跑测试确认失败**（MyProjectListPage 现无这些成员/列 → 编译失败即失败信号）

- [ ] **Step 3: 抽 `ProjectListRowBuilder`**

把 `ProjectListPage.LoadData` 中「投影查询 + nodeNamesTask + reportChangeCountsTask + 行映射」整段搬入 `BuildAsync`（含自备的 users/serviceTypes/subTypes/customers/status 查找字典构建与 `LoadNodeNames`/`IsTerminalNode`/`ResolveStatusText` 内部副本；NotStart 取 `DataConfigModel.Instance.ProjectStatus`）。`ProjectListPage.LoadData` 主体保留（BusyIndicator、_suppressFocusEvents、RestoreRightColumnAfterReload），行构造替换为一行 `await ProjectListRowBuilder.BuildAsync(_db, filtered)`。页面自己的 Lookup 助手与导出路径不动（导出里的 LoadNodeNames 改调 builder 的公有静态版，删页面私有版）。既有 ProjectListPage 全套 UI 测试即回归网。

- [ ] **Step 4: 重写 MyProjectListPage**

XAML：GridControl 9 列与 ProjectListPage 同款（状态列带 CellTemplate 省略号+ToolTip；名称列 DisplayTemplate 超链接样式、点击 `NameCell_Click`；`SortFieldName="ProjectNumber"` 同款）；TableView `AllowEditing="False" NavigationStyle="Row" ShowGroupPanel="False"`；工具栏保留「刷新」与「显示当前用户相关项目」。
Code-behind：`LoadData()` 改 async，`_db.ProjBaseInfos.AsNoTracking().Where(p => p.SalesUserId == uid || p.PmuserId == uid)` → `ProjectListRowBuilder.BuildAsync`；`OpenFocusedProject()` 取焦点行 → 懒加载 Model（`_db.ProjBaseInfos.AsNoTracking().First(...)`，同 ProjectListPage.OpenEditWindow）→ `ProjectWindowLauncher.Open(Window.GetWindow(this), model) == true` 则 `LoadData()`。双击与名称格点击都调它。编辑权限不在本页判定——ProjectWindow 内部既有逻辑负责（spec §3）。

- [ ] **Step 5: 跑新测试 + ProjectListPage 既有套件回归确认通过**

Run（回归）：`dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ProjectListPage"`（含 Checkbox/OpenWindow/RightColumn 等）

- [ ] **Step 6: Commit**

```bash
git add QQCPA/Services/ProjectListRowBuilder.cs QQCPA/Views/PersonalManagement QQCPA/Views/ProjectManagement/ProjectListPage.xaml.cs QQCPA.UITests/MyProjectListPageTests.cs
git commit -m "feat: 我的项目列表按项目列表同款构造并可打开项目窗；行构造抽公共 ProjectListRowBuilder"
```

---

## 收尾（手动联调，用户亲自做）

1. 关闭正在调试的 QQCPA.exe → 重新启动（确认 FileServer 5000 在跑）。
2. 用有 005004 权限的账号「新增通知」，ToUser 填自己的 UserId（如 308），钉钉应收到「QQCPA·<标题>」卡片；编辑该通知应再次收到。
3. 主菜单确认「人事管理」下不再有「人员管理」。
4. 「我的项目」页双击/点名称打开项目窗，只读账号应见表单灰显。
