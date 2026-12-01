# 钉钉机器人提醒项目名超链接 — 设计（小改动）

日期：2026-11-30 ｜ 状态：已确认（对话中口头批准方案，本文为落档）

## 意图

WPF 群聊触发钉钉机器人提醒时，消息里的**项目名可点击**，直达 QQCPA.Server 的项目详情页 `/projects/{ProjectId}`。让接收人从钉钉一键跳到 H5 看项目上下文，是「钉钉收到提醒 → 打开系统」路径的补全。

## 现状链路

`DingTalkNotifyService`（WPF，拼纯文本 `【QQCPA·项目名】发送人：内容`）
→ `DingTalkClientService.SendRobotMessageAsync`（POST FileServer `/api/dingtalk/robot/send`，body `{userIds, content}`）
→ FileServer `DingTalkApi.SendRobotAsync` → 钉钉 `v1.0/robot/oToMessages/batchSend`，**msgKey=sampleText**。

`sampleText` 不支持链接，故必须换消息模板。

## 方案（已选定）

**sampleMarkdown + 内联链接**：文案结构不变，项目名写成 `【QQCPA·[项目名](url)】…`。
官方文档已核实（2026-11-30，open.dingtalk.com 消息类型文档 + batchSend 接口示例）：

- batchSend 请求示例本身即 `msgKey: sampleMarkdown`，msgParam `{"title","text"}`；
- sampleMarkdown 支持的语法包含链接 `[this is a link](http://name.com)`。

被排除的备选：
- **sampleLink / sampleActionCard**（整条消息/卡片一个链接）— 模板排版受限，信息密度低；
- **sampleText + 明文 URL** — 不会渲染成可点链接，不可靠。

## 决策

1. **文案（WPF `DingTalkNotifyService`）**：三个 Build* 纯函数改为生成 markdown；
   链接 = `{ServerPublicUrl}/projects/{projectId}`（base 去尾斜杠）。项目名作为链接显示文本，
   对 `[ ] \` 等 markdown 特殊字符做转义；正文 content 原样不转义（与现状一致）。
2. **公网地址来源**：WPF `App.config` 新键 `ServerPublicUrl`；缺省/为空 → 整条消息退化为现纯文本（无链接），不阻断发送。注意 WPF 运行读的是 exe 旁的配置副本，部署机要同步改。
3. **请求契约（FileServer `/api/dingtalk/robot/send`）**：body 加可选 `title`（通知栏预览/卡片标题），WPF 传 `QQCPA·项目名`；FileServer `SendRobotAsync` 换 `msgKey=sampleMarkdown`，`msgParam={"title","text"}`；title 缺省时用 content 前 30 字。
4. **深链登录回跳（QQCPA.Server）**：现在未登录点深链 → 免登成功后固定 `Redirect("/")`，会丢原地址。改为整条登录链路（`/login` → `/auth/dingtalk` → `/auth/bind`）携带并校验（仅本地路径）`returnUrl`，登录后落回原项目页。
5. **不改**：RobotCode/钉钉后台配置不动（无需重新发布应用）；收件人筛选、去重、静默语义全部不动。

## 非目标

- 不做卡片按钮（sampleActionCard）、不改其他消息文案样式；
- 不给 FileServer 建 HTTP 端点测试项目（按现状人工验证，WPF 侧纯函数走单测）。

## 验证

- `QQCPA.UITests\DingTalkNotifyServiceTests.cs` 更新/新增：markdown 文案（有/无 URL 两种）、转义、title。→ 已完成：TC-DTN-01~16 共 16/16 通过（无 URL 走纯文本退化分支）。
- 端到端：本机起 FileServer + Server（隧道 5002），WPF 群聊发一条，手机钉钉点链接直达项目页。→ 2026-12-01 结果：
  - 单测/套件：DingTalkNotifyServiceTests 16/16；DingTalkApiTests 11/11（含 sampleMarkdown 契约 + title 回退/截断）；QQCPA.Server.Tests 102/102（含 returnUrl 净化控制字符用例）；全量 QQCPA.UITests 1056 总计 / 1031 通过 / 12 失败 / 13 跳过——12 个失败逐名核对均为 COS 对账与 WPF DevExpress/UIA 渲染域的既有基线失败，与本改动无文件交集。
- 最终评审（fresh reviewer）发现并已修复：①Critical open redirect——returnUrl 净化不拒控制字符，`/\t/evil` 经浏览器剥 TAB 变 `//evil`（已加 `char.IsControl` 拒绝 + 3 条用例）；②Important——DingTalkApiTests TC-DTAPI-03 陈旧断言仍指向 sampleText 旧契约（已对齐并补 TC-DTAPI-10/11）。遗留 Minor 见下。
  - 隧道/服务：ZeroNews 在线、FileServer(5000)、QQCPA.Server(5002) 起动。
  - 深链回跳（curl 走公网隧道）：`GET /projects/390` → 302 `/login?ReturnUrl=%2Fprojects%2F390`；`/login` 页渲染隐藏域 `<input name="returnUrl" value="/projects/390">`。
  - 机器人消息：POST FileServer `/api/dingtalk/robot/send`（与 WPF 生成一致的 payload）→ `{"ok":true}`，已投递到 liujw（刘建伟）钉钉。**手机端点链接 → 直达/免登后落回项目页**：待用户手机确认。
  - 环境坑（已记入记忆）：FileServer appsettings.local.json 的 ClientSecret 过期（errcode=40096），已更新为当前密钥——与 QQCPA.Server 的 local.json 是两份独立副本，换密钥要两边同步。

## 遗留（用户裁决）

- **Minor**：H5 端（QQCPA.Server 的 ChatMessageService 聊天/文件提醒，经 FileServerBridge 打到 sampleMarkdown）项目名未做 `\ [ ]` 转义——有项目编辑权限者把项目名设成 `[点我](http://evil.example)` 可在 H5 触发的提醒里注入可点外链；WPF 端已转义。修复成本低：在两个 H5 builder 里对项目名做与 WPF 相同的转义（或顺带也接上项目超链接）。

## 风险备注

- 无 BOM 中文脚本坑、构建时 FileServer 必须停（已有记忆约束，见实施计划）；
- 正文含 markdown 语法（如 `#`）会被渲染成样式 — 接受（聊天正文极少出现，转义会污染显示）。
