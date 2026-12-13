# 2026-12-06 QQCPA 客户端安装包、强制自动更新与服务器部署 设计文档

## 1. 背景与意图

用户需求（2026-12-06 会话原意）：

1. 把 QQCPA WPF 客户端打成一个"双击即可自动安装"的可执行安装包（exe）；
2. 已安装用户启动客户端时，若服务器上存在新版本，**必须先强制更新**（不可跳过）才能进入登录；
3. QQCPA.Server 与 QQCPA.FileServer 一并部署到腾讯云轻量服务器 152.136.255.177（用户确认这两者"也要部署到该服务器"）。

**为什么**：系统已从老 SageLight 迁移到新 QQCPA（客户端 + H5 + 文件服务），需要把成果交付到用户桌面，并保证后续发版时全员及时升级。

## 2. 服务器实况（2026-12-06 已 SSH 实测）

| 项 | 实测状态 |
|---|---|
| 端口 80 | ✅ 公网可达，IIS Default Web Site（wwwroot 为空） |
| 端口 5000 / 1433 | ✅ 腾讯云防火墙已开放（用户已设置）；但服务器内 **无进程监听** |
| 端口 5002 | ❌ 腾讯云防火墙未开放（本设计需要它，见 §6） |
| SQL Server 2025（实例目录 MSSQL17.MSSQLSERVER） | ✅ 运行中，sa 可登录（sqlcmd -C），SageLightDB / OldSageLightDB 均在；❌ **TCP/IP 协议未启用**（注册表 `SuperSocketNetLib\Tcp` Enabled=0），故 1433 未监听。注册表键名已实测确认为 MSSQL17 |
| 服务器规格 | Windows Server 2025 Datacenter，2 vCPU，8GB RAM（空闲约 3GB），C 盘已用 22.6GB / 剩 57.3GB |
| 服务器 sagelightdb 数据 | 575 用户、68 表，`Sys_User` 最新记录停在 2026-11-17（早于今日 2026-12-06 约 3 周）——**是否权威生产数据待用户确认，见 §11** |
| QQCPA.Server / FileServer | ❌ **均未部署**（无进程、IIS 无应用） |
| SSH | ✅ Administrator 可登录（Posh-SSH 4.0.0 已装于本机，作为部署通道） |

## 3. 目标 / 非目标 / 反目标

**目标**
- 单文件 `Setup.exe`：双击一键安装（无向导，装到 `%LocalAppData%\QQCPA`——Velopack 默认路径，无需管理员权限；桌面/开始菜单快捷方式、卸载入口自动创建）。
- 启动时强制更新：本地版本 < feed 最新版本 → 弹强制更新窗（无跳过）→ 自动下载（含增量）→ 应用并自动重启。
- FileServer、QQCPA.Server 以 Windows 服务形式部署在 152.136.255.177，开机自启、崩溃自动重启。
- 更新包发布流程脚本化：改版本号 → 一键打包 → 一键上传到 IIS 静态目录。

**非目标**
- 老系统（OldSageLightApplication）的安装/更新。
- HTTPS 证书与域名的引入（服务器只有 IP）。
- 数据库结构变更（sagelightdb 已就绪）。

**反目标**
- 用户能跳过强制更新进入登录——不允许。
- 服务器程序依赖用户手动登录会话才能运行（不能是"开着 RDP 挂着的控制台"）。
- 打包/部署流程依赖手工点 UI、依赖开发机常驻进程（现有 ZeroNews 隧道模式即此类，本设计淘汰之）。

## 4. 方案选择（已定与备选）

### 4.1 安装 + 强制更新：Velopack（方案 A，用户已选）
- 备选 B：Inno Setup + 自写更新器——更新要 UAC、无增量、自写替换/重启逻辑坑多；C：MSIX——需代码签名证书，否决。
- Velopack 已核实的官方用法：`dotnet publish -c Release -r win-x64 -o publish` → `vpk pack --packId QQCPA --packVersion x.y.z --packDir publish --mainExe QQCPA.exe`；feed 为任意能静态伺服 `releases.win.json` + `.nupkg` 的 HTTP 端点（IIS 即可）；客户端 `UpdateManager(url)` → `CheckForUpdatesAsync()` → `DownloadUpdatesAsync()` → `ApplyUpdatesAndRestart()`。

