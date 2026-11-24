# Entity Model

> 输入：`docs/requirements.md`、设计文档 §5–§6。DB-first：列名与 `QQCPA/Models/*.cs`（数据库实际结构）一致，本应用不建迁移。
> 外部边界（本模型不映射）：`SYS_MODULE (ModuleID, ModuleName, ParentModuleID, NavigateUri, isPublic)` 权限模块表（`SYS_ROLE_MODULE` 引用之）；`FLOW_BASE_INFO`、`FLOW_OPINION`（流程引擎配套表，仅经 `FLOW_DEAL_TRANSATION` 只读联查）。

## Entity Relationship Diagram

```mermaid
erDiagram
    CUST_CHANNEL ||--o{ CUST_ORGANIZATION : "归属渠道"
    CUST_ORGANIZATION ||--o{ CUST_CONNECTION_PERSON : "客户联系人"
    CUST_CHANNEL ||--o{ CONTRACT_BASE_INFO : "合同渠道"
    SYS_REFERENCE_NUMBER ||--o{ PROJ_BASE_INFO : "文号"
    SYS_INSTITUTION ||--o{ PROJ_BASE_INFO : "机构"
    SYS_INSTITUTION ||--o{ SYS_ORGANIZATION : "机构部门"
    SYS_ORGANIZATION ||--o{ SYS_ORGANIZATION : "上级部门"
    SYS_REFERENCE_NUMBER ||--o{ SYS_REFERENCE_NUMBER : "上级文号"
    SYS_FILE_DICTIONARY ||--o{ PROJ_BASE_INFO : "服务类型"
    SYS_FILE_DICTIONARY ||--o{ PROJ_REPORT_INFO : "服务子类"
    SYS_USER ||--o{ PROJ_BASE_INFO : "业务人员/项目经理"
    PROJ_BASE_INFO }o--|| CONTRACT_BASE_INFO : "挂接合同"
    PROJ_BASE_INFO ||--o{ PROJ_REPORT_INFO : "项目报告"
    CUST_ORGANIZATION ||--o{ PROJ_REPORT_INFO : "服务单位"
    PROJ_REPORT_INFO ||--o{ PROJ_SIGN_REPORT : "签字/修改记录"
    SYS_USER ||--o{ SYS_USER_ROLE : "用户-角色"
    SYS_ROLE ||--o{ SYS_USER_ROLE : "角色-用户"
    SYS_ROLE ||--o{ SYS_ROLE_MODULE : "角色-模块权限"
    SYS_USER ||--o| SYS_USER_DINGTALK : "一对一映射"
    SYS_USER ||--o{ SYS_USER_LOG : "操作日志"
    FLOW_NODE ||--o{ FLOW_DEAL_TRANSATION : "节点流转"
```

> 说明：`PROJ_BASE_INFO.TransationGUID` / `PROJ_REPORT_INFO.TransationGUID` 与 `FLOW_DEAL_TRANSATION.TransationGUID` 是弱关联（无外键，按 GUID 字符串匹配）；多个 CSV 字段（Sales/CustomerIDs/AccountantLeader 等）存储 `SYS_USER.UserID` 列表，非外键。

### CUST_ORGANIZATION

客户档案（外部客户机构）。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| CustID | 客户标识 | Long | 19 | Primary Key, Sequence |
| Name | 客户名称 | String | 100 | Not Null |
| CustomerCategory | 客户类别（字典编码） | Integer | 10 | Optional |
| CustomerType | 服务类型（字典编码） | Integer | 10 | Optional |
| Channel | 销售渠道 ID | Long | 19 | Optional, Foreign Key (CUST_CHANNEL.ChannelID) |
| Sales | 业务人员 ID 的 CSV | String | 500 | Optional |
| SalesName | 业务人员姓名快照 | String | 800 | Optional |
| Status | 状态（字典编码，活动 44） | Integer | 10 | Optional |
| OrganizationType | 组织形式（字典编码） | Integer | 10 | Optional |
| Trade | 所属行业（字典编码） | Integer | 10 | Optional |
| Address | 地址 | String | 250 | Optional |
| Zipcode | 邮编 | String | 20 | Optional |
| BusinessDescription | 业务说明 | String | 500 | Optional |
| Description | 备注 | String | 300 | Optional |
| EstablishTime | 成立日期 | DateTime | - | Optional |
| CreateTime | 创建时间 | DateTime | - | Optional |
| CreateUserID | 创建人 | Long | 19 | Optional |
| OrganizationID | 负责部门 | String | 30 | Optional |
| ReaderID | 可读人 ID 列表 | String | 500 | Optional |
| EditorID | 可编辑人 ID 列表 | String | 500 | Optional |

