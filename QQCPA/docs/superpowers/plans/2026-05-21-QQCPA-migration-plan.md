# QQCPA 项目迁移实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 将 SageLightApplicationSourceCode (Silverlight) 全部功能迁移至 QQCPA (DevExpress WPF + EF Core + FluentFTP)

**Architecture:** Code-behind模式, DevExpress WPF控件, EF Core直接数据访问, FluentFTP集中文件存储, 左侧树形菜单布局还原老系统风格

**Tech Stack:** .NET 9 WPF, DevExpress 25.2, EF Core 9.0, SQL Server (sagelightdb), FluentFTP

**排除:** BBS论坛, USB Key加密, 老系统复杂查询筛选组件

---

## Phase 0: 基础设施改造

### Task 0.1: 引入FluentFTP NuGet包

**Files:**
- Modify: `QQCPA.csproj`

- [ ] **Step 1: 添加FluentFTP包引用**

在 `<ItemGroup>` 中添加:
```xml
<PackageReference Include="FluentFTP" Version="52.*" />
```

- [ ] **Step 2: 还原包并验证编译**

Run: `dotnet restore C:\Work\Project\QQCPA\QQCPA\QQCPA.csproj`
Run: `dotnet build C:\Work\Project\QQCPA\QQCPA\QQCPA.csproj`

### Task 0.2: 重写FileService使用FluentFTP

**Files:**
- Modify: `Services/FileService.cs`

- [ ] **Step 1: 改用FluentFTP重写FileService**

将现有基于FtpWebRequest的代码替换为FluentFTP的AsyncFtpClient:
- 构造函数: 从App.config读取FTP连接信息
- UploadFileAsync: 使用FluentFTP上传
- DownloadFileAsync: 使用FluentFTP下载
- OpenFileAsync: 下载到临时目录并打开
- DeleteFileAsync: 使用FluentFTP删除
- 保持现有 GetFiles / GetMyFiles 数据库查询逻辑不变

- [ ] **Step 2: 验证编译**

Run: `dotnet build C:\Work\Project\QQCPA\QQCPA\QQCPA.csproj`

### Task 0.3: 引入DevExpress SchedulerControl包

**Files:**
- Modify: `QQCPA.csproj`

- [ ] **Step 1: 添加DevExpress.Wpf.Scheduler包引用**

```xml
<PackageReference Include="DevExpress.Wpf.Scheduler" Version="25.2.*" />
```

- [ ] **Step 2: 还原并验证编译**

Run: `dotnet restore C:\Work\Project\QQCPA\QQCPA\QQCPA.csproj`
Run: `dotnet build C:\Work\Project\QQCPA\QQCPA\QQCPA.csproj`

### Task 0.4: 主窗口布局改造 - 左侧树形菜单

**Files:**
- Modify: `MainWindow.xaml`
- Modify: `MainWindow.xaml.cs`

- [ ] **Step 1: 重构MainWindow.xaml布局**

将当前顶部工具栏按钮布局替换为左侧树形菜单+右侧内容区布局:
```xml
<dx:ThemedWindow ...>
    <Grid>
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
        </Grid.RowDefinitions>
        
        <!-- 顶部: Logo + 标题栏 -->
        <Border Grid.Row="0" ...>
            <StackPanel Orientation="Horizontal">
                <Image Source="/Assets/Icons/..." Height="32"/>
                <TextBlock Text="QQCPA 项目管理" FontSize="18"/>
                <Button x:Name="BtnLogout" Content="退出"/>
            </StackPanel>
        </Border>
        
        <Grid Grid.Row="1">
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="220"/>
                <ColumnDefinition Width="*"/>
            </Grid.ColumnDefinitions>
            
            <!-- 左侧: 树形菜单 -->
            <Border Grid.Column="0" BorderBrush="#D0D0D0" BorderThickness="0,0,1,0">
                <TreeView x:Name="ModuleTree" .../>
            </Border>
            
            <!-- 右侧: 内容区 -->
            <ContentControl Grid.Column="1" x:Name="ContentArea" Margin="5"/>
        </Grid>
        
        <!-- 底部: 状态栏 -->
        <StatusBar Grid.Row="2" .../>
    </Grid>
</dx:ThemedWindow>
```