### 4.2 服务器程序宿主：Windows 服务（我的判断，可否决）
- 备选：IIS 托管（需在服务器装 ASP.NET Core Hosting Bundle + ANCM；FileServer 进程内还内嵌 FTP:21 监听，与 IIS 进程模型别扭；Blazor 子应用还要 PathBase 改造）。
- Windows 服务方案：两程序各加一行 `builder.Host.UseWindowsService()`（加包 `Microsoft.Extensions.Hosting.WindowsServices`），自包含发布后 `sc create` 安装，本地开发完全不受影响。
- IIS 只做一件事：静态伺服更新包（纯静态，无需任何 ASP.NET 模块）。

### 4.3 H5 公网入口：直接 `http://152.136.255.177:5002`（我的判断，可否决）
- 备选：IIS ARR 反代 80→5002（要装 ARR 模块）；保留 ZeroNews 隧道（依赖开发机常驻，脆弱，淘汰）。
- 需要**用户在腾讯云再开放 5002**（一行操作，与已开的 5000/1433 同法）。
- 代码已兼容：`ForwardedHeaders` + `App:PublicBaseUrl` 配置为 `http://152.136.255.177:5002` 后直连无降级问题。

## 5. 客户端改造（QQCPA 项目）

### 5.1 csproj 变更
- `<Version>1.0.0</Version>`（版本唯一来源，vpk 与更新比对都以它为准）。
- Velopack NuGet 包。
- WPF 接线（Velopack 官方要求）：`App.xaml` 的 Build Action 从 ApplicationDefinition 改为 Page：
  ```xml
  <ItemGroup>
    <ApplicationDefinition Remove="App.xaml" />
    <Page Include="App.xaml" />
  </ItemGroup>
  <PropertyGroup><StartupObject>QQCPA.App</StartupObject></PropertyGroup>
  ```

### 5.2 App.xaml.cs：自定义 Main + 启动时更新检查
```csharp
[STAThread]
private static void Main(string[] args)
{
    VelopackApp.Build().Run();   // Velopack 引导（安装钩子/更新应用期间由它处理）
    App app = new();
    app.InitializeComponent();
    app.Run();
}
```
`OnStartup` 顺序改为：InitializeConfigs → **UpdateCheck（新）** → LoginWindow。

### 5.3 强制更新流程（UpdateService 新增）
```
启动
 ├─ UpdateManager.IsInstalled == false（VS 直跑/开发）→ 跳过检查，直接登录
 ├─ CheckForUpdatesAsync() 超时/网络失败 → 放行进登录（DB 在同一服务器，
 │   网络不通时登录自然失败；不额外拦死）
 ├─ 无新版本 → 进登录
 └─ 有新版本 → ForcedUpdateWindow（模态、无关闭钮、Closing 可取消）
      ├─ 文案：「发现新版本 x.y.z，必须更新后才能使用」+ 版本说明（Velopack notes，可选）
      ├─ 自动开始 DownloadUpdatesAsync（进度条 + 速度/大小）
      ├─ 下载完成 → 自动 ApplyUpdatesAndRestart()（应用并重启新版本）
      └─ 下载失败 → 「重试」按钮，仍不给跳过
```

### 5.4 生产配置：App.Release.config（新文件，git 跟踪）
开发 `App.config` 不动；打包脚本在 publish 后用 `App.Release.config` **覆盖产物中的 `QQCPA.dll.config`**（builder 检查已实测：publish 输出里运行时配置文件名是 `QQCPA.dll.config`，不叫 App.config——覆盖错文件会让客户端永远连 localhost）：

| 键 | 生产值 |
|---|---|
| SageLightDb 连接串 | `Server=152.136.255.177,1433;Database=sagelightdb;User Id=sa;Password=1qaz!QAZ;TrustServerCertificate=True;…` |
| ChatServerUrl | `http://152.136.255.177:5000` |
| ServerPublicUrl | `http://152.136.255.177:5002` |
| Update:FeedUrl（新键） | `http://152.136.255.177/qqcpa-releases/` |

`Update:FeedUrl` 缺省回退到生产 URL；测试时可指本地 feed。

## 6. 服务器侧部署（152.136.255.177）

