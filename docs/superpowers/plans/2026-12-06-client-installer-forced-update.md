# QQCPA 客户端安装包与强制自动更新 + 服务器部署 实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把 QQCPA WPF 客户端打成 Velopack 一键安装包并实现启动时强制自动更新，同时把 SQL TCP/FileServer/QQCPA.Server/更新源全部部署到 152.136.255.177。

**Architecture:** 客户端加 Velopack 引导（自定义 Main + 启动时 UpdateManager 检查，新版本弹无跳过的强制更新窗，下载后应用并重启）；服务器上 SQL Server 开 TCP/IP、IIS 静态目录做更新分发源、FileServer 与 QQCPA.Server 改造为 Windows 服务自包含部署；打包/部署全部脚本化（Posh-SSH 通道）。

**Tech Stack:** .NET 9 WPF（DevExpress 26.1.4）/ .NET 9 & 10 ASP.NET Core、Velopack（NuGet + `vpk` 全局工具）、Posh-SSH 4.0.0、IIS、SQL Server 2025（MSSQL17.MSSQLSERVER）。

**Spec:** `docs/superpowers/specs/2026-12-06-client-installer-forced-update-design.md`（设计已含用户 5 项确认；执行者需先读它）。

## Global Constraints

- DevExpress 26.1.4 精确钉版，任何任务不得改版本（漂移=DX1000 试用弹窗卡死，memory 教训）。
- 仓库内任何脚本/文件**不得硬编码 SSH 密码或 sa 密码**（App.Release.config 的 sa 连接串除外——那是设计要求的交付内容）。凭据一律从参数/环境变量获得。
- PowerShell 脚本必须**纯 ASCII 或 UTF-8 带 BOM**（无 BOM 会被 PowerShell 5.1 按 GBK 解码，中文行静默吞掉下一行，memory 教训）。
- 开发用 `QQCPA\App.config`（localhost 值）任何任务不得改动；生产值只进 `App.Release.config`。
- publish 一律**单项目**（非整解决方案）；发布 QQCPA.FileServer / QQCPA 前先确认本机没有这两个进程在跑（运行时锁 exe，memory 教训）。
- 服务器远程命令一律经 `powershell -EncodedCommand`（base64）下发，避免 GBK/引号剥离问题。
- Velopack NuGet 包与 `vpk` 工具版本保持一致（`dotnet tool list -g` 核对）。
- 提交信息结尾：`Co-Authored-By: Claude Code <noreply@anthropic.com>`。

## Review Focus

1. **打包覆盖错文件**（publish 产物是 `QQCPA.dll.config`，不是 `App.config`）→ Task 10 的验证步骤 pin 了产物内连接串必须含 `152.136.255.177`。
2. **更新检查网络失败必须放行**（fail-open，不能把客户端锁死在启动）→ `CheckAsync` 异常路径实现 `CheckFailed` + Task 11 Step 3.5 断网 E2E 实测（断网启动不弹窗、直接进登录）。
3. **强制窗不可被 Alt+F4/关闭按钮跳过** → Task 11 E2E 实测步骤明确"尝试关窗仍停留"。
4. **H5 下载链接 localhost 泄漏**（生产用户浏览器下载指向自己机器）→ Task 1 单测覆盖 PublicBaseUrl 优先与回退。
5. **VS 直跑（IsInstalled=false）不做更新检查**（否则开发启动弹窗死循环）→ Task 8 单测 `Decide(isInstalled:false, hasNewVersion:true) → CheckSkipped`。
6. **断网首启**（feed 不可达）→ Task 8 的 CheckFailed 放行 + Task 11 手工断测步骤。

---

### Task 1: QQCPA.Server 下载链接公网化（FileServer:PublicBaseUrl）

