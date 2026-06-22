# 客户管理模块对齐设计 (Sub-Project 1 of 8)

**Date**: 2026-06-22
**Branch**: fix/system-mgmt-p0-alignment
**Status**: Design

## 背景与总目标

将新系统 QQCPA 逐一与老系统对齐，覆盖 8 个一级模块。对齐标准：
- **后端逻辑标准** = `OldSageLightApplication/decompiled/` 反编译版（线上生产版本，业务逻辑完整、代码可读）
- **前端 UI 标准** = `SageLightApplicationSourceCode/` 源码版 XAML（唯一的前端参考，151 个 Silverlight XAML）

8 模块推进顺序：Customer → System → Flow → Finance → Project → Personnel → Knowledge → Procedure。每模块各自走 spec → plan → implement 循环。**本 spec 仅覆盖 Customer 模块。**

## 架构决策

新系统是单层 WPF 桌面应用：业务逻辑内联在各 `.xaml.cs` 中，通过 `FromSqlRaw` 直查 `SageLightDbContext`，仅有 4 个通用 Service（Auth/File/Message/Dict）。老系统反编译版是 8 个模块化 `*DomainService` 服务层。

**策略（用户已确认）**：保留新系统现有 `FromSqlRaw` 内联 SQL 架构，**不引入 Service 层**。将老 DomainService 中的查询条件拼接、校验规则、业务流程逻辑逐一比对补齐到新系统代码逻辑中。改动最小、风险最低。

## 范围

**In scope**: `QQCPA/Views/CustomerManagement/` 下全部页面的前端 XAML 重构 + 后端逻辑补齐。

**Out of scope**:
- 工作流 Flow（属 Flow 子项目）
- 跨模块财务（Invoice / HasReceive / HasPayable 完整实现属 Finance 子项目；本模块在 ContractWindow 中仅做只读展示占位）
- 联系人独立子模块为新增能力（老系统无独立页面），保留新系统实现，仅校验字段与老 CPTab 一致

## 切片划分（垂直切片，按依赖顺序）

| # | 切片 | 前端标准（源码 XAML） | 后端方法（反编译 CustomerDomainService） |
|---|---|---|---|
| S1 | CustomerListPage | CustomerListPage.xaml：左 310px 查询面板（名称/渠道/服务类型/SearchBox 多维分类）+ DataGrid 10列 + Toolbar(新增/修改/删除/导出/刷新) + DataPager | `spGetCust_OrganizationByCondition`, `GetCust_OrganizationByPageSize`, `GetCust_OrganizationByPageIndex`, `HasSameNameItem`, `ExportCustExcelFile`, `spMenuSaveRoleUser`(共享设置) |
| S2 | CustomerWindow | CustomerWindow.xaml + CustomerPage.xaml：3 Tab(基本信息/联系人CP/合同) + FileBox 附件 + ProjectTab 关联项目 | `GetCustomerByCustID`, `GetConnectionPersonByCustID`, `GetContractBaseInfoByContractID`, Insert/Update/Delete Cust_Organization & Cust_ConnectionPerson |
| S3 | ContractListPage | ContractListPage.xaml：6 筛选字段 + 归档复选框列 + NameWithNumber 复合编号 + DataPager | `MainGetContractByUserID`, `GetContract_BaseInfoByCondition`, `ExportContractExcelFile` |
| S4 | ContractWindow | ContractWindow.xaml：7 Tab(基本/应收/应付/已收/已付/发票/关联项目) + FileBox + ProjectFlowControl | `GetContract_RevicedByCondition`, `GetContract_PayableByCondition`, Insert/Update/Delete Contract_BaseInfo/Payable/Receiveable, `GetContractNumber`/`CreateContractNumber`; Invoice/HasReceive/HasPayable 只读占位(待 Finance) |
| S5 | SalesChannel | SalesChannelListPage/Page/Window.xaml + FileBox | `GetChannelByUserID`, `MainGetChannelByUserID`, `GetChannelByChannelID`, `HasSameConditionsItem`, Insert/Update/Delete Cust_Channel, `ExportChannelExcelFile` |
| S6 | ServiceUnitListPage | 老系统为空壳 TabControl | 保留新系统现状，无老逻辑可对齐 |
| S7 | OverviewPage | OverviewPage.xaml：三列数据预览仪表盘(最近20条 客户/合同/渠道) + 更多超链 | `GetChannelByUserIDTopx`, `MainGetChannelByUserID`(top), 客户/合同 top-N 查询 |
| S8 | ContactListPage + ContactWindow | 老系统无独立联系人页(嵌入 CPTab) | `GetCust_ConnectionPerson` 跨客户查询；保留新系统，校验字段对齐老 CPTab 13 字段 |

## 每切片工作流

1. **前端 diff**：读老源码 XAML + 新 XAML，列出 delta（列/Tab/按钮/筛选/布局）
2. **后端 diff**：老 DomainService 方法 → 新 `.xaml.cs` 方法映射；识别缺失/分歧逻辑
3. **Patch**：编辑新 XAML（DevExpress 风格）+ 代码逻辑（`FromSqlRaw` 对齐老逻辑）
4. **Verify**：`dotnet build` 通过 + 手动 smoke（开页面/加载/CRUD 一条）。DevExpress BarButtonItem 不做 UI 自动化（按 memory 限制），CRUD+权限走后端直测

## 共享 Helpers（按需引入）

- `Helpers/CombinationFilter.cs` — 移植老 `CombinationFilterStr`（多条件 SQL 过滤拼接，所有列表页共用）
- `Helpers/ExcelExporter.cs` — 移植老 EPPlus 导出逻辑（ExportCust/Channel/ContractExcelFile）
- `Helpers/ContractNumberGenerator.cs` — 移植 `GetContractNumber`/`CreateContractNumber` 规则

仅当被 ≥2 切片共用或单处 >50 行时才抽取。

## 测试与验证

- 每切片后 `dotnet build` 绿
- CRUD + 权限后端直测（模块码 002001/002002/002004，按 memory）
- 每切片手动 UI smoke
- 不为 DevExpress BarButtonItem 写 UI 自动化

## 已知缺口（来自前序对比，待切片落地）

1. ContractWindow 缺 6 个 Tab（应收/应付/已收/已付/发票/关联项目）+ FileBox + 工作流 — 最重
2. CustomerWindow 缺 FileBox + 关联项目 Tab + 业务人员退化为单选
3. CustomerListPage 缺左侧多维筛选面板 / Excel 导出 / 行级菜单 / BusyIndicator
4. ContractListPage 缺归档列 / NameWithNumber / DataPager
5. SalesChannel 缺 FileBox
6. OverviewPage 是导航按钮面板 vs 老数据预览仪表盘

## 风险

- 老源码 CustomerPage.xaml 部分文件加密（Flow/Knowledge/Personnel 不可读）— Customer 模块全部可读，无影响
- ContractWindow 的 Invoice/HasReceive/HasPayable 数据来源跨 FinanceDomainService，本模块只做只读占位，完整实现 deferred 到 Finance 子项目
- DevExpress 与 Silverlight 控件能力差异：DataPager 用 DevExpress DataControlBase 内置分页或 Server Mode 替代；Accordion 用 Expander 替代（新系统已如此）
