# QQCPA SageLight Migration Design

**Date**: 2026-05-20
**Target**: Migrate SageLight Silverlight ERP to QQCPA DevExpress WPF
**Tech Stack**: DevExpress WPF 25.2.5 + EF Core + SQL Server (sagelightdb)

---

## 1. Project Structure

```
QQCPA/
├── App.xaml / App.xaml.cs              -- App entry, global resources, theme, login
├── MainWindow.xaml / MainWindow.xaml.cs -- Main navigation shell
├── LoginWindow.xaml / LoginWindow.xaml.cs
├── QQCPA.csproj                         -- .NET 9.0-windows, DevExpress packages
├── App.config                           -- Connection string
├── Models/                              -- EF Core entities (scaffolded from DB)
├── Data/
│   └── SageLightDbContext.cs            -- EF Core DbContext
├── Services/
│   ├── AuthService.cs                   -- Login, RBAC permission loading
│   ├── WorkflowService.cs              -- Flow templates, nodes, approval engine
│   ├── FileService.cs                   -- FTP upload/download, metadata CRUD
│   └── MessageService.cs               -- Internal message CRUD
├── Controls/                            -- Custom WPF controls (ported from old)
├── Views/
│   ├── Home/                            -- HomePage, AboutPage, HelpPage
│   ├── CustomerManagement/              -- Customer, Contract, SalesChannel, Overview
│   ├── ProjectManagement/               -- Project, Flow, Task, Report, StaffSchedule, Overview
│   ├── FinanceManagement/               -- Invoice, Collection, Payable, Summary, Overview
│   ├── PersonnelManagement/             -- Employee, Report, Performance, Overview
│   ├── KnowledgeManagement/             -- FileManagement, FileSearch, InformationPage, Overview
│   ├── PersonalManagement/              -- Profile, Messages, MyProjects, MySchedule, Overview
│   └── SystemManagement/                -- User, Role, Authority, Org, Workflow, Dict, Log, Overview
├── Assets/
│   ├── Icons/                           -- Copied from old system
│   └── Styles/                          -- Minimal, rely on DevExpress themes
├── Helpers/
│   ├── Session.cs                       -- Static user/session state
│   ├── MD5Helper.cs                     -- Password hashing
│   └── DataValidator.cs                -- Input validation
└── FTP/                                 -- FTP client helpers
```

## 2. Data Access Layer

- **Approach**: EF Core Database First, scaffold from existing `sagelightdb` (58 tables)
- **Connection**: `Server=localhost;Database=sagelightdb;User Id=sa;Password=1qaz!QAZ;TrustServerCertificate=True`
- **DbContext**: `SageLightDbContext` with all table DbSets
- **Pattern**: Direct DbContext access from code-behind (no repository layer)

### Key Entity Groups

| Prefix | Tables | Module |
|--------|--------|--------|
| Cust_ | Organization, ConnectionPerson, Channel | CRM |
| Proj_ | BaseInfo, ReportInfo, SignReport, TaskInfo, TaskRecord, TaskType, WorkPlan, NumberRule, ModifyReportLog | Project |
| Contract_ | BaseInfo, Payable, Receiveable, NumberRule | Contract |
| Fina_ | Invoice, InvoiceDetail, RealCollection, RealPayable, HasPayable, HasReceived, ContractAccountReceiveable | Finance |
| Flow_ | BaseInfo, Node, DealTransation, Opinion, FormType | Workflow |
| Pers_ | EmployInfo, DailyReport, FileDictionary, PositionChange | HR |
| Sys_ | User, Role, UserRole, Module, RoleModule, Organization, Institution, Position, Dictionary, FileDictionary, ProjectDictionary, Information, InformationDetail, Message, MessageBoard, ReferenceNumber, USBToken, UserLog | System |
| File_ | Management | Files |
| Other | BankAccount, MessageReadStatus, Proj_ChatMessage, Proj_GroupMembers | Misc |

## 3. Authentication & RBAC