**Files:**
- Modify: `QQCPA.Server/Features/UC013_ProjectChat/ChatFileProxyService.cs:20-25,63-65`
- Modify: `QQCPA.Server/appsettings.json`（FileServer 节点加 PublicBaseUrl）
- Create: `QQCPA.Server.Tests/Features/UC013_ProjectChat/ChatFileProxyServiceTests.cs`

**Interfaces:**
- Consumes: `FileServerBridge(IConfiguration, ChatEventBus, ILogger<FileServerBridge>)`（现有）。
- Produces: `ChatFileProxyService(FileServerBridge bridge, IConfiguration configuration, ILogger<ChatFileProxyService> logger)`；`BuildDownloadUrl(int projectId, string relativePath)` 行为改为：优先 `FileServer:PublicBaseUrl`（TrimEnd('/')），未配置时回退 `_bridge.BaseUrl`。

- [ ] **Step 1: 写失败测试**

```csharp
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using QQCPA.Server.Features.UC013_ProjectChat;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC013_ProjectChat;

public class ChatFileProxyServiceTests
{
    private static FileServerBridge MakeBridge(string baseUrl)
        => new(new ConfigurationBuilder().AddInMemoryCollection(
               new Dictionary<string, string?> { ["FileServer:BaseUrl"] = baseUrl })!.Build(),
               new ChatEventBus(), NullLogger<FileServerBridge>.Instance);

    [Theory]
    [InlineData("http://152.136.255.177:5000", "http://internal:5000",
        "http://152.136.255.177:5000/api/chat/files/3/a.pdf")]
    [InlineData("http://152.136.255.177:5000/", "http://internal:5000",
        "http://152.136.255.177:5000/api/chat/files/3/a.pdf")]          // 尾斜杠要裁掉
    [InlineData(null, "http://internal:5000",
        "http://internal:5000/api/chat/files/3/a.pdf")]                  // 未配置回退 BaseUrl
    public void BuildDownloadUrl_UsesPublicBaseUrlFirst(string? pub, string bridgeBase, string expected)
    {
        var cfg = new Dictionary<string, string?> { ["FileServer:BaseUrl"] = bridgeBase };
        if (pub is not null) cfg["FileServer:PublicBaseUrl"] = pub;
        var proxy = new ChatFileProxyService(MakeBridge(bridgeBase),
            new ConfigurationBuilder().AddInMemoryCollection(cfg)!.Build(),
            NullLogger<ChatFileProxyService>.Instance);
        Assert.Equal(expected, proxy.BuildDownloadUrl(3, "a.pdf"));
    }
}
```

（若 `FileServerBridge` 构造函数依赖导致测试无法实例化，允许在测试里换用最小替身：把 `BuildDownloadUrl` 的公网基址逻辑抽到可注入点即可，不许改生产语义。）

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet test QQCPA.Server.Tests --filter ChatFileProxyServiceTests`
Expected: 编译失败（构造函数无 IConfiguration 参数）。

- [ ] **Step 3: 实现**

`ChatFileProxyService` 构造函数加 `IConfiguration configuration` 参数（DI 自动满足），存 `_publicBaseUrl = (configuration["FileServer:PublicBaseUrl"] ?? bridge.BaseUrl).TrimEnd('/')`；`BuildDownloadUrl` 改用 `_publicBaseUrl`。上传协议各端点继续用 `_bridge.BaseUrl`（内部走 localhost，设计 §6.2）。`appsettings.json` 的 `FileServer` 节点加 `"PublicBaseUrl": "http://localhost:5000"`（开发默认与 BaseUrl 相同）。

- [ ] **Step 4: 跑测试通过**

Run: `dotnet test QQCPA.Server.Tests --filter ChatFileProxyServiceTests`
Expected: PASS（3 条）。

- [ ] **Step 5: 全量服务端测试不回归**

Run: `dotnet test QQCPA.Server.Tests`
Expected: 无新增失败（基线 6 个失败内，见 memory「钉 26.1.4 后降到 6」）。

- [ ] **Step 6: Commit** `fix: H5 聊天文件下载链接改用 FileServer:PublicBaseUrl（生产指向公网 5000）`

---

### Task 2: FileServer / QQCPA.Server Windows 服务化

**Files:**
- Modify: `QQCPA.FileServer/QQCPA.FileServer.csproj`（加包）
- Modify: `QQCPA.FileServer/Program.cs:7` 后（`var builder =` 之后加一行）
- Modify: `QQCPA.Server/QQCPA.Server.csproj`（加包）
- Modify: `QQCPA.Server/Program.cs:8` 后
- Create: `QQCPA.Server/appsettings.Production.json`

**Interfaces:**
- Produces: 两程序以 Windows 服务运行的能力（`builder.Host.UseWindowsService()`）；QQCPA.Server 生产监听 `http://0.0.0.0:5002`。