#### Constraints

- 客户名称（Name）不允许与既有客户（含已停用）重复（应用层校验）。

### CUST_CONNECTION_PERSON

客户联系人。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| ID | 联系人标识 | Long | 19 | Primary Key, Sequence |
| CustID | 所属客户 | Long | 19 | Not Null, Foreign Key (CUST_ORGANIZATION.CustID) |
| Name | 姓名 | String | 20 | Not Null |
| EnglishName | 英文名 | String | 30 | Optional |
| Sex | 性别 | String | 1 | Optional |
| Department | 部门 | String | 50 | Optional |
| Post | 职务 | String | 50 | Optional |
| OfficePhone | 办公电话 | String | 30 | Optional |
| Cellphone | 手机 | String | 20 | Optional |
| Email | 电子邮件 | String | 50 | Optional, Format: Email |
| Qq | QQ 号 | String | 20 | Optional |
| Msn | MSN | String | 50 | Optional |
| Birthday | 出生日期 | Date | - | Optional |
| Address | 地址 | String | 200 | Optional |
| Des | 说明 | String | 500 | Optional |
| CreateTime | 创建时间 | DateTime | - | Optional |
| CreateUserID | 创建人 | Long | 19 | Optional |

### CUST_CHANNEL

销售渠道。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| ChannelID | 渠道标识 | Long | 19 | Primary Key, Sequence |
| Name | 渠道名称 | String | 50 | Not Null |
| OrganizationType | 组织形式（字典编码） | Integer | 10 | Optional |
| Source | 来源（字典编码） | Integer | 10 | Optional |
| Status | 状态（字典编码） | Integer | 10 | Optional |
| Sales | 业务人员 ID 的 CSV | String | 500 | Optional |
| Role | 保留字段 | Integer | 10 | Optional |
| FoundTime | 渠道创建时间 | DateTime | - | Optional |
| Des | 说明 | String | 250 | Optional |
| CreateTime | 记录创建时间 | DateTime | - | Optional |
| CreateUserID | 创建人 | Long | 19 | Optional |
| ReaderID | 可读人 ID 列表 | String | 500 | Optional |
| EditorID | 可编辑人 ID 列表 | String | 500 | Optional |

#### Constraints

- 渠道名称（Name）不允许同名（应用层校验）。

### PROJ_BASE_INFO

业务项目主档。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| ProjectID | 项目标识 | Long | 19 | Primary Key, Sequence |
| Name | 项目名称（自动生成） | String | 100 | Not Null |
| ContractID | 挂接合同 | Long | 19 | Not Null, Foreign Key (CONTRACT_BASE_INFO.ContractID) |
| ReferenceID | 文号 | Integer | 10 | Not Null, Foreign Key (SYS_REFERENCE_NUMBER.ReferenceID) |
| InstitutionID | 机构 | Integer | 10 | Not Null, Foreign Key (SYS_INSTITUTION.InstitutionID) |
| ServiceTypeID | 服务类型 | Long | 19 | Not Null, Foreign Key (SYS_FILE_DICTIONARY.FileDictionaryID) |
| SubServiceTypeID | 子服务类型 | Long | 19 | Optional, Foreign Key (SYS_FILE_DICTIONARY.FileDictionaryID) |
| Annual | 年度 | String | 4 | Not Null |
| SequenceNumber | 编号序号（SP 生成） | String | 10 | Optional |
| ProjectNumber | 项目编号（SP 生成） | String | 500 | Optional |
| Status | 状态 | Integer | 10 | Not Null, Values: 90, 92, 93, 94, 95, 96 |
| OrganizationID | 部门 | String | 30 | Optional |
| ChannelID | 销售渠道 | Long | 19 | Optional, Foreign Key (CUST_CHANNEL.ChannelID) |
| SalesUserID | 业务人员 | Long | 19 | Optional, Foreign Key (SYS_USER.UserID) |
| CustomerIDs | 客户 ID 的 CSV | String | 100 | Optional |
| ServiceTargetIDs | 服务对象 ID 的 CSV | String | 100 | Optional |
| PMUserID | 项目经理 | Long | 19 | Optional, Foreign Key (SYS_USER.UserID) |
| AssistantUserIDs | 项目助理 ID 的 CSV | String | 200 | Optional |
| AssistantUserName | 助理姓名快照 | String | 100 | Optional |
| WorkMethod | 工作方式（项目字典编码） | Integer | 10 | Optional |
| TransationGUID | 流程关联 GUID | String | 50 | Optional |
| BeginTime | 开始日期 | DateTime | - | Optional |
| CompleteTime | 完成日期 | DateTime | - | Optional |
| FinishTime | 结束日期 | DateTime | - | Optional |
| OutBeginDate | 外勤开始 | DateTime | - | Optional |
| OutEndDate | 外勤结束 | DateTime | - | Optional |
| WorkEndDate | 工作结束 | DateTime | - | Optional |
| IsPerformance | 参与绩效 | Boolean | 1 | Optional |
| Description | 说明 | String | 300 | Optional |
| CreateTime | 创建时间 | DateTime | - | Optional |
| CreateUserID | 创建人 | Long | 19 | Optional |
| BBSFormID | 论坛帖 ID | Long | 19 | Optional |
| ReaderID / EditorID | 可读/可编辑人 ID 列表 | String | 500 | Optional |

