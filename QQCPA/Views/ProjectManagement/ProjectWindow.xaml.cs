using DevExpress.Xpf.Bars;
using DevExpress.Xpf.Core;
using DevExpress.Xpf.Editors;
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Helpers;
using QQCPA.Services;
using QQCPA.Views.CustomerManagement;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Views.ProjectManagement;

/// <summary>
/// 项目信息编辑窗口，复刻老系统的ProjectInfoWindow + BasicInfoControl
/// </summary>
public partial class ProjectWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private ProjBaseInfo _project;
    /// <summary>本窗当前是不是「新建态」。构造器给初值（null 项目 = 新建），
    /// 之后**可变**：在已有项目的窗口里点「新增」，就是一次 编辑态 → 新建态 的合法转移
    /// （`BtnCreate_Click`）。它不只影响标题：`SetToolbarPermission` 的「基本信息 Tab
    /// 隐藏新增」、`BtnCancel_Click` 的放弃分支、`SaveProject` 的新增/修改分流都读它。</summary>
    private bool _isNew;
    private bool _isEditing;
    /// <summary>报告页独立编辑态：只有修改/新增/删除报告权限的角色不进入项目整体编辑态。</summary>
    private bool _isEditingReport;
    /// <summary>保存成功后窗口保持打开；关闭时用它决定是否向列表页回传 DialogResult=true。</summary>
    private bool _hasSavedChanges;
    /// <summary>删除已提交：关闭时跳过财务 Tab 未保存提示（删除本就要丢弃这些编辑）。</summary>
    private bool _deleteSucceeded;

    // 查找数据缓存
    private List<SysInstitution> _institutions = new();
    private List<SysFileDictionary> _serviceTypes = new();       // ServiceSystem 服务类型（Level 2）
    private List<SysFileDictionary> _subServiceTypes = new();    // 服务子类：Level 2 的直接子节点（Level 3，报告页用）
    /// <summary>当前服务类型下现算出来的子服务类型（级联结果）。下拉搜索框清空时要恢复到这个列表，
    /// 而不是恢复到 _subServiceTypes 全量——否则输入几个字再删掉，就会列出别的父级下的子节点。</summary>
    private List<SysFileDictionary> _currentSubServiceTypes = new();
    private List<SysUser> _users = new();
    private List<SysProjectDictionary> _workMethods = new();
    private List<SysProjectDictionary> _statusList = new();
    private List<SysProjectDictionary> _reportTypes = new();     // 报告形式
    private List<SysProjectDictionary> _pickupTypes = new();     // 领取方式
    private List<SysOrganization> _organizations = new();
    private List<ContractBaseInfo> _contracts = new();
    private List<CustOrganization> _customers = new();
    private List<CustChannel> _channels = new();
    private List<SysReferenceNumber> _references = new();        // 文号
    private List<string> _annuals = new();                        // 年度列表

    // 报告数据
    private ObservableCollection<ReportRow> _reports = new();
    private ReportRow? _selectedReport;
    /// <summary>本次“添加报告”刚创建的记录。只有 CanCreate 没有 CanModify 的用户只能保存这一条。</summary>
    private int? _newlyCreatedReportId;

    #region 权限辅助属性（匹配老系统 WebContext.Current.User 权限体系）

    /// <summary>匹配老系统 WebContext.Current.User.isSupperUser（规则见 ProjectFilePermission，spec 2026-09-19B §6.5）。</summary>
    private bool IsSuperUser => ProjectFilePermission.IsSuperUser(_db);

    /// <summary>项目修改特权：超管或拥有 ProjectChangeRoles 中任一角色。</summary>
    private bool IsProjectChangeUser => ProjectFilePermission.IsProjectChangeUser(_db);

    /// <summary>
    /// 本窗权限判定使用的项目模块号。固定取 DataConfig 的 ProjectInfoPage，而不是
    /// <see cref="Session.CurrentModuleId"/>：项目窗可能被客户窗口等其它模块宿主打开，
    /// 用宿主模块号拼 "001"/"002" 会算成别的模块的子模块权限。
    /// 与 <see cref="ProjectReportWindow"/> / <see cref="ReportHistoryWindow"/> 的模块号解析同一口径。
    /// </summary>
    public static string ResolveProjectModuleCode() =>
        DataConfigModel.Instance.ModuleIDByPage.TryGetValue("ProjectInfoPage", out var moduleId)
        && !string.IsNullOrWhiteSpace(moduleId)
            ? moduleId
            : "003002";

    #endregion

    public ProjectWindow()
    {
        _isNew = true;
        _project = new ProjBaseInfo();
        InitializeComponent();
        InitRightColumn();
    }

    public ProjectWindow(ProjBaseInfo project)
    {
        _isNew = false;
        _project = project;
        InitializeComponent();
        InitRightColumn();
    }

    /// <summary>右列的纯视图默认态（不碰数据库，故放构造器而非 Window_Loaded，spec §11.1 T10）。
    /// 默认停在「文件管理」（共用控件构造期已设，spec 2026-09-19B §5 第 1 条）；
    /// 未保存项目折叠群聊面板并提示（§5 第 2 条）。关窗退群的订阅也在这里挂：
    /// 与「不碰数据库」同理，不依赖 Window_Loaded 那一长串可失败的加载。
    /// 项目身份（SetProjectIdentity）也只写不加载，同理放构造期——它是「切群聊页签」这条路的
    /// 前置，若等 MountRightColumn 才写，则 Window_Loaded 跑完之前切页签打不开群聊。</summary>
    private void InitRightColumn()
    {
        var hasProject = !_isNew && _project.ProjectId > 0;
        RightColumn.SetChatAvailable(hasProject, "保存项目后可用");
        if (hasProject)
            RightColumn.SetProjectIdentity(_project.ProjectId, _project.Name ?? "");

        // 退订再订阅：本方法在窗口生命周期内只跑一次，但保持与面板内部事件挂接同一路数（幂等）。
        Closed -= Window_Closed;
        Closed += Window_Closed;
    }

    #region 窗口加载
    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        LoadLookupData();
        BindForm();
        LoadReports();
        LoadRelatedProjects();
        MountRightColumn();
        LoadFlowProgress();
        LoadFlowDetails();

        if (_isNew)
        {
            EnterEditMode();
            // 新建时禁用其他Tab
            DisableOtherTabs();
            // 设置创建时间
            _project.CreateTime = DateTime.Now;
            _project.BeginTime = DateTime.Now;
            CreateDateEdit.EditValue = _project.CreateTime;
        }
        else
        {
            SetReadOnlyMode();
            // 匹配老系统 SetCurrentUserControl：加载项目后根据流程状态设置工具栏
            SetCurrentUserControl();
        }

        UpdateTitle();
        SetToolbarState();
        ApplyFinanceTabPermissions();
        BindFinanceTabs();
    }
    #endregion

    #region 加载基础数据
    private void LoadLookupData()
    {
        try
        {
            _institutions = _db.SysInstitutions.OrderBy(i => i.Sort).ToList();

            // 服务体系字典按层级取，对齐老系统 DictionaryModel.InitFileDictionary()
            // （它按 item.Level 分桶，BasicInfoControl 只把 Level2 绑给服务类型下拉）。
            // 此前这里取 FileType=="ServiceSystem" 全量后按 Sort 排序，把一级分类（鉴证业务）、
            // 三级、四级节点和服务类型拍平混在同一个下拉里。
            // 注：ProjectListPage 的服务类型筛选仍是全量取法（那边的收窄另议）。
            _serviceTypes = _db.SysFileDictionaries
                .Where(d => d.FileType == "ServiceSystem" && d.Level == 2)
                .OrderBy(d => d.Sort)
                .ToList();

            // 子服务类型 = 服务类型的直接子节点，按 ParentID 取。
            // 不按 Level==3 取：库里有 21 行 Level 为空（如「基本建设工程财务决算审计」），
            // 但 ParentID 正常指向 Level 2，业务确实在建这些子类。
            // 另注：此前这里用 FileType=="Service"，而该值在库里一行都没有 → 报告页「服务子类」
            // 下拉永远是空的（ResolveSubServiceName 也永远返回空串），本次一并修正。
            var level2Ids = _serviceTypes.Select(d => d.FileDictionaryId).ToList();
            _subServiceTypes = _db.SysFileDictionaries
                .Where(d => d.FileType == "ServiceSystem"
                            && d.ParentId != null && level2Ids.Contains(d.ParentId.Value))
                .OrderBy(d => d.Sort)
                .ToList();
            // 用户 = 非"终止"。库中 Status 为字典值(27/28/29)，旧的 Status==1 永远为空。
            _users = _db.SysUsers.Where(u => u.Status != UserStatus.Abort).OrderBy(u => u.Name).ToList();
            // 兜底：极端情况下仍为空则加载全部
            if (_users.Count == 0)
                _users = _db.SysUsers.OrderBy(u => u.Name).ToList();
            _workMethods = _db.SysProjectDictionaries
                .Where(d => d.Service != null)
                .OrderBy(d => d.Sort)
                .ToList();
            _statusList = _db.SysProjectDictionaries
                .Where(d => d.ProjectDictionary == "ProjectStatus" || d.Service == null)
                .OrderBy(d => d.Sort)
                .ToList();
            if (_statusList.Count == 0)
                _statusList = _db.SysProjectDictionaries.OrderBy(d => d.Sort).ToList();

            _reportTypes = _db.SysProjectDictionaries
                .Where(d => d.ProjectDictionary == "ReportType")
                .OrderBy(d => d.Sort)
                .ToList();
            if (_reportTypes.Count == 0)
                _reportTypes = _db.SysProjectDictionaries.OrderBy(d => d.Sort).ToList();
            _pickupTypes = _db.SysProjectDictionaries
                .Where(d => d.ProjectDictionary == "TakenType")
                .OrderBy(d => d.Sort)
                .ToList();
            if (_pickupTypes.Count == 0)
                _pickupTypes = _db.SysProjectDictionaries.OrderBy(d => d.Sort).ToList();

            _organizations = _db.SysOrganizations.OrderBy(o => o.Name).ToList();
            // 只读查询：项目保存/流程编号由独立 DbContext 写入，跟踪实体会被 EF 身份解析
            // 返回旧实例，导致合同编号/状态刷新不出来（见 RefreshProjectFromDb）。
            _contracts = _db.ContractBaseInfos.AsNoTracking().OrderBy(c => c.Name).ToList();
            _customers = _db.CustOrganizations.OrderBy(c => c.Name).ToList();
            _channels = _db.CustChannels.OrderBy(c => c.Name).ToList();
            _references = _db.SysReferenceNumbers.OrderBy(r => r.Name).ToList();

            // 年度列表（去重）
            _annuals = _db.ProjBaseInfos
                .Select(p => p.Annual)
                .Distinct()
                .OrderByDescending(a => a)
                .ToList();
            // 确保最近10年都有
            var currentYear = DateTime.Now.Year;
            for (int y = currentYear - 5; y <= currentYear + 5; y++)
            {
                var yStr = y.ToString();
                if (!_annuals.Contains(yStr))
                    _annuals.Add(yStr);
            }
            _annuals = _annuals.OrderByDescending(a => a).ToList();

            // 绑定下拉框
            StatusComboBox.ItemsSource = _statusList;
            ReferenceComboBox.ItemsSource = _references;
            InstitutionComboBox.ItemsSource = _institutions;
            AnnualComboBox.ItemsSource = _annuals;
            ServiceTypeComboBox.ItemsSource = _serviceTypes;
            // 子服务类型初始为空：它的列表要等选定了服务类型才现算（见 ServiceTypeComboBox_EditValueChanged）
            SubServiceTypeComboBox.ItemsSource = _currentSubServiceTypes;
            OrganizationComboBox.ItemsSource = _organizations;
            PMComboBox.ItemsSource = _users;
            WorkMethodComboBox.ItemsSource = _workMethods;
            ReportTypeComboBox.ItemsSource = _reportTypes;
            ReportPickupTypeComboBox.ItemsSource = _pickupTypes;
            ReportSubServiceComboBox.ItemsSource = _subServiceTypes;
            CustomerComboBox.ItemsSource = _customers;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"加载基础数据失败: {ex.Message}");
        }
    }
    #endregion

    #region 绑定表单
    private void BindForm()
    {
        if (_project == null) return;

        try
        {
            // 状态
            StatusComboBox.EditValue = _project.Status;

            // 文号
            ReferenceComboBox.EditValue = _project.ReferenceId;

            // 机构
            InstitutionComboBox.EditValue = _project.InstitutionId;

            // 年度
            AnnualComboBox.EditValue = _project.Annual;

            // 服务类型
            ServiceTypeComboBox.EditValue = _project.ServiceTypeId;

            // 子服务类型：必须排在服务类型之后——上一行会触发级联把子列表填好，
            // 顺序反了会往空列表里设值，回显被吞掉。
            SubServiceTypeComboBox.EditValue = _project.SubServiceTypeId;

            // 业务人员
            SalesTextBox.Text = ResolveUserName(_project.SalesUserId);

            // 合同 — 只读显示项目自动创建/关联的合同；项目字段为空时才从合同兜底。
            var contract = _contracts.FirstOrDefault(c => c.ContractId == _project.ContractId);
            if (contract != null)
            {
                ContractTextBox.Text = FormatContractDisplay(contract);
                ContractTextBox.Tag = contract.ContractId;

                // 从合同兜底客户/服务对象（仅当项目字段为空）
                if (string.IsNullOrEmpty(_project.CustomerIds)
                    && !string.IsNullOrEmpty(contract.Customers))
                {
                    _project.CustomerIds = contract.Customers;
                }
                if (string.IsNullOrEmpty(_project.ServiceTargetIds)
                    && !string.IsNullOrEmpty(contract.ServiceOrganization))
                {
                    _project.ServiceTargetIds = contract.ServiceOrganization;
                }
                // 从合同兜底销售渠道
                if (contract.ChannelId.HasValue && !_project.ChannelId.HasValue)
                {
                    _project.ChannelId = contract.ChannelId;
                }
                // 从合同兜底业务人员
                if (!string.IsNullOrEmpty(contract.SalesUserId)
                    && int.TryParse(contract.SalesUserId, out var salesUid)
                    && _project.SalesUserId == null)
                {
                    _project.SalesUserId = salesUid;
                }
            }
            else if (_project.ContractId > 0)
            {
                ContractTextBox.Text = _project.ContractId.ToString();
                ContractTextBox.Tag = _project.ContractId;
            }
            else if (_isNew)
            {
                ContractTextBox.Text = "保存后自动创建合同";
                ContractTextBox.Tag = null;
            }

            // 客户多选下拉（根据 CustomerIds 回显）
            BindCustomerCombo();

            // 服务对象列表（根据 ServiceTargetIds 解析名称并显示）
            BindServiceTargetList();

            // 销售渠道
            if (_project.ChannelId.HasValue)
            {
                var ch = _channels.FirstOrDefault(c => c.ChannelId == _project.ChannelId.Value);
                ChannelTextBox.Text = ch?.Name ?? _project.ChannelId.ToString();
            }

            // 部门/组织
            OrganizationComboBox.EditValue = _project.OrganizationId;

            // 项目经理
            PMComboBox.EditValue = _project.PmuserId;

            // 项目助理
            AssistantTextBox.Text = _project.AssistantUserName ?? ResolveUserNames(_project.AssistantUserIds);
            AssistantTextBox.Tag = _project.AssistantUserIds;

            // 工作方式
            WorkMethodComboBox.EditValue = _project.WorkMethod;

            // 日期字段
            OutBeginDatePicker.EditValue = _project.OutBeginDate;
            OutEndDatePicker.EditValue = _project.OutEndDate;
            WorkEndDatePicker.EditValue = _project.WorkEndDate;
            CreateDateEdit.EditValue = _project.CreateTime;
            BeginDateEdit.EditValue = _project.BeginTime;
            CompleteDateEdit.EditValue = _project.CompleteTime;
            FinishDateEdit.EditValue = _project.FinishTime;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"绑定表单失败: {ex.Message}");
        }
    }

    private void BindCustomerCombo()
    {
        CustomerComboBox.SelectedItems.Clear();
        if (string.IsNullOrEmpty(_project.CustomerIds)) return;

        foreach (var raw in _project.CustomerIds.Split(
                     new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(raw.Trim(), out var id))
            {
                var cust = _customers.FirstOrDefault(c => c.CustId == id);
                if (cust != null) CustomerComboBox.SelectedItems.Add(cust);
            }
        }
    }

    private void BindServiceTargetList()
    {
        if (string.IsNullOrEmpty(_project.ServiceTargetIds))
        {
            ServiceTargetListBox.ItemsSource = null;
            return;
        }

        var names = ResolveCompanyNames(_project.ServiceTargetIds);
        ServiceTargetListBox.ItemsSource = names.Select(n => new NameItem { Name = n }).ToList();
    }

    private List<string> ResolveCompanyNames(string idsStr)
    {
        var names = new List<string>();
        if (string.IsNullOrEmpty(idsStr)) return names;

        var parts = idsStr.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
        {
            if (int.TryParse(part.Trim(), out var id))
            {
                var cust = _customers.FirstOrDefault(c => c.CustId == id);
                names.Add(cust?.Name ?? id.ToString());
            }
            else
            {
                names.Add(part.Trim());
            }
        }
        return names;
    }

    private string ResolveUserName(int? userId)
    {
        if (!userId.HasValue) return "";
        var user = _users.FirstOrDefault(u => u.UserId == userId.Value);
        return user?.Name ?? "";
    }

    private string ResolveUserNames(string? ids)
    {
        if (string.IsNullOrEmpty(ids)) return "";
        var parts = ids.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
        var names = new List<string>();
        foreach (var part in parts)
        {
            if (int.TryParse(part.Trim(), out var id))
            {
                var user = _users.FirstOrDefault(u => u.UserId == id);
                if (user != null) names.Add(user.Name);
            }
        }
        return string.Join(", ", names);
    }
    #endregion

    #region 编辑模式控制
    private void EnterEditMode()
    {
        _isEditing = true;
        SetFormEnabled(true);

        // 匹配老系统 BasicInfoControl.ModifyData() 的权限控制：
        // 当项目状态不是"未启动"且当前用户不是项目修改特权用户时，
        // 锁定关键字段（合同/文号/机构/服务类型/年度/部门/PM/助理/工作方式/日期）
        ApplyStatusBasedFieldPermissions();
        // 报告 Tab：完成态仅领取人/领取方式/防伪编号可改
        ApplyReportFieldPermissions();
    }

    /// <summary>进入报告页独立编辑态（不启用基本信息字段）。</summary>
    private void EnterReportEditMode()
    {
        _isEditingReport = true;
        SetReportFormEnabled(true);
        SetToolbarState();
    }

    /// <summary>退出报告页独立编辑态；若项目整体编辑态仍在，则保持报告字段可编辑。</summary>
    private void ExitReportEditMode()
    {
        _isEditingReport = false;
        SetReportFormEnabled(_isEditing);
        SetToolbarState();
    }

    /// <summary>报告表单此刻是否真的可编辑：进入编辑态（项目整体编辑态也算）、
    /// 拥有新增/修改权限位、且项目状态/处理人放行，三者缺一不可。
    /// 没有修改权限的账号打开报告页时，整张表单要一眼看出是灰的。</summary>
    private bool IsReportFormEditable =>
        (_isEditing || _isEditingReport) && CanEditReportForm && CanEditReportByStatus;

    /// <summary>完成态且非项目修改角色：报告字段只留领取信息可编辑（匹配老系统 ModifyData）。
    /// 一律用 IsEnabled 而不是 IsReadOnly 表达「不能改」：只读的白底输入框看起来仍能编辑，
    /// 灰显才对得上「没有权限/不在编辑态」这件事。</summary>
    private void ApplyReportFieldPermissions()
    {
        if (_project == null) return;
        var editable = IsReportFormEditable;
        bool Locked(string field) => !editable
            || ReportPermission.IsFieldLockedAtComplete(_project.Status, IsProjectChangeUser, field);

        ReportSubNumberTextBox.IsEnabled = !Locked("SunReportNumber");
        ReportSubServiceComboBox.IsEnabled = !Locked("SunServiceTypeId");
        ReportNumTextBox.IsEnabled = !Locked("ReportNum");
        ReportTypeComboBox.IsEnabled = !Locked("ReportType");
        // 服务单位/签字人始终只读展示，值靠「+」按钮选择；按钮跟字段同生共死
        ReportServiceCompanyTextBox.IsEnabled = !Locked("ServiceCampanyId");
        SelectReportServiceBtn.IsEnabled = !Locked("ServiceCampanyId");
        ReportSignTextBox.IsEnabled = !Locked("AccountantLeader");
        SelectReportSignBtn.IsEnabled = !Locked("AccountantLeader");
        ReportTimePicker.IsEnabled = !Locked("ReportTime");
        ReportBeginTimePicker.IsEnabled = !Locked("BeginTime");
        ReportEndTimePicker.IsEnabled = !Locked("EndTime");
        ReportTakenPersonTextBox.IsEnabled = !Locked("TakenPerson");
        ReportPickupTypeComboBox.IsEnabled = !Locked("TakenType");
        ReportPreventMarkTextBox.IsEnabled = !Locked("PreventMark");
    }

    /// <summary>
    /// 匹配老系统 BasicInfoControl.ModifyData() 的状态锁定逻辑：
    /// 项目已启动（status != NotStart）且用户非 projectChangeUser 时，锁定以下字段：
    /// Contract, Reference, Institution, ServiceType, Annual, Department, PM,
    /// Assistant, WorkMethod, OutBeginDate, OutEndDate, WorkEndDate
    /// </summary>
    private void ApplyStatusBasedFieldPermissions()
    {
        if (_project == null) return;

        var notStartValue = DataConfigModel.Instance.ProjectStatus
            .GetValueOrDefault("NotStart")?.DatabaseValue;
        if (notStartValue == null) return;

        // 项目状态为"未启动"或有项目修改特权 → 全部字段可编辑，不需要锁定
        if (_project.Status == notStartValue.Value || IsProjectChangeUser)
            return;

        // 项目已启动且用户无特权 → 锁定以下字段（匹配老系统 switch 逻辑）。
        // 用 IsEnabled 而不是 IsReadOnly：锁住的字段要看起来也是锁住的（灰显），
        // 否则白底看着能改、实际改不了。外勤/工作结束日期三个字段已隐藏，不再引用。
        // 合同由项目自动创建、只读显示，不再有「选择合同」按钮需要锁定。
        // RefField → 文号
        ReferenceComboBox.IsEnabled = false;
        // InstField → 机构
        InstitutionComboBox.IsEnabled = false;
        // ServiceField → 服务类型
        ServiceTypeComboBox.IsEnabled = false;
        // 子服务类型是服务类型的子级，父级锁了它自然也不能单独改
        SubServiceTypeComboBox.IsEnabled = false;
        // AnnualField → 年度
        AnnualComboBox.IsEnabled = false;
        // DepartField → 部门
        OrganizationComboBox.IsEnabled = false;
        // PMField → 项目经理
        PMComboBox.IsEnabled = false;
        // AsField → 项目助理选择按钮
        SelectAssistantBtn.IsEnabled = false;
        ClearAssistantBtn.IsEnabled = false;
        // WorkTypeField → 工作方式
        WorkMethodComboBox.IsEnabled = false;
    }

    private void SetReadOnlyMode()
    {
        _isEditing = false;
        _isEditingReport = false;
        _newlyCreatedReportId = null;
        SetFormEnabled(false);
    }

    private void SetFormEnabled(bool enabled)
    {
        // 始终不可编辑的字段（匹配老系统：状态通过流程修改；其余由合同/选择器回填）。
        // 这些在只读与编辑两种模式下都保持灰显——「点修改才能编辑」的边界才一眼可辨。
        StatusComboBox.IsEnabled = false;   // 状态通过流程修改
        SalesTextBox.IsEnabled = false;     // 由合同绑定
        ChannelTextBox.IsEnabled = false;   // 由合同绑定
        ContractTextBox.IsEnabled = false;
        AssistantTextBox.IsEnabled = false; // 由「选择助理」回填
        CreateDateEdit.IsEnabled = false;   // 系统写入
        BeginDateEdit.IsEnabled = false;
        CompleteDateEdit.IsEnabled = false;
        FinishDateEdit.IsEnabled = false;

        // 可编辑字段：只读时整格灰掉（IsEnabled），而不是仅 IsReadOnly——
        // IsReadOnly 外观不变，用户看不出当前能不能改，这正是要修的问题。
        ReferenceComboBox.IsEnabled = enabled;
        InstitutionComboBox.IsEnabled = enabled;
        AnnualComboBox.IsEnabled = enabled;
        ServiceTypeComboBox.IsEnabled = enabled;
        SubServiceTypeComboBox.IsEnabled = enabled;   // 跟随父级：服务类型能改，子服务类型才能改
        OrganizationComboBox.IsEnabled = enabled;
        PMComboBox.IsEnabled = enabled;
        WorkMethodComboBox.IsEnabled = enabled;
        // 客户 / 服务对象此前漏了，只读模式下仍能勾选
        CustomerComboBox.IsEnabled = enabled;
        ServiceTargetListBox.IsEnabled = enabled;

        // 按钮
        ViewContractButton.IsEnabled = true;   // 查看不是编辑，始终可用
        SelectAssistantBtn.IsEnabled = enabled;
        ClearAssistantBtn.IsEnabled = enabled; // 此前漏了，只读模式下仍能清除助理

        // 报告编辑：报告页有独立的编辑态与权限位（新增/删除不依赖项目编辑态）
        SetReportFormEnabled(enabled || _isEditingReport);
    }

    /// <summary>报告页表单/按钮启用：新增、删除只看各自权限位 + 项目状态门禁；
    /// 保存还要求处于报告编辑态；只有新增权限的用户只能保存“刚添加的那条”。
    /// 表单字段的启用/灰显统一交给 <see cref="ApplyReportFieldPermissions"/>：
    /// 无修改权限、未进入编辑态、或状态锁定，都表现为 IsEnabled=false 的灰色控件。</summary>
    private void SetReportFormEnabled(bool enabled)
    {
        AddReportBtn.IsEnabled = CanCreateReport && CanEditReportByStatus;
        DeleteReportBtn.IsEnabled = CanDeleteReport && CanEditReportByStatus;
        SaveReportBtn.IsEnabled = enabled
            && (CanModifyReport || (CanCreateReport && IsNewlyCreatedReportSelected));

        // 三个始终只读的展示字段：值由选择器或项目回填，不直接键入
        ReportServiceCompanyTextBox.IsReadOnly = true;
        ReportSignTextBox.IsReadOnly = true;
        ReportProjectNumberTextBox.IsReadOnly = true;
        ReportProjectNumberTextBox.IsEnabled = false;   // 项目编号只作展示

        ApplyReportFieldPermissions();
    }

    private void DisableOtherTabs()
    {
        // 新建时禁用报告信息、关联项目、流程明细 Tab
        foreach (var item in ProjectTabControl.Items)
        {
            if (item is DXTabItem tabItem && tabItem.Header?.ToString() != "基本信息")
                tabItem.IsEnabled = false;
        }

        // 光禁用不够：TabControl 不会因为选中项被禁用就自己换走它，于是「在报告信息 Tab 上
        // 点新增」的人会被留在一个灰掉、内容点不动的页上。切回「基本信息」，让这条入口与
        // 「从列表页以新建态开窗」的落点一致。
        ProjectTabControl.SelectedItem = ProjectTabControl.Items
            .OfType<DXTabItem>()
            .FirstOrDefault(t => t.Header?.ToString() == "基本信息");
    }

    private void EnableOtherTabs()
    {
        foreach (var item in ProjectTabControl.Items)
        {
            if (item is DXTabItem tabItem)
                tabItem.IsEnabled = true;
        }
    }
    #endregion

    #region 工具栏状态与权限控制

    /// <summary>
    /// 当前Tab页的子模块编号（匹配老系统 ModuleSubID）
    /// </summary>
    private string CurrentSubModuleId =>
        ProjectTabControl.SelectedItem is DXTabItem tab && tab.Header?.ToString() == "报告信息" ? "002" : "001";

    /// <summary>
    /// 是否允许编辑（权限 + 项目状态综合判断）
    /// 匹配老系统 BasicInfoControl.SetToolbarStatus() 的完整逻辑
    /// </summary>
    private bool CanEditThisProject
    {
        get
        {
            // 无用户登录 → 允许（调试/离线模式）
            if (!Session.IsLoggedIn) return true;

            var moduleCode = ResolveProjectModuleCode() + CurrentSubModuleId;
            // 无模块权限记录 → 禁止编辑（匹配老系统 GetModulePermission 返回空数组的行为）
            if (!Session.RolePermissions.TryGetValue(moduleCode, out var access)) return false;

            // 报告 Tab：003002002 独立规则。流程中/审核中要求当前处理人或项目修改角色；
            // 完成态可进入编辑，但字段级锁定只留领取信息（ApplyReportFieldPermissions）。
            if (CurrentSubModuleId == "002")
            {
                return IsSuperUser
                    || ReportPermission.CanCrud(_project?.Status, IsProjectChangeUser,
                        IsCurrentProjectHandler(), access.CanModify);
            }

            // 匹配老系统 SetToolbarStatus：
            // 项目状态为"完成"/"结束"/"终止" → 不能修改
            // 或：项目状态不为"未启动"且用户非 projectChangeUser → 不能修改
            if (_project != null)
            {
                var ps = DataConfigModel.Instance.ProjectStatus;
                var status = _project.Status;

                // Complete / Finish / Abort → 禁止修改
                if (status == ps.GetValueOrDefault("Complete")?.DatabaseValue
                    || status == ps.GetValueOrDefault("Finish")?.DatabaseValue
                    || status == ps.GetValueOrDefault("Abort")?.DatabaseValue)
                    return false;

                // 非未启动状态 且 用户无项目修改特权 → 禁止修改
                var notStartValue = ps.GetValueOrDefault("NotStart")?.DatabaseValue;
                if (notStartValue != null && status != notStartValue.Value && !IsProjectChangeUser)
                    return false;
            }

            return access.CanModify;
        }
    }

    /// <summary>当前用户是否是项目流程当前节点的待处理人。报告 Tab 在流程中/审核中据此放行。</summary>
    private bool IsCurrentProjectHandler()
    {
        if (_project == null || string.IsNullOrEmpty(_project.TransationGuid)) return false;
        var user = Session.CurrentUser;
        if (user == null) return false;

        var todo = _db.FlowDealTransations.AsNoTracking()
            .Where(t => t.TransationGuid == _project.TransationGuid && t.IsCurrentDeal)
            .Select(t => t.ToDoUser)
            .FirstOrDefault();
        if (string.IsNullOrWhiteSpace(todo)) return false;

        return todo.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Any(x => int.TryParse(x.Trim(), out var id) && id == user.UserId);
    }

    /// <summary>报告页模块号固定 003002002。</summary>
    private string ReportModuleCode => ResolveProjectModuleCode() + "002";

    // 报告页三个动作各自的权限位（超管/离线放行）。项目状态与处理人限制在 CanEdit/CanDeleteThisProject。
    private bool CanCreateReport => !Session.IsLoggedIn || IsSuperUser || Session.CanCreate(ReportModuleCode);
    private bool CanModifyReport => !Session.IsLoggedIn || IsSuperUser || Session.CanModify(ReportModuleCode);
    private bool CanDeleteReport => !Session.IsLoggedIn || IsSuperUser || Session.CanDelete(ReportModuleCode);
    private bool CanEditReportForm => CanCreateReport || CanModifyReport;

    /// <summary>项目状态/处理人是否允许报告增删改（权限位另判）。</summary>
    private bool CanEditReportByStatus =>
        !Session.IsLoggedIn || IsSuperUser
        || ReportPermission.CanCrud(_project?.Status, IsProjectChangeUser, IsCurrentProjectHandler(), true);

    /// <summary>当前选中的是不是本次“添加报告”刚创建的那条（供只有新增权限的用户保存）。</summary>
    private bool IsNewlyCreatedReportSelected =>
        _newlyCreatedReportId.HasValue && _selectedReport?.ReportId == _newlyCreatedReportId.Value;

    /// <summary>文件管理面板权限（spec 2026-09-16 §4）：与 CanEditThisProject 同规则、固定基本信息子模块；
    /// 面板在 tab 外不随选中页切换，上传是后台传输、不要求编辑模式。</summary>
    private bool CanManageProjectFiles =>
        ProjectFilePermission.CanManage(_db, _project?.Status, ResolveProjectModuleCode() + "001");

    /// <summary>挂载/刷新右列上下文：权限回调 + 项目加载或未保存提示。
    /// 编辑窗用 LazyOnTab（§5 第 5 条）：构造期默认停在「文件管理」，故 SelectProjectAsync
    /// 只加载文件清单，群聊保持**未加载**，等用户切到群聊页签。</summary>
    private void MountRightColumn()
    {
        RightColumn.CanManageResolver = () => CanManageProjectFiles;
        // 报告/修改文件夹的群成员上传权限：项目状态由宿主提供
        RightColumn.FilePanel.ProjectStatusResolver = () => _project?.Status;
        if (!_isNew && _project.ProjectId > 0)
            _ = RightColumn.SelectProjectAsync(_project.ProjectId, _project.Name ?? "");
        else
            RightColumn.ShowNotSavedHint();
    }

    /// <summary>
    /// 是否允许删除（匹配老系统 SetToolbarStatus 的删除按钮逻辑）
    /// </summary>
    private bool CanDeleteThisProject
    {
        get
        {
            if (_project == null || _project.ProjectId == 0) return false;
            if (!Session.IsLoggedIn) return true;

            var moduleCode = ResolveProjectModuleCode() + CurrentSubModuleId;
            // 报告 Tab：003002002 的 CanDelete；删除报告仍有 HasSignReport 保护。
            if (CurrentSubModuleId == "002")
            {
                if (IsSuperUser) return true;
                if (!Session.RolePermissions.TryGetValue(moduleCode, out var reportAccess)) return false;
                return ReportPermission.CanCrud(_project.Status, IsProjectChangeUser,
                    IsCurrentProjectHandler(), reportAccess.CanDelete);
            }

            var ps = DataConfigModel.Instance.ProjectStatus;
            var status = _project.Status;

            // 匹配老系统：Complete/Finish/Abort → 不允许删除
            if (status == ps.GetValueOrDefault("Complete")?.DatabaseValue
                || status == ps.GetValueOrDefault("Finish")?.DatabaseValue
                || status == ps.GetValueOrDefault("Abort")?.DatabaseValue)
                return false;

            // 匹配老系统：非未启动 且 用户无特权 → 不允许删除
            var notStartValue = ps.GetValueOrDefault("NotStart")?.DatabaseValue;
            if (notStartValue != null && status != notStartValue.Value && !IsProjectChangeUser)
                return false;

            // 匹配老系统：Process（进行中）→ 不允许删除
            var processValue = ps.GetValueOrDefault("Process")?.DatabaseValue;
            if (processValue != null && status == processValue.Value)
                return false;

            // 匹配老系统：NotStart → 允许删除
            if (notStartValue != null && status == notStartValue.Value)
                return true;

            if (!Session.RolePermissions.ContainsKey(moduleCode)) return false;
            return Session.CanDelete(moduleCode);
        }
    }

    private void SetToolbarState()
    {
        // 第一步：根据权限控制按钮可见性（匹配老系统 SetToolbarPermission）
        SetToolbarPermission();

        // 第二步：根据编辑状态控制按钮启用/禁用（匹配老系统 ToolbarAction 处理）
        if (_isEditing)
        {
            CreateButton.IsEnabled = false;
            ModifyButton.IsEnabled = false;
            SaveButton.IsEnabled = CanEditThisProject;
            DeleteButton.IsEnabled = false;
            RefreshButton.IsEnabled = false;
            CancelButton.IsEnabled = true;
            // 编辑模式下隐藏流程相关按钮
            StartButton.Visibility = Visibility.Collapsed;
            GotoButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            CreateButton.IsEnabled = CanEditThisProject;
            ModifyButton.IsEnabled = !_isNew && CanEditThisProject;
            SaveButton.IsEnabled = false;  // 匹配老系统：只读模式下保存按钮禁用
            DeleteButton.IsEnabled = !_isNew && CanDeleteThisProject;
            RefreshButton.IsEnabled = !_isNew;
            CancelButton.IsEnabled = _isEditingReport;
            // 只读模式下由 SetCurrentUserControl 控制流程按钮可见性
        }

        if ((_isEditing || _isEditingReport) && CurrentSubModuleId == "002")
            ApplyReportFieldPermissions();
    }

    /// <summary>
    /// 按模块权限控制工具栏按钮可见性（匹配老系统 SetToolbarPermission）
    /// 老系统逻辑：超管全可见 → 按模块权限控制 → 基本信息Tab隐藏新增
    /// </summary>
    private void SetToolbarPermission()
    {
        // 未登录 → 全部显示
        if (!Session.IsLoggedIn) return;

        var moduleCode = ResolveProjectModuleCode() + CurrentSubModuleId;

        // 匹配老系统：超级用户全部可见（流程按钮由 SetCurrentUserControl 控制）
        if (IsSuperUser)
        {
            CreateButton.Visibility = Visibility.Visible;
            SaveButton.Visibility = Visibility.Visible;
            DeleteButton.Visibility = Visibility.Visible;
            ModifyButton.Visibility = Visibility.Visible;
            RefreshButton.Visibility = Visibility.Visible;
            CancelButton.Visibility = Visibility.Visible;
            // Start/Goto/BBS 由 SetCurrentUserControl 按流程状态控制
            HideProjectLevelButtonsOnReportTab();
            return;
        }

        // 有模块权限记录时，按权限控制（匹配老系统 GetModulePermission）
        if (Session.RolePermissions.TryGetValue(moduleCode, out var access))
        {
            // _userPermissions[1] → 新增权限 → Create + Save
            CreateButton.Visibility = access.CanCreate ? Visibility.Visible : Visibility.Collapsed;
            SaveButton.Visibility = (access.CanCreate || access.CanModify) ? Visibility.Visible : Visibility.Collapsed;

            // _userPermissions[2] → 修改权限 → Modify + Save
            ModifyButton.Visibility = access.CanModify ? Visibility.Visible : Visibility.Collapsed;

            // _userPermissions[3] → 删除权限 → Delete
            DeleteButton.Visibility = access.CanDelete ? Visibility.Visible : Visibility.Collapsed;
        }
        else
        {
            // 无模块权限记录 → 折叠编辑按钮（匹配老系统 CollapsedAllButton + GetModulePermission 返回空）
            CreateButton.Visibility = Visibility.Collapsed;
            SaveButton.Visibility = Visibility.Collapsed;
            ModifyButton.Visibility = Visibility.Collapsed;
            DeleteButton.Visibility = Visibility.Collapsed;
        }

        // 基本信息/报告信息 Tab 禁用顶部“新增”：前者是已有项目详情页，
        // 后者的新增报告入口是报告页自己的“添加报告”按钮（顶部新增会新建项目）。
        if (!_isNew && (CurrentSubModuleId == "001" || CurrentSubModuleId == "002"))
        {
            CreateButton.Visibility = Visibility.Collapsed;
        }

        // Refresh和Cancel始终可见
        RefreshButton.Visibility = Visibility.Visible;
        CancelButton.Visibility = Visibility.Visible;
        HideProjectLevelButtonsOnReportTab();
    }

    /// <summary>报告 Tab 的增删改由页内按钮承担；顶部“新增/保存/删除”是项目级操作，
    /// 隐藏以免在报告页误删项目或误存项目。顶部“修改”保留，用于进入报告编辑态。</summary>
    private void HideProjectLevelButtonsOnReportTab()
    {
        if (CurrentSubModuleId != "002") return;
        CreateButton.Visibility = Visibility.Collapsed;
        SaveButton.Visibility = Visibility.Collapsed;
        DeleteButton.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// 更新窗口标题
    /// </summary>
    private void UpdateTitle()
    {
        if (_isNew)
            Title = "新增项目";
        else if (!string.IsNullOrEmpty(_project?.ProjectNumber))
            Title = $"编辑项目 - {_project.ProjectNumber} {_project.Name}";
        else
            Title = $"编辑项目 - {_project?.Name ?? ""}";
    }
    #endregion

    #region 工具栏按钮事件
    private void BtnCreate_Click(object sender, RoutedEventArgs e)
    {
        // 新建项目。从「编辑已有项目」切到「新建态」是一次**完整的状态转移**：
        // 光换掉 _project 只是换了数据对象，屏幕上摘要栏、流程进度、关联项目、流程明细、
        // 右列（群聊 + 文件管理）各自攥着上一份内容，谁都不会自己清。
        _project = new ProjBaseInfo
        {
            CreateTime = DateTime.Now,
            BeginTime = DateTime.Now,
            Status = 0 // 未启动
        };
        _isNew = true;          // 标题、工具栏、保存分流、取消分支都读它
        ClearForm();            // 表单字段（含报告列表与报告编辑区）
        ResetProjectContext();  // 原项目在界面上留下的痕迹
        BindForm();
        CreateDateEdit.EditValue = _project.CreateTime;
        EnterEditMode();
        DisableOtherTabs();
        UpdateTitle();
        SetToolbarState();
        BindFinanceTabs();
    }

    /// <summary>把上一个项目在**界面上**留下的痕迹一次抹掉：摘要栏与流程进度
    /// （见 <see cref="ClearProjectSummary"/>）、关联项目与流程明细两个网格、以及右列。
    ///
    /// 右列走的是与「以新建态开窗」完全相同的两步——<c>InitRightColumn</c> 的
    /// `SetChatAvailable(false, …)` 加 <c>MountRightColumn</c> 的 `ShowNotSavedHint()`——
    /// 于是「保存前群聊与文件管理不生效」这条规则只有一份实现，不因入口不同而漂移。
    ///
    /// <c>CloseAsync</c> 负责先退掉原项目的 SignalR 群组并清空面板。它是 fire-and-forget，
    /// 但同步段就走完 `_pendingProjectId = 0`；紧随其后的 `SetChatAvailable(false)`
    /// 把 `_chatAvailable` 置 false，`ShouldPrepareOn` 由此拦住任何重新入群——
    /// 退群还没飞完也不会漏。</summary>
    private void ResetProjectContext()
    {
        ClearProjectSummary();

        RelatedProjectGrid.ItemsSource = null;

        FlowDetailGrid.ItemsSource = null;
        FlowNameText.Text = "";
        FlowNodeNameText.Text = "";
        FlowDealUserText.Text = "";

        _ = RightColumn.CloseAsync();
        RightColumn.SetChatAvailable(false, "保存项目后可用");
        RightColumn.ShowNotSavedHint();
    }

    private void BtnModify_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentSubModuleId == "002")
        {
            EnterReportEditMode();
            return;
        }
        EnterEditMode();
        SetToolbarState();
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        SaveProject();
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null || _project.ProjectId == 0)
        {
            MessageBox.Show("当前项目尚未保存，无法删除。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var result = MessageBox.Show($"确认删除项目 \"{_project.Name}\"？", "确认删除",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        // 删除本就要丢弃财务 Tab 里未保存的编辑；先取消，避免 OnClosing 在删除已提交后
        // 再次提示，甚至取消关闭把窗口留在已删除的数据上。
        receiveableTab.CancelEdit();
        payableTab.CancelEdit();

        try
        {
            using var tx = _db.Database.BeginTransaction();
            var project = _db.ProjBaseInfos.Find(_project.ProjectId);
            if (project != null)
            {
                var contractId = project.ContractId;
                _db.ProjBaseInfos.Remove(project);
                _db.SaveChanges();
                ProjectContractService.TryDeleteOrphanAutoContract(
                    contractId, project.ProjectId, _db);
            }
            tx.Commit();

            _deleteSucceeded = true;
            // 设置 DialogResult 即关闭对话框（无需再 Close()）。
            DialogResult = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"删除失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e)
    {
        if (_project?.ProjectId > 0)
        {
            // 与 RefreshProjectFromDb 一致：编号由独立 DbContext 写入，跟踪的 Find 会
            // 返回本窗口持有的旧实例；合同缓存也必须重载。
            var fresh = _db.ProjBaseInfos.AsNoTracking()
                .FirstOrDefault(p => p.ProjectId == _project.ProjectId);
            if (fresh != null)
            {
                _project = fresh;
                _contracts = _db.ContractBaseInfos.AsNoTracking().OrderBy(c => c.Name).ToList();
                BindForm();
                LoadReports();
                LoadRelatedProjects();
                LoadFlowProgress();
                LoadFlowDetails();
                RightColumn.FilePanel.RefreshPermissions();
                _ = RightColumn.FilePanel.RefreshAsync();
            }
        }
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        // 报告页独立编辑态：只退出报告编辑，不影响项目基本信息
        if (_isEditingReport && !_isEditing)
        {
            // 取消时回滚本次新增但从未保存的报告，避免留下空记录
            if (_newlyCreatedReportId.HasValue)
            {
                ReportInfoService.Delete(_db, _newlyCreatedReportId.Value);
                _newlyCreatedReportId = null;
            }
            _isEditingReport = false;
            LoadReports();
            SetReportFormEnabled(false);
            SetToolbarState();
            return;
        }

        if (_isNew)
        {
            DialogResult = false;
            Close();
            return;
        }

        // 取消编辑，重新加载数据
        var fresh = _db.ProjBaseInfos.Find(_project.ProjectId);
        if (fresh != null)
        {
            _project = fresh;
            BindForm();
            // LoadReports 已保证「选中行 + 底部表单回显」一致；此处再清空会让
            // grid 显示高亮行而表单为空、_selectedReport 为 null（点同一行不再触发
            // FocusedRowChanged，保存报"请先选择要保存的报告"）。
            LoadReports();
        }
        // 项目级取消（_isEditing == true 时也可能在报告 Tab 点过「添加报告」）
        // 也要回滚本次新增但从未保存的报告。必须在 SetReadOnlyMode 之前删除，
        // 否则 id 会先被清空，报告就永远留下了。
        if (_newlyCreatedReportId.HasValue)
        {
            ReportInfoService.Delete(_db, _newlyCreatedReportId.Value);
            _newlyCreatedReportId = null;
        }
        SetReadOnlyMode();
        SetToolbarState();
    }

    /// <summary>
    /// 启动按钮 — 匹配老系统 StartProject：启动项目流程
    /// </summary>
    private void StartButton_Click(object sender, RoutedEventArgs e)
    {
        StartProject();
    }

    /// <summary>
    /// 流转按钮 — 匹配老系统 SetFlowProject：推进流程到下一节点
    /// </summary>
    private void GotoButton_Click(object sender, RoutedEventArgs e)
    {
        SetFlowProject();
    }

    #endregion

    #region 保存项目
    /// <summary>
    /// 把表单上的值读回 _project（SaveProject 的第一段）。
    /// 单独抽出来是为了让直测能验证「界面上选了值 → 实体上确实有值」这一段：
    /// SaveProject 末尾有 MessageBox.Show，直测直接调它会把 STA 线程卡在模态框上。
    /// 必须是 public：本仓没有 InternalsVisibleTo（同各列表页的 *ForTest 缝）。
    /// </summary>
    public void ReadFormIntoProject()
    {
        if (_project == null) return;

        // 从表单读取值
        _project.ReferenceId = (short?)(ReferenceComboBox.EditValue as short?) ?? _project.ReferenceId;
        _project.InstitutionId = (byte?)(InstitutionComboBox.EditValue as byte?) ?? _project.InstitutionId;
        _project.Annual = AnnualComboBox.EditValue as string ?? _project.Annual;
        _project.ServiceTypeId = (int?)(ServiceTypeComboBox.EditValue as int?) ?? _project.ServiceTypeId;
        // 子服务类型可以直接清空（可空列），所以不做"空则保留原值"，清空就是要存 NULL
        _project.SubServiceTypeId = SubServiceTypeComboBox.EditValue as int?;
        _project.OrganizationId = OrganizationComboBox.EditValue as string ?? _project.OrganizationId;
        _project.PmuserId = PMComboBox.EditValue as int?;
        _project.WorkMethod = WorkMethodComboBox.EditValue as short?;
        _project.OutBeginDate = OutBeginDatePicker.EditValue as DateTime?;
        _project.OutEndDate = OutEndDatePicker.EditValue as DateTime?;
        _project.WorkEndDate = WorkEndDatePicker.EditValue as DateTime?;

        // 合同（从Tag中获取）
        if (ContractTextBox.Tag is int contractId && contractId > 0)
            _project.ContractId = contractId;

        // 客户和服务对象（保留已有的 IDs）
        BuildCustomerIds();
        ApplyCustomerDefaults();
        BuildServiceTargetIds();

        // 销售渠道
        if (_project.ChannelId == null && _project.ContractId > 0)
        {
            var contract = _contracts.FirstOrDefault(c => c.ContractId == _project.ContractId);
            if (contract?.ChannelId != null)
                _project.ChannelId = contract.ChannelId;
        }

        // 业务人员
        if (_project.SalesUserId == null && _project.ContractId > 0)
        {
            var contract = _contracts.FirstOrDefault(c => c.ContractId == _project.ContractId);
            if (!string.IsNullOrEmpty(contract?.SalesUserId)
                && int.TryParse(contract.SalesUserId, out var salesUid))
                _project.SalesUserId = salesUid;
        }
    }

    /// <summary>直测用只读视图（必须是 public：本仓没有 InternalsVisibleTo）。</summary>
    public ProjBaseInfo ProjectForTest => _project;

    /// <summary>直测用：合同显示串（见 FormatContractDisplay）。</summary>
    public static string FormatContractDisplayForTest(ContractBaseInfo contract)
        => FormatContractDisplay(contract);

    /// <summary>
    /// 把 _project 的可编辑字段复制到库里那条记录上（SaveProject 的修改分支）。
    /// 抽出来同 ReadFormIntoProject：分开容易漏字段——新增存了、修改没存的 bug 就藏在这里。
    /// </summary>
    public void CopyEditableFields(ProjBaseInfo existing)
    {
        existing.ReferenceId = _project.ReferenceId;
        existing.InstitutionId = _project.InstitutionId;
        existing.Annual = _project.Annual;
        existing.ServiceTypeId = _project.ServiceTypeId;
        existing.SubServiceTypeId = _project.SubServiceTypeId;
        existing.OrganizationId = _project.OrganizationId;
        existing.PmuserId = _project.PmuserId;
        existing.WorkMethod = _project.WorkMethod;
        existing.OutBeginDate = _project.OutBeginDate;
        existing.OutEndDate = _project.OutEndDate;
        existing.WorkEndDate = _project.WorkEndDate;
        existing.ContractId = _project.ContractId;
        existing.CustomerIds = _project.CustomerIds;
        existing.ServiceTargetIds = _project.ServiceTargetIds;
        existing.ChannelId = _project.ChannelId;
        existing.SalesUserId = _project.SalesUserId;
        existing.AssistantUserIds = _project.AssistantUserIds;
        existing.AssistantUserName = _project.AssistantUserName;
    }

    private void SaveProject()
    {
        if (_project == null) return;

        try
        {
            ReadFormIntoProject();

            // 新项目没有名称输入框；按老系统 SetProjectName 规则补一个。
            if (string.IsNullOrWhiteSpace(_project.Name))
                _project.Name = BuildProjectName();

            // 查重：同年度+同客户+同服务类型+同服务子类不允许重复保存（新建或改成都算）。
            var duplicate = ProjectDuplicateService.FindDuplicate(_db, _project);
            if (duplicate != null)
            {
                MessageBox.Show(
                    $"已存在重复项目“{duplicate.Name}”（年度 {_project.Annual}、客户、服务类型及子类均相同），不能创建重复项目。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 业务人员角色（方案A：只要拥有即限制，不豁免）只能为"属于自己的客户"创建项目。
            var currentUserId = Session.CurrentUser?.UserId ?? 0;
            if ((_isNew || _project.ProjectId == 0)
                && ProjectCustomerOwnershipService.HasBusinessRole(_db, currentUserId))
            {
                var foreignNames = ProjectCustomerOwnershipService.FindForeignCustomerNames(
                    _db, currentUserId, _project.CustomerIds);
                if (foreignNames.Count > 0)
                {
                    MessageBox.Show(
                        "不能创建不属于您的客户的项目。\n\n" +
                        "以下客户不属于您（既不是您创建的客户，其业务人员中也未包含您）：\n" +
                        "　" + string.Join("、", foreignNames.Select(n => $"“{n}”")) + "\n\n" +
                        "如需为这些客户创建项目，请联系该客户的业务人员或创建人操作，" +
                        "或请系统管理员在“客户信息”中将您添加为该客户的业务人员。",
                        "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            using var tx = _db.Database.BeginTransaction();

            ProjBaseInfo target;
            if (_isNew || _project.ProjectId == 0)
            {
                _project.TransationGuid = Guid.NewGuid().ToString().ToUpper();
                _project.CreateTime = DateTime.Now;
                _project.BeginTime = DateTime.Now;
                _project.Status = 0;
                _db.ProjBaseInfos.Add(_project);
                _db.SaveChanges();
                target = _project;
            }
            else
            {
                var existing = _db.ProjBaseInfos.Find(_project.ProjectId)
                    ?? throw new InvalidOperationException("项目不存在");
                CopyEditableFields(existing);
                _db.SaveChanges();
                target = existing;
            }

            var userId = Session.CurrentUser?.UserId ?? 0;
            ProjectContractService.EnsureContractForProject(target, _db, userId);
            _db.SaveChanges();
            ReportNameService.RefreshForProject(_db, target.ProjectId);
            _db.SaveChanges();
            tx.Commit();

            _project.ContractId = target.ContractId;

            // 新合同创建后，重新加载合同缓存，否则合同显示会退回 ContractId。
            _contracts = _db.ContractBaseInfos.AsNoTracking().OrderBy(c => c.Name).ToList();

            _hasSavedChanges = true;
            _isNew = false;
            _isEditing = false;
            SetReadOnlyMode();
            EnableOtherTabs();
            BindFinanceTabs();
            BindForm();
            SetToolbarState();
            UpdateTitle();

            MessageBox.Show("保存成功！可继续录入财务数据。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"保存失败: {ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>兼容 SelectedItems 里放的是实体还是 ValueMember 值。</summary>
    private static int? CustIdOf(object? item)
    {
        if (item is CustOrganization c) return c.CustId;
        if (item is int i) return i;
        return int.TryParse(item?.ToString(), out var v) ? v : null;
    }

    private void BuildCustomerIds()
    {
        var ids = CustomerComboBox.SelectedItems
            .Select(CustIdOf)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .ToList();

        // 历史数据里可能有已删除客户的 ID：未被控件解析的 ID 原样保留，避免保存时丢数据。
        var original = (_project.CustomerIds ?? "")
            .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToList();
        var unresolved = original
            .Where(s => int.TryParse(s, out var id) && _customers.All(c => c.CustId != id))
            .ToList();

        _project.CustomerIds = string.Join(",",
            ids.Select(id => id.ToString()).Concat(unresolved).Distinct());
    }

    /// <summary>项目渠道/业务人员为空时，用第一个选中客户的渠道/业务员兜底
    /// （等价老系统从客户建合同的行为）。</summary>
    private void ApplyCustomerDefaults()
    {
        var firstId = CustomerComboBox.SelectedItems
            .Select(CustIdOf)
            .FirstOrDefault(id => id.HasValue);
        if (firstId == null) return;

        var first = _customers.FirstOrDefault(c => c.CustId == firstId.Value);
        if (first == null) return;

        if (_project.ChannelId == null && first.Channel.HasValue)
            _project.ChannelId = first.Channel;

        if (_project.SalesUserId == null && int.TryParse(first.Sales, out var sales))
            _project.SalesUserId = sales;
    }

    /// <summary>新项目名称为空时按老系统规则生成：客户名 + 年度 + 服务类型名。</summary>
    private string BuildProjectName()
    {
        var firstId = CustomerComboBox.SelectedItems
            .Select(CustIdOf)
            .FirstOrDefault(id => id.HasValue);
        var first = firstId is int id
            ? _customers.FirstOrDefault(c => c.CustId == id)
            : null;

        var annual = AnnualComboBox.EditValue as string;
        var serviceType = (ServiceTypeComboBox.SelectedItem as SysFileDictionary)?.Name;
        var name = BuildProjectName(first?.Name, annual, serviceType);
        return string.IsNullOrWhiteSpace(name) ? "未命名项目" : name;
    }

    private static string BuildProjectName(
        string? customerName, string? annual, string? serviceTypeName)
        => (customerName ?? "") + (annual ?? "") + (serviceTypeName ?? "");

    /// <summary>直测缝：纯字符串拼接，不依赖控件。</summary>
    public static string BuildProjectNameForTest(
        string? customerName, string? annual, string? serviceTypeName)
        => BuildProjectName(customerName, annual, serviceTypeName);

    private void BuildServiceTargetIds()
    {
        // 服务对象IDs保持不变（仅当项目字段为空时由合同兜底）
        if (string.IsNullOrEmpty(_project.ServiceTargetIds) && ContractTextBox.Tag is int contractId)
        {
            var contract = _contracts.FirstOrDefault(c => c.ContractId == contractId);
            if (contract?.ServiceOrganization != null)
                _project.ServiceTargetIds = contract.ServiceOrganization;
        }
    }
    #endregion

    #region 清空表单
    private void ClearForm()
    {
        ContractTextBox.Text = "";
        ContractTextBox.Tag = null;
        CustomerComboBox.SelectedItems.Clear();
        ServiceTargetListBox.ItemsSource = null;
        ChannelTextBox.Text = "";
        StatusComboBox.EditValue = null;
        ReferenceComboBox.EditValue = null;
        InstitutionComboBox.EditValue = null;
        AnnualComboBox.EditValue = null;
        ServiceTypeComboBox.EditValue = null;
        SalesTextBox.Text = "";
        OrganizationComboBox.EditValue = null;
        PMComboBox.EditValue = null;
        AssistantTextBox.Text = "";
        AssistantTextBox.Tag = null;
        WorkMethodComboBox.EditValue = null;
        OutBeginDatePicker.EditValue = null;
        OutEndDatePicker.EditValue = null;
        WorkEndDatePicker.EditValue = null;
        CreateDateEdit.EditValue = null;
        BeginDateEdit.EditValue = null;
        CompleteDateEdit.EditValue = null;
        FinishDateEdit.EditValue = null;
        _reports.Clear();
        ReportGrid.ItemsSource = null;
        ClearReportEditForm();
    }
    #endregion

    #region 合同显示/查看
    /// <summary>
    /// 合同显示串的唯一出处：「名称(合同编号)」；自动创建但尚未生成编号时给出「编号待生成」。
    ///
    /// 两个字段都空的历史合同必须给一个非空标签：库里现有 14 行（ContractID 13099…51691，
    /// 只有机构/客户/业务人员，Name 与 SequenceNumber 均未填，且被 6 个项目引用），
    /// 按 Name 排序时 SQL Server 把 NULL 排在最前，选择窗一屏 11 行会被这 14 行占满，
    /// 整个列表看起来就是「空白窗口」。
    /// </summary>
    private static string FormatContractDisplay(ContractBaseInfo contract)
    {
        var name = contract.Name ?? string.Empty;
        var number = contract.ContractNumber ?? string.Empty;

        if (string.IsNullOrEmpty(name) && string.IsNullOrEmpty(number))
            return $"（无名称合同 #{contract.ContractId}）";
        if (string.IsNullOrEmpty(number))
            return contract.IsAutoCreated ? $"{name}（编号待生成）" : name;
        if (string.IsNullOrEmpty(name))
            return $"({number})";
        return $"{name}({number})";
    }

    private void ViewContractButton_Click(object sender, RoutedEventArgs e)
    {
        if (ContractTextBox.Tag is int contractId && contractId > 0)
        {
            using var db = new SageLightDbContext();
            var entity = db.ContractBaseInfos.Find(contractId);
            if (entity != null)
            {
                var window = new ContractWindow(entity);
                window.ShowDialog();
                // 刷新合同数据（只读查询，避免命中本窗口跟踪的旧实例）
                _contracts = _db.ContractBaseInfos.AsNoTracking().OrderBy(c => c.Name).ToList();
                BindForm();
            }
        }
    }

    #endregion

    #region 项目助理选择
    private void SelectAssistantBtn_Click(object sender, RoutedEventArgs e)
    {
        SelectAssistant();
    }

    private void ClearAssistantBtn_Click(object sender, RoutedEventArgs e)
    {
        AssistantTextBox.Text = "";
        AssistantTextBox.Tag = null;
        _project.AssistantUserIds = null;
        _project.AssistantUserName = null;
    }

    private void SelectAssistant()
    {
        // 解析已选中的ID列表
        var existingIds = (AssistantTextBox.Tag as string ?? "")
            .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => int.TryParse(s.Trim(), out var id) ? id : (int?)null)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .ToHashSet();

        // 构建多选窗口
        var win = new DXWindow
        {
            Title = "选择项目助理（可多选）",
            Width = 400,
            Height = 500,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this
        };

        var grid = new System.Windows.Controls.Grid { Margin = new Thickness(10) };
        grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = GridLength.Auto });

        // 搜索框
        var searchPanel = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
        System.Windows.Controls.Grid.SetRow(searchPanel, 1);
        var searchLabel = new System.Windows.Controls.TextBlock { Text = "搜索: ", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) };
        var searchBox = new System.Windows.Controls.TextBox { Width = 300, Height = 24 };
        searchPanel.Children.Add(searchLabel);
        searchPanel.Children.Add(searchBox);
        grid.Children.Add(searchPanel);

        // 用户多选列表
        var listBox = new System.Windows.Controls.ListBox { Margin = new Thickness(0, 5, 0, 5) };
        System.Windows.Controls.Grid.SetRow(listBox, 0);

        var userSelections = _users.Select(u => new UserSelection
        {
            UserId = u.UserId,
            Name = u.Name,
            IsSelected = existingIds.Contains(u.UserId)
        }).ToList();

        listBox.ItemsSource = userSelections;
        listBox.ItemTemplate = CreateUserCheckBoxTemplate();
        grid.Children.Add(listBox);

        // 搜索过滤
        searchBox.TextChanged += (s, ev) =>
        {
            var kw = searchBox.Text?.Trim();
            listBox.ItemsSource = string.IsNullOrEmpty(kw)
                ? userSelections
                : userSelections.Where(u => u.Name.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();
        };

        // 按钮面板
        var buttonPanel = new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0)
        };
        System.Windows.Controls.Grid.SetRow(buttonPanel, 2);

        var okBtn = new System.Windows.Controls.Button { Content = "确定", Width = 80, Height = 28, Margin = new Thickness(0, 0, 10, 0) };
        var cancelBtn = new System.Windows.Controls.Button { Content = "取消", Width = 80, Height = 28 };
        buttonPanel.Children.Add(okBtn);
        buttonPanel.Children.Add(cancelBtn);
        grid.Children.Add(buttonPanel);

        win.Content = grid;
        bool? dialogResult = null;

        okBtn.Click += (s, ev) => { dialogResult = true; win.Close(); };
        cancelBtn.Click += (s, ev) => { dialogResult = false; win.Close(); };

        win.ShowDialog();

        if (dialogResult == true)
        {
            var selectedIds = userSelections.Where(u => u.IsSelected).Select(u => u.UserId).ToList();
            _project.AssistantUserIds = selectedIds.Count > 0 ? string.Join(",", selectedIds) : null;
            AssistantTextBox.Tag = _project.AssistantUserIds;
            AssistantTextBox.Text = selectedIds.Count > 0 ? string.Join(", ", userSelections.Where(u => u.IsSelected).Select(u => u.Name)) : "";
            _project.AssistantUserName = AssistantTextBox.Text;
        }
    }

    private System.Windows.DataTemplate CreateUserCheckBoxTemplate()
    {
        var template = new System.Windows.DataTemplate();
        var factory = new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.CheckBox));
        factory.SetValue(System.Windows.Controls.CheckBox.MarginProperty, new Thickness(5, 3, 5, 3));
        factory.SetValue(System.Windows.Controls.CheckBox.FontSizeProperty, 13.0);

        var contentBinding = new System.Windows.Data.Binding("Name");
        factory.SetBinding(System.Windows.Controls.CheckBox.ContentProperty, contentBinding);

        var isCheckedBinding = new System.Windows.Data.Binding("IsSelected") { Mode = BindingMode.TwoWay };
        factory.SetBinding(System.Windows.Controls.CheckBox.IsCheckedProperty, isCheckedBinding);

        template.VisualTree = factory;
        return template;
    }
    #endregion

    #region 搜索过滤
    /// <summary>
    /// 统一下拉搜索过滤：输入文字时实时筛选下拉列表，用户从过滤结果中点击选择
    /// </summary>
    private void FilterCombo_EditValueChanging(object sender, EditValueChangingEventArgs e)
    {
        if (sender is not ComboBoxEdit combo || combo.Tag == null) return;
        var tag = combo.Tag.ToString();
        var searchText = e.NewValue as string;

        // 获取对应 Tag 的完整数据源
        System.Collections.IList? fullList = tag switch
        {
            "PM" => _users,
            "Organization" => _organizations,
            "Institution" => _institutions,
            "Reference" => _references,
            "ServiceType" => _serviceTypes,
            // 子服务类型只搜当前父级下的那些，不是全量
            "SubServiceType" => _currentSubServiceTypes,
            "WorkMethod" => _workMethods,
            _ => null
        };

        if (fullList == null) return;

        if (string.IsNullOrEmpty(searchText))
        {
            // 清空时恢复完整列表
            combo.ItemsSource = fullList;
        }
        else
        {
            // 根据名称模糊过滤
            var filtered = fullList.Cast<object>().Where(item =>
            {
                var name = item switch
                {
                    SysUser u => u.Name,
                    SysOrganization o => o.Name,
                    SysInstitution i => i.ShortName,
                    SysReferenceNumber r => r.Name,
                    SysFileDictionary f => f.Name,
                    SysProjectDictionary p => p.Name,
                    _ => null
                };
                return name != null && name.Contains(searchText, StringComparison.OrdinalIgnoreCase);
            }).ToList();

            combo.ItemsSource = filtered;

            // 仅用户输入搜索时保持下拉展开，让用户从过滤结果中选择
            combo.IsPopupOpen = true;
        }
    }
    #endregion

    #region 机构变化联动服务类型
    private void InstitutionComboBox_EditValueChanged(object sender, EditValueChangedEventArgs e)
    {
        // 老系统中，机构变化时联动过滤服务类型
        // 当前简化实现：保持全部服务类型可选
        // 后续可扩展机构→服务类型的映射关系
        ServiceTypeComboBox.ItemsSource = _serviceTypes;
    }
    #endregion

    #region 服务类型 → 子服务类型 级联
    /// <summary>
    /// 选定服务类型后，子服务类型只列它在字典树里的直接子节点（按 ParentID 现算，不是预先绑死的列表）。
    /// </summary>
    private void ServiceTypeComboBox_EditValueChanged(object sender, EditValueChangedEventArgs e)
    {
        var parentId = ServiceTypeComboBox.EditValue as int?;
        var childId = SubServiceTypeComboBox.EditValue as int?;   // 先记下来：下面重设 ItemsSource 可能把它冲掉

        _currentSubServiceTypes = parentId == null
            ? new List<SysFileDictionary>()
            : _subServiceTypes.Where(s => s.ParentId == parentId.Value)
                .OrderBy(s => s.Sort)
                .ToList();
        SubServiceTypeComboBox.ItemsSource = _currentSubServiceTypes;

        // 子级必须属于当前父级：换父级后旧子级就不在新列表里了，必须清掉，
        // 否则会把「税务 + 财务报表审计」这种跨父级错配存进库。
        // 判据用「还在不在新列表里」而不是「父级是否变化」——InstitutionComboBox_EditValueChanged
        // 会重设 ServiceTypeComboBox.ItemsSource 从而重复触发本方法，按父级变化判断会误清用户已选的子级。
        SubServiceTypeComboBox.EditValue =
            childId != null && _currentSubServiceTypes.Any(s => s.FileDictionaryId == childId.Value)
                ? childId    // 仍属当前父级 → 保住
                : null;      // 父级已换 → 清空
    }
    #endregion

    #region Tab切换事件
    private void ProjectTabControl_SelectionChanged(object sender, DevExpress.Xpf.Core.TabControlSelectionChangedEventArgs e)
    {
        // DXTabControl 在 InitializeComponent 解析期就会因首个 Tab 被选中而同步触发本事件，
        // 此时文档顺序位于其后的元素尚未创建（曾致 SetCurrentUserControl 空引用）；
        // 该元素现在是本项目页的 `RightColumn`（`FilePanel` 已随共用控件搬走，不再是本窗口的元素）。
        // 解析期的首选不是用户行为，直接忽略，等 Window_Loaded 走完整初始化。
        if (!IsInitialized) return;

        if (ProjectTabControl.SelectedItem is DXTabItem selectedTab)
        {
            var header = selectedTab.Header?.ToString();
            System.Diagnostics.Debug.WriteLine($"切换到Tab: {header}");

            // 切换到报告信息Tab时，过滤服务子类（匹配老系统 ReportDataForm_ContentLoaded）
            if (header == "报告信息")
            {
                FilterReportSubServices();
                if (_isEditing) ApplyReportFieldPermissions();
            }
            // 切换到基本信息Tab时，刷新流程权限（匹配老系统 SetCurrentUserControl）
            else if (header == "基本信息")
            {
                SetCurrentUserControl();
            }
            // 切换到流程明细Tab时，刷新流程详情
            else if (header == "流程明细")
            {
                LoadFlowDetails();
            }
            // 切换到关联项目Tab时，刷新关联项目
            else if (header == "关联项目")
            {
                LoadRelatedProjects();
            }

            // 财务 Tab 懒加载：切到哪页才查哪页
            if (selectedTab == tabReceiveable) receiveableTab.Load();
            else if (selectedTab == tabPayable) payableTab.Load();
            else if (selectedTab == tabHasReceived) hasReceivedTab.Load();
            else if (selectedTab == tabHasPayable) hasPayableTab.Load();
            else if (selectedTab == tabInvoice) invoiceTab.Load();

            // 更新工具栏权限
            SetToolbarState();
        }
    }

    /// <summary>把财务 Tab 绑定到当前项目对应的合同；新建态先绑 0，保存后再绑真实 ID。
    /// 换合同前丢弃应收/应付 Tab 里未保存的编辑，避免串到新合同。</summary>
    private void BindFinanceTabs()
    {
        if (receiveableTab.HasUnsavedChanges) receiveableTab.CancelEdit();
        if (payableTab.HasUnsavedChanges) payableTab.CancelEdit();

        var contractId = _project?.ContractId ?? 0;
        receiveableTab.ContractId = contractId;
        payableTab.ContractId = contractId;
        hasReceivedTab.ContractId = contractId;
        hasPayableTab.ContractId = contractId;
        invoiceTab.ContractId = contractId;

        var projectId = _project?.ProjectId is int id && id > 0 ? (int?)id : null;
        receiveableTab.DefaultProjectId = projectId;
        payableTab.DefaultProjectId = projectId;
    }

    /// <summary>财务 Tab → 权限码映射（public 测试缝：本仓没有 InternalsVisibleTo）。
    /// 应收/已收/发票沿用合同页权限码；应付/已付按付款管理(004004)权限（spec 2026-11-12，
    /// 仅系统管理员、主任会计师、行政总监、会计、出纳可见）。
    /// 注意：会计在 004004 下 CanCreate/CanModify=1，但 Tab 内按钮仍按老合同码
    /// 002002003 判定（PayableTabControl），故会计实际是只读——若日后把按钮判定
    /// 也对齐 004004，会计会静默获得增删改权限，需业务确认。</summary>
    public static IReadOnlyDictionary<string, string> FinanceTabModuleCodes { get; } =
        new Dictionary<string, string>
        {
            [nameof(tabReceiveable)] = "002002002",
            [nameof(tabPayable)] = "004004",
            [nameof(tabHasReceived)] = "002002004",
            [nameof(tabHasPayable)] = "004004",
            [nameof(tabInvoice)] = "002002006",
        };

    /// <summary>财务 Tab 权限：无对应模块 CanLook 的用户看不到对应 Tab。
    /// 未登录（调试直测）沿用现有语义，视为有权限。</summary>
    private void ApplyFinanceTabPermissions()
    {
        tabReceiveable.Visibility = CanLook(FinanceTabModuleCodes[nameof(tabReceiveable)]) ? Visibility.Visible : Visibility.Collapsed;
        tabPayable.Visibility = CanLook(FinanceTabModuleCodes[nameof(tabPayable)]) ? Visibility.Visible : Visibility.Collapsed;
        tabHasReceived.Visibility = CanLook(FinanceTabModuleCodes[nameof(tabHasReceived)]) ? Visibility.Visible : Visibility.Collapsed;
        tabHasPayable.Visibility = CanLook(FinanceTabModuleCodes[nameof(tabHasPayable)]) ? Visibility.Visible : Visibility.Collapsed;
        tabInvoice.Visibility = CanLook(FinanceTabModuleCodes[nameof(tabInvoice)]) ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>必须是 public：本仓没有 InternalsVisibleTo，直测走这里（同各页面的 *ForTest 缝）。</summary>
    public static bool CanLook(string moduleId) =>
        Session.CurrentUser == null || Session.HasPermission(moduleId);

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_deleteSucceeded
            && (receiveableTab.HasUnsavedChanges || payableTab.HasUnsavedChanges))
        {
            var result = MessageBox.Show("财务 Tab 有未保存的修改，确定关闭吗？",
                "提示", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
        }

        // 保存成功后窗口保持打开；关闭时把「已保存」回传给列表页。
        // 删除分支已在提交后设置过 DialogResult，不重复设置。
        if (!_deleteSucceeded && _hasSavedChanges)
            DialogResult = true;

        base.OnClosing(e);
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        // 用户直接点 X 关窗时不会走「取消」分支，本次新增且从未保存的报告同样要回滚。
        if (_newlyCreatedReportId.HasValue)
        {
            ReportInfoService.Delete(_db, _newlyCreatedReportId.Value);
            _newlyCreatedReportId = null;
        }
        _ = RightColumn.CloseAsync();
    }
    #endregion

    #region 报告信息辅助
    /// <summary>
    /// 过滤报告服务子类，只显示父级服务类型对应的子类（匹配老系统逻辑）
    /// </summary>
    private void FilterReportSubServices()
    {
        if (_project?.ServiceTypeId == null)
        {
            ReportSubServiceComboBox.ItemsSource = _subServiceTypes;
            return;
        }

        // 过滤出 ParentID == 当前项目服务类型ID 的子级别服务
        var filtered = _subServiceTypes
            .Where(s => s.ParentId == _project.ServiceTypeId)
            .OrderBy(s => s.Sort)
            .ToList();

        // 如果过滤结果为空，显示全部服务子类
        ReportSubServiceComboBox.ItemsSource = filtered.Count > 0 ? filtered : _subServiceTypes;
    }
    #endregion

    #region 报告信息
    private void LoadReports()
    {
        if (_project?.ProjectId == 0) return;

        var keepReportId = _selectedReport?.ReportId;

        try
        {
            var reports = _db.ProjReportInfos
                .Where(r => r.ProjectId == _project.ProjectId)
                .ToList();

            // 一次分组查完本项目所有报告的修改次数，避免逐行 N+1（匹配老系统“修改N次”）
            var signCounts = (from s in _db.ProjSignReports.AsNoTracking()
                              join r in _db.ProjReportInfos.AsNoTracking()
                                  on s.ReportId equals r.ReportId
                              where r.ProjectId == _project.ProjectId
                              group s by s.ReportId into g
                              select new { ReportId = g.Key, Count = g.Count() })
                             .ToDictionary(x => x.ReportId, x => x.Count);

            // 报告流程/修改流程状态一次批量汇总，避免逐行查流程表。
            var flowSummaries = ReportFlowService
                .LoadProjectSummaries(_db, _project.ProjectId)
                .ToDictionary(s => s.ReportId);

            _reports.Clear();
            foreach (var r in reports)
            {
                var signCount = signCounts.GetValueOrDefault(r.ReportId);
                flowSummaries.TryGetValue(r.ReportId, out var flowSummary);

                _reports.Add(new ReportRow
                {
                    ReportId = r.ReportId,
                    SunReportNumber = r.SunReportNumber ?? "",
                    ReportNumber = r.ReportNumber ?? "",
                    ReportFlowText = flowSummary?.ReportFlowText ?? "",
                    ModificationFlowText = flowSummary?.ModificationFlowText ?? "",
                    ServiceCampanyId = r.ServiceCampanyId,
                    ServiceCampanyName = ResolveCompanyName(r.ServiceCampanyId),
                    SunServiceTypeId = r.SunServiceTypeId,
                    SunServiceTypeName = ResolveSubServiceName(r.SunServiceTypeId),
                    ReportNum = r.ReportNum ?? 0,
                    ReportType = r.ReportType,
                    ReportTypeName = ResolveReportTypeName(r.ReportType),
                    AccountantLeader = r.AccountantLeader,
                    AccountantLeaderName = ResolveUserNames(r.AccountantLeader),
                    PreventMark = r.PreventMark ?? "",
                    ReportTime = r.ReportTime,
                    BeginTime = r.BeginTime,
                    EndTime = r.EndTime,
                    TakenType = r.TakenType,
                    TakenPerson = r.TakenPerson ?? "",
                    HistoryButtonText = signCount > 0 ? $"修改{signCount}次" : "修改0次",
                    SignReportCount = signCount
                });
            }
            ReportGrid.ItemsSource = _reports;

            // 报告 Tab 的 GridControl 未设 SelectionMode（默认 None），点行只改变 FocusedRow，
            // 不会触发 SelectionChanged；这里统一由焦点行驱动底部表单回显。
            // 重绑 ItemsSource 后焦点会丢失，按 ReportId 恢复原选中行，没有则回落到第一条。
            var keep = keepReportId.HasValue
                ? _reports.FirstOrDefault(r => r.ReportId == keepReportId.Value)
                : null;
            keep ??= _reports.FirstOrDefault();
            if (keep != null)
            {
                _selectedReport = keep;
                BindReportEditForm(keep);
                ReportGridView.FocusedRowHandle = _reports.IndexOf(keep);
            }
            else
            {
                _selectedReport = null;
                ClearReportEditForm();
            }

            LoadReportFlowProgress();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"加载报告信息失败: {ex.Message}");
        }
    }

    private string ResolveCompanyName(int? companyId)
    {
        if (!companyId.HasValue) return "";
        var company = _customers.FirstOrDefault(c => c.CustId == companyId.Value);
        return company?.Name ?? "";
    }

    private string ResolveSubServiceName(int? subServiceId)
    {
        if (!subServiceId.HasValue) return "";
        var svc = _subServiceTypes.FirstOrDefault(s => s.FileDictionaryId == subServiceId.Value);
        return svc?.Name ?? "";
    }

    private string ResolveReportTypeName(short? typeId)
    {
        if (!typeId.HasValue) return "";
        var t = _reportTypes.FirstOrDefault(r => r.ProjectDictionaryId == typeId.Value);
        return t?.Name ?? "";
    }

    private void ReportGrid_FocusedRowChanged(object sender, DevExpress.Xpf.Grid.FocusedRowChangedEventArgs e)
    {
        _selectedReport = ReportGrid.GetFocusedRow() as ReportRow;
        if (_selectedReport != null)
            BindReportEditForm(_selectedReport);
        else
            ClearReportEditForm();
        SetReportFormEnabled(_isEditing || _isEditingReport);
        LoadReportFlowProgress();
    }

    /// <summary>选中报告的报告流程节点（数据与项目报告窗口一致）。</summary>
    private void LoadReportFlowProgress()
    {
        if (_selectedReport == null || (_project?.ProjectId ?? 0) == 0)
        {
            ReportFlowProgressItems.ItemsSource = null;
            return;
        }
        try
        {
            var report = _db.ProjReportInfos.AsNoTracking()
                .FirstOrDefault(r => r.ReportId == _selectedReport.ReportId);
            ReportFlowProgressItems.ItemsSource = report == null
                ? null
                : ReportFlowService.Load(_db, report).Progress;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"加载报告流程进度失败: {ex.Message}");
            ReportFlowProgressItems.ItemsSource = null;
        }
    }

    private void BindReportEditForm(ReportRow row)
    {
        ReportProjectNumberTextBox.Text = _project?.ProjectNumber ?? "";
        ReportNumberTextBox.Text = row.ReportNumber;
        ReportSubNumberTextBox.Text = row.SunReportNumber;
        ReportServiceCompanyTextBox.Text = row.ServiceCampanyName;
        ReportServiceCompanyTextBox.Tag = row.ServiceCampanyId;
        ReportSubServiceComboBox.EditValue = row.SunServiceTypeId;
        ReportNumTextBox.Text = row.ReportNum.ToString();
        ReportTypeComboBox.EditValue = row.ReportType;
        ReportSignTextBox.Text = row.AccountantLeaderName;
        ReportSignTextBox.Tag = row.AccountantLeader;
        ReportPreventMarkTextBox.Text = row.PreventMark;
        ReportTakenPersonTextBox.Text = row.TakenPerson;
        ReportPickupTypeComboBox.EditValue = row.TakenType;
        ReportTimePicker.EditValue = row.ReportTime;
        ReportBeginTimePicker.EditValue = row.BeginTime;
        ReportEndTimePicker.EditValue = row.EndTime;
    }

    private void ClearReportEditForm()
    {
        ReportProjectNumberTextBox.Text = _project?.ProjectNumber ?? "";
        ReportNumberTextBox.Text = "";
        ReportSubNumberTextBox.Text = "";
        ReportServiceCompanyTextBox.Text = "";
        ReportServiceCompanyTextBox.Tag = null;
        ReportSubServiceComboBox.EditValue = null;
        ReportNumTextBox.Text = "";
        ReportTypeComboBox.EditValue = null;
        ReportSignTextBox.Text = "";
        ReportSignTextBox.Tag = null;
        ReportPreventMarkTextBox.Text = "";
        ReportTakenPersonTextBox.Text = "";
        ReportPickupTypeComboBox.EditValue = null;
        ReportTimePicker.EditValue = null;
        ReportBeginTimePicker.EditValue = null;
        ReportEndTimePicker.EditValue = null;
        _selectedReport = null;
    }

    private void AddReportBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_project?.ProjectId == 0)
        {
            MessageBox.Show("请先保存项目基本信息后再添加报告。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            // 走共享服务：新报告默认 Status=90（未启动）+ TransationGuid，与老系统一致
            var newReport = ReportInfoService.Create(_db, _project.ProjectId, Session.CurrentUser?.UserId);
            _newlyCreatedReportId = newReport.ReportId;
            LoadReports();

            var newRow = _reports.FirstOrDefault(r => r.ReportId == newReport.ReportId);
            if (newRow != null)
            {
                _selectedReport = newRow;
                BindReportEditForm(newRow);
                var index = _reports.IndexOf(newRow);
                if (index >= 0)
                    ReportGridView.FocusedRowHandle = index;   // 无分组/过滤时行句柄=列表索引
            }
            else
            {
                ClearReportEditForm();
            }

            EnterReportEditMode();
            MessageBox.Show("报告已添加，请填写后点击“保存报告”。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"添加报告失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DeleteReportBtn_Click(object sender, RoutedEventArgs e)
    {
        var row = ReportGrid.GetFocusedRow() as ReportRow;
        if (row == null)
        {
            MessageBox.Show("请选择要删除的报告。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // 匹配老系统 HasSignReport：存在修改记录的报告不能删除
        if (ReportInfoService.HasSignRecords(_db, row.ReportId))
        {
            MessageBox.Show("报告中有修改记录，不能被删除。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var result = MessageBox.Show("确认删除该报告？", "确认删除",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        try
        {
            var deleted = ReportInfoService.Delete(_db, row.ReportId);
            // 只清掉被删掉的那条新增报告；删的是别的行不能影响待回滚的新增记录。
            if (_newlyCreatedReportId == row.ReportId)
                _newlyCreatedReportId = null;
            if (deleted)
            {
                _reports.Remove(row);
                LoadReports();
                SetReportFormEnabled(_isEditing || _isEditingReport);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"删除报告失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SelectReportServiceBtn_Click(object sender, RoutedEventArgs e)
    {
        var items = _customers.Select(c => new SelectionItem(c.CustId.ToString(), c.Name)).ToList();
        var preId = ReportServiceCompanyTextBox.Tag as int?;
        var win = new SelectionWindow("选择服务单位", items, preId?.ToString());
        win.Owner = this;
        if (win.ShowDialog() == true && win.SelectedItem != null)
        {
            if (int.TryParse(win.SelectedItem.Id, out var custId))
            {
                ReportServiceCompanyTextBox.Text = win.SelectedItem.Name;
                ReportServiceCompanyTextBox.Tag = custId;
            }
        }
    }

    private void SelectReportSignBtn_Click(object sender, RoutedEventArgs e)
    {
        // 支持多选签字人（匹配老系统 MultiSelectWindow + UserByOrganization）
        var existingIds = (ReportSignTextBox.Tag as string ?? "")
            .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => int.TryParse(s.Trim(), out var id) ? id : (int?)null)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .ToHashSet();

        var win = new DXWindow
        {
            Title = "选择签字人（可多选）",
            Width = 400,
            Height = 500,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this
        };

        var grid = new System.Windows.Controls.Grid { Margin = new Thickness(10) };
        grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = GridLength.Auto });

        var searchPanel = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
        System.Windows.Controls.Grid.SetRow(searchPanel, 1);
        var searchLabel = new System.Windows.Controls.TextBlock { Text = "搜索: ", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) };
        var searchBox = new System.Windows.Controls.TextBox { Width = 300, Height = 24 };
        searchPanel.Children.Add(searchLabel);
        searchPanel.Children.Add(searchBox);
        grid.Children.Add(searchPanel);

        var listBox = new System.Windows.Controls.ListBox { Margin = new Thickness(0, 5, 0, 5) };
        System.Windows.Controls.Grid.SetRow(listBox, 0);

        var userSelections = _users.Select(u => new UserSelection
        {
            UserId = u.UserId,
            Name = u.Name,
            IsSelected = existingIds.Contains(u.UserId)
        }).ToList();

        listBox.ItemsSource = userSelections;
        listBox.ItemTemplate = CreateUserCheckBoxTemplate();
        grid.Children.Add(listBox);

        searchBox.TextChanged += (s, ev) =>
        {
            var kw = searchBox.Text?.Trim();
            listBox.ItemsSource = string.IsNullOrEmpty(kw)
                ? userSelections
                : userSelections.Where(u => u.Name.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();
        };

        var buttonPanel = new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0)
        };
        System.Windows.Controls.Grid.SetRow(buttonPanel, 2);

        var okBtn = new System.Windows.Controls.Button { Content = "确定", Width = 80, Height = 28, Margin = new Thickness(0, 0, 10, 0) };
        var cancelBtn = new System.Windows.Controls.Button { Content = "取消", Width = 80, Height = 28 };
        buttonPanel.Children.Add(okBtn);
        buttonPanel.Children.Add(cancelBtn);
        grid.Children.Add(buttonPanel);

        win.Content = grid;
        bool? dialogResult = null;

        okBtn.Click += (s, ev) => { dialogResult = true; win.Close(); };
        cancelBtn.Click += (s, ev) => { dialogResult = false; win.Close(); };

        win.ShowDialog();

        if (dialogResult == true)
        {
            var selected = userSelections.Where(u => u.IsSelected).ToList();
            ReportSignTextBox.Tag = selected.Count > 0 ? string.Join(",", selected.Select(u => u.UserId)) : null;
            ReportSignTextBox.Text = selected.Count > 0 ? string.Join(", ", selected.Select(u => u.Name)) : "";
        }
    }

    /// <summary>
    /// 保存报告按钮点击
    /// </summary>
    private async void SaveReportBtn_Click(object sender, RoutedEventArgs e)
    {
        if (await SaveCurrentReportAsync())
            MessageBox.Show("报告保存成功！", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    /// <summary>打开选中报告的文件目录：文件管理只有右列一个入口，这里只做导航。
    /// 子报告按需建目录；主报告若还没有文件夹通知则补建/补发（幂等）。</summary>
    private async void OpenReportFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        var row = ReportGrid.GetFocusedRow() as ReportRow;
        if (row == null || row.ReportId == 0)
        {
            MessageBox.Show("请先保存报告后再打开文件夹。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            var report = _db.ProjReportInfos.Find(row.ReportId);
            if (report == null) return;
            await new ReportFolderService().EnsureReportFolderAsync(report, notifyIfMain: true);
            await RightColumn.OpenFileFolderAsync(ReportFolderNaming.ReportFolder(report));
        }
        catch (Exception ex)
        {
            MessageBox.Show($"打开报告文件夹失败：{ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// 报告Grid双击打开修改历史窗口（匹配老系统 HistoryRecordButton_Click）
    /// </summary>
    private void ReportGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) =>
        OpenReportHistory(ReportGrid.GetFocusedRow() as ReportRow);

    private void ReportHistoryBtn_Click(object sender, RoutedEventArgs e) =>
        OpenReportHistory(ReportGrid.GetFocusedRow() as ReportRow);

    /// <summary>打开报告修改历史列表窗口；修改记录里的“打开修改文件夹”交回本窗口右列导航。</summary>
    private void OpenReportHistory(ReportRow? row)
    {
        if (row == null || row.ReportId == 0)
        {
            MessageBox.Show("请先保存报告后再查看修改历史。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // 无修改权限：仍可查看修改历史，但窗口内新增/编辑/删除/流程按钮隐藏
        var historyWin = new ReportHistoryWindow(row.ReportId, OpenFileFolderFromHistory,
            readOnly: !CanModifyReport)
        {
            Owner = this
        };
        historyWin.ShowDialog();
        // 刷新报告列表以更新修改次数
        LoadReports();
    }

    /// <summary>修改历史窗口请求打开修改文件夹：切到右列文件管理并下钻。</summary>
    private async void OpenFileFolderFromHistory(string relativePath)
    {
        try { await RightColumn.OpenFileFolderAsync(relativePath); }
        catch (Exception ex)
        {
            MessageBox.Show($"打开修改文件夹失败：{ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// 保存当前报告编辑内容到数据库；返回是否真的保存成功。
    /// 主报告（子编号含“主报告”）保存后确保文件目录存在并补一条群聊通知（幂等）。
    /// </summary>
    private async Task<bool> SaveCurrentReportAsync()
    {
        if (_selectedReport == null)
        {
            MessageBox.Show("请先选择要保存的报告。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }
        // 只有新增权限的用户只能保存本次刚添加的那条，不能改历史报告
        if (!CanModifyReport && !IsNewlyCreatedReportSelected)
        {
            MessageBox.Show("没有修改报告的权限。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        var reportNumText = ReportNumTextBox.Text?.Trim() ?? "";
        int? reportNum = null;
        if (reportNumText.Length > 0)
        {
            if (!int.TryParse(reportNumText, out var parsedNum) || parsedNum < 0)
            {
                MessageBox.Show("报告份数必须是非负整数。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            reportNum = parsedNum;
        }

        try
        {
            var report = _db.ProjReportInfos.Find(_selectedReport.ReportId);
            if (report == null) return false;

            ReportInfoService.Save(_db, report, new ReportInfoInput
            {
                ServiceCompanyId = ReportServiceCompanyTextBox.Tag as int?,
                SunReportNumber = ReportSubNumberTextBox.Text,
                SunServiceTypeId = ReportSubServiceComboBox.EditValue as int?,
                ReportNum = reportNum,
                ReportType = ReportTypeComboBox.EditValue as short?,
                AccountantLeader = ReportSignTextBox.Tag as string,
                PreventMark = ReportPreventMarkTextBox.Text,
                TakenPerson = ReportTakenPersonTextBox.Text,
                TakenType = ReportPickupTypeComboBox.EditValue as short?,
                ReportTime = ReportTimePicker.EditValue as DateTime?,
                BeginTime = ReportBeginTimePicker.EditValue as DateTime?,
                EndTime = ReportEndTimePicker.EditValue as DateTime?
            });
            LoadReports();
            // 刚新增的记录保存后即变成历史记录：只有新增权限的用户不能再改
            _newlyCreatedReportId = null;
            SetReportFormEnabled(_isEditing || _isEditingReport);

            if (ReportRules.IsMainReport(report.SunReportNumber))
            {
                try
                {
                    await new ReportFolderService().EnsureReportFolderAsync(report, notifyIfMain: true);
                    _ = RightColumn.FilePanel.RefreshAsync();
                }
                catch (Exception folderEx)
                {
                    // 业务保存已成功；文件夹/通知是附属动作，失败不回滚，可下次保存重试。
                    MessageBox.Show(
                        $"报告已保存，但主报告文件夹/群聊通知创建失败：{folderEx.Message}\n\n可在文件管理中手动打开或稍后重试。",
                        "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"保存报告失败：{ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    #endregion

    #region 关联项目
    private void LoadRelatedProjects()
    {
        if (_project?.ProjectId == 0) return;

        try
        {
            // 加载同一合同下的关联项目（匹配老系统 GetRelativeProjectsByCondition）
            var related = _db.ProjBaseInfos
                .Where(p => p.ContractId == _project.ContractId && p.ProjectId != _project.ProjectId)
                .OrderByDescending(p => p.CreateTime)
                .ToList();

            var displayList = related.Select(p => new ProjectListRow
            {
                ProjectId = p.ProjectId,
                ProjectNumber = p.ProjectNumber ?? "",
                Name = p.Name ?? "",
                Status = p.Status,
                StatusText = GetStatusText(p.Status),
                SalesUserName = ResolveUserName(p.SalesUserId),
                ServiceTypeName = ResolveServiceTypeName(p.ServiceTypeId),
                BeginTime = p.BeginTime,
                PmUserName = ResolveUserName(p.PmuserId),
                AssistantUserName = p.AssistantUserName ?? ResolveUserNames(p.AssistantUserIds),
                Model = p
            }).ToList();

            RelatedProjectGrid.ItemsSource = displayList;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"加载关联项目失败: {ex.Message}");
        }
    }

    /// <summary>
    /// 关联项目双击打开项目详情窗口（匹配老系统 ProjectHyperLink_Click）
    /// </summary>
    private void RelatedProjectGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        OpenRelatedProjectDetail();
    }

    private void RelatedProjectView_RowDoubleClick(object sender, DevExpress.Xpf.Grid.RowDoubleClickEventArgs e)
    {
        OpenRelatedProjectDetail();
    }

    private void OpenRelatedProjectDetail()
    {
        var row = RelatedProjectGrid.GetFocusedRow() as ProjectListRow;
        if (row?.Model == null) return;

        // 与列表页同一入口：这边也是同一段慢加载，走同一个等待界面。
        ProjectWindowLauncher.Open(this, row.Model);
        // 刷新关联项目列表
        LoadRelatedProjects();
    }

    private string GetStatusText(short status)
    {
        var dict = _statusList.FirstOrDefault(d => d.ProjectDictionaryId == status);
        return dict?.Name ?? status.ToString();
    }

    private string ResolveServiceTypeName(int serviceTypeId)
    {
        var svc = _serviceTypes.FirstOrDefault(s => s.FileDictionaryId == serviceTypeId);
        return svc?.Name ?? "";
    }
    #endregion

    #region 流程进度（匹配老系统 ProjectFlowControl）

    /// <summary>折叠并清空项目信息摘要栏与流程进度条。
    ///
    /// 摘要栏（编号/名称/状态）只有 <see cref="LoadFlowProgress"/> 会写，进度条也只有它会填；
    /// 所以「没有当前项目」这个前置条件在两处都要成立——`LoadFlowProgress` 的无项目分支
    /// 与「点新增」的 <see cref="ResetProjectContext"/>。收在一处，免得两边的折叠逻辑各写一份
    /// 而漏掉其中几个控件（摘要栏藏在进度条上方，最容易只顾着一个）。</summary>
    private void ClearProjectSummary()
    {
        ProjectInfoBar.Visibility = Visibility.Collapsed;
        ProjectNumberText.Text = "";
        ProjectNameText.Text = "";
        ProjectStatusText.Text = "";

        FlowProgressBorder.Visibility = Visibility.Collapsed;
        FlowProgressItems.ItemsSource = null;
    }

    /// <summary>
    /// 加载项目流程进度节点，匹配老系统 ProjectFlowControl.GetFlowListByTransationGUID
    /// </summary>
    private void LoadFlowProgress()
    {
        if (_project?.ProjectId == 0 || string.IsNullOrEmpty(_project?.TransationGuid))
        {
            ClearProjectSummary();
            return;
        }

        try
        {
            // 更新项目信息摘要栏
            ProjectNumberText.Text = _project.ProjectNumber ?? "";
            ProjectNameText.Text = _project.Name ?? "";
            ProjectStatusText.Text = GetStatusText(_project.Status);
            ProjectInfoBar.Visibility = Visibility.Visible;

            // 查询流程处理记录。必须走 AsNoTracking：FlowWindow 用另一个 DbContext
            // 推进流程后，跟踪查询会返回本窗口内存里的旧行，进度条不刷新（见 FlowHistoryService）。
            var flowTransations = FlowHistoryService.Load(_db, _project.TransationGuid);

            if (flowTransations.Count == 0)
            {
                FlowProgressBorder.Visibility = Visibility.Collapsed;
                return;
            }

            // 取流程模板的全部节点：未开始的节点在 Flow_DealTransation 里没有记录，
            // 只查历史的话永远显示不出来。补上模板才能显示成一整条流程。
            var flowId = flowTransations.First().FlowId;
            var templateNodes = flowId == null
                ? new List<FlowNode>()
                : _db.FlowNodes.Where(n => n.FlowId == flowId.Value).ToList();

            var nodeItems = FlowProgressBuilder.Build(flowTransations, templateNodes);

            FlowProgressItems.ItemsSource = nodeItems;
            FlowProgressBorder.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"加载流程进度失败: {ex.Message}");
            FlowProgressBorder.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>
    /// 加载流程明细Tab的数据（匹配老系统 FlowDetailInfoControl.InitializeData）
    /// </summary>
    private void LoadFlowDetails()
    {
        if (_project?.ProjectId == 0 || string.IsNullOrEmpty(_project?.TransationGuid))
        {
            FlowNameText.Text = "";
            FlowNodeNameText.Text = "";
            FlowDealUserText.Text = "";
            FlowDetailGrid.ItemsSource = null;
            return;
        }

        try
        {
            // 查询流程处理记录（含审批意见）。同 LoadFlowProgress：避免跟踪器里的旧行。
            var flowTransations = FlowHistoryService.Load(_db, _project.TransationGuid);

            if (flowTransations.Count == 0)
            {
                FlowNameText.Text = "无流程记录";
                FlowNodeNameText.Text = "";
                FlowDealUserText.Text = "";
                FlowDetailGrid.ItemsSource = null;
                return;
            }

            var flowDetailItems = new List<FlowDetailItem>();
            foreach (var trans in flowTransations)
            {
                var nodeName = trans.Node?.NodeName
                    ?? _db.FlowNodes.Where(n => n.NodeId == trans.NodeId)
                        .Select(n => n.NodeName).FirstOrDefault()
                    ?? $"节点{trans.NodeId}";

                var flowName = trans.Flow?.FlowName
                    ?? _db.FlowBaseInfos.Where(f => f.FlowId == trans.FlowId)
                        .Select(f => f.FlowName).FirstOrDefault()
                    ?? "";

                // 获取处理意见
                var opinions = _db.FlowOpinions
                    .Where(o => o.TransationId == trans.TransationId)
                    .ToList();
                var opinionText = string.Join("; ", opinions.Select(o => o.Opinion));

                var dealUser = trans.DealUser ?? "";
                // 解析处理人ID为名称
                if (!string.IsNullOrEmpty(dealUser))
                {
                    var userIds = dealUser.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    var userNames = userIds.Select(uid =>
                    {
                        if (int.TryParse(uid.Trim(), out var uId))
                        {
                            var user = _users.FirstOrDefault(u => u.UserId == uId);
                            return user?.Name ?? uid;
                        }
                        return uid;
                    });
                    dealUser = string.Join(", ", userNames);
                }

                flowDetailItems.Add(new FlowDetailItem
                {
                    NodeName = nodeName,
                    DealUser = dealUser,
                    CompleteTime = trans.CompleteTime,
                    Opinion = opinionText,
                    IsCurrentDeal = trans.IsCurrentDeal == true,
                    FlowName = flowName,
                    ToDoUser = trans.ToDoUser ?? ""
                });
            }

            // 设置当前流程状态栏
            var currentTrans = flowTransations.FirstOrDefault(t => t.IsCurrentDeal == true);
            if (currentTrans != null)
            {
                FlowNameText.Text = flowDetailItems.First(d => d.IsCurrentDeal).FlowName;
                FlowNodeNameText.Text = flowDetailItems.First(d => d.IsCurrentDeal).NodeName;

                var todoUser = currentTrans.ToDoUser ?? "";
                if (!string.IsNullOrEmpty(todoUser))
                {
                    var userIds = todoUser.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    var userNames = userIds.Select(uid =>
                    {
                        if (int.TryParse(uid.Trim(), out var uId))
                        {
                            var user = _users.FirstOrDefault(u => u.UserId == uId);
                            return user?.Name ?? uid;
                        }
                        return uid;
                    });
                    FlowDealUserText.Text = string.Join(", ", userNames);
                }
                else
                {
                    FlowDealUserText.Text = "";
                }
            }
            else if (flowDetailItems.Count > 0)
            {
                // 没有当前处理节点，说明流程已结束
                FlowNameText.Text = flowDetailItems[0].FlowName;
                FlowNodeNameText.Text = "流程已结束";
                FlowDealUserText.Text = "";
            }

            FlowDetailGrid.ItemsSource = flowDetailItems;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"加载流程明细失败: {ex.Message}");
        }
    }
    #endregion

    #region 流程控制与工具栏权限（匹配老系统 SetCurrentUserControl / StartProject / SetFlowProject）

    /// <summary>
    /// 匹配老系统 ProjectInfoWindow.SetCurrentUserControl：
    /// 根据流程当前处理人和项目状态，动态控制 Start/Goto/BBS 按钮的可见性
    /// 以及基本信息/报告信息的文件管理权限
    /// </summary>
    private void SetCurrentUserControl()
    {
        if (_project?.ProjectId == 0 || string.IsNullOrEmpty(_project?.TransationGuid))
            return;

        try
        {
            // 查询当前流程处理记录（AsNoTracking：流转后要读到最新待处理人）
            var currentTrans = FlowHistoryService.LoadCurrent(_db, _project.TransationGuid);

            var currentUser = Session.CurrentUser;
            var currentUserIdStr = currentUser?.UserId.ToString() ?? "";
            var dealUserIds = currentTrans?.ToDoUser ?? "";

            // 匹配老系统：未启动状态 + 当前用户是项目创建人 → 显示启动按钮
            var notStartValue = DataConfigModel.Instance.ProjectStatus
                .GetValueOrDefault("NotStart")?.DatabaseValue;
            if (_project.Status == notStartValue
                && _project.CreateUserId == currentUser?.UserId)
            {
                StartButton.Visibility = Visibility.Visible;
                StartButton.IsEnabled = true;
            }

            // 匹配老系统：当前用户是待处理人 或 有项目修改特权 → 显示流转按钮
            var dealUserContainsCurrent = !string.IsNullOrEmpty(currentUserIdStr)
                && !string.IsNullOrEmpty(dealUserIds)
                && ("," + dealUserIds + ",").Contains("," + currentUserIdStr + ",");

            if (dealUserContainsCurrent || IsProjectChangeUser)
            {
                GotoButton.Visibility = Visibility.Visible;
                GotoButton.IsEnabled = true;
            }

            // 流程状态影响文件面板权限（spec 2026-09-16 §4：状态锁定 + 特权用户绕过）
            RightColumn.FilePanel.RefreshPermissions();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"SetCurrentUserControl 失败: {ex.Message}");
        }
    }

    /// <summary>
    /// 匹配老系统 BasicInfoControl.StartProject()：
    /// 启动项目流程，将项目从"未启动"状态推进到流程中
    /// </summary>
    private void StartProject()
    {
        if (_project == null || _project.ProjectId == 0)
        {
            MessageBox.Show("请先保存项目基本信息。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (string.IsNullOrEmpty(_project.TransationGuid))
        {
            _project.TransationGuid = Guid.NewGuid().ToString().ToUpper();
            // 更新数据库
            try
            {
                var existing = _db.ProjBaseInfos.Find(_project.ProjectId);
                if (existing != null)
                {
                    existing.TransationGuid = _project.TransationGuid;
                    _db.SaveChanges();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"生成流程标识失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
        }

        // 匹配老系统：检查报告信息完整性
        var reports = _db.ProjReportInfos
            .Where(r => r.ProjectId == _project.ProjectId)
            .ToList();

        if (reports.Count == 0)
        {
            var result = MessageBox.Show(
                "该项目尚未添加任何报告信息。\n\n是否仍要启动项目流程？\n（建议先添加报告信息后再启动）",
                "确认启动", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes)
                return;
        }

        // 匹配老系统：打开 FlowWindow 启动流程
        var flowModuleId = ResolveProjectModuleCode() + "001";
        var flowWin = new FlowWindow(flowModuleId, isStart: true,
            _project.TransationGuid, _project.ServiceTypeId);
        flowWin.Owner = this;
        flowWin.Closed += FlowWin_Closed;
        flowWin.ShowDialog();
    }

    /// <summary>
    /// 匹配老系统 BasicInfoControl.SetFlowProject()：
    /// 验证报告信息完整性后推进流程到下一节点
    /// </summary>
    private void SetFlowProject()
    {
        if (_project == null || _project.ProjectId == 0)
            return;

        try
        {
            var reports = _db.ProjReportInfos
                .Where(r => r.ProjectId == _project.ProjectId)
                .ToList();
            var status = _project.Status;
            var ps = DataConfigModel.Instance.ProjectStatus;

            // 判断是否为分配节点（匹配老系统 isAssignNode 判断）。
            // LoadCurrent 带 Include(Node)，AsNoTracking 下导航属性才有值。
            var currentTrans = FlowHistoryService.LoadCurrent(_db, _project.TransationGuid);
            var isAssignNode = currentTrans?.Node?.NodeName?.Contains("分配") == true;

            // 匹配老系统：进行中 + 分配节点 → 验证报告服务单位/服务子类/报告形式
            var processStatus = ps.GetValueOrDefault("Process")?.DatabaseValue;
            if (status == processStatus && isAssignNode)
            {
                foreach (var r in reports)
                {
                    if (r.ServiceCampanyId == null
                        || r.SunServiceTypeId == null
                        || r.ReportType == null)
                    {
                        MessageBox.Show(
                            $"报告【{r.SunReportNumber}】的服务单位、服务子类或报告形式不完整。\n\n" +
                            "在流转到分配节点前，请完善所有报告的基本信息。",
                            "验证失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                }
            }

            // 匹配老系统：完成状态 → 验证领取人/领取方式/防伪编号
            var completeStatus = ps.GetValueOrDefault("Complete")?.DatabaseValue;
            if (status == completeStatus)
            {
                foreach (var r in reports)
                {
                    if (string.IsNullOrEmpty(r.TakenPerson)
                        || r.TakenType == null
                        || string.IsNullOrEmpty(r.PreventMark))
                    {
                        MessageBox.Show(
                            $"报告【{r.SunReportNumber}】的领取人、领取方式或防伪编号不完整。\n\n" +
                            "在项目完成前，请完善所有报告的领取信息。",
                            "验证失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                }
            }

            // 匹配老系统：审核状态 → 验证服务单位/服务子类/报告形式/签字人
            var verifyStatus = ps.GetValueOrDefault("Verify")?.DatabaseValue;
            if (status == verifyStatus)
            {
                foreach (var r in reports)
                {
                    if (r.ServiceCampanyId == null
                        || r.SunServiceTypeId == null
                        || r.ReportType == null
                        || string.IsNullOrEmpty(r.AccountantLeader))
                    {
                        MessageBox.Show(
                            $"报告【{r.SunReportNumber}】的服务单位、服务子类、报告形式或签字人不完整。\n\n" +
                            "在审核前，请完善所有报告的基本信息。",
                            "验证失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                }
            }

            // 匹配老系统：验证通过后打开 FlowWindow 推进流程
            var flowModuleId = ResolveProjectModuleCode() + "001";
            var flowWin = new FlowWindow(flowModuleId, isStart: false,
                _project.TransationGuid, _project.ServiceTypeId);
            flowWin.Owner = this;
            flowWin.Closed += FlowWin_Closed;
            flowWin.ShowDialog();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"流转验证失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// 匹配老系统 FlowWin_Unloaded：FlowWindow 关闭后的处理
    /// </summary>
    private void FlowWin_Closed(object? sender, EventArgs e)
    {
        if (sender is not FlowWindow fw) return;

        if (fw.IsSuccessStart)
        {
            // 启动成功：隐藏启动按钮，刷新项目信息
            StartButton.Visibility = Visibility.Collapsed;
            RefreshProjectFromDb();
            LoadFlowProgress();
            LoadFlowDetails();
            EnableOtherTabs();
            SetToolbarState();
            SetCurrentUserControl();
        }
        else if (fw.IsSuccessGoto)
        {
            // 流转成功：隐藏流转按钮，刷新项目信息
            GotoButton.Visibility = Visibility.Collapsed;
            RefreshProjectFromDb();
            LoadFlowProgress();
            LoadFlowDetails();
            SetToolbarState();
            SetCurrentUserControl();
        }
        else if (fw.IsSuccessBack)
        {
            // 退回成功
            GotoButton.Visibility = Visibility.Collapsed;
            RefreshProjectFromDb();
            LoadFlowProgress();
            LoadFlowDetails();
            SetToolbarState();
            SetCurrentUserControl();
        }
    }

    /// <summary>
    /// 从数据库刷新项目数据（匹配老系统 RefreshData / SetProjectInfoByTransationGUID）
    /// </summary>
    private void RefreshProjectFromDb()
    {
        if (_project?.ProjectId > 0)
        {
            // 编号由 ProjectNumberService 的独立 DbContext 写入；用跟踪查询的 Find 会被
            // EF 身份解析返回本窗口持有的旧实例，项目编号/状态和合同编号都刷不出来。
            var fresh = _db.ProjBaseInfos.AsNoTracking()
                .FirstOrDefault(p => p.ProjectId == _project.ProjectId);
            if (fresh != null)
            {
                _project = fresh;
                // 流程生成合同编号后，合同缓存里的 ContractNumber 仍是旧值，必须重载才能刷新合同行。
                _contracts = _db.ContractBaseInfos.AsNoTracking().OrderBy(c => c.Name).ToList();
                BindForm();
                LoadReports();
                LoadRelatedProjects();
                RightColumn.FilePanel.RefreshPermissions();
                _ = RightColumn.FilePanel.RefreshAsync();
            }
        }
    }

    #endregion

}

#region 辅助模型类
public class NameItem
{
    public string Name { get; set; } = "";
}

public class ReportRow
{
    public int ReportId { get; set; }
    public string SunReportNumber { get; set; } = "";
    public string ReportNumber { get; set; } = "";
    /// <summary>报告自身流程状态：历史数据/未启动/“状态 · 节点”/已结束。</summary>
    public string ReportFlowText { get; set; } = "";
    /// <summary>每次修改流程的节点与状态汇总。</summary>
    public string ModificationFlowText { get; set; } = "";
    public int? ServiceCampanyId { get; set; }
    public string ServiceCampanyName { get; set; } = "";
    public int? SunServiceTypeId { get; set; }
    public string SunServiceTypeName { get; set; } = "";
    public int ReportNum { get; set; }
    public short? ReportType { get; set; }
    public string ReportTypeName { get; set; } = "";
    public string? AccountantLeader { get; set; }
    public string AccountantLeaderName { get; set; } = "";
    public string PreventMark { get; set; } = "";
    public DateTime? ReportTime { get; set; }
    public DateTime? BeginTime { get; set; }
    public DateTime? EndTime { get; set; }
    public short? TakenType { get; set; }
    public string TakenPerson { get; set; } = "";
    /// <summary>
    /// 修改历史次数文本（匹配老系统 HistoryRecordButton），如 "修改3次"
    /// </summary>
    public string HistoryButtonText { get; set; } = "";
    /// <summary>
    /// 修改历史次数
    /// </summary>
    public int SignReportCount { get; set; }
}

/// <summary>
/// 项目助理多选条目
/// </summary>
public class UserSelection
{
    public int UserId { get; set; }
    public string Name { get; set; } = "";
    public bool IsSelected { get; set; }
}

/// <summary>
/// 流程明细项（匹配老系统 FlowDetailInfoControl 的 spGetOpinionByTransationGUID_Result）
/// </summary>
public class FlowDetailItem
{
    public string NodeName { get; set; } = "";
    public string DealUser { get; set; } = "";
    public DateTime? CompleteTime { get; set; }
    public string Opinion { get; set; } = "";
    public bool IsCurrentDeal { get; set; }
    public string FlowName { get; set; } = "";
    public string ToDoUser { get; set; } = "";
}

#endregion