- [ ] **Step 1: 两个项目各加包引用**

`Microsoft.Extensions.Hosting.WindowsServices`（net9 项目 9.0.*；net10 项目 10.0.*）。

- [ ] **Step 2: 两处各加一行**

`var builder = WebApplication.CreateBuilder(args);` 之后：
```csharp
builder.Host.UseWindowsService();   // 服务器上以 Windows 服务宿主；本地交互运行无影响
```

- [ ] **Step 3: 新建 `QQCPA.Server/appsettings.Production.json`**

```json
{ "Urls": "http://0.0.0.0:5002" }
```
（本地开发不受影响：dev 环境 Production 文件不加载。）

- [ ] **Step 4: 构建验证两项目**

Run: `dotnet build QQCPA.FileServer && dotnet build QQCPA.Server`
Expected: 0 错误。（本机两个服务若在跑，先停。）

- [ ] **Step 5: 本地交互运行回归**（各 `dotnet run` 一次，FileServer 5000 / Server 5002 正常起）后停掉。

- [ ] **Step 6: Commit** `feat: FileServer/QQCPA.Server 支持 Windows 服务宿主，Server 生产监听 5002`

---

### Task 3: tools/ssh-lib.ps1 共享 SSH 工具库

**Files:**
- Create: `tools/ssh-lib.ps1`（纯 ASCII：函数名/消息全英文）

**Interfaces:**
- Produces（后续所有服务器脚本 dot-source 它）：
  - `New-QQCPASession [-ComputerName 152.136.255.177] [-User Administrator] [-Password <string>]` → 返回 Posh-SSH `SSHSession`。密码取参 → 环境变量 `QQCPA_SSH_PW` → 都没有则 `Read-Host -AsSecureString`。**不写入任何密码默认值**。
  - `Invoke-RemoteCommand $session $label $psScript`（把 PowerShell 脚本文本 base64 编码后 `powershell -NoProfile -EncodedCommand` 下发，回显 Output/Error）。
  - `Send-Directory $session $localDir $remoteDir`：本地 `Compress-Archive`（排除 pdb）→ `Set-SCPItem -ComputerName <session.Connection Host> …`（用同账号建 SCP 连接，传 zip）→ 远程 `Expand-Archive -Force` 到 `$remoteDir` → 删 zip。
  - `$QQCPA_SERVER = '152.136.255.177'` 常量。

- [ ] **Step 1: 写库文件**（含 SYNOPSIS 注释头）。

- [ ] **Step 2: 冒烟验证**

Run: `powershell -NoProfile -Command ". 'tools/ssh-lib.ps1'; $s = New-QQCPASession; Invoke-RemoteCommand $s 'SMOKE' 'hostname'; Remove-SSHSession $s"`
Expected: 输出服务器主机名（执行时通过参数或环境变量传密码）。

- [ ] **Step 3: Commit** `feat: tools/ssh-lib.ps1 共享 SSH 部署工具库（凭据参数化）`

---

### Task 4: server-prepare.ps1 —— SQL TCP 启用、防火墙、IIS 更新源

**Files:**
- Create: `tools/server-prepare.ps1`（纯 ASCII；dot-source ssh-lib）