- [ ] **Step 2: 重构MainWindow.xaml.cs**

实现树形菜单的初始化与导航逻辑:
- 从Session.CurrentUser读取模块权限
- 递归构建TreeView节点 (绑定Sys_Module表, 根据Sys_RoleModule过滤)
- 节点选中事件: 根据模块的NavigateUri属性切换ContentArea内容
- 保持Logout逻辑不变

- [ ] **Step 3: 验证编译和运行**

Run: `dotnet build C:\Work\Project\QQCPA\QQCPA\QQCPA.csproj`
手动验证应用启动和导航

### Task 0.5: 配置FTP连接信息

**Files:**
- Modify: `App.config`

- [ ] **Step 1: 添加FTP连接设置**

在App.config的appSettings中添加:
```xml
<add key="FtpHost" value="localhost"/>
<add key="FtpPort" value="21"/>
<add key="FtpUsername" value="qqcpa"/>
<add key="FtpPassword" value="qqcpa123"/>
```

---

## Phase 1: 客户管理模块补全

### Task 1.1: 补全CustomerWindow - 所有字段

**Files:**
- Modify: `Views/CustomerManagement/CustomerWindow.xaml`
- Modify: `Views/CustomerManagement/CustomerWindow.xaml.cs`

- [ ] **Step 1: 补全XAML编辑字段**

CustOrganization实体共15个可编辑字段。当前只有6个字段(Name, OrgId, Address, Zipcode, Business, Description)。需要补全:
- CustomerCategory (下拉: SysDictionary中客户类别)
- Channel (下拉: CustChannel列表, 可搜索)
- Sales (开发人员选择)
- Status (下拉: 状态字典)
- OrganizationType (下拉: 组织形式字典)
- Trade (下拉: 所属行业字典)
- EstablishTime (日期选择器)
- CustomerType (客户类型下拉)
- OrganizationId (已有, 保留)

- [ ] **Step 2: 补全C#保存逻辑**

`BtnSave_Click` 需要保存所有15个字段的值到CustOrganization实体, 区分新增和编辑模式

- [ ] **Step 3: 更新CustomerListPage的Edit方法**

确保打开CustomerWindow时传入完整的实体对象以填充所有字段

### Task 1.2: 补全ContactListPage - 联系人列表

**Files:**
- Modify: `Views/CustomerManagement/ContactListPage.xaml`
- Modify: `Views/CustomerManagement/ContactListPage.xaml.cs`
- Create: `Views/CustomerManagement/ContactWindow.xaml`
- Create: `Views/CustomerManagement/ContactWindow.xaml.cs`

- [ ] **Step 1: 创建ContactWindow编辑窗口**

CustConnectionPerson实体字段:
- Name (姓名)
- Position (职位)
- Tel (电话)
- Mobile (手机)
- Email (邮箱)
- Qq (QQ号)
- CustID (所属客户, 下拉选择)

- [ ] **Step 2: 完善ContactListPage**

GridControl绑定CustConnectionPerson表, 关联查询CustOrganization获取客户名称, 工具栏新增/编辑/删除/刷新, 编辑按钮打开ContactWindow弹窗

### Task 1.3: 补全ContractWindow - 所有字段

**Files:**
- Modify: `Views/CustomerManagement/ContractWindow.xaml`
- Modify: `Views/CustomerManagement/ContractWindow.xaml.cs`

- [ ] **Step 1: 补全XAML编辑字段**

ContractBaseInfo实体主要字段:
- Name (合同名称)
- ContractNumber (合同编号)
- ContractCategory (合同类别)
- CustomerId (客户, 下拉选择)
- Amount (合同金额)
- SignDate (签订日期)
- BeginDate (开始日期)
- EndDate (截止日期)
- Status (状态)
- ChannelId (销售渠道)
- SalesUserId (销售人员)
- Description (说明)
- 其他字段...

- [ ] **Step 2: 补全C#保存逻辑**

保存所有字段, 新增时自动生成合同编号(根据ContractNumberRule规则)

### Task 1.4: 补全SalesChannelListPage - 销售渠道编辑