#### Constraints

- 同年度 + 同服务类型 + 同子服务类型（NULL 视为 0）+ 客户集合有交集 → 视为重复项目（应用层校验）。
- 状态 0 为 WPF 重写期遗留值，语义等同 90（未启动）。
- 项目编号由 WPF 流程存储过程生成，本应用新建时不生成。

### PROJ_REPORT_INFO

项目报告。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| ReportID | 报告标识 | Long | 19 | Primary Key, Sequence |
| ProjectID | 所属项目 | Long | 19 | Not Null, Foreign Key (PROJ_BASE_INFO.ProjectID) |
| ReportName | 报告名称（自动生成） | String | 200 | Optional |
| ReportNumber | 报告编号（自动生成） | String | 300 | Optional, Unique |
| SunReportNumber | 子编号 | String | 500 | Optional |
| SunServiceTypeID | 服务子类 | Long | 19 | Optional, Foreign Key (SYS_FILE_DICTIONARY.FileDictionaryID) |
| ServiceCampanyID | 服务单位 | Long | 19 | Optional, Foreign Key (CUST_ORGANIZATION.CustID) |
| ReportNum | 报告份数 | Integer | 10 | Optional, Min: 0, Max: 999 |
| ReportType | 报告形式（项目字典编码） | Integer | 10 | Optional |
| PreventMark | 防伪编号 | String | 20 | Optional |
| AccountantLeader | 签字人 ID 的 CSV | String | 50 | Optional |
| TakenPerson | 领取人 | String | 20 | Optional |
| TakenType | 领取方式（项目字典编码） | Integer | 10 | Optional |
| TakenTime | 领取时间 | DateTime | - | Optional |
| Status | 状态 | Integer | 10 | Optional, Values: 90, 92, 93, 94, 95, 96 |
| BeginTime | 开始日期 | DateTime | - | Optional |
| EndTime | 结束日期 | DateTime | - | Optional |
| ReportTime | 报告日期 | DateTime | - | Optional |
| SignTime / SignTime2 | 签字时间 | DateTime | - | Optional |
| Leader / Opinion / Service / ServiceContent | 保留字段 | String | 20-50 | Optional |
| TransationGUID | 流程关联 GUID | String | 50 | Optional |
| ReportFolderName | 报告文件夹名（本应用不写） | String | 300 | Optional |
| CreateTime | 创建时间 | DateTime | - | Optional |
| CreateUserID | 创建人 | Long | 19 | Optional |

#### Constraints

- ReportNumber 生成后不可变；非空值全局唯一（数据库过滤唯一索引 UX_Proj_ReportInfo_ReportNumber）。
- 报告名称 = 项目名 + "-" + 子服务类名（≤200，应用层生成）。

### PROJ_SIGN_REPORT

报告签字与修改记录。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| SignReportID | 记录标识 | Long | 19 | Primary Key, Sequence |
| ReportID | 所属报告 | Long | 19 | Not Null, Foreign Key (PROJ_REPORT_INFO.ReportID) |
| Title | 修改原因 | String | 50 | Not Null |
| Opinion | 审核意见 | String | 500 | Optional |
| SignTime | 修改时间 | DateTime | - | Optional |
| Status | 状态 | Integer | 10 | Optional |
| isReceiveReport | 回收报告 | Boolean | 1 | Optional |
| TransationGUID | 流程关联 GUID | String | 50 | Optional |
| ModifyNumber | 修改编号（自动生成） | String | 300 | Optional |
| ModifyFolderName | 修改文件夹名（本应用不写） | String | 300 | Optional |
| CreateTime | 创建时间 | DateTime | - | Optional |
| CreateUserID | 创建人 | Long | 19 | Optional |