**Interfaces:**
- Produces: 服务器上 1433 对外监听；`C:\inetpub\qqcpa-releases` 挂到 IIS `http://152.136.255.177/qqcpa-releases/`；Windows 防火墙入站规则 TCP 1433/5000/5002。

- [ ] **Step 1: 写脚本**，按序做五件事（全部 `Invoke-RemoteCommand` 下发）：
  1. 注册表启用 SQL TCP：`HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\MSSQL17.MSSQLSERVER\MSSQLServer\SuperSocketNetLib\Tcp` 设 `Enabled=1`；其 `IPAll` 子键 `TcpPort='1433'`、`TcpDynamicPorts=''`。
  2. `Restart-Service MSSQLSERVER -Force`。
  3. `netsh advfirewall firewall add rule name="QQCPA SQL" dir=in action=allow protocol=TCP localport=1433`（5000、5002 同法，各一条规则）。
  4. `New-Item C:\inetpub\qqcpa-releases`；`appcmd add vdir /site.name:"Default Web Site" /path:/qqcpa-releases /physicalPath:C:\inetpub\qqcpa-releases`；`appcmd set config /section:staticContent /+"[fileExtension='.nupkg',mimeType='application/octet-stream']"`；`.json` 若 404 再同样补 `application/json`。
  5. 回读验证：`netstat -ano | findstr :1433` 有 LISTENING；`appcmd list vdir`。
  注意 appcmd 路径 `C:\Windows\System32\inetsrv\appcmd.exe`，在 base64 脚本里用全路径。

- [ ] **Step 2: 执行**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools/server-prepare.ps1`
Expected: 脚本回读输出 `0.0.0.0:1433 LISTENING`、vdir 列表含 qqcpa-releases。

- [ ] **Step 3: 从开发机外部验证 1433**

Run: `sqlcmd -S 152.136.255.177,1433 -U sa -P <密码> -C -Q "SELECT @@VERSION" -W`
Expected: 版本行返回。（密码为设计文档记录的 sa 口令，命令行传入，不写进文件。）

- [ ] **Step 4: 验证 feed URL 可达**

Run: `curl -s -o /dev/null -w "%{http_code}" http://152.136.255.177/qqcpa-releases/releases.win.json`
Expected: `404`（空目录正常，目录已挂上、IIS 能路由；上传后变 200）。

- [ ] **Step 5: Commit** `feat: 服务器准备脚本——SQL TCP 启用/防火墙放行/IIS 更新源（已对 152.136.255.177 执行）`

---

### Task 5: deploy-fileserver.ps1 —— FileServer 上服务器（Windows 服务）

**Files:**
- Create: `tools/deploy-fileserver.ps1`（纯 ASCII）

**Interfaces:**
- Consumes: `tools/ssh-lib.ps1`。
- Produces: 服务器 `C:\QQCPA\FileServer\QQCPA.FileServer.exe` 以服务 `QQCPAFileServer` 运行，监听 0.0.0.0:5000；更新重跑=覆盖重启。

- [ ] **Step 1: 写脚本**：
  1. 确认本机 FileServer 进程已停，然后 `dotnet publish QQCPA.FileServer -c Release -r win-x64 --self-contained -o artifacts/fileserver`。
  2. 复制 `QQCPA.FileServer/appsettings.local.json` 到 publish 目录（gitignored 密钥随发布走，服务器缺它启动会抛错）。
  3. `Send-Directory` 上传到 `C:\QQCPA\FileServer`。
  4. `Invoke-RemoteCommand`：若服务已存在先 `sc.exe stop/delete`；`sc.exe create QQCPAFileServer binPath= "C:\QQCPA\FileServer\QQCPA.FileServer.exe" start= auto`；`sc.exe failure QQCPAFileServer reset= 86400 actions= restart/60000/restart/60000/restart/60000`；`sc.exe start QQCPAFileServer`；`Get-Service QQCPAFileServer` 状态回读。