**Files:**
- Modify: `Views/CustomerManagement/SalesChannelListPage.xaml`
- Modify: `Views/CustomerManagement/SalesChannelListPage.xaml.cs`
- Create: `Views/CustomerManagement/SalesChannelWindow.xaml`
- Create: `Views/CustomerManagement/SalesChannelWindow.xaml.cs`

- [ ] **Step 1: 创建SalesChannelWindow**

CustChannel实体字段: Name, Description, Type, Status等

- [ ] **Step 2: 完善SalesChannelListPage**

添加新增/编辑弹窗功能

### Task 1.5: 补全OverviewPage - 客户管理首页

**Files:**
- Modify: `Views/CustomerManagement/OverviewPage.xaml`
- Modify: `Views/CustomerManagement/OverviewPage.xaml.cs`

- [ ] **Step 1: 完善导航按钮**

确保所有子功能按钮正确导航: 客户列表, 联系人列表, 合同列表, 销售渠道列表

---

## Phase 2: 财务管理模块补全

### Task 2.1: 补全InvoiceListPage - 发票管理

**Files:**
- Modify: `Views/FinanceManagement/InvoiceListPage.xaml`
- Modify: `Views/FinanceManagement/InvoiceListPage.xaml.cs`
- Create: `Views/FinanceManagement/InvoiceWindow.xaml`
- Create: `Views/FinanceManagement/InvoiceWindow.xaml.cs`

- [ ] **Step 1: 创建InvoiceWindow编辑窗口**

FinaInvoice实体字段:
- InvoiceNumber (发票编号)
- InvoiceDate (开票日期)
- Amount (金额)
- ContractId (关联合同, 下拉)
- CustomerId (客户, 下拉)
- Status (状态)
- Type (发票类型)
- Description (说明)
- 其他字段...

- [ ] **Step 2: 完善InvoiceListPage**

GridControl显示发票列表, 工具栏新增/编辑/删除/刷新, 编辑按钮打开InvoiceWindow

### Task 2.2: 补全收款管理

**Files:**
- Modify: `Views/FinanceManagement/RealCollectionListPage.xaml`
- Modify: `Views/FinanceManagement/RealCollectionListPage.xaml.cs`
- Modify: `Views/FinanceManagement/RealCollectionInfoWindow.xaml`
- Modify: `Views/FinanceManagement/RealCollectionInfoWindow.xaml.cs`

- [ ] **Step 1: 补全RealCollectionInfoWindow**

FinaRealCollection实体全部字段: 收款编号, 金额, 日期, 关联发票, 关联合同, 客户, 收款方式等

- [ ] **Step 2: 完善RealCollectionListPage**

完整CRUD功能

### Task 2.3: 补全付款管理

**Files:**
- Modify: `Views/FinanceManagement/PayableListPage.xaml`
- Modify: `Views/FinanceManagement/PayableListPage.xaml.cs`
- Modify: `Views/FinanceManagement/RealPayableControl.xaml`
- Modify: `Views/FinanceManagement/RealPayableControl.xaml.cs`

- [ ] **Step 1: 补全付款列表页面**

FinaRealPayable实体CRUD

- [ ] **Step 2: 补全应付管理**

HasPayablePage/HasPayableWindow - FinaHasPayable实体完整CRUD

### Task 2.4: 补全应收管理

**Files:**
- Modify: `Views/FinanceManagement/HasReceivedPage.xaml`
- Modify: `Views/FinanceManagement/HasReceivedPage.xaml.cs`
- Modify: `Views/FinanceManagement/HasReceivedWindow.xaml`
- Modify: `Views/FinanceManagement/HasReceivedWindow.xaml.cs`

- [ ] **Step 1: 补全HasReceived编辑**

FinaHasReceived实体全部字段

### Task 2.5: 补全财务汇总页面

**Files:**
- Modify: `Views/FinanceManagement/FinanceSummaryPage.xaml`
- Modify: `Views/FinanceManagement/FinanceSummaryPage.xaml.cs`
- Modify: `Views/FinanceManagement/ContractFinanceDataSummaryPage.xaml`
- Modify: `Views/FinanceManagement/ContractFinanceDataSummaryPage.xaml.cs`
- Modify: `Views/FinanceManagement/ProFinanceDataSummaryPage.xaml`
- Modify: `Views/FinanceManagement/ProFinanceDataSummaryPage.xaml.cs`

