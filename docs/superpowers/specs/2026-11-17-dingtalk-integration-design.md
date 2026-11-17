# 钉钉集成设计：通讯录同步 + 机器人消息提醒

日期：2026-11-17
状态：待用户批准

## 意图与背景

QQCPA 的项目群聊/文件管理目前只有站内推送，用户不在系统前就看不到新消息。
目标：

1. **通讯录同步**：把钉钉通讯录的用户同步到本系统，并保存钉钉 userid ↔ sys_user.UserID 的映射关系（按姓名比对同人）。在"用户管理"页加"同步钉钉"按钮手动触发。
2. **机器人提醒**：ProjectWindow 的"群聊"和"文件管理"里有新消息/新文件时，用钉钉企业机器人"QQCPA"给项目群成员里**除发送者以外**的其他成员发单聊提醒。

钉钉企业内部应用"QQCPA"已创建（Client ID `dingvinli9yacrtimi9x`，RobotCode 同），机器人消息走 Stream 模式应用下的 batchSendOTO 接口（本系统只需主动发送，不接收消息，因此不需要建立 Stream 长连接）。

## 已选方案：直接调钉钉 REST 接口（方案 A），经 FileServer 转发（用户确认）

不移植 TopSdk（老版 .NET 2.0 oapi SDK，且不含 batchSendOTO），
SDK 源码（`dingtalk-sdk-cshap/taobao-sdk-net-auto_1479188381469-20261022-source`）仅作接口参数格式参考。

**架构（2026-11-17 用户确认）：客户端不直接访问钉钉，统一经 FileServer 转发。**
客户端虽能上外网，但凭证集中在服务端、token 只在服务端缓存、便于将来统一管控/换应用。
FileServer 无 DB 访问，保持纯代理职责：

- FileServer 新增 `DingTalkProxyService` + 两个 minimal API 端点（照现有 `/api/...` 风格）：
  - `GET /api/dingtalk/contacts` — 服务端完成部门递归 + 用户分页拉取，返回全量部门与用户列表（姓名、userid、部门名）。
  - `POST /api/dingtalk/robot/send` — 入参 `{userIds:[], content}`，转发 batchSendOTO，返回成功/失败明细。
- 匹配、去重、映射表读写、收件人筛选都在 WPF 客户端（持有 SageLightDbContext），通过 HttpClient 调上面两个端点。

需要调用的接口：

| 用途 | 接口 |
|---|---|
| 取 access_token（缓存 ~2h，过期前刷新） | `POST https://oapi.dingtalk.com/gettoken?appkey=...&appsecret=...` |
| 拉子部门列表（从根 1 开始递归） | `POST https://oapi.dingtalk.com/topapi/v2/department/listsub` |
| 按部门分页拉用户 | `POST https://oapi.dingtalk.com/topapi/v2/user/list`（cursor 分页） |
| 机器人批量单聊 | `POST https://api.dingtalk.com/v1.0/robot/oToMessages/batchSend`（msgKey=sampleText，robotCode、userIds 列表） |

## 数据库

新建映射表（不动 sys_user 老表，便于回滚），SQL 脚本放 `database/dingtalk-user-mapping.sql`（**UTF-8 带 BOM**）：

```sql
CREATE TABLE sys_user_dingtalk (
    DingTalkMapID     INT IDENTITY PRIMARY KEY,
    UserID            INT NOT NULL UNIQUE REFERENCES sys_user(UserID),  -- 按老库实际约束风格调整
    DingTalkUserID    VARCHAR(64) NOT NULL UNIQUE,
    DingTalkName      NVARCHAR(50) NULL,      -- 钉钉侧姓名，同步时快照
    DingTalkDept      NVARCHAR(200) NULL,     -- 钉钉部门名（逗号分隔，仅展示用）
    MatchType         VARCHAR(10) NOT NULL,   -- 'auto'(姓名匹配) / 'manual'(手工绑定)
    SyncTime          DATETIME NOT NULL,
    CreateTime        DATETIME NOT NULL DEFAULT GETDATE()
);
```