- [ ] **Step 2: 执行 + 健康验证**

Run: `powershell … tools/deploy-fileserver.ps1` 然后从开发机：
`curl -s http://152.136.255.177:5000/healthz`
Expected: `{"status":"ok"}`；`Test-NetConnection 152.136.255.177 -Port 5000` True。

- [ ] **Step 3: 服务器重启自愈验证（一次性抽查）**：远程 `Restart-Computer` → 等 2 分钟 → 再次 curl healthz ok（服务 auto 启动）。**做之前知会用户**服务器会重启。

- [ ] **Step 4: Commit** `feat: FileServer 部署脚本（自包含 Windows 服务，已上线 152.136.255.177:5000）`

---

### Task 6: deploy-server.ps1 —— QQCPA.Server 上服务器（Windows 服务）

**Files:**
- Create: `tools/deploy-server.ps1`（纯 ASCII）

**Interfaces:**
- Consumes: `tools/ssh-lib.ps1`；Task 2 的 Production Urls 配置。
- Produces: 服务器 `C:\QQCPA\Server\QQCPA.Server.exe` 服务 `QQCPAServer`，公网 H5 入口 `http://152.136.255.177:5002`。

- [ ] **Step 1: 写脚本**：同 Task 5 模式（publish 自包含 → 带 `appsettings.local.json` → Send-Directory 到 `C:\QQCPA\Server` → sc create `QQCPAServer`/failure/start/回读）。服务器上的 `appsettings.local.json` 里 `App:PublicBaseUrl` 改为 `http://152.136.255.177:5002`（其余密钥原样）。

- [ ] **Step 2: 执行 + 页面验证**

Run: 脚本后 `curl -s -o /dev/null -w "%{http_code}" http://152.136.255.177:5002/` 与 `/login`
Expected: 200 或 302→200；页面 HTML 含登录表单字样。H5 群聊页下载链接抽查含 `152.136.255.177:5000`（PublicBaseUrl 生效）。

- [ ] **Step 3: Commit** `feat: QQCPA.Server 部署脚本（自包含 Windows 服务 :5002，公网基址已配）`

---

### Task 7: 客户端 Velopack 引导接线

**Files:**
- Modify: `QQCPA/QQCPA.csproj`
- Modify: `QQCPA/App.xaml.cs:20-30`

**Interfaces:**
- Produces: 自定义入口 `App.Main(string[] args)`（STAThread，先 `VelopackApp.Build().Run()` 再启动 Application）；csproj 含 `<Version>1.0.0</Version>`、`<StartupObject>QQCPA.App</StartupObject>`、`ApplicationDefinition Remove App.xaml` + `<Page Include="App.xaml"/>`、Velopack 包引用（版本与 vpk 工具一致）。

- [ ] **Step 1: csproj 四处改动**（`<ItemGroup>`/`<PropertyGroup>` 见设计 §5.1 原文，照抄 Velopack 官方 WPF 接线）+ `dotnet tool install -g vpk`（已装则 `dotnet tool list -g` 核对版本一致）。

- [ ] **Step 2: App.xaml.cs 加 Main**（`OnStartup` 保持不动）：

```csharp
[STAThread]
private static void Main(string[] args)
{
    VelopackApp.Build().Run();
    App app = new();
    app.InitializeComponent();
    app.Run();
}
```

- [ ] **Step 3: 构建并本地跑**

Run: `dotnet build QQCPA` → 启动 `QQCPA\bin\Debug\net9.0-windows\QQCPA.exe`
Expected: LoginWindow 正常出现（Velopack 引导在未安装环境是无操作）。

- [ ] **Step 4: Commit** `feat: 客户端接入 Velopack 引导（自定义 Main + Version 1.0.0）`

---

### Task 8: UpdateChecker 决策逻辑 + 客户端测试项目（TDD）