- [ ] **Step 1: 实现FinanceSummaryPage**

从空壳补全为有数据的汇总页面: 总应收, 总应付, 总实收, 总实付, 按时间段筛选

- [ ] **Step 2: 实现ContractFinanceDataSummaryPage**

按合同的财务汇总

- [ ] **Step 3: 实现ProFinanceDataSummaryPage**

按项目的财务汇总

---

## Phase 3: 项目管理模块补全

### Task 3.1: 补全ProjectWindow - 所有字段

**Files:**
- Modify: `Views/ProjectManagement/ProjectWindow.xaml`
- Modify: `Views/ProjectManagement/ProjectWindow.xaml.cs`

- [ ] **Step 1: 补全XAML编辑字段**

ProjBaseInfo实体主要可编辑字段 (~20个):
- Name, ProjectNumber (已有)
- ContractId (合同选择下拉)
- ReferenceId (地域选择)
- InstitutionId (机构选择)
- ServiceTypeId (服务类型选择)
- Annual (年度)
- Status (状态下拉)
- CustomerIds (客户多选)
- ServiceTargetIds (服务对象)
- BeginTime, CompleteTime, FinishTime (日期)
- SalesUserId (销售人员选择)
- PmuserId (项目经理选择)
- AssistantUserIds (项目助理选择)
- WorkMethod (工作方式)
- OrganizationId (组织)
- ChannelId (渠道)
- Description (已有)

- [ ] **Step 2: 补全C#保存逻辑**

区分新增和编辑模式, 保存所有字段值, 新增时自动生成项目编号

### Task 3.2: 补全ProjectDetailPage - 各Tab内容

**Files:**
- Modify: `Views/ProjectManagement/ProjectDetailPage.xaml`
- Modify: `Views/ProjectManagement/ProjectDetailPage.xaml.cs`

- [ ] **Step 1: 补全"基本信息"Tab**

显示所有项目基本信息字段 (只读)

- [ ] **Step 2: 补全"任务管理"Tab**

嵌入ProjTaskRecord的列表: 显示项目关联的所有任务记录, 支持新增/编辑/删除任务

- [ ] **Step 3: 补全"报告管理"Tab**

嵌入ProjReportInfo列表: 显示项目关联的报告, 支持新增/编辑/删除报告

- [ ] **Step 4: 补全"工作流"Tab**

嵌入ProjectFlowControl: 显示项目当前工作流节点状态

### Task 3.3: 实现ProjectFlowControl - 工作流可视化

**Files:**
- Modify: `Views/ProjectManagement/ProjectFlowControl.xaml`
- Modify: `Views/ProjectManagement/ProjectFlowControl.xaml.cs`

- [ ] **Step 1: 实现工作流流转图**

从空壳实现为可视化工作流节点状态显示: 查询Flow_DealTransation表获取流转记录, 以列表形式显示各节点审批状态和意见

### Task 3.4: 补全报告管理功能

**Files:**
- Modify: `Views/ProjectManagement/ReportInfoControl.xaml`
- Modify: `Views/ProjectManagement/ReportInfoControl.xaml.cs`
- Modify: `Views/ProjectManagement/ReportHistoryControl.xaml`
- Modify: `Views/ProjectManagement/ReportHistoryControl.xaml.cs`
- Modify: `Views/ProjectManagement/ReportHistoryWindow.xaml`
- Modify: `Views/ProjectManagement/ReportHistoryWindow.xaml.cs`

- [ ] **Step 1: 补全ReportInfoControl**

项目报告基本信息展示和编辑

- [ ] **Step 2: 补全报告历史功能**

ReportHistoryControl/ReportHistoryWindow实现报告修改历史查看

### Task 3.5: 实现StaffSchedulePage - 人员排班日历

**Files:**
- Modify: `Views/ProjectManagement/StaffSchedulePage.xaml`
- Modify: `Views/ProjectManagement/StaffSchedulePage.xaml.cs`

- [ ] **Step 1: 使用DevExpress SchedulerControl重写StaffSchedulePage**

将当前的简单列表替换为DevExpress SchedulerControl:
- 日/周/月视图切换
- 显示项目人员排班信息
- 支持新增/编辑排班约会
- 数据源绑定到Proj_GroupMembers和排班相关表