#### Constraints

- 存在任何 PROJ_SIGN_REPORT 记录的报告不可删除（应用层校验）。

### CONTRACT_BASE_INFO

合同（项目自动创建/同步）。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| ContractID | 合同标识 | Long | 19 | Primary Key, Sequence |
| Name | 合同名称（自动合同=项目名） | String | 100 | Optional |
| InstitutionID | 机构 | String | 50 | Not Null |
| Status | 状态 | Integer | 10 | Not Null, Values: 206, 208, 210 |
| ChannelID | 销售渠道 | Long | 19 | Optional, Foreign Key (CUST_CHANNEL.ChannelID) |
| SalesUserID | 业务人员 | String | 100 | Optional |
| Customers | 客户 ID 的 CSV | String | 100 | Optional |
| ServiceOrganization | 服务对象 ID 的 CSV | String | 100 | Optional |
| Annual | 年度 | String | 4 | Optional |
| SequenceNumber | 编号序号（SP 生成） | String | 10 | Optional |
| ContractNumber | 合同编号（SP 生成） | String | 300 | Optional |
| BeginDate | 开始日期 | DateTime | - | Optional |
| EndDate | 结束日期 | DateTime | - | Optional |
| Description | 说明 | String | 300 | Optional |
| IsAutoCreated | 是否项目自动创建 | Boolean | 1 | Not Null |
| IsSettlement / IsReturn | 保留标志 | Boolean | 1 | Optional |
| CreateTime | 创建时间 | DateTime | - | Optional |
| CreateUserID | 创建人 | Long | 19 | Optional |
| InstitutionName / SalesName / ChannelName | 展示快照列 | String | 100 | Optional |
| ReaderID / EditorID | 可读/可编辑人 ID 列表 | String | 500 | Optional |

#### Constraints

- 历史合同（IsAutoCreated = false）永不被自动同步或删除。
- 孤立自动合同仅在无其他项目/财务行引用时才随项目删除（应用层校验）。

### SYS_USER

系统用户。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| UserID | 用户标识 | Long | 19 | Primary Key, Sequence |
| UserGUID | 用户 GUID | String | 50 | Not Null |
| LoginName | 登录名 | String | 50 | Not Null |
| Name | 姓名 | String | 50 | Not Null |
| Sex | 性别 | String | 20 | Not Null |
| Status | 状态 | Integer | 10 | Not Null, Values: 0, 1, 27, 28, 29 |
| EncryptPassword | 密码（明文或 MD5，存量兼容） | String | 100 | Not Null |
| OrganizationID | 所属组织 | String | 30 | Optional |
| Level | 级别 | String | 20 | Optional |
| Position | 职位 | String | 20 | Optional |
| Phone / CellPhone / Email / Msn / Qq | 联系方式 | String | 20-100 | Optional |
| FamilyRegister / Education / TopDegree / Profession / GraduateSchool / Professional | 人事档案字段 | String | 20-50 | Optional |
| Qualification | 资质 | String | 20 | Optional |
| Address | 地址 | String | 200 | Optional |
| Birthday | 生日 | Date | - | Optional |
| EmergencyPerson / EmergencyPhone | 紧急联系人 | String | 10-20 | Optional |
| Description | 说明 | String | 500 | Optional |
| CreateTime / ModifyTime | 创建/修改时间 | DateTime | - | Optional |
| CreateUserID | 创建人 | Long | 19 | Optional |

#### Constraints

- `Status ∈ (0,29)`（离职/终止）的账号拒绝登录与绑定。

### SYS_USER_ROLE

用户-角色关联。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| UserID | 用户 | Long | 19 | Primary Key, Foreign Key (SYS_USER.UserID) |
| RoleID | 角色 | Integer | 10 | Primary Key, Foreign Key (SYS_ROLE.RoleID) |
| CreateTime | 创建时间 | DateTime | - | Optional |
| CreateUserID | 创建人 | Long | 19 | Optional |

### SYS_ROLE

角色。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| RoleID | 角色标识 | Integer | 10 | Primary Key, Sequence |
| Name | 角色名 | String | 20 | Not Null |
| Category | 类别 | String | 10 | Optional |
| Description | 说明 | String | 500 | Optional |
| Sort | 排序 | Integer | 10 | Optional |
| CreateTime | 创建时间 | DateTime | - | Optional |
| CreateUserID | 创建人 | Long | 19 | Optional |