**Files:**
- Create: `QQCPA/Services/UpdateChecker.cs`
- Create: `QQCPA.ClientTests/QQCPA.ClientTests.csproj` + `UpdateCheckerTests.cs`（加进 QQCPA.sln）

**Interfaces:**
- Produces:
  - `enum UpdateCheckKind { CheckSkipped, NoUpdate, UpdateRequired, CheckFailed }`
  - `record UpdateCheckOutcome(UpdateCheckKind Kind, VelopackAsset? Target = null, string? Error = null)`
  - `static class UpdateChecker { const string ProdFeedUrl = "http://152.136.255.177/qqcpa-releases/"; string ResolveFeedUrl(string? configured); UpdateCheckKind Decide(bool isInstalled, bool hasNewVersion); Task<UpdateCheckOutcome> CheckAsync(TimeSpan? timeout = null); }`
  - 语义：`Decide(false,*) → CheckSkipped`；`Decide(true,false) → NoUpdate`；`Decide(true,true) → UpdateRequired`。`CheckAsync`：读 `AppSettings["Update:FeedUrl"]` → `ResolveFeedUrl` → `new UpdateManager(url)` → `!IsInstalled → CheckSkipped` → 带 `CancellationTokenSource(timeout 默认 15s)` 的 `CheckForUpdatesAsync()` → `Decide(true, result != null)` 包 `Target`；任何异常 → `CheckFailed`（fail-open，见 Review Focus #2/#5）。

- [ ] **Step 1: 建测试项目**（`net9.0-windows`、xunit 2.9.3、ProjectReference 到 `..\QQCPA\QQCPA.csproj`、`<Nullable>disable</Nullable>` 对齐主项目）。

- [ ] **Step 2: 写失败测试**

```csharp
public class UpdateCheckerTests
{
    [Theory]
    [InlineData(null, UpdateChecker.ProdFeedUrl)]
    [InlineData("",  UpdateChecker.ProdFeedUrl)]
    [InlineData("  ", UpdateChecker.ProdFeedUrl)]
    [InlineData(" http://alt/feed ", "http://alt/feed")]
    public void ResolveFeedUrl_FallsBackToProd_WhenUnset(string? cfg, string expected)
        => Assert.Equal(expected, UpdateChecker.ResolveFeedUrl(cfg));

    [Theory]
    [InlineData(false, true,  UpdateCheckKind.CheckSkipped)]   // VS 直跑：不检查
    [InlineData(true,  false, UpdateCheckKind.NoUpdate)]
    [InlineData(true,  true,  UpdateCheckKind.UpdateRequired)]
    [InlineData(false, false, UpdateCheckKind.CheckSkipped)]
    public void Decide_Policy(bool isInstalled, bool hasNew, UpdateCheckKind expected)
        => Assert.Equal(expected, UpdateChecker.Decide(isInstalled, hasNew));
}
```

- [ ] **Step 3: 跑测试确认失败**（类型不存在）→ **Step 4: 实现**（纯函数 + `CheckAsync` 胶水；`ConfigurationManager.AppSettings["Update:FeedUrl"]`）→ **Step 5: `dotnet test QQCPA.ClientTests` PASS**。

- [ ] **Step 6: Commit** `feat: UpdateChecker——feed 解析与强制更新决策（fail-open）+ 客户端测试项目`

---

### Task 9: ForcedUpdateWindow + 启动集成

**Files:**
- Create: `QQCPA/Windows/ForcedUpdateWindow.xaml` + `.cs`
- Modify: `QQCPA/App.xaml.cs`（OnStartup）