### Task 3.6: 补全MonitorListPage和ServiceProjectListPage

**Files:**
- Modify: `Views/ProjectManagement/MonitorListPage.xaml`
- Modify: `Views/ProjectManagement/MonitorListPage.xaml.cs`
- Modify: `Views/ProjectManagement/ServiceProjectListPage.xaml`
- Modify: `Views/ProjectManagement/ServiceProjectListPage.xaml.cs`

- [ ] **Step 1: 完善MonitorListPage**

项目监控面板: 显示项目进度状态, 逾期预警

- [ ] **Step 2: 完善ServiceProjectListPage**

服务项目列表: 显示类型为服务的项目

---

## Phase 4: 知识管理模块补全

### Task 4.1: 实现FileManagementPage - 文件管理

**Files:**
- Modify: `Views/KnowledgeManagement/FileManagementPage.xaml`
- Modify: `Views/KnowledgeManagement/FileManagementPage.xaml.cs`
- Modify: `Views/KnowledgeManagement/FileInformationWindow.xaml`
- Modify: `Views/KnowledgeManagement/FileInformationWindow.xaml.cs`

- [ ] **Step 1: 实现文件树形目录**

左侧: TreeView显示File_Management表的文件目录结构
右侧: GridControl显示当前目录下的文件列表

- [ ] **Step 2: 实现文件操作**

通过FluentFTP FileService实现: 上传文件, 下载文件, 删除文件, 新建文件夹

- [ ] **Step 3: 补全FileInformationWindow**

文件属性编辑: 名称, 描述, 分类, 权限等

### Task 4.2: 实现FileSearchPage - 文件搜索

**Files:**
- Modify: `Views/KnowledgeManagement/FileSearchPage.xaml`
- Modify: `Views/KnowledgeManagement/FileSearchPage.xaml.cs`

- [ ] **Step 1: 实现文件搜索功能**

搜索框 + GridControl结果列表: 按文件名、上传人、日期范围搜索File_Management表

### Task 4.3: 补全通知公告管理

**Files:**
- Modify: `Views/KnowledgeManagement/InfoPage.xaml`
- Modify: `Views/KnowledgeManagement/InfoPage.xaml.cs`

- [ ] **Step 1: 完善InfoPage**

SysInformation表的CRUD: 标题, 内容, 发布人, 发布时间, 阅读状态
通知详情页显示完整内容和阅读记录

---

## Phase 5: 人事管理模块补全

### Task 5.1: 补全PersonnelPage - 人员编辑Tab

**Files:**
- Modify: `Views/PersonnelManagement/PersonnelPage.xaml`
- Modify: `Views/PersonnelManagement/PersonnelPage.xaml.cs`

- [ ] **Step 1: 补全"基本信息"Tab**

PersEmployInfo实体全部字段: 姓名, 性别, 出生日期, 身份证号, 学历, 专业, 毕业院校, 入职日期, 转正日期, 职位等

- [ ] **Step 2: 补全"职位变动"Tab**

显示PersPositionChange表的职位变动历史记录列表

- [ ] **Step 3: 补全"从业信息"Tab**

从业人员注册信息等

### Task 5.2: 补全PersonnelListPage - CRUD功能

**Files:**
- Modify: `Views/PersonnelManagement/PersonnelListPage.xaml`
- Modify: `Views/PersonnelManagement/PersonnelListPage.xaml.cs`

- [ ] **Step 1: 添加新增/编辑/删除功能**

目前只有Refresh按钮, 需要添加新增/编辑/删除按钮, 编辑打开PersonnelPage

### Task 5.3: 补全PerformanceListPage和ReportListPage

**Files:**
- Modify: `Views/PersonnelManagement/PerformanceListPage.xaml`
- Modify: `Views/PersonnelManagement/PerformanceListPage.xaml.cs`
- Modify: `Views/PersonnelManagement/ReportListPage.xaml`
- Modify: `Views/PersonnelManagement/ReportListPage.xaml.cs`

- [ ] **Step 1: 完善PerformanceListPage**

绩效考核数据展示 (读取相关表)

- [ ] **Step 2: 完善ReportListPage**