### SYS_ROLE_MODULE

角色-模块权限位。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| RoleID | 角色 | Integer | 10 | Primary Key, Foreign Key (SYS_ROLE.RoleID) |
| ModuleID | 模块 | String | 15 | Primary Key, Foreign Key (SYS_MODULE.ModuleID) |
| CanLook | 可查看 | Boolean | 1 | Optional |
| CanCreate | 可新建 | Boolean | 1 | Optional |
| CanModify | 可修改 | Boolean | 1 | Optional |
| CanDelete | 可删除 | Boolean | 1 | Optional |
| CanManage | 可管理 | Boolean | 1 | Optional |
| CreateTime | 创建时间 | DateTime | - | Optional |
| CreateUserID | 创建人 | Long | 19 | Optional |

#### Constraints

- 同一用户多角色的权限位按并集聚合（应用层）。

### SYS_DICTIONARY

通用字典（TableName+Type 定位，如 CustomerType/Status/Industry）。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| DictionaryID | 字典标识 | Integer | 10 | Primary Key, Sequence |
| TableName | 所属表名 | String | 50 | Optional |
| Type | 字典类型 | String | 20 | Not Null |
| Name | 字典文本 | String | 50 | Not Null |
| DicValue | 字典值 | Integer | 10 | Optional |
| Sort | 排序 | Integer | 10 | Optional |
| Des | 说明 | String | 100 | Optional |
| CreateTime | 创建时间 | DateTime | - | Optional |
| CreateUserID | 创建人 | Long | 19 | Optional |

### SYS_FILE_DICTIONARY

文件/服务类型字典（层级树，ServiceSystem 用于服务类型）。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| FileDictionaryID | 节点标识 | Long | 19 | Primary Key, Sequence |
| FileType | 类型域 | String | 20 | Optional |
| Name | 名称 | String | 50 | Not Null |
| ParentID | 父节点 | Long | 19 | Optional, Foreign Key (SYS_FILE_DICTIONARY.FileDictionaryID) |
| Level | 层级 | Integer | 10 | Optional |
| isHaveSun | 有子节点 | Boolean | 1 | Optional |
| Path | 路径 | String | 250 | Optional |
| Sort | 排序 | Integer | 10 | Optional |
| CreateTime | 创建时间 | DateTime | - | Optional |
| CreateUserID | 创建人 | Long | 19 | Optional |

### SYS_PROJECT_DICTIONARY

项目字典（报告形式 ReportType/领取方式 TakenType/工作方式等，Service 非空行用于工作方式）。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| ProjectDictionaryID | 字典标识 | Integer | 10 | Primary Key, Sequence |
| ProjectDictionary | 类型名 | String | 20 | Not Null |
| Service | 关联服务值 | Integer | 10 | Optional |
| Name | 字典文本 | String | 50 | Optional |
| Sort | 排序 | Integer | 10 | Optional |
| CreateTime | 创建时间 | DateTime | - | Optional |
| CreateUserID | 创建人 | Long | 19 | Optional |

### SYS_INSTITUTION

机构。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| InstitutionID | 机构标识 | Integer | 10 | Primary Key, Sequence |
| Name | 名称 | String | 100 | Not Null |
| ShortName | 简称 | String | 20 | Not Null |
| LegalPerson | 法人 | String | 20 | Optional |
| ConnetPerson | 联系人 | String | 20 | Optional |
| Phone / Fax / ZipCode / Address / Info | 联系与地址信息 | String | 20-500 | Optional |
| CreateInstitutionTime | 成立日期 | DateTime | - | Optional |
| Sort | 排序 | Integer | 10 | Optional |
| CreateTime | 创建时间 | DateTime | - | Optional |
| CreateUserID | 创建人 | Long | 19 | Optional |

### SYS_ORGANIZATION

部门（组织）。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| OrganizationID | 部门标识 | String | 30 | Primary Key |
| Name | 名称 | String | 100 | Not Null |
| InstitutionID | 所属机构 | Integer | 10 | Optional, Foreign Key (SYS_INSTITUTION.InstitutionID) |
| ShortName / Type / Leader / ConnetPerson | 属性字段 | String | 20-50 | Optional |
| Phone / Fax / Address | 联系信息 | String | 30-250 | Optional |
| ParentOrganizationID | 上级部门 | String | 30 | Optional, Foreign Key (SYS_ORGANIZATION.OrganizationID) |
| Description | 说明 | String | 500 | Optional |
| Sort | 排序 | Integer | 10 | Optional |
| CreateOrganizationTime / CreateTime | 创建时间 | DateTime | - | Optional |
| CreateUserID | 创建人 | Long | 19 | Optional |