EF Core：新实体 `SysUserDingTalk` + DbSet，老库 Database-first 风格照 `SageLightDbContext` 现有写法。

## 同步流程（用户管理页 → "同步钉钉"按钮）

入口：`Views/SystemManagement/UserPage.xaml` 工具栏加按钮（管理员可见，权限沿用用户管理页现有控制）。

流程（点击后确认弹窗 → 执行 → 结果弹窗）：

1. 取 token；从根部门递归拉全部部门；逐部门分页拉全部用户（姓名、userid、部门名）。
2. 与 sys_user 在职用户按**姓名精确匹配**。"在职"定义（用户确认）：`Status ≠ 29（终止）且 Status ≠ 0（离职）`，包含 27（潜在）和界面新写的"暂停"等状态——宁可多绑。同名冲突判定也在这个在职集合内做。
   - 唯一匹配 → upsert 映射（MatchType=auto；已存在手工绑定的不覆盖）。
   - 钉钉侧同名多人、或本系统同名多人 → **跳过，不猜**，进"未匹配"清单。
   - 钉钉用户在本系统无同名 → "未匹配"清单（新增用户账号不做——本系统账号开号涉及角色权限，留管理员手工建号）。
3. 结果弹窗：已绑定 N、更新 M、未匹配（钉钉侧/本系统侧同名冲突、钉钉有而本系统没有），未匹配项支持后续手工绑定（本次先展示，手工绑定入口为后续迭代，不在本设计范围）。

## 机器人提醒

触发点（都在客户端、发送成功**之后**异步执行，fire-and-forget，失败仅记日志，绝不阻塞聊天/上传）：

1. `ChatService.SendTextAsync` 文字消息成功。
2. 群聊文件上传成功（ProjectChatPanel 的上传完成回调）。
3. 文件管理上传成功（ProjectFilePanel.xaml.cs:591 上传完成后）。

消息内容（sampleText 纯文本）：
- 文字消息：`【QQCPA·{项目名}】{发送者姓名}：{消息内容}`
- 文件：`【QQCPA·{项目名}】{发送者姓名} 上传了文件 {文件名}（文件管理）` / `（群聊）`

收件人：`ProjGroupMembers` 中除发送者外的成员 → 过滤掉 Status 为 29（终止）/0（离职）的用户 → 按用户去重 → 查映射表取钉钉 userid → 一次 batchSendOTO 批量发。
无映射的成员自然收不到，不报错；全部无映射则直接跳过。

## 配置

钉钉凭证放 **FileServer 的 appsettings.json**（客户端不持有 secret）：
`DingTalk:ClientId`、`DingTalk:ClientSecret`、`DingTalk:RobotCode`。
客户端沿用现有 FileServer 基址配置，不新增凭证配置。

## 目标 / 非目标

**目标**：手动全量同步 + 映射表；三类事件机器人提醒；同步结果可核对。
**非目标**：不做事件订阅实时推送（内网无公网回调地址）；不做本系统→钉钉方向写操作；不自动创建本系统账号；不做手工绑定编辑界面（后续迭代）。
**反目标（做了即失败）**：提醒发送失败影响聊天/上传本身；同名自动猜测绑定。

## 约束

- 钉钉侧需已申请"通讯录部门信息读权限、成员信息读权限、企业内机器人发送消息权限"（用户已在开发者后台配置；若未开通，调用时会以明确错误码暴露，同步/发消息失败并在结果里显示钉钉 errmsg）。
- SQL 脚本 UTF-8 带 BOM；构建前 FileServer 不能在跑（现有环境约束）。
- 测试：DingTalk API 层做接口抽象（可注入 fake HttpClient），对匹配/去重/跳过逻辑写后端单测（QQCPA.UITests 现有 xUnit 基建）；真实钉钉调用以用户手动验证为准。

### 通知粒度与特殊场景（builder check 后补充，实现者的决定）