日报列表: 读取PersDailyReport表, 按日期/人员筛选

### Task 5.4: 补全通知公告

**Files:**
- Modify: `Views/PersonnelManagement/InfoListPage.xaml`
- Modify: `Views/PersonnelManagement/InfoListPage.xaml.cs`
- Modify: `Views/PersonnelManagement/InformationInfoPage.xaml`
- Modify: `Views/PersonnelManagement/InformationInfoPage.xaml.cs`

- [ ] **Step 1: 完善人事通知公告列表和详情**

类似知识管理的通知公告, 范围为人事模块相关

---

## Phase 6: 个人管理模块补全

### Task 6.1: 补全ProfilePage和UserEditPage

**Files:**
- Modify: `Views/PersonalManagement/ProfilePage.xaml`
- Modify: `Views/PersonalManagement/ProfilePage.xaml.cs`
- Modify: `Views/PersonalManagement/UserEditPage.xaml`
- Modify: `Views/PersonalManagement/UserEditPage.xaml.cs`

- [ ] **Step 1: 完善ProfilePage**

显示当前登录用户的完整信息: 姓名, 角色, 部门, 联系方式等

- [ ] **Step 2: 完善UserEditPage**

个人资料编辑: 修改密码, 修改联系方式等

### Task 6.2: 补全消息管理

**Files:**
- Modify: `Views/PersonalManagement/MessagePage.xaml`
- Modify: `Views/PersonalManagement/MessagePage.xaml.cs`
- Modify: `Views/PersonalManagement/MessageInfoPage.xaml`
- Modify: `Views/PersonalManagement/MessageInfoPage.xaml.cs`

- [ ] **Step 1: 完善MessagePage**

通过MessageService显示当前用户的消息列表, 标记已读/未读, 删除

- [ ] **Step 2: 完善MessageInfoPage**

显示消息详情

### Task 6.3: 补全"我的"列表页面

**Files:**
- Modify: `Views/PersonalManagement/MyProjectListPage.xaml`
- Modify: `Views/PersonalManagement/MyProjectListPage.xaml.cs`
- Modify: `Views/PersonalManagement/MyReportListPage.xaml`
- Modify: `Views/PersonalManagement/MyReportListPage.xaml.cs`
- Modify: `Views/PersonalManagement/MyFilePage.xaml`
- Modify: `Views/PersonalManagement/MyFilePage.xaml.cs`
- Modify: `Views/PersonalManagement/MySchedulePage.xaml`
- Modify: `Views/PersonalManagement/MySchedulePage.xaml.cs`
- Modify: `Views/PersonalManagement/MyFinanceSummaryPage.xaml`
- Modify: `Views/PersonalManagement/MyFinanceSummaryPage.xaml.cs`

- [ ] **Step 1: 完善MyProjectListPage**

按当前用户ID过滤ProjBaseInfo表(PM或成员)

- [ ] **Step 2: 完善MyReportListPage**

按当前用户过滤报告列表

- [ ] **Step 3: 完善MyFilePage**

按当前用户过滤文件列表, 通过FileService操作

- [ ] **Step 4: 完善MySchedulePage**

使用DevExpress SchedulerControl展示个人日程

- [ ] **Step 5: 完善MyFinanceSummaryPage**

按当前用户维度汇总个人相关财务数据

---

## Phase 7: 系统管理模块补全

### Task 7.1: 补全UserPage和UserEditWindow

**Files:**
- Modify: `Views/SystemManagement/UserPage.xaml`
- Modify: `Views/SystemManagement/UserPage.xaml.cs`
- Modify: `Views/SystemManagement/UserEditWindow.xaml`
- Modify: `Views/SystemManagement/UserEditWindow.xaml.cs`

- [ ] **Step 1: 补全UserEditWindow**

SysUser实体全部字段: LoginName, Name, Password, Email, Phone, Position, Organization, Institution, Status, Role分配等

### Task 7.2: 补全RolePage和RoleEditWindow

**Files:**
- Modify: `Views/SystemManagement/RolePage.xaml`
- Modify: `Views/SystemManagement/RolePage.xaml.cs`
- Modify: `Views/SystemManagement/RoleEditWindow.xaml`
- Modify: `Views/SystemManagement/RoleEditWindow.xaml.cs`