### SYS_REFERENCE_NUMBER

文号。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| ReferenceID | 文号标识 | Integer | 10 | Primary Key, Sequence |
| Name | 名称 | String | 30 | Not Null |
| ShortName | 简称 | String | 10 | Not Null |
| ParentID | 上级 | Integer | 10 | Optional, Foreign Key (SYS_REFERENCE_NUMBER.ReferenceID) |
| Description | 说明 | String | 500 | Optional |
| CreateTime | 创建时间 | DateTime | - | Optional |
| CreateUserID | 创建人 | Long | 19 | Optional |

### SYS_USER_DINGTALK

钉钉用户 ↔ 系统用户一对一映射。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| DingTalkMapID | 映射标识 | Long | 19 | Primary Key, Sequence |
| UserID | 系统用户 | Long | 19 | Not Null, Unique, Foreign Key (SYS_USER.UserID) |
| DingTalkUserID | 钉钉 userid | String | 64 | Not Null, Unique |
| DingTalkName | 钉钉姓名快照 | String | 50 | Optional |
| DingTalkDept | 钉钉部门快照 | String | 200 | Optional |
| MatchType | 匹配方式 | String | 10 | Not Null, Values: auto, manual |
| SyncTime | 最近同步/绑定时间 | DateTime | - | Not Null |
| CreateTime | 创建时间 | DateTime | - | Not Null |

#### Constraints

- manual 行不会被通讯录同步覆盖或删除。
- 绑定冲突（任一侧已被对方占用）时拒绝绑定，不自动替换（应用层校验）。

### SYS_USER_LOG

操作审计日志。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| UserLogID | 日志标识 | Long | 19 | Primary Key, Sequence |
| UserID | 操作人 | Long | 19 | Not Null, Foreign Key (SYS_USER.UserID) |
| OrganizationID | 组织 | Long | 19 | Optional |
| ModuleName | 模块名 | String | 50 | Optional |
| WorkType | 操作类型 | String | 50 | Optional |
| WorkContent | 操作内容 | String | 500 | Optional |
| BeginTime / EndTime | 起止时间 | DateTime | - | Optional |
| CreateTime | 记录时间 | DateTime | - | Optional |
| CreateUserID | 记录人 | Long | 19 | Optional |

### FLOW_NODE

流程节点（只读：判断终端节点与编号节点）。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| NodeID | 节点标识 | Long | 19 | Primary Key, Sequence |
| FlowID | 所属流程 | Long | 19 | Not Null |
| NodeName | 节点名 | String | 50 | Optional |
| IsStartNode | 起始节点 | Boolean | 1 | Not Null |
| IsCreateNumber | 编号生成节点 | Boolean | 1 | Optional |
| NextNode | 后继节点列表（CSV，空=终端） | String | 100 | Optional |
| Roles / Users | 角色/用户处理人（CSV） | String | 100 | Optional |
| Description | 说明 | String | 200 | Optional |
| CreateTime | 创建时间 | DateTime | - | Optional |
| CreateUserID | 创建人 | Long | 19 | Optional |

### FLOW_DEAL_TRANSATION

流程流转记录（只读：查 open 节点判断当前处理人）。

| Attribute | Description | Data Type | Length/Precision | Validation Rules |
|-----------|-------------|-----------|------------------|------------------|
| TransationID | 流转标识 | Long | 19 | Primary Key, Sequence |
| TransationGUID | 业务关联 GUID | String | 50 | Not Null |
| FlowID | 流程 | Long | 19 | Optional |
| NodeID | 节点 | Long | 19 | Optional, Foreign Key (FLOW_NODE.NodeID) |
| PreviousTransationID | 前一流转 | Long | 19 | Optional |
| ToDoUser | 待办人（当前处理人判定依据） | String | 100 | Optional |
| DealUser | 已办人 | String | 100 | Optional |
| Reader | 抄送人 | String | 100 | Optional |
| IsCurrentDeal | 当前进行中标志 | Boolean | 1 | Not Null |
| DealFlag | 办结标志 | Integer | 10 | Not Null |
| CompleteTime | 办结时间 | DateTime | - | Optional |
| CreateTime | 创建时间 | DateTime | - | Optional |
| CreateUserID | 创建人 | Long | 19 | Optional |