- **Login**: MD5(password) hash comparison against `Sys_User` table
- **Session**: Static `Session` class holds CurrentUser + ModulePermissions list
- **Authorization**: Navigation buttons and page actions check `Session.HasPermission(moduleCode)`
- **No USB Key**: Hardware token validation excluded per requirements
- **Audit Log**: All login/operations recorded to `Sys_UserLog`

## 4. Navigation Shell

```
┌─────────────────────────────────────────────┐
│ Top Navigation Bar (ToolbarControl)          │
│ [Home] [CRM] [Project] [Finance] [HR] ...   │
├──────────┬──────────────────────────────────┤
│ Side     │                                   │
│ Menu     │    Content Area                    │
│          │    (Direct control swap)           │
├──────────┴──────────────────────────────────┤
│ Status Bar                                    │
└─────────────────────────────────────────────┘
```

- Top bar: DevExpress ToolbarControl with BarButtonItems, visibility driven by RBAC
- Side menu: Dynamic per-module, generated from `Sys_Module` table
- Content: Direct UserControl/Window swap (no Frame navigation)

## 5. Control Migration Map

| Old (Silverlight/Telerik) | New (DevExpress WPF) |
|---------------------------|---------------------|
| RadGridView | GridControl (dxg:GridControl) |
| RadComboBox | ComboBoxEdit / LookUpEdit |
| RadDatePicker | DateEdit |
| RadTreeView | TreeListControl |
| RadTabControl | DXTabControl |
| RadWindow | DXWindow |
| RadRichTextBox | RichEditControl |
| RadButton | SimpleButton |
| RadTextBox | TextEdit |
| RadCheckBox | CheckEdit |
| SearchBox/SearchToolbar | GridControl AutoFilterRow + SearchPanel |
| Custom SchedulerView | SchedulerControl |
| CheckBoxTree | TreeListControl with CheckBox column |
| ComboBoxTree | TreeListLookUpEdit |

**Query/Filter**: Replace all old complex left-panel search filters with DevExpress GridControl built-in: AutoFilterRow, SearchPanel, Column Chooser, Group Panel.

## 6. Themes & Icons

- **Theme**: DevExpress Office2019Colorful (closest to old Windows7 style)
- **Icons**: Copy entire `Assets/Resources/Icons/` from old system to new `Assets/Icons/`
  - ActionIcon, FileIcon, MainPageIcon, MenuIcon, StatusIcon
- **Styles**: Rely on DevExpress built-in themes; no manual XAML style files

## 7. File Management (FTP Architecture)

```
WPF Client ──FTP──→ QQCPA.FileServer ──→ SQL (File_Management metadata)
```

### FTP Server (New Project: QQCPA.FileServer)
- .NET 9.0 console/service project
- Library: FubarDev.FtpServer (open-source .NET FTP)
- Config: Port 21, storage root `D:\QQCPA_Files`, simple auth (qqcpa/qqcpa123)
- Directory structure: `/{Module}/{ReferenceID}/{guid}.{ext}`

### WPF Client FileService
- Upload: Copy local file to FTP, insert `File_Management` metadata record
- Download: Fetch from FTP to local path
- Delete: Soft delete (IsDeleted flag)
- Open: Download to temp, launch with system default program

## 8. Workflow Engine

### Tables
- `Flow_FormType`: Workflow templates (name, code, active status)
- `Flow_Node`: Template nodes (name, order, role, user, start/end, reject, timeout, next node)
- `Flow_BaseInfo`: Running process instances (form reference, state, timestamps)
- `Flow_DealTransation`: Approval transactions (node, user, result, opinion)
- `Flow_Opinion`: Detailed approval comments

### Node Routing Logic
```
[Start] → [Node A] → [Node B] → [Node C] → [End]
                        ↓ (reject)
                   Back to Node A
```

### WorkflowService Methods
- **Template Management**: GetAllFlowTypes, SaveFlowType, DeleteFlowType
- **Node Management**: GetNodesByFlowType, SaveNode, DeleteNode, MoveNodeUp/Down
- **Flow Queries**: GetFlowsByModule, GetMyPendingFlows, GetMyCompletedFlows, GetFlowHistory
- **Flow Actions**: StartFlow, ApproveNode, RejectNode