**Interfaces:**
- Consumes: Task 8 的 `UpdateCheckOutcome`/`UpdateChecker`。
- Produces: `ForcedUpdateWindow(VelopackAsset target)`——构造 `new UpdateManager(UpdateChecker.ResolveFeedUrl(ConfigurationManager.AppSettings["Update:FeedUrl"]))`；`Loaded` 自动 `DownloadUpdatesAsync(target, progress)`（进度映射到 ProgressBar + 状态文本）；完成即 `ApplyUpdatesAndRestart(target)`；异常显示「下载失败」+「重试」按钮重跑下载；`Closing` 事件 `e.Cancel = true`（除已完成场景）——**无任何跳过路径**（Review Focus #3）。XAML：普通 Window，标题「QQCPA 更新」，TextBlock 版本号+更新说明、ProgressBar、状态行、重试 Button（默认隐藏）。

- [ ] **Step 1: 写窗口（XAML + code-behind）**，App.OnStartup 改为：

```csharp
protected override async void OnStartup(StartupEventArgs e)
{
    base.OnStartup(e);
    ApplicationThemeHelper.ApplicationThemeName = Theme.Office2019ColorfulName;
    InitializeConfigs();
    var outcome = await UpdateChecker.CheckAsync();   // CheckSkipped/NoUpdate/CheckFailed 都放行
    if (outcome.Kind == UpdateCheckKind.UpdateRequired)
    {
        new ForcedUpdateWindow(outcome.Target!).ShowDialog();
        Shutdown();
        return;
    }
    new LoginWindow().Show();
}
```

- [ ] **Step 2: 构建验证** `dotnet build QQCPA` → 本地跑 exe：LoginWindow 直接出现（开发 IsInstalled=false 跳过检查）。

- [ ] **Step 3: Commit** `feat: 强制更新窗与启动时更新检查集成（无跳过、失败放行）`

---

### Task 10: App.Release.config + pack-client.ps1 + 首装实测

**Files:**
- Create: `QQCPA/App.Release.config`
- Create: `tools/pack-client.ps1`

**Interfaces:**
- Produces: `artifacts/releases/`（Setup.exe、`QQCPA-{ver}-win-full.nupkg`、增量包、releases.win.json）；`artifacts/client-publish/` 中间产物。脚本从 `QQCPA/QQCPA.csproj` 的 `<Version>` 正则读版本号。

- [ ] **Step 1: 写 App.Release.config**（完整复制 dev App.config 的结构，仅改四值，见设计 §5.4 表格：SageLightDb→152.136.255.177,1433 / ChatServerUrl→`http://152.136.255.177:5000` / ServerPublicUrl→`http://152.136.255.177:5002` / 新增 `Update:FeedUrl`=`http://152.136.255.177/qqcpa-releases/`；FtpHost 等死配置原样保留）。

- [ ] **Step 2: 写 pack-client.ps1**（纯 ASCII）：
  1. `dotnet publish QQCPA -c Release -r win-x64 --self-contained -o artifacts/client-publish`
  2. `Copy-Item QQCPA/App.Release.config artifacts/client-publish/QQCPA.dll.config -Force`（**目标必须是 dll.config**，Review Focus #1）
  3. `vpk pack --packId QQCPA --packVersion <csproj版本> --packDir artifacts/client-publish --mainExe QQCPA.exe --packTitle "QQCPA" --outputDir artifacts/releases`
  4. 完成后打印产物清单。

- [ ] **Step 3: 执行打包**（先确认本机 QQCPA.exe 没在跑）

Run: `powershell … tools/pack-client.ps1`
Expected: `artifacts/releases/` 出现 Setup.exe 与 `releases.win.json`。

- [ ] **Step 4: 产物内配置断言**

Run: `grep -c "152.136.255.177" artifacts/client-publish/QQCPA.dll.config`
Expected: ≥3（连接串+两个 URL+feed 都在；若 0 说明覆盖失败，停止）。

- [ ] **Step 5: 开发机首装实测**：双击 `Setup.exe`（SmartScreen → 更多信息 → 仍要运行）→ 安装到 `%LocalAppData%\QQCPA` → 启动 → 用测试账号 liujw/961217 登录成功（此时服务器 1433/5000 已就绪，Task 4/5）→ 装完卸载测试放 Task 11 后。

