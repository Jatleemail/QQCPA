# 钉钉提醒项目名超链接 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 钉钉机器人提醒里的项目名变为可点击链接，直达 QQCPA.Server 的 `/projects/{ProjectId}`；未登录点深链登录后落回原页面。

**Architecture:** 三段小改：WPF `DingTalkNotifyService` 文案函数生成 markdown（项目名内联链接 + title）；FileServer `DingTalkApi.SendRobotAsync` 由 `sampleText` 换 `sampleMarkdown`（msgParam `{"title","text"}`，官方文档已核实支持链接语法）；QQCPA.Server 登录链路（Login.razor → `/auth/dingtalk` → `/auth/bind`）携带并校验 `returnUrl`。

**Tech Stack:** WPF (.NET Framework, EF6 风格 DbContext) / ASP.NET Core minimal API (FileServer) / Blazor SSR + MVC controller (QQCPA.Server) / xUnit（QQCPA.UITests 真库、QQCPA.Server.Tests）。

**Spec:** `docs/superpowers/specs/2026-11-30-dingtalk-project-link-design.md`

## Global Constraints

- 官方文档已核实：batchSend 请求示例即 `msgKey: sampleMarkdown`，msgParam 为字符串化 JSON `{"title":"…","text":"…"}`；markdown 支持链接 `[text](url)`。
- 构建全解决方案前必须先停 FileServer（运行中会锁自身 exe 导致构建失败）；跑 QQCPA.UITests 真库用例前不能有 QQCPA.exe 在跑。
- 不改 RobotCode / 钉钉后台配置（无需重新发布应用）；收件人筛选、去重、catch-all 静默语义不动。
- 文案模板「【QQCPA·项目名】」结构不变，仅项目名换成链接形式。
- WPF 侧 URL 配置键：`App.config` → `ServerPublicUrl`；空/缺省 → 整条消息退化为现行纯文本（无链接），不得抛异常。
- DevExpress 引用保持 26.1.4，不新增包引用。
- 提交信息末尾带 `Co-Authored-By: Claude Code <noreply@anthropic.com>`。

## Review Focus

以下输入/失败模式最可能咬人（每条已锚定到所属任务的测试）：

1. 项目名含 markdown 特殊字符（`[` `]` `\`）破坏链接渲染 → Task 1 转义测试（TC-DTN-13）。
2. `ServerPublicUrl` 空白/未配置 → 必须退化为纯文本而非抛异常或发空链接 → Task 1（TC-DTN-12）。
3. `ServerPublicUrl` 带尾斜杠 → URL 出现 `//projects/` 双斜杠 → Task 1 BuildProjectUrl 测试（TC-DTN-14）。
4. FileServer 收到旧客户端请求（无 title 字段）→ 默认标题回退，不 500 → Task 2 + Task 4 E2E。
5. returnUrl 为外站绝对地址（`http://evil`、`//evil`）→ 拒绝回跳、落 `/` → Task 3 LocalRedirectTests。
6. 未登录点深链 → 免登/绑定后回原项目页而非首页 → Task 4 E2E 清单步骤。

---

### Task 1: WPF 文案 markdown 化（纯函数 + 单测 + 发送链路）

**Files:**
- Modify: `QQCPA\Services\DingTalkNotifyService.cs`
- Modify: `QQCPA\Services\DingTalkClientService.cs`（接口 + payload）
- Modify: `QQCPA\App.config`（新键）
- Test: `QQCPA.UITests\DingTalkNotifyServiceTests.cs`

**Interfaces:**
- Produces（本任务后其他代码依赖的签名）:
  - `static string? BuildProjectUrl(int projectId, string? baseUrl)`
  - `static string ProjectNameMarkdown(string projectName, string? projectUrl)`
  - `static string EscapeMarkdownLinkText(string text)`
  - `static string BuildTitle(string projectName)`
  - `BuildTextMessage / BuildUploadMessage / BuildFolderMessage` 追加末参 `string? projectUrl`（如 `BuildTextMessage(string projectName, string senderName, string content, string? projectUrl)`；Task 1 测试按此位置调用）
  - `IDingTalkClient.SendRobotMessageAsync(IReadOnlyList<string> userIds, string content, string? title)`
  - `DingTalkNotifyService` ctor 追加 `string? serverPublicUrl = null`（默认 null，既有测试构造不破坏）；`Create()` 读 `App.config` 键 `ServerPublicUrl`
