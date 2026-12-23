## 目录

- [项目简介](#项目简介)
- [功能特性](#功能特性)
- [界面截图](#界面截图)
- [系统架构](#系统架构)
- [技术栈](#技术栈)
- [仓库结构](#仓库结构)
- [快速开始](#快速开始)
- [测试](#测试)
- [部署与运维](#部署与运维)
- [文档索引](#文档索引)
- [安全与配置说明](#安全与配置说明)
- [已知限制](#已知限制)

---

## 项目简介

QQCPA 承接原 Silverlight + RIA DomainService 老系统的全部核心业务，使用现代 .NET 重写：

| 端 | 形态 | 技术 | 主要用户 |
|---|---|---|---|
| **QQCPA** | Windows 桌面客户端 | .NET 9 WPF + DevExpress WPF 26.1.4 + EF Core 9 | 所内员工（全功能） |
| **QQCPA.Server** | 钉钉 H5 微应用（移动端） | .NET 10 Blazor InteractiveServer + DevExpress Blazor 26.1.4 | 钉钉内免登用户（查 + 录） |
| **QQCPA.FileServer** | 后台服务 | .NET 9 Kestrel + SignalR + FTP + 腾讯云 COS | 聊天 / 文件 / 钉钉代理 |
| 辅助工具 | 迁移与运维 | 控制台工具 + PowerShell | 管理员 / 实施人员 |

核心特点：

- **一套数据库、两端一致**：模块权限（`Sys_RoleModule` 位）、流程状态、报告计算状态在服务端与桌面端按同一口径计算。
- **钉钉深度集成**：H5 免登 + 首次绑定、通讯录同步、机器人单聊提醒（群聊新消息 / 新文件 / 通知通告推送）。
- **项目群聊与文件**：类微信的项目群聊、分块断点续传上传（文件 / 文件夹）、项目文件管理、知识库。
- **存储可切换**：文件存储支持 **腾讯云 COS** 与 **本地磁盘（Local）** 双模式，由 `storage.json` 一键切换。
- **完整工作流**：项目流程、报告流程、发票流程、发票冲销流程的逐节点流转、退回、意见与历史。
- **自动化测试**：xUnit + bUnit + FlaUI.UIA3，覆盖服务端功能、客户端窗口 CRUD 与全流程节点。

---

## 功能特性

### 桌面端 QQCPA（WPF）

- **客户管理**
  - 客户信息（新建向导、联系人、相关项目、权限与业务人员归属校验）
  - 合同信息（基本信息 / 应收 / 应付 / 已收 / 已付 / 发票 / 项目 七页签）
  - 销售渠道、服务单位、联系人管理
- **项目管理**
  - 项目列表（多条件筛选、右列项目群聊、批量删除、列宽/权限对齐）
  - 项目窗口（基本信息、报告、关联项目、流程明细；主档字段锁）
  - 流程引擎：项目流程、报告流程、发票流程、发票冲销流程，支持逐节点流转、退回与意见记录
  - 项目报告（编号按「项目名 + 子类」全局计数、签字/修改记录、报告历史、防伪登记）
  - 项目群聊（SignalR 实时推送、文字 + 文件/文件夹、断点续传）、项目文件面板
- **财务管理**
  - 财务总表（合同 / 项目汇总）、收款管理（实收 + 导入）、付款管理（实付 + 导入）
  - 发票管理、发票冲销（红字发票、幂等完成）
  - 业绩批量管理
- **个人工作台**
  - 我的项目（与项目列表同款列构造，可打开项目窗口）、我的报告、我的文件
  - 我的日程、我的消息、我的财务汇总、个人资料
- **知识管理**
  - 文件管理（目录树、权限）、文件搜索、知识分享与上传
- **系统管理**
  - 机构、组织、用户、角色、权限（模块权限位）、字典、服务类型
  - 文号与项目编号规则、工作流配置（流程/节点/表单类型）、操作日志
  - **通知通告**（按模块权限门禁，保存后经钉钉机器人推送收件人）
  - 钉钉通讯录同步（同名比对、未匹配清单）
- **钉钉集成**
  - 用户 ↔ 钉钉 userid 映射（`sys_user_dingtalk`）
  - 群聊 / 项目文件 / 通知通告新消息机器人单聊提醒
  - 机器人消息中的项目名链接指向 H5 项目详情
- **客户端更新**
  - 基于 Velopack 的强制自动更新（启动检查 → 强制更新窗 → 自动重启）

### 移动端 QQCPA.Server（钉钉 H5）

- 钉钉容器内 **免登** + 首次进入 **系统账号密码绑定**（`manual` 映射），无权限用户显示明确提示页
- 服务端强制模块权限（查看 / 新建 / 修改 / 删除），修复桌面端「无记录默认放行」缺陷
- 四大业务模块 + 财务模块的列表、搜索、分页、新建、编辑、删除：
  - 客户信息、销售渠道、项目信息（含流程时间线只读查看）、项目报告
  - 财务总表、收款管理、付款管理、发票管理、发票冲销（含导出）
- 项目群聊互通（FileServerBridge 作为 SignalR 客户端接入 `/chatHub`）
- 手机单手可用：390px 移动视口、触控目标 ≥44px、列表 3–4 关键列

### 文件与消息服务 QQCPA.FileServer

- FTP 服务（端口 21）+ HTTP/SignalR（端口 5000，`/healthz` 健康检查）
- 聊天 / 项目文件 / 知识库的**分块上传、断点续传、下载、列目录、mkdir、删除**
- SignalR Hub `/chatHub` 实时推送新消息与新文件
- 钉钉 API 代理：通讯录读取、机器人单聊消息发送（密钥只存服务端）
- 存储后端：**腾讯云 COS** / **Local 本地磁盘**，双写灾备与迁移对账

### 辅助工具

| 项目 | 说明 |
|---|---|
| `QQCPA.MigrationTool` | 老系统数据与文件迁移（源目录 → 本地文件根，输出迁移报告 CSV） |
| `QQCPA.CosMigrator` | 老 COS 文件全量迁移（列举 → Key 映射 → 服务端 Copy → 逐条对账，支持 `--dry-run`） |
| `tools/` | 客户端打包/发布、服务端部署、文件备份、老文件导入、存储配置模板等 PowerShell 脚本 |

---

## 界面截图

移动端（390×844 视口）：

| 客户列表 | 项目列表 | 项目报告 | 销售渠道 |
|---|---|---|---|
| ![客户列表](docs/screenshots/m2-customers-390.png) | ![项目列表](docs/screenshots/m3-projects-390.png) | ![项目报告](docs/screenshots/m4-reports-390.png) | ![销售渠道](docs/screenshots/m5-channels-390.png) |

桌面端：

| 财务总表 | 项目流程页签 |
|---|---|
| ![财务总表](docs/screenshots/2026-12-13-finance-summary.png) | ![项目流程](docs/screenshots/2026-12-13-project-flow-tabs.png) |

---

## 系统架构

```mermaid
flowchart LR
    subgraph Clients["客户端"]
        WPF["QQCPA 桌面端<br/>WPF + DevExpress (net9.0)"]
        H5["QQCPA.Server 钉钉 H5<br/>Blazor InteractiveServer (net10.0)"]
    end

    subgraph Services["服务端"]
        FS["QQCPA.FileServer (net9.0)<br/>HTTP 5000 / SignalR / FTP 21<br/>COS 或 Local 存储"]
        DD["钉钉开放平台<br/>免登 / 通讯录 / 机器人"]
        COS["腾讯云 COS<br/>QQCPA/ 前缀"]
    end

    DB[("SQL Server<br/>sagelightdb<br/>桌面端与 H5 共用")]

    WPF -- "EF Core 直连" --> DB
    H5 -- "EF Core 直连" --> DB
    WPF -- "SignalR / 分块上传 / 钉钉代理" --> FS
    H5 -- "SignalR 群聊互通 / 文件" --> FS
    FS -- "COS SDK / 本地磁盘" --> COS
    FS --> DD
    H5 -- "免登授权" --> DD
```

关键设计：

- **DB-first**：直接映射共享库 `sagelightdb`（EF Core `SageLightDbContext`），不对既有表做 EF 迁移；少量库结构变更以 `database/*.sql` 脚本管理。
- **凭据集中**：钉钉 ClientSecret / COS 密钥只写入服务端本地配置 `appsettings.local.json`（gitignored），客户端不持有。
- **端口约定**：`5000` = FileServer，`5002` = QQCPA.Server，`1433` = SQL Server。
- **模块权限口径**：`Sys_RoleModule` 的 `CanLook / CanCreate / CanModify / CanDelete / CanManage` 位；超级角色（4/5）与项目变更角色（5/7/10）有专门豁免规则。

---

## 技术栈

| 类别 | 技术 |
|---|---|
| 桌面端 | .NET 9、WPF、DevExpress WPF **26.1.4（精确版本）**、EPPlus 6.2 |
| 移动端 | .NET 10、Blazor Web App（InteractiveServer）、DevExpress Blazor **26.1.4** |
| 数据访问 | Entity Framework Core 9 / 10（SQL Server）、Microsoft.Data.SqlClient |
| 实时通信 | ASP.NET Core SignalR（Hub + 客户端） |
| 文件服务 | FubarDev.FtpServer 3.1.2、腾讯云 COS SDK 5.4.51 |
| 客户端更新 | Velopack 1.2.161（`vpk`） |
| 测试 | xUnit 2.9、bUnit 2.15、FlaUI.UIA3 5.0、FluentFTP、Playwright MCP（E2E 走查） |
| 运维脚本 | PowerShell（部署 / 打包 / 上传 / 备份） |

> ⚠️ DevExpress 包版本必须**精确钉在 26.1.4**。浮动 `26.1.*` 会漂移到未注册版本，触发 DX1000/DX1001 试用告警并卡死登录。

---

## 仓库结构

```text
QQCPA/
├── QQCPA/                    # WPF 桌面端（主客户端）
│   ├── Views/                # 各业务模块页面与窗口
│   ├── Models/               # EF Core 实体（DB-first）
│   ├── Services/             # 业务服务（流程、财务、钉钉、聊天、文件…）
│   ├── Controls/ Helpers/    # 公共控件与工具
│   └── App.config / App.Release.config
├── QQCPA.Server/             # 钉钉 H5（Blazor）服务端
│   ├── Components/           # Razor 页面（Customers/Channels/Projects/Reports/Finance）
│   ├── Controllers/          # 登录、财务导出
│   ├── Features/             # UC-002 ~ UC-018 垂直切片
│   ├── Services/             # 认证、报表命名、财务
│   └── appsettings.json      # 仅占位，机密在 appsettings.local.json（不入库）
├── QQCPA.FileServer/         # 文件 / 群聊 / 钉钉代理服务（HTTP 5000 + FTP 21）
├── QQCPA.MigrationTool/      # 老系统数据与文件迁移工具
├── QQCPA.CosMigrator/        # 老 COS 文件迁移与对账工具
├── QQCPA.UITests/            # WPF UI 自动化（FlaUI）+ 窗口/流程直测
├── QQCPA.Server.Tests/       # H5 服务端测试（xUnit + bUnit）
├── QQCPA.ClientTests/        # 客户端纯逻辑单测
├── database/                 # 数据库变更脚本与老库迁移流程（database/migration/full）
├── docs/                     # 设计文档、需求、用例、测试报告、截图
│   ├── superpowers/specs/    # 按功能的设计文档
│   ├── use_cases/            # 用例规格（UC-001 ~ UC-018）
│   └── screenshots/          # 界面截图
├── tools/                    # 打包、部署、备份等 PowerShell 脚本
├── OldSageLightApplication/  # 老系统部署程序与反编译参考（只读参考）
├── SageLightApplicationSourceCode/  # 老系统 Silverlight 源码（只读参考）
└── QQCPA.sln
```

---

## 快速开始

### 环境要求

- Windows 10/11（客户端与服务端均面向 Windows）
- **.NET 9 SDK**（桌面端、FileServer、迁移工具）+ **.NET 10 SDK**（QQCPA.Server）
- SQL Server（数据库 `sagelightdb`，含完整业务数据与基础配置表）
- [DevExpress WPF / Blazor 26.1.4](https://www.devexpress.com/) 授权（本机需安装对应组件或配置 NuGet 源）
- 可选：全局工具 `vpk`（仅发版打包时需要）

### 1. 配置

**桌面端**（QQCPA/App.config，开发环境）—— 指向本地 SQL Server 与本地 FileServer：

```xml
<connectionStrings>
  <add name="SageLightDb"
       connectionString="Server=localhost;Database=sagelightdb;User Id=...;Password=...;TrustServerCertificate=True"
       providerName="Microsoft.EntityFrameworkCore.SqlServer" />
</connectionStrings>
```

**FileServer**（`QQCPA.FileServer/appsettings.local.json`，gitignored）：

```json
{
  "DingTalk": { "ClientId": "...", "ClientSecret": "...", "RobotCode": "..." },
  "Cos": { "SecretId": "...", "SecretKey": "...", "Bucket": "...", "Region": "ap-beijing" }
}
```

- 存储模式由安装目录下的 `storage.json` 控制（`Cos` / `Local`），模板见 `tools/storage.example.json`；不提供时默认 `Cos`。改完重启服务，访问 `http://localhost:5000/healthz` 验证。

**QQCPA.Server**（`QQCPA.Server/appsettings.local.json`，gitignored）：

```json
{
  "ConnectionStrings": { "SageLight": "Server=<db-host>;Database=sagelightdb;User Id=<user>;Password=<pwd>;TrustServerCertificate=True;Connect Timeout=30;Command Timeout=120" },
  "DingTalk": { "ClientId": "...", "ClientSecret": "..." },
  "App": { "PublicBaseUrl": "https://<公网域名>" }
}
```

> 开发环境可在 `appsettings.local.json` 设置 `DevAuth:Enabled=true` 使用 `/dev-login?user=<账号>` 跳过钉钉免登；**生产环境启用会拒绝启动**。

### 2. 启动

```powershell
# 1) 先启动 FileServer（聊天/文件/钉钉代理，端口 5000）
dotnet run --project QQCPA.FileServer

# 2) 启动 H5 服务端（端口 5002，开发环境）
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project QQCPA.Server --urls http://0.0.0.0:5002

# 3) 启动桌面客户端
dotnet run --project QQCPA
```

> 提示：**FileServer 运行时不要构建整个解决方案**（它锁住自身 exe 会导致构建失败）；请按项目分别构建，或先停止 FileServer 进程。运行聊天后端测试前同样需要确保 `QQCPA.exe` 未在运行；手动测试聊天下载前先启动 FileServer。

健康检查：

- FileServer：`http://127.0.0.1:5000/healthz` → `{"status":"ok","storage":"Cos|Local"}`
- H5：`http://127.0.0.1:5002/login`

---

## 测试

```powershell
# 客户端纯逻辑单测
dotnet test QQCPA.ClientTests/QQCPA.ClientTests.csproj

# H5 服务端测试（xUnit + bUnit）
dotnet test QQCPA.Server.Tests/QQCPA.Server.Tests.csproj

# WPF 自动化测试（FlaUI 导航 + 窗口/流程直测，需要可访问的 sagelightdb）
dotnet test QQCPA.UITests/QQCPA.UITests.csproj
```

- 测试写入的数据统一使用 `UITEST_` / `E2E-` / `ZZTEST-` 前缀，并在用例结束时按 ID 清理，不修改既有业务行。
- 服务端测试的设计用例与验收记录见 `docs/use_cases/`、`docs/test_cases/` 及 `docs/QQCPA与QQCPA.Server-全面测试计划与用例-2026-12-15.md`。
- 测试账号与数据库连接请使用**本地测试环境**，不要指向生产库。

---

## 部署与运维

| 内容 | 文档 |
|---|---|
| H5 服务端部署（端口 5002、ZeroNews 隧道、钉钉后台配置） | [`docs/QQCPA.Server-部署说明.md`](docs/QQCPA.Server-部署说明.md) |
| 客户端打包、强制更新与发版流程 | [`docs/客户端发布与安装指南.md`](docs/客户端发布与安装指南.md) |
| Cos / Local 存储模式切换与文件迁移 | [`docs/存储模式部署手册.md`](docs/存储模式部署手册.md) |
| 老库数据全量迁移流程 | [`database/migration/full/README.md`](database/migration/full/README.md) |

常用脚本：

```powershell
# 打包客户端（先修改 QQCPA/QQCPA.csproj 的 <Version>）
powershell -ExecutionPolicy Bypass -File tools/pack-client.ps1
# 上传更新包到更新源
powershell -ExecutionPolicy Bypass -File tools/upload-releases.ps1
# 部署 FileServer / Server
powershell -ExecutionPolicy Bypass -File tools/deploy-fileserver.ps1
powershell -ExecutionPolicy Bypass -File tools/deploy-server.ps1
```

生产环境服务均以 Windows 服务运行，两个服务端口：`QQCPAFileServer` → 5000，`QQCPAServer` → 5002。

---

## 文档索引

- 业务需求与愿景：[`docs/vision.md`](docs/vision.md)、[`docs/requirements.md`](docs/requirements.md)、[`docs/glossary.md`](docs/glossary.md)
- 数据模型：[`docs/entity_model.md`](docs/entity_model.md)（Mermaid ER 图 + 字段说明）
- 用例规格：[`docs/use_cases/`](docs/use_cases/)、用例图 [`docs/use_cases.puml`](docs/use_cases.puml)
- 功能设计文档：[`docs/superpowers/specs/`](docs/superpowers/specs/)
- 用户操作手册：[`docs/QQCPA用户操作手册-V1.0.docx`](docs/QQCPA用户操作手册-V1.0.docx)
- 测试计划与报告：[`docs/QQCPA与QQCPA.Server-全面测试计划与用例-2026-12-15.md`](docs/QQCPA与QQCPA.Server-全面测试计划与用例-2026-12-15.md)、[`docs/QQCPA与QQCPA.Server-测试报告-2026-12-15.md`](docs/QQCPA与QQCPA.Server-测试报告-2026-12-15.md)
- 老系统差距分析：[`docs/反编译-老源码-对比-差距分析.md`](docs/反编译-老源码-对比-差距分析.md)

---

## 安全与配置说明

- `**/appsettings.local.json`、`QQCPA.FileServer/appsettings.local.json`、`artifacts/`、`*.log` 均已加入 `.gitignore`，**不要提交任何密钥、连接串或证书**。
- 钉钉 ClientSecret、COS 密钥、数据库 `sa` 口令只应存在于部署机本地配置文件。
- 钉钉后台修改首页地址/可信域名后**必须重新发布应用**才生效。
- 客户端更新源当前为 HTTP 明文分发，且 Velopack 未做发布包签名校验，存在残余风险，详见《客户端发布与安装指南》§5。

---

## 已知限制

- `人员管理` 菜单已通过代码级隐藏（模块编码 `005001`），数据库与页面保留，恢复只需移除 `MainWindow.HiddenMenuModuleIds` 中对应条目。
- H5 移动端本期不包含：流程流转、修改历史、文件面板与 COS、打印导出、批量删除、行级数据范围。
- 钉钉真机免登需在钉钉工作台内打开并完成应用发布后验证。
- 部分 WPF 工具栏控件（DevExpress BarManager）在 UIA 中不可见，界面 CRUD 自动化采用 STA 窗口级真实控件直测替代。
- 旧系统源码目录（`SageLightApplicationSourceCode/`、`OldSageLightApplication/`）仅作迁移对照参考，不参与构建，也不代表当前系统的代码质量与演进方向。

---

## 许可证

本项目为内部业务系统，未附公开开源许可证。如需引用或复用，请联系项目维护者。