- [ ] **Step 6: Commit** `feat: 客户端生产配置与 Velopack 打包脚本（Setup.exe 产物验证）`

---

### Task 11: upload-releases.ps1 + 强制更新回路实测（1.0.0→1.0.1）

**Files:**
- Create: `tools/upload-releases.ps1`

**Interfaces:**
- Consumes: `tools/ssh-lib.ps1`、Task 10 产物。
- Produces: `artifacts/releases/*` 全部上传到 `C:\inetpub\qqcpa-releases`；远端按文件名版本号只保留最近 3 个版本的 `.nupkg`（`releases.win.json`、Setup.exe 不删）。

- [ ] **Step 1: 写脚本**：`Send-Directory artifacts/releases → C:\inetpub\qqcpa-releases`（合并覆盖）→ 远端清理旧 nupkg → `curl` 回读 `http://152.136.255.177/qqcpa-releases/releases.win.json` 应 200。

- [ ] **Step 2: 首个 feed 上线**：执行脚本 → curl 返回 JSON 含 `"1.0.0"`。

- [ ] **Step 3: 强制更新回路**：
  1. 确认本机装的 QQCPA 是 1.0.0（安装目录 `QQCPA.exe` 产品版本）。
  2. 改 `QQCPA/QQCPA.csproj` `<Version>` → `1.0.1`，跑 `pack-client.ps1`（增量包生成）+ `upload-releases.ps1`。
  3. 启动已安装的 QQCPA → **强制更新窗出现**：显示 1.0.1、自动下载进度、自动重启 → 重启后版本 1.0.1。
  4. **关不掉验证**：更新窗上试 Alt+F4 / 点关闭——窗不关（Review Focus #3）。
  5. **断网验证**：断开外网后启动 → 不弹更新窗、直接进登录（登录自然失败提示）（Review Focus #6）——验证完恢复网络。
  6. （可选抽查）更新下载进度中断→重试按钮可用。

- [ ] **Step 4: 卸载干净验证**（设计 §8.6）：控制面板/WINDOWS 设置卸载 QQCPA → 安装目录 `%LocalAppData%\QQCPA` 与开始菜单快捷方式消失、无残留进程。

- [ ] **Step 5: Commit**（版本号保持 1.0.1）`feat: 更新包上传脚本（滚动保留 3 版）；强制更新回路 1.0.0→1.0.1 实测通过`

---

### Task 12: 交付说明文档

**Files:**
- Create: `docs/客户端发布与安装指南.md`

- [ ] **Step 1: 写文档**，四节：
  1. **新用户安装**：拿 `Setup.exe` 双击；SmartScreen「Windows 已保护你的电脑」→ 点**更多信息**→**仍要运行**（或先右键 exe→属性→勾「解除锁定」再运行则不弹）——用户答复确认过可接受。
  2. **发版流程**：改 csproj `<Version>` → `tools/pack-client.ps1` → `tools/upload-releases.ps1`；已装用户下次启动强制更新。
  3. **服务器运维**：服务 `QQCPAFileServer`/`QQCPAServer` 的启停命令、`appsettings.local.json` 密钥位置、SQL TCP 已启用说明。
  4. **钉钉后台步骤**（用户自己操作）：微应用首页地址/安全域名改 `http://152.136.255.177:5002` 并版本管理→发布。

- [ ] **Step 2: Commit** `docs: 客户端发布与安装指南（SmartScreen/发版/运维/钉钉后台）`

---

## 执行顺序与依赖

Task 1、2（代码）→ Task 3（SSH 库）→ Task 4（SQL TCP/防火墙/IIS——**Task 10 的登录实测依赖它**）→ Task 5 → Task 6 → Task 7、8、9（客户端代码，8 依赖 7 的 Velopack 包）→ Task 10（依赖 4/5）→ Task 11 → Task 12。Task 5 Step 3 重启服务器需先知会用户。