- Consumes: FileServer 端点契约 `{userIds, content, title}`（Task 2 实现；本任务先把 title 发出去，FileServer 旧版忽略未知字段，可先行合入）。

- [ ] **Step 1: 写失败测试**（追加到 `QQCPA.UITests\DingTalkNotifyServiceTests.cs`，沿用 TC-DTN 编号；既有 TC-DTN-01~11 断言的纯文本模板在「projectUrl=null」分支下保持原样，签名补第 4 参 `null`）

```csharp
[Fact(DisplayName = "TC-DTN-12 BuildTextMessage 带 URL：项目名为 markdown 链接")]
public void BuildTextMessage_WithUrl_ProjectNameIsMarkdownLink()
{
    Assert.Equal(
        "【QQCPA·[某项目](https://x.hn.takin.cc/projects/390)】张三：今晚发版",
        DingTalkNotifyService.BuildTextMessage(
            "某项目", "张三", "今晚发版", "https://x.hn.takin.cc/projects/390"));
}

[Fact(DisplayName = "TC-DTN-13 项目名含方括号转义，链接不被破坏")]
public void ProjectNameMarkdown_EscapesBrackets()
{
    Assert.Equal(
        "[测试\\[一\\]期](https://x/projects/1)",
        DingTalkNotifyService.ProjectNameMarkdown("测试[一]期", "https://x/projects/1"));
}

[Fact(DisplayName = "TC-DTN-14 BuildProjectUrl：null/空白/尾斜杠/正常")]
public void BuildProjectUrl_TrimsAndFallsBackToNull()
{
    Assert.Null(DingTalkNotifyService.BuildProjectUrl(1, null));
    Assert.Null(DingTalkNotifyService.BuildProjectUrl(1, "  "));
    Assert.Equal("https://x/projects/390", DingTalkNotifyService.BuildProjectUrl(
        390, "https://x/"));
    Assert.Equal("http://localhost:5002/projects/1", DingTalkNotifyService.BuildProjectUrl(
        1, "http://localhost:5002"));
}

[Fact(DisplayName = "TC-DTN-15 BuildTitle 精确模板")]
public void BuildTitle_ExactTemplate()
    => Assert.Equal("QQCPA·某项目", DingTalkNotifyService.BuildTitle("某项目"));

[Fact(DisplayName = "TC-DTN-16 NotifyTextAsync 带 URL 时发出的文案与 title")]
public async Task NotifyTextAsync_WithUrl_SendsMarkdownAndTitle()
{
    // 与 TC-DTN-09 同法：PickProjectWithNotifiableMembers + InsertMapping，
    // 但构造服务传 serverPublicUrl: "https://x.hn.takin.cc"：
    // 断言 call.Title == BuildTitle(projectName)
    //       call.Content == BuildTextMessage(projectName, senderName, "今晚发版",
    //           BuildProjectUrl(pick.ProjectId, "https://x.hn.takin.cc"))
}
```

`RecordingDingTalkClient` / `ThrowOnSendClient` 的 `SendRobotMessageAsync` 签名同步改为 3 参（`(userIds, content, title)`），`Calls` 记录元组追加 Title。

- [ ] **Step 2: 跑测试确认失败**（前置：QQCPA.exe 不在运行）

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~DingTalkNotifyServiceTests"`
Expected: 编译失败（`BuildTextMessage` 无 4 参重载 / `ProjectNameMarkdown` 不存在）。

- [ ] **Step 3: 实现（`DingTalkNotifyService.cs` + `DingTalkClientService.cs` + `App.config`）**