### Admin Configuration Pages
- `WorkflowPage.xaml`: Flow template list (GridControl), CRUD operations
- `WorkFlowFormTypeWindow.xaml`: Edit template properties (popup DXWindow)
- `WorkFlowNodePage.xaml`: Node list for selected template, ordered with reorder buttons, visual flow preview
- `WorkFlowNodePageWindow.xaml`: Edit node properties (role assignee, user assignee, start/end/reject flags, timeout, next node selection)

## 9. Module Migration Checklist

### Customer Management (10 pages)
CustomerList, CustomerWindow, ContractList, ContractWindow, SalesChannelList, SalesChannelWindow, ConnectionPerson, Overview

### Project Management (18 pages)
ProjectList, ProjectInfo, ProjectInfoWindow, ProjectDetail, ProjectFlow, ProjectFlowItem, ProjectNumber, MonitorList, BasicInfo, ReportInfo, ReportHistory, ReportHistoryWindow, ReportHistoryList, ServiceProject, ServiceProjectList, StaffSchedule, Overview

### Finance Management (20 pages)
FinanceSummary, ContractFinance, ProFinance, InvoiceList, InvoiceInfo, InvoiceInfoWindow, InvoiceInfoControl, InvoiceListControl, CollectionInfo, CollectionList, PayableInfo, PayableControl, PayableInfoWindow, PayableList, HasPayable, HasPayableWindow, HasReceived, HasReceivedWindow, RealCollection, RealCollectionWindow, RealCollectionList, RealCollectionInfo, RealPayableControl, Overview

### Personnel Management (7 pages)
PersonnelList, PersonnelPage, InformationList, InformationInfo, PerformanceList, ReportList, Overview

### Knowledge Management (4 pages, excluding BBS)
FileManagement, FileSearch, FileInformationWindow, InformationPage, Overview

### Personal Workspace (10 pages)
Profile, UserEdit, MessagePage, MessageInfo, ProjectList, ReportList, ScheduleList, FileManagement, FileInformationWindow, MyFinanceSummary, Overview

### System Management (14 pages)
UserPage, UserEdit, RolePage, Authority, Organization, Institution, Dictionary, Log, WorkflowPage, WorkFlowNodePage, WorkFlowFormTypeWindow, ProjectNumber, Other, Overview

## 10. Exclusions

| Feature | Reason |
|---------|--------|
| BBS Forum (BBSCtl, ForumsService, YAF) | Explicitly excluded |
| USB Key Encryption (Rockey3, USBTokenModule) | Explicitly excluded |
| SMS Notifications (EUCP gateway) | SDK unavailable, replace with internal messages |
| Complex search/filter components (SearchBox, SearchToolbar, etc.) | Use DevExpress GridControl built-in search |
| Custom schedule/calendar controls (SchedulerView) | Use DevExpress SchedulerControl |

## 11. Error Handling & Logging

- **Logging**: .NET ILogger with file sink (`logs/qqcpa-{Date}.txt`)
- **Audit**: All operations logged to `Sys_UserLog` table
- **Errors**: User-friendly messages in UI, full exception details in log files
- **No log4net**: Use .NET built-in logging instead

## 12. Implementation Phases

| Phase | Content | Deliverable |
|-------|---------|-------------|
| 1. Infrastructure | EF Core scaffold, DbContext, Session, AuthService, FTP server | Compilable, DB connected |
| 2. Shell | App.xaml theme, MainWindow navigation, LoginWindow | Login + navigate |
| 3. System Management | User/Role/Authority/Org/Dict/WorkflowConfig | Admin functions |
| 4. Customer Management | All CRM pages | CRM operational |
| 5. Project Management | All project pages + workflow engine | Core functionality |
| 6. Finance Management | All finance pages | Finance operational |
| 7. Personnel Management | All HR pages | HR operational |
| 8. Knowledge Management | File management (FTP) | Docs operational |
| 9. Personal Workspace | All personal pages | Personal views |
| 10. Polish | Internal testing, bug fixes | Complete delivery |
