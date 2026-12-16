# 设计：隐藏人员管理菜单 + 通知钉钉推送 + 我的项目列表重构

日期：2026-12-16｜状态：已批准（用户选定方案 A）

## 1. 隐藏「人员管理」菜单与 PersonnelListPage

**为什么**：人员管理功能暂时不用，避免用户误入。

**做法**：`MainWindow.BuildMenuTree` 加代码级隐藏集合（模块编码 `005001`），构建菜单树时跳过。不动数据库 `Sys_Module`、不动权限数据；要恢复删一行即可。页面类 `PersonnelListPage` 与 `ResolvePage` 分支保留（仅无入口）。

## 2. InfoListPage 权限门禁 + 通知钉钉推送

**为什么**：通知的新增/编辑不该人人可用；发布后要让 QQCPA 钉钉机器人把内容推给接收人，替代老系统未实现的短信/邮件。

**做法**：
- 工具栏权限：按 005004（通知通告）模块权限位启用「新增通知」「编辑」（CanCreate/CanModify，与 `ProjectListPage.SetToolbar` 同款；未登录/超管照旧放行）。「删除/查看详情/刷新」不动。
- 推送时机：`InfoListEditWindow` 保存成功（新增或编辑）后 fire-and-forget 触发，不阻塞、不影响保存结果；异常只写 Debug 日志（契约与 `DingTalkNotifyService` 一致）。
- 收件人（方案 A，用户选定）：解析 `Sys_Information.ToUser` 逗号分隔 UserId 名单 → 排除发送者本人、排除离职(0)/终止(29) → 查 `sys_user_dingtalk` 映射 → 批量单聊发送。**ToUser 为空/全解析不出时，发给全体有映射的在职用户**（不含发送者）。名单非空但全无映射 → 静默不发。
- 文案：markdown，标题 = `QQCPA·{通知标题}`，内容 = 发布人 + 通知正文；沿用 `DingTalkNotifyService` 的 title/sampleMarkdown 通道（`IDingTalkClient.SendRobotMessageAsync`）。
- 落点：通知推送逻辑收在 `DingTalkNotifyService` 新增的 `NotifyInformationAsync`（或同级新方法），页面只调用。
- 顺手修复：列表 `PublishTime` 列改为 `CreateTime`（模型无 PublishTime 字段，该列恒空）。

**非目标**：不做 Sys_InformationDetail 已读/接收状态维护；不做邮件/短信通道；不改 ToUser 的录入交互（仍是自由文本 CSV）。

## 3. MyProjectListPage 按项目列表构造 + 打开 ProjectWindow

**为什么**：我的项目当前是 4 列裸表，信息量不足，且无法进入项目详情。

**做法**：
- 列与行模型与 ProjectListPage 一致：复用 `ProjectListRow`（状态列走流程优先、状态兜底的 `FlowStatusResolver`；ID→名称经预计算字典）。数据源仍限定 `SalesUserId == 当前用户 || PmuserId == 当前用户`，按 CreateTime 倒序。**不带**批量删除勾选列/搜索面板/右列群聊面板（那是项目管理页的事）。
- 交互：双击行（沿用现有入口）打开 `ProjectWindowLauncher.Open`，保存后刷新列表。
- 编辑权限：不在本页造新逻辑——`ProjectWindow` 内部既有判定（模块权限位 + 项目状态 + 处理人门禁）负责「能不能编辑」；本页只负责浏览入口。

**非目标**：不复制工具栏（新增/删除/导出/打印等），保留「刷新」。

## 测试

- 通知推送的文案/收件人解析为静态纯函数，进内存直测（QQCPA.ClientTests 风格）；InfoListPage 权限门禁走既有 UI 测试模式。
- 我的项目列构造与开窗复用既有测试缝（`ProjectWindowLauncher` 已有注入缝）。

## 明确留给实现者的决定

- 推送方法放 `DingTalkNotifyService` 还是并列新类 → 实现时按内聚性定，行为不变。