- `BuildProjectUrl`：baseUrl `IsNullOrWhiteSpace` → null；否则 `baseUrl.Trim().TrimEnd('/') + "/projects/" + projectId`。
- `EscapeMarkdownLinkText`：对 `\`、`[`、`]` 前插 `\`。
- `ProjectNameMarkdown(projectName, url)`：url 为 null → 原文 projectName；否则 `$"[{EscapeMarkdownLinkText(projectName)}]({url})"`。
- 三个 Build*：`【QQCPA·{ProjectNameMarkdown(projectName, projectUrl)}】…` 其余拼接不动。
- `BuildTitle` → `$"QQCPA·{projectName}"`。
- ctor 追加 `string? serverPublicUrl = null` 存字段；`Create()` 读 `ConfigurationManager.AppSettings["ServerPublicUrl"]`（空白当 null）。
- `NotifyCoreAsync`：`buildMessage` 委托签名改为接收 `projectUrl`；`var projectUrl = BuildProjectUrl(projectId, _serverPublicUrl);` `title = BuildTitle(projectName);` 发送调用改 3 参。三个 Notify* 的 lambda 相应改。
- `IDingTalkClient.SendRobotMessageAsync(IReadOnlyList<string> userIds, string content, string? title)`（无默认值，逼所有实现/伪类同步）；`DingTalkClientService` 的 POST body 序列化追加 `title = title ?? ""`。
- `App.config` `<appSettings>` 追加：`<add key="ServerPublicUrl" value="https://d52cfc4844634e23bafb980c3e47c1e9.hn.takin.cc"/>`（隧道重建后需同步改，写进代码注释或配置旁注释一行）。

- [ ] **Step 4: 跑测试确认通过**

Run: `dotnet test QQCPA.UITests --filter "FullyQualifiedName~DingTalkNotifyServiceTests"`
Expected: 全部 PASS（含 TC-DTN-01~11 旧断言，projectUrl=null 走纯文本分支）。

- [ ] **Step 5: Commit**

```bash
git add QQCPA/Services/DingTalkNotifyService.cs QQCPA/Services/DingTalkClientService.cs QQCPA/App.config QQCPA.UITests/DingTalkNotifyServiceTests.cs
git commit -m "feat: 机器人提醒项目名生成 markdown 超链接与 title（WPF 侧）

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

### Task 2: FileServer 换 sampleMarkdown

**Files:**
- Modify: `QQCPA.FileServer\DingTalkApi.cs`（`DingTalkRobotSendRequest` 加 `Title`；`SendRobotAsync` 改 msgKey/msgParam）
- Modify: `QQCPA.FileServer\Program.cs:105-116`（透传 `req.Title`）

**Interfaces:**
- Consumes: Task 1 的请求契约 `{userIds, content, title}`。
- Produces: POST `/api/dingtalk/robot/send` body `{"userIds":[],"content":"","title":""}` → 钉钉 `oToMessages/batchSend` `msgKey="sampleMarkdown"`、`msgParam={"title":"…","text":"…"}`。

- [ ] **Step 1: 改 `DingTalkRobotSendRequest` 与 `SendRobotAsync`**

- `record DingTalkRobotSendRequest(IReadOnlyList<string>? UserIds, string? Content, string? Title);`
- `SendRobotAsync(IReadOnlyList<string> userIds, string content, string? title)`：
  - `title` 空白回退：`content` 前 30 字（`content.Length > 30 ? content[..30] : content`），仍空则 `"QQCPA 提醒"`；
  - `msgParam = JsonSerializer.Serialize(new { title = effectiveTitle, text = content ?? "" }, JsonOpts);`
  - `body` 的 `msgKey` 由 `"sampleText"` 改 `"sampleMarkdown"`；其余（robotCode/userIds/请求头/错误语义）不动。
  - XML 注释同步：方法注释里的「sampleText」改为「sampleMarkdown」，并注明 title 的回退规则。
- `Program.cs` 端点：`dingTalk.SendRobotAsync(req.UserIds ?? Array.Empty<string>(), req.Content ?? "", req.Title)`。

无自动化测试（FileServer 无测试项目，spec 非目标明确）；正确性由 Task 4 E2E 兜底。

- [ ] **Step 2: 构建（前置：FileServer 不在运行，否则构建失败）**

Run: `dotnet build QQCPA.FileServer`
Expected: 0 errors。

- [ ] **Step 3: Commit**

```bash
git add QQCPA.FileServer/DingTalkApi.cs QQCPA.FileServer/Program.cs
git commit -m "feat: 机器人发送改 sampleMarkdown（title+text），接收项目链接消息

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

### Task 3: QQCPA.Server 登录链路保留 returnUrl

**Files:**
- Create: `QQCPA.Server\Services\Auth\LocalRedirect.cs`
- Modify: `QQCPA.Server\Components\Pages\Login.razor`
- Modify: `QQCPA.Server\Controllers\AuthController.cs`
- Test: `QQCPA.Server.Tests\Services\LocalRedirectTests.cs`

**Interfaces:**
- Produces: `static class LocalRedirect { public static string Sanitize(string? url); }` —— 只接受本地相对路径：非空、以 `/` 开头、不以 `//` 或 `/\` 开头、不含反斜杠与协议冒号、长度 ≤ 2048；否则返回 `"/"`。
- Consumes: cookie 认证未登录重定向到 `/login?ReturnUrl=%2Fprojects%2F390`（框架默认行为，已存在）。

