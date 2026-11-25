# QQCPA.Server 部署说明（钉钉 H5）

## 1. 前置条件

- Windows 主机可访问 SQL Server `sagelightdb`（与 WPF 同一个库）。
- .NET 10 运行时/主机；端口 **5002**（5000 留给 QQCPA.FileServer）。
- 公网 HTTPS 入口（当前开发用 ZeroNews 隧道；正式环境用正式域名证书）。
- 钉钉企业内部应用 QQCPA（Client ID `dingvinli9yacrtimi9x`）已开通 H5 微应用。

## 2. 配置

`QQCPA.Server/appsettings.json`（可提交，只有占位，**不含凭据**）：

```json
{
  "ConnectionStrings": {
    "SageLight": "Server=localhost;Database=sagelightdb;User Id=__USER__;Password=__SET_IN_appsettings.local.json__;TrustServerCertificate=True;Connect Timeout=30;Command Timeout=120"
  }
}
```

`QQCPA.Server/appsettings.local.json`（**gitignored，不入库**，启动时覆盖上面的占位）：

```json
{
  "ConnectionStrings": {
    "SageLight": "Server=<db-host>;Database=sagelightdb;User Id=<user>;Password=<pwd>;TrustServerCertificate=True;Connect Timeout=30;Command Timeout=120"
  },
  "DingTalk": {
    "ClientId": "dingvinli9yacrtimi9x",
    "ClientSecret": "<当前有效的 ClientSecret>"
  },
  "App": {
    "PublicBaseUrl": "https://<公网域名>"
  }
}
```

- `App:PublicBaseUrl` 用于在隧道/反代不转发 `X-Forwarded-Proto` 时把登录重定向纠正为 https；请求 Host 与该域名一致才生效。
- 生产环境不要设置 `DevAuth:Enabled`（启动会拒绝）。

## 3. 构建与启动

```powershell
dotnet build QQCPA.Server/QQCPA.Server.csproj -c Release
dotnet run --project QQCPA.Server -c Release --urls http://0.0.0.0:5002
# 或发布后：dotnet QQCPA.Server.dll --urls http://0.0.0.0:5002
```

注意：**不要**全解决方案构建（FileServer 运行时锁定其 exe，见既有环境笔记）。

## 4. 公网入口（ZeroNews）

开发期隧道：`https://d52cfc4844634e23bafb980c3e47c1e9.hn.takin.cc` → `127.0.0.1:5002`。

长期在线（管理员 PowerShell）：

```powershell
cd C:\zeronews
.\zeronews.exe service install
.\zeronews.exe service start
.\zeronews.exe status --json   # 期望 login:true、connected:true、endpoint_count>=1
```

## 5. 钉钉后台

1. `https://open-dev.dingtalk.com` → 企业内部应用 **QQCPA** → 应用能力 → H5 微应用。
2. 移动端/PC 端首页地址填 `https://<公网域名>/`。
3. 安全域名/可信域名加入 `<公网域名>`（若后台有该项）。
4. **版本管理与发布 → 发布**（配置变更不发布不生效）。
5. 手机钉钉工作台打开应用，验证免登与四个模块。

## 6. 关联系统

- **QQCPA.FileServer 的 ClientSecret 需更新**为新值，否则 WPF 的通讯录同步/机器人提醒会报 `不合法的 appKey 或 appSecret`。
- 钉钉通讯录同步继续由 WPF/FileServer 负责；本应用只读 `sys_user_dingtalk` 并在首次绑定时写入 `manual` 行。

## 7. 已知运行约束

- 首次绑定需用户输入一次系统账号密码；管理员可在数据库中删除 `sys_user_dingtalk` 行来解绑。
- 权限为登录时快照，角色调整后需重新登录。
- 列表为服务端分页（20 行/页）；项目/报告列表首屏实测 <1s（本机数据量）。
- 本应用不创建报告文件夹、不发通知、不跑流程；这些仍由 WPF 承担。
