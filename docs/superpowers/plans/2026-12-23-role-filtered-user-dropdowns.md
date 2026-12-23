# 搜索面板人员下拉按角色取数 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 搜索面板的项目经理/项目助理/业务人员下拉只列出对应角色已授权用户，并补上 ProjectListPage 项目助理筛选。

**Architecture:** 新增 `RoleUserService`（角色→用户）与 `ProjectAssistantFilter`（助理 ID 边界匹配）；各页面只替换下拉 ItemsSource 并接通助理查询。

**Tech Stack:** .NET 9 WPF、EF Core、DevExpress、xUnit

**Spec:** `docs/superpowers/specs/2026-12-23-role-filtered-user-dropdowns-design.md`

## Global Constraints

- 角色 ID：PM=44、业务人员=45、项目助理=46；口径同 AuthorityPage.LstAssigned（不按用户状态过滤）。
- ProjectListPage 的 `_users` 全表仍保留给 `_userNameLookup`。

### Task 1: 角色用户查询 + 助理 ID 过滤 + 接线

**Files:**
- Create: `QQCPA/Services/RoleUserService.cs`
- Create: `QQCPA/Services/ProjectAssistantFilter.cs`
- Modify: `QQCPA/Views/ProjectManagement/ProjectListPage.xaml.cs`（下拉 ItemsSource + BuildFilterQuery 助理条件）
- Modify: `QQCPA/Views/FinanceManagement/ProFinanceDataSummaryPage.xaml.cs`
- Modify: `QQCPA/Views/FinanceManagement/ContractFinanceDataSummaryPage.xaml.cs`
- Modify: `QQCPA/Views/CustomerManagement/SalesChannelListPage.xaml.cs`
- Test: `QQCPA.UITests/SearchPanelRoleUserFilterTests.cs`

**Interfaces:**
- `RoleUserService.PmRoleId/BusinessRoleId/AssistantRoleId : short`
- `RoleUserService.GetUsersInRole(SageLightDbContext db, short roleId) : List<SysUser>`（AsNoTracking，按 Name 排序）
- `ProjectAssistantFilter.WhereAssistant(IQueryable<ProjBaseInfo> query, int userId) : IQueryable<ProjBaseInfo>`

- [ ] **Step 1:** 写测试：角色用户集合与 `Sys_UserRole` 一致；种子项目助理 `1101` 与 `11011`，只匹配 `1101`。
- [ ] **Step 2:** 跑测试确认失败（类型不存在）。
- [ ] **Step 3:** 实现两个服务并改四处页面。
- [ ] **Step 4:** 构建 + 跑测试通过。
- [ ] **Step 5:** 提交（用户未要求提交则停在工作区）。