- [ ] **Step 1: 写失败测试**

```csharp
public class LocalRedirectTests
{
    [Theory]
    [InlineData("/projects/390", "/projects/390")]
    [InlineData(null, "/")]
    [InlineData("", "/")]
    [InlineData("http://evil.com/x", "/")]   // 外站绝对地址
    [InlineData("//evil.com", "/")]          // 协议相对
    [InlineData("/\\evil", "/")]             // 反斜杠绕径
    [InlineData("https://x", "/")]
    public void Sanitize_AcceptsOnlyLocalPaths(string? input, string expected)
        => Assert.Equal(expected, LocalRedirect.Sanitize(input));
}
```

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.Server.Tests --filter "FullyQualifiedName~LocalRedirectTests"`
Expected: 编译失败（LocalRedirect 不存在）。

- [ ] **Step 3: 实现**

- `LocalRedirect.Sanitize` 按 Interfaces 的规则实现。
- `Login.razor`：`@code` 加 `[SupplyParameterFromQuery(Name = "ReturnUrl")] public string? ReturnUrl { get; set; }`；form 内加 `<input type="hidden" name="returnUrl" value="@ReturnUrl" />`。
- `AuthController.DingTalk`：`([FromForm] string? code, [FromForm] string? returnUrl)`；三处错误重定向的 `/login?error=…` 追加 `&returnUrl=`（Uri.EscapeDataString(LocalRedirect.Sanitize(returnUrl))），成功 `Redirect(LocalRedirect.Sanitize(returnUrl))`；未绑定跳 `/bind` 时把 returnUrl 并入 `BindUrl` 查询串。
- `AuthController.Bind`：`([FromForm] string? bindToken, [FromForm] string? loginName, [FromForm] string? password, [FromForm] string? returnUrl)`；`BindUrl` 重载带 returnUrl；绑定+登录成功 `Redirect(LocalRedirect.Sanitize(returnUrl))`。
- `dev-login` 不动。

- [ ] **Step 4: 跑测试确认通过**

Run: `dotnet test QQCPA.Server.Tests --filter "FullyQualifiedName~LocalRedirectTests"`
Expected: PASS。

- [ ] **Step 5: Commit**

```bash
git add QQCPA.Server/Services/Auth/LocalRedirect.cs QQCPA.Server/Components/Pages/Login.razor QQCPA.Server/Controllers/AuthController.cs QQCPA.Server.Tests/Services/LocalRedirectTests.cs
git commit -m "feat: 登录链路携带 returnUrl，深链登录后落回原项目页

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```

### Task 4: E2E 验证 + 收尾

**Files:**
- Modify: `docs\superpowers\specs\2026-11-30-dingtalk-project-link-design.md`（追加验证结果）

**Interfaces:** Consumes Task 1–3 全部产出。

- [ ] **Step 1: 本机 E2E（顺序不能倒）**

1. 确认 ZeroNews 客户端在跑（公网地址生效）；
2. 启动 FileServer（5000）；启动 QQCPA.Server（5002，Development + DevAuth 按现状）；
3. 跑 WPF QQCPA.exe，登录 liujw，打开任一项目「群聊」发一条消息；
4. 手机钉钉查收：项目名显示为可点链接，点击 → 未登录时走免登/绑定 → **落回该项目详情页**（Task 3 的验证点）；已登录时直达；
5. App.config 把 `ServerPublicUrl` 置空重发一条 → 收到的是现行纯文本格式、发送无异常（退化路径）。

- [ ] **Step 2: 记录结果到设计文档「验证」节**，发现的问题回修。

- [ ] **Step 3: 更新记忆** `dingtalk-robot-integration-facts`：追加 sampleMarkdown 事实（msgParam {"title","text"}、链接语法、WPF App.config ServerPublicUrl 键、隧道重建需同步改）。

- [ ] **Step 4: Commit**

```bash
git add docs/superpowers/specs/2026-11-30-dingtalk-project-link-design.md docs/superpowers/plans/2026-11-30-dingtalk-project-link.md
git commit -m "docs: 钉钉项目链接 E2E 验证结果

Co-Authored-By: Claude Code <noreply@anthropic.com>"
```