- [ ] **Step 1: 补全RoleEditWindow**

目前已有部分实现, 补全: Name, Description, 模块权限Grid(已部分实现, 需验证), 保存角色后更新SysRoleModule关联

### Task 7.3: 补全字典管理

**Files:**
- Modify: `Views/SystemManagement/DictionaryPage.xaml`
- Modify: `Views/SystemManagement/DictionaryPage.xaml.cs`

- [ ] **Step 1: 实现SysDictionary的CRUD**

分类树 + 字典项GridControl, 新增/编辑/删除字典项

### Task 7.4: 补全组织和机构管理

**Files:**
- Modify: `Views/SystemManagement/OrganizationPage.xaml`
- Modify: `Views/SystemManagement/OrganizationPage.xaml.cs`
- Modify: `Views/SystemManagement/InstitutionPage.xaml`
- Modify: `Views/SystemManagement/InstitutionPage.xaml.cs`

- [ ] **Step 1: 完善OrganizationPage**

SysOrganization表的CRUD, 树形结构展示

- [ ] **Step 2: 完善InstitutionPage**

SysInstitution表的CRUD

### Task 7.5: 补全工作流管理

**Files:**
- Modify: `Views/SystemManagement/WorkflowPage.xaml`
- Modify: `Views/SystemManagement/WorkflowPage.xaml.cs`
- Modify: `Views/SystemManagement/WorkFlowNodePage.xaml`
- Modify: `Views/SystemManagement/WorkFlowNodePage.xaml.cs`
- Modify: `Views/SystemManagement/WorkFlowNodeEditWindow.xaml`
- Modify: `Views/SystemManagement/WorkFlowNodeEditWindow.xaml.cs`
- Modify: `Views/SystemManagement/WorkFlowFormTypeEditWindow.xaml`
- Modify: `Views/SystemManagement/WorkFlowFormTypeEditWindow.xaml.cs`

- [ ] **Step 1: 补全WorkflowPage**

FlowBaseInfo表CRUD: 工作流名称, 描述, 关联表单类型

- [ ] **Step 2: 补全WorkFlowNodePage**

工作流节点管理: 节点列表(含排序上下移动), 节点编辑

- [ ] **Step 3: 补全WorkFlowNodeEditWindow**

FlowNode实体全部字段编辑: 节点名称, 审批人, 流转方式, 通知设置等

### Task 7.6: 补全其他系统管理页面

**Files:**
- Modify: `Views/SystemManagement/LogPage.xaml`
- Modify: `Views/SystemManagement/LogPage.xaml.cs`
- Modify: `Views/SystemManagement/AuthorityPage.xaml`
- Modify: `Views/SystemManagement/AuthorityPage.xaml.cs`
- Modify: `Views/SystemManagement/ProjectNumberPage.xaml`
- Modify: `Views/SystemManagement/ProjectNumberPage.xaml.cs`
- Modify: `Views/SystemManagement/OtherPage.xaml`
- Modify: `Views/SystemManagement/OtherPage.xaml.cs`

- [ ] **Step 1: 完善LogPage**

SysUserLog表查询展示 (只读Grid), 按用户/时间/操作类型筛选

- [ ] **Step 2: 完善AuthorityPage**

权限查看页面: 按角色显示模块权限矩阵

- [ ] **Step 3: 完善ProjectNumberPage**

ProjNumberRule表的CRUD: 编辑项目编号生成规则

- [ ] **Step 4: 完善OtherPage**

其他系统设置

---

## Phase 8: 最终验证

### Task 8.1: 全局验证和修复

- [ ] **Step 1: 编译验证**

Run: `dotnet build C:\Work\Project\QQCPA\QQCPA\QQCPA.csproj`
确保零编译错误

- [ ] **Step 2: 数据库连接验证**

启动应用, 验证所有模块的数据库操作正常

- [ ] **Step 3: 权限验证**

用不同角色账号登录, 验证模块权限过滤正常

- [ ] **Step 4: 文件管理验证**

验证FluentFTP文件上传/下载/删除功能正常

- [ ] **Step 5: 日程控件验证**

验证DevExpress SchedulerControl功能正常
