# 搜索面板人员下拉按角色取数 — 短设计

## 意图

`ProjectListPage`、`ProFinanceDataSummaryPage`、`ContractFinanceDataSummaryPage`、`SalesChannelListPage` 的搜索面板里，
「项目经理 / 项目助理 / 业务人员」下拉目前都绑定 `Sys_User` 全表（库里 575 人，绝大多数已终止），选项过多。
这些下拉应只列出 `AuthorityPage` 中已获对应角色授权的用户（即角色页 `LstAssigned` 的口径）。

## 角色映射

来源：`DataConfig.xml` 的 `<Roles>` 与 `Sys_Role` 表一致。

| 下拉语义 | 角色名 | RoleID |
|---|---|---|
| 项目经理 / PM | 项目经理 | 44 |
| 项目助理 | 项目助理 | 46 |
| 业务人员 / 业务/开发 | 业务人员 | 45 |

## 方案

- 新增 `QQCPA.Services.RoleUserService`：
  - 常量 `PmRoleId = 44`、`BusinessRoleId = 45`、`AssistantRoleId = 46`（与 `ProjectCustomerOwnershipService.BusinessRoleId` 同值）。
  - `GetUsersInRole(SageLightDbContext db, short roleId)`：查 `Sys_UserRole` 中该角色对应的 `Sys_User`，按 `Name` 排序。
    口径与 `AuthorityPage.RefreshUserLists` 的 `LstAssigned` 相同：不额外按用户状态过滤。
- 各页面只替换下拉的 `ItemsSource`：
  - `ProjectListPage`：`PMComboBox`→44、`AssistantComboBox`→46、`SalesComboBox`→45。
    `_users` 仍查全表，供 `_userNameLookup` 把列表行的用户 ID 翻译成姓名，**不能缩减**。
  - `ProFinanceDataSummaryPage`：`CmbSales`→45、`CmbPm`→44，保留首项「全部」（UserId=0）。
  - `ContractFinanceDataSummaryPage`：`CmbSales`→45，保留首项「全部」。
  - `SalesChannelListPage`：`LstSalesFilter` 业务人员筛选→45。
- 保留既有筛选逻辑与「全部」首项。

## 顺带修复：ProjectListPage 项目助理筛选

`AssistantComboBox` 之前只填了下拉、`BuildFilterQuery` 未使用它。补上：

- `Proj_BaseInfo.AssistantUserIDs` 存逗号分隔的用户 ID（如 `2598,113,559`，库中无空格/分号）。
- 选中助理时以边界匹配 ID token 过滤：
  `p.AssistantUserIds != null && ("," + p.AssistantUserIds + ",").Contains("," + id + ",")`，
  翻译为 SQL `CHARINDEX`，避免 `259` 误匹配 `2598`。

## 验证

- 构建解决方案。
- 新增/运行测试覆盖：角色用户查询结果与 `Sys_UserRole` 一致；`AssistantUserIds` 边界匹配不误中前缀相近 ID。
