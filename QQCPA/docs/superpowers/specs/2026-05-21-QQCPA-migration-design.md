# QQCPA 项目迁移设计方案

**日期**: 2026-05-21
**目标**: 将 SageLightApplicationSourceCode (Silverlight) 所有功能迁移至 QQCPA (DevExpress WPF)

---

## 一、技术架构

| 层面 | 技术选型 |
|------|---------|
| UI框架 | DevExpress WPF 25.2 (ThemedWindow, GridControl, SchedulerControl, TreeView, AccordionControl) |
| 数据访问 | EF Core 9.0 Database First (现有40个实体模型, SageLightDbContext) |
| 数据库 | SQL Server (sagelightdb, 与老系统共用) |
| 文件存储 | FluentFTP 集中管理 (替代过时的FtpWebRequest) |
| 架构风格 | Code-behind 模式, 快速实现 |
| 查询筛选 | DevExpress GridControl 自带搜索面板 + 自动筛选行 (不实现老系统复杂查询组件) |

## 二、排除项

- BBS论坛功能
- USB Key加密功能
- 老系统的复杂自定义查询筛选组件 (左侧查询面板)

## 三、主窗口布局

还原老系统左侧树形菜单布局：

- 顶部: Logo + 系统名称 + 版本号
- 左侧: DevExpress TreeView/AccordionControl, 绑定Sys_Module表, 根据角色权限过滤
- 右侧: 内容区 (ContentControl切换显示各功能页面)
- 底部: 状态栏 (当前用户、角色)

## 四、模块迁移范围

### 1. 客户管理 (12页)
- 客户列表/编辑窗口: 补全CustOrganization所有字段
- 联系人列表/编辑: CustConnectionPerson
- 合同列表/编辑窗口: 补全ContractBaseInfo所有字段
- 销售渠道列表/编辑: CustChannel
- 服务单位列表

### 2. 财务管理 (24页)
- 发票列表/编辑/详情: 补全FinaInvoice/FinaInvoiceDetail
- 收款列表/编辑: FinaRealCollection
- 付款列表/编辑: FinaRealPayable
- 应付管理: FinaHasPayable + 编辑窗口
- 应收管理: FinaHasReceived + 编辑窗口
- 财务汇总(合同级/项目级/总览): 从空壳补全为功能页面

### 3. 项目管理 (18页)
- 项目列表/编辑窗口: 补全ProjBaseInfo所有字段
- 项目详情页(Tab: 基本信息/任务/报告/工作流): 补全各Tab内容
- 项目监控列表
- 人员排班: 使用DevExpress SchedulerControl
- 服务项目列表
- 报告信息/历史编辑窗口

### 4. 知识管理 (6页, 不含BBS)
- 文件管理(树形目录+文件列表): 使用FluentFTP
- 文件搜索
- 通知公告列表/详情
- 文件信息编辑窗口

### 5. 人事管理 (7页)
- 人员列表/编辑窗口(Tab: 基本信息/职位变动/从业信息)
- 绩效列表
- 日报列表
- 通知公告列表/详情

### 6. 个人管理 (12页)
- 个人资料查看/编辑
- 消息列表/详情
- 我的项目/报告/日程/文件列表
- 我的财务汇总

### 7. 系统管理 (14页)
- 用户列表/编辑窗口
- 角色列表/编辑窗口(含模块权限分配)
- 权限查看
- 组织架构管理
- 机构管理
- 字典管理: SysDictionary + SysProjectDictionary
- 工作流定义/节点编辑/表单类型编辑
- 系统日志查看
- 项目编号规则
- 其他设置

## 五、数据访问模式

- EF Core SageLightDbContext 直接在各页面code-behind中使用
- 查询使用DevExpress GridControl自带搜索面板和自动筛选行
- 编辑操作使用DXWindow弹窗模式 (ShowDialog), 保存成功后刷新Grid
- 所有CRUD操作同步方式 (保持现有code-behind风格)

## 六、文件管理方案

- FluentFTP替代过时的FtpWebRequest
- FileService作为集中式文件服务, 所有模块(知识管理/项目附件/个人文件等)统一通过它上传下载
- FTP服务器连接信息通过App.config配置
- 文件元数据存储在File_Management表中
- 所有QQCPA客户端上传的文件统一存放在FTP服务器上

## 七、样式和资源

- 复用老系统所有图标资源 (ActionIcon, FileIcon, MenuIcon, MainPageIcon, RichTextIcon, StatusIcon)
- DevExpress主题: Office2019Colorful (当前已配置)
- 老系统样式参考转换为DevExpress WPF主题样式