### 6.1 一次性准备（脚本 `tools/server-prepare.ps1`，全部经 Posh-SSH）
1. **启用 SQL TCP/IP**：注册表 `HKLM\SOFTWARE\Microsoft\Microsoft SQL Server\MSSQL17.MSSQLSERVER\MSSQLServer\SuperSocketNetLib\Tcp` 设 `Enabled=1`、`IPAll/TcpPort=1433` → 重启 MSSQLSERVER → 远端 netstat 验证 1433 监听 → 本机外连验证。
2. **Windows 防火墙**：入站规则放行 TCP 1433、5000、5002（云防火墙 5000/1433 用户已开；5002 待用户在腾讯云控制台开放）。
3. **IIS 更新目录**：建 `C:\inetpub\qqcpa-releases`，Default Web Site 加虚拟目录 `/qqcpa-releases`；显式注册 MIME `.nupkg=application/octet-stream`、`.json=application/json`（appcmd）。
4. 建目录 `C:\QQCPA\FileServer`、`C:\QQCPA\Server`。

### 6.2 FileServer / QQCPA.Server 代码小改
- 各加 `builder.Host.UseWindowsService()`（+ NuGet 包）；本地跑不受影响。
- QQCPA.Server 监听地址：服务器侧用 `appsettings.Production.json` 写 `"Urls": "http://0.0.0.0:5002"`（本地 launchSettings 不动；FileServer 已硬编码 0.0.0.0:5000）。
- **H5 浏览器下载链接公网化（builder 检查发现的设计缺口，必须改）**：`ChatTab.razor` 的下载 URL 由 `FileServerBridge.BaseUrl`（现 `http://localhost:5000`）生成——生产上 H5 页面会把下载链指向用户自己的 localhost。改法：新增配置 `FileServer:PublicBaseUrl = http://152.136.255.177:5000`，`ChatFileProxyService`（生成下载链）改用公网基址；`FileServerBridge` 内部 SignalR/上传桥继续走 localhost。属小代码改动。
- `appsettings.local.json`（COS/DingTalk 密钥）部署时从开发机拷到服务器（gitignored，密钥不进设计文档）。服务器上 DB 连接串本来就是 localhost，无需改。
- FileServer 本地镜像（上传双写 COS + 本地 C:\QQCPA_ChatFiles 等）保留现有默认行为；C 盘剩 57GB，短期够用，部署后关注磁盘水位（后续可加开关）。

### 6.3 服务安装（脚本 deploy-*.ps1）
- `dotnet publish -c Release -r win-x64 --self-contained`（net9 / net10 各自自包含，**服务器无需任何运行时**）。
- Posh-SSH SCP 上传产物 + local.json 到 `C:\QQCPA\{FileServer,Server}`。
- `sc create QQCPA.FileServer / binPath=… start= auto` + `sc failure` 崩溃自动重启；QQCPA.Server 同法。
- 验证：`http://152.136.255.177:5000/healthz` 返回 ok；`http://152.136.255.177:5002` 出登录页（DevAuth 生产自动拒绝，符合现有代码约束）。

### 6.4 配套配置变更（钉钉开放平台后台，用户操作）
- 机器人链接地址改为新 H5 地址。
- **H5 微应用的"移动端/PC 端首页地址"与"安全域名/可信域名"同步改为 `http://152.136.255.177:5002`**，随后版本管理→发布使配置生效（不改这两处，工作台入口与免登仍然指向旧地址）。
- 钉钉是否接受纯 HTTP 的 IP 地址待实测；若强制 https，回退：保留 ZeroNews 隧道或引入域名+证书（均另行立项）。
- 客户端机器不再依赖 ZeroNews；隧道退役（是否删除隧道另行决定）。

## 7. 打包与发版流程（交付后日常使用）

```powershell
# 一次性：dotnet tool install -g vpk
# 发版：
tools/pack-client.ps1          # publish → 覆盖 App.Release.config → vpk pack（版本读 csproj）
tools/upload-releases.ps1      # SCP artifacts\releases\* → C:\inetpub\qqcpa-releases\
```
产物：`Setup.exe`（发给新用户装）、`QQCPA-x.y.z-win.nupkg` + 增量包 + `releases.win.json`（更新源）。已装用户下次启动即被强制更新。

- **发布目录保留策略（我的判断）**：feed 保留最近 3 个全量包 + 其增量，`upload-releases.ps1` 自动清理更旧的（每个全量约 250-300MB，C 盘 57GB 预算内必须滚动清理）。
- 部署/服务器脚本凭据从**参数或交互输入**获得（不硬编码进脚本/仓库）；SQL sa 密码按用户给定值写入 App.Release.config（见 §9 风险）。