- 一次上传（单文件、一次多选、一个文件夹任务）完成时发**一条**提醒，不按文件逐条发；
- 多文件时消息列文件名，超过 3 个只列前 3 个 + "等 N 个文件"；
- 文件夹任务走 `ChatUploadManager.FinishAsync` 完成回调（群聊与文件管理两域统一在此挂，能覆盖面板已关闭、下次登录续传完成的场景）；
- 全部为"已存在跳过"、用户取消、无任何成功文件的上传**不发**提醒。

### 映射表生命周期（builder check 后补充）

- 全量同步对 auto 行是**权威**的：本次拉取中没再出现的 auto 行删除；manual 行永不自动删/改。
- 冲突（要绑的 UserID 已映射到别的钉钉 ID，或反向）不自动改绑，进结果弹窗的冲突清单，留人工处理。

### 按钮权限（builder check 后补充）

按钮不做字面 admin 判断，沿用用户管理模块 `008003` 的 CanManage 权限（能管理用户的人才能做全局同步）。

## 留给实现者的决定

- DingTalkClient 内部重试策略（建议 token 401 失效时取新 token 重试一次）。
- 结果弹窗具体排版（照系统现有 DevExpress 弹窗风格）。
- 同步按钮防重复点击（执行中禁用）。

## 验证记录（2026-11-17）

### 自动化

- 全套件（FileServer 在线）：890 通过 / 10 失败。10 个失败与功能前基线（7206216）全套件失败集完全重合（基线 13 个），为历史性测试顺序干扰（DXGrid 渲染类），与本功能无关；两组测试单独运行 49/49 通过。
- 钉钉相关测试：58/58 全绿（DingTalkMappingTable / DingTalkApi / DingTalkClientService / DingTalkUserMatcher / DingTalkSyncService / DingTalkNotifyService / DingTalkNotifyWiring / DingTalkLijianE2E）。

### 端到端（真实钉钉，2026-11-17 用户确认）

用例 `QQCPA.UITests/DingTalkLijianE2ETests.cs`（真实数据 lijian/李剑，不清理）：

| 步骤 | 结果 |
|---|---|
| FlaUI 真实 UI：用户管理→新增→填 登录名/姓名/电话/密码→角色 3,4→保存 | ✅ 库中 UserID=4953，状态启用，密码 Im781216，角色 系统管理员+主任会计师 |
| 同步钉钉（FileServer→钉钉） | ✅ 新增绑定 12 人、未匹配 6 人（钉钉有本系统无同名）、冲突 0；李剑→userid 0233576838840899，部门「开发者」，MatchType=auto |
| 加入项目 1596（成员仅 翟琦[已终止]、刘建伟[发送者]、李剑） | ✅ 唯一收件人=李剑 |
| 群聊文字 + 群聊文件 + 文件管理文件 → 机器人单聊 | ✅ 李剑钉钉收到 4 条（3 条业务提醒 + 1 条直连验证） |

### 环境与配置结论

- FileServer 基址 http://localhost:5000；钉钉凭证在 `QQCPA.FileServer/appsettings.local.json`（gitignored），committed appsettings.json 只含 ClientId/RobotCode 与空 ClientSecret 占位。
- **RobotCode = ClientId（钉钉已将机器人能力并入企业内部应用）**；应用/机器人**重新发布**是 batchSendOTO 生效的前提，未发布时报 `invalidParameter.robotCode.notExsit`。
- Stream 模式仅用于机器人接收消息，本项目只主动发送，不依赖 Stream。
- 钉钉应用需开通：`qyapi_get_department_list`、`qyapi_get_member`、企业内机器人发送消息权限。
- **UIA 环境实测**：FlaUI 可驱动标准 WPF 按钮（新增/保存/取消）与 DevExpress 编辑器（ValuePattern 设值有效，密码框读回为空是掩码）；但以 `MessageBox.Show` 开头的 Click 处理器在本机 UIA 下观察不到弹窗且不阻塞 UI 线程（空表单保存对照实验同样无弹窗），故「同步钉钉」按钮的确认框无法自动化，E2E 改为「按钮存在性断言 + 同一服务调用链」。
- 部署注意：`appsettings.local.json` 会被复制进 bin/，打包发布时需剔除或部署后重写 secret。