## 8. 测试计划（手动，按依赖顺序）

1. server-prepare 后：开发机 `sqlcmd -S 152.136.255.177 -U sa -P *** -C` 连通；端口探测 1433/5000/5002 全通。
2. FileServer 服务：/healthz ok；从外网 `curl http://152.136.255.177:5000/healthz`。
3. QQCPA.Server：外网打开 5002 登录页、钉钉免登链路可用。
4. 客户端 Setup.exe 安装 → 启动 → 无新版本 → 登录成功（连 152.136.255.177 库）→ 聊天/文件收发（走 5000）。
5. 强制更新回路：装 1.0.0 → pack/upload 1.0.1（改个可见文案标记）→ 启动 1.0.0 → 强制窗无跳过 → 自动更新重启 → 关于页/日志确认 1.0.1；断网启动 → 直接进登录（登录自然失败，不误伤）。
6. 卸载：控制面板卸载干净（Velopack 自带 uninstall）。

## 9. 风险与已知取舍（用户已知情或我的判断）

- **sa 密码明文随安装包下发 + 1433 公网暴露**：用户知情选择（老架构即直连库）。建议后续换强密码/专用账号。
- 更新走 HTTP 明文：**Velopack 1.2.161 无包签名/公钥校验**，只有对 `releases.win.json` 中 SHA-256 的校验；而该清单同样经明文 HTTP 下发，网络攻击者可同时替换包与哈希——即存在"强制更新通道被劫持→全量客户端执行任意代码"的残余风险。当前按用户决定接受（无证书/无域名）；缓解措施（后续可选）：feed 改 HTTPS（域名+证书）、或在客户端内置发布公钥做离线签名校验。**新版发版前应重新评估。**
- 全量包大（DevExpress 自包含约 250-300MB，首装一次；后续 Velopack 增量包仅 MB 级）。
- 安装包/更新器**未签名**（无代码签名证书）：首次安装 SmartScreen 弹"未知发布者"，需用户点"仍要运行"；部分 EDR 可能拦自更新器——用户知情，暂接受。
- FTP 21 不开放：新客户端不用 FTP（仅 App.config 残留死配置）；老系统若要用 FTP 文件需另行开 21 端口——非本期。
- QQCPA.Server 直连公网 IP，无 TLS：钉钉 H5 内嵌打开 http 页面可行性待实测（若钉钉侧强制 https 或后台拒绝 http://IP 配置，回退：保留 ZeroNews 隧道或引入域名+证书，另行立项）。
- SQL TCP 启用需**重启 MSSQLSERVER 服务**（分钟级中断）。该服务器上目前没有任何已部署应用在用这个库（实测无 QQCPA 进程/服务），开发机连的是本机库，故重启窗口随时可做、风险极低。

## 10. 留给执行者的小决策
- 脚本错误处理与重试粒度、日志输出样式。
- `sc failure` 的重置周期参数。
- ForcedUpdateWindow 的视觉细节（沿用 DevExpress 主题）。
- 上传通道实现细节（Posh-SSH `Set-SCPItem` 的分块/超时参数）。

## 11. 用户已确认（2026-12-06）

1. **数据新鲜度**：服务器 sagelightdb 即终局数据，不做额外同步。
2. **钉钉后台**：部署完成后用户自行在钉钉开放平台把首页地址/安全域名改为 `http://152.136.255.177:5002` 并发布。
3. **首次分发**：所有用户均为首次安装使用 QQCPA，无存量拷贝。
4. **无签名可接受**；SmartScreen 首装绕过方法写进交付说明：安装 `Setup.exe` 时弹出"Windows 已保护你的电脑"→ 点**更多信息**→**仍要运行**（或右键 exe→属性→勾选"解除锁定"后再运行，则不弹）。
5. 腾讯云已开放 5002 端口（与 5000/1433 同为开放状态）。

## 12. builder 检查已核实的事实纠正（已并入正文）
- publish 产物中的运行时配置文件名是 `QQCPA.dll.config`（非 App.config）——打包脚本覆盖目标必须是它（§5.4）。
- Velopack 默认安装路径是 `%LocalAppData%\QQCPA`（非 `\Programs\QQCPA`）；安装 UI 是一键进度框而非向导（符合"自动安装"诉求，§3 已改）。
- 服务器 SQL Server 为 2025（MSSQL17），注册表键以实测为准（§2 已改）。
