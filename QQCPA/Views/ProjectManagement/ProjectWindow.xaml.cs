using DevExpress.Xpf.Bars;
using DevExpress.Xpf.Core;
using DevExpress.Xpf.Editors;
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Helpers;
using QQCPA.Views.CustomerManagement;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;

namespace QQCPA.Views.ProjectManagement;

/// <summary>
/// 项目信息编辑窗口，复刻老系统的ProjectInfoWindow + BasicInfoControl
/// </summary>
public partial class ProjectWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private ProjBaseInfo _project;
    private readonly bool _isNew;
    private bool _isEditing;

    // 查找数据缓存
    private List<SysInstitution> _institutions = new();
    private List<SysFileDictionary> _serviceTypes = new();       // ServiceSystem 服务类型
    private List<SysFileDictionary> _subServiceTypes = new();    // 服务子类（报告用）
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

    #region 权限辅助属性（匹配老系统 WebContext.Current.User 权限体系）

    /// <summary>
    /// 当前用户是否为超级管理员（匹配老系统 WebContext.Current.User.isSupperUser）
    /// </summary>
    private bool IsSuperUser
    {
        get
        {
            if (!Session.IsLoggedIn || Session.CurrentUser?.UserId == null) return false;
            var userRoles = _db.SysUserRoles
                .Where(ur => ur.UserId == Session.CurrentUser.UserId)
                .Select(ur => ur.RoleId)
                .ToList();
            var superRoleIds = DataConfigModel.Instance.SupperRole.Values;
            return userRoles.Any(r => superRoleIds.Contains(r));
        }
    }

    /// <summary>
    /// 当前用户是否拥有项目修改特权（匹配老系统 WebContext.Current.User.isProjectChangeUser）
    /// 超级管理员或拥有 ProjectChangeRoles 中任一角色的用户可绕过状态锁定
    /// </summary>
    private bool IsProjectChangeUser
    {
        get
        {
            if (!Session.IsLoggedIn || Session.CurrentUser?.UserId == null) return false;
            if (IsSuperUser) return true;
            var userRoles = _db.SysUserRoles
                .Where(ur => ur.UserId == Session.CurrentUser.UserId)
                .Select(ur => ur.RoleId)
                .ToList();
            var changeRoleIds = DataConfigModel.Instance.ProjectChangeRoles.Values;
            return userRoles.Any(r => changeRoleIds.Contains(r));
        }
    }

    #endregion

    public ProjectWindow()
    {
        _isNew = true;
        _project = new ProjBaseInfo();
        InitializeComponent();
    }

    public ProjectWindow(ProjBaseInfo project)
    {
        _isNew = false;
        _project = project;
        InitializeComponent();
    }

    #region 窗口加载
    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        LoadLookupData();
        BindForm();
        LoadReports();
        LoadRelatedProjects();
        LoadFileList();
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
    }
    #endregion

    #region 加载基础数据
    private void LoadLookupData()
    {
        try
        {
            _institutions = _db.SysInstitutions.OrderBy(i => i.Sort).ToList();
            _serviceTypes = _db.SysFileDictionaries
                .Where(d => d.FileType == "ServiceSystem")
                .OrderBy(d => d.Sort)
                .ToList();
            _subServiceTypes = _db.SysFileDictionaries
                .Where(d => d.FileType == "Service")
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
            _contracts = _db.ContractBaseInfos.OrderBy(c => c.Name).ToList();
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
            OrganizationComboBox.ItemsSource = _organizations;
            PMComboBox.ItemsSource = _users;
            WorkMethodComboBox.ItemsSource = _workMethods;
            ReportTypeComboBox.ItemsSource = _reportTypes;
            ReportPickupTypeComboBox.ItemsSource = _pickupTypes;
            ReportSubServiceComboBox.ItemsSource = _subServiceTypes;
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

            // 业务人员
            SalesTextBox.Text = ResolveUserName(_project.SalesUserId);

            // 合同 — 先查找合同，然后从合同拉取客户/服务对象/渠道/业务人员
            var contract = _contracts.FirstOrDefault(c => c.ContractId == _project.ContractId);
            if (contract != null)
            {
                var contractDisplay = string.IsNullOrEmpty(contract.ContractNumber)
                    ? contract.Name
                    : $"{contract.Name}({contract.ContractNumber})";
                ContractTextBox.Text = contractDisplay;
                ContractTextBox.Tag = contract.ContractId;

                // 从合同填充客户列表（优先用合同数据，项目数据为兜底）
                if (!string.IsNullOrEmpty(contract.Customers))
                {
                    _project.CustomerIds = contract.Customers;
                }
                // 从合同填充服务对象列表
                if (!string.IsNullOrEmpty(contract.ServiceOrganization))
                {
                    _project.ServiceTargetIds = contract.ServiceOrganization;
                }
                // 从合同填充销售渠道
                if (contract.ChannelId.HasValue && !_project.ChannelId.HasValue)
                {
                    _project.ChannelId = contract.ChannelId;
                }
                // 从合同填充业务人员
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

            // 客户列表（根据 CustomerIds 解析名称并显示）
            BindCustomerList();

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

    private void BindCustomerList()
    {
        if (string.IsNullOrEmpty(_project.CustomerIds))
        {
            CustomerListBox.ItemsSource = null;
            return;
        }

        var names = ResolveCompanyNames(_project.CustomerIds);
        CustomerListBox.ItemsSource = names.Select(n => new NameItem { Name = n }).ToList();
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

        // 项目已启动且用户无特权 → 锁定以下字段（匹配老系统 switch 逻辑）
        // ContractField → 合同选择按钮
        ModifyContractButton.IsEnabled = false;
        // RefField → 文号
        ReferenceComboBox.IsReadOnly = true;
        // InstField → 机构
        InstitutionComboBox.IsReadOnly = true;
        // ServiceField → 服务类型
        ServiceTypeComboBox.IsReadOnly = true;
        // AnnualField → 年度
        AnnualComboBox.IsReadOnly = true;
        // DepartField → 部门
        OrganizationComboBox.IsReadOnly = true;
        // PMField → 项目经理
        PMComboBox.IsReadOnly = true;
        // AsField → 项目助理选择按钮
        SelectAssistantBtn.IsEnabled = false;
        ClearAssistantBtn.IsEnabled = false;
        // WorkTypeField → 工作方式
        WorkMethodComboBox.IsReadOnly = true;
        // OutBeginDateField → 外勤开始日期
        OutBeginDatePicker.IsReadOnly = true;
        // OutEndDateField → 外勤结束日期
        OutEndDatePicker.IsReadOnly = true;
        // WorkEndDateField → 工作结束日期
        WorkEndDatePicker.IsReadOnly = true;
    }

    private void SetReadOnlyMode()
    {
        _isEditing = false;
        SetFormEnabled(false);
    }

    private void SetFormEnabled(bool enabled)
    {
        // 基本信息 - 部分字段始终禁用（匹配老系统：状态通过流程修改，不允许手动编辑）
        StatusComboBox.IsEnabled = false; // 状态通过流程修改，始终灰显禁用
        SalesTextBox.IsReadOnly = true;   // 由合同绑定
        ChannelTextBox.IsReadOnly = true; // 由合同绑定
        ContractTextBox.IsReadOnly = true;

        ReferenceComboBox.IsReadOnly = !enabled;
        InstitutionComboBox.IsReadOnly = !enabled;
        AnnualComboBox.IsReadOnly = !enabled;
        ServiceTypeComboBox.IsReadOnly = !enabled;
        OrganizationComboBox.IsReadOnly = !enabled;
        PMComboBox.IsReadOnly = !enabled;
        WorkMethodComboBox.IsReadOnly = !enabled;
        OutBeginDatePicker.IsReadOnly = !enabled;
        OutEndDatePicker.IsReadOnly = !enabled;
        WorkEndDatePicker.IsReadOnly = !enabled;

        // 按钮可见性
        ModifyContractButton.IsEnabled = enabled;
        ViewContractButton.IsEnabled = true;
        SelectAssistantBtn.IsEnabled = enabled;

        // 报告编辑
        AddReportBtn.IsEnabled = enabled;
        DeleteReportBtn.IsEnabled = enabled;
        SaveReportBtn.IsEnabled = enabled;
        SelectReportServiceBtn.IsEnabled = enabled;
        SelectReportSignBtn.IsEnabled = enabled;
        ReportSubServiceComboBox.IsReadOnly = !enabled;
        ReportTypeComboBox.IsReadOnly = !enabled;
        ReportPickupTypeComboBox.IsReadOnly = !enabled;
        ReportSubNumberTextBox.IsReadOnly = !enabled;
        ReportNumTextBox.IsReadOnly = !enabled;
        ReportPreventMarkTextBox.IsReadOnly = !enabled;
        ReportTakenPersonTextBox.IsReadOnly = !enabled;
        ReportTimePicker.IsReadOnly = !enabled;
        ReportBeginTimePicker.IsReadOnly = !enabled;
        ReportEndTimePicker.IsReadOnly = !enabled;
        ReportServiceCompanyTextBox.IsReadOnly = true;
        ReportSignTextBox.IsReadOnly = true;
        UploadReportFileBtn.IsEnabled = enabled;
        DownloadReportFileBtn.IsEnabled = enabled;
        DeleteReportFileBtn.IsEnabled = enabled;
    }

    private void DisableOtherTabs()
    {
        // 新建时禁用报告信息、关联项目、流程明细 Tab
        foreach (var item in ProjectTabControl.Items)
        {
            if (item is DXTabItem tabItem && tabItem.Header?.ToString() != "基本信息")
                tabItem.IsEnabled = false;
        }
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

            var moduleCode = Session.CurrentModuleId + CurrentSubModuleId;
            // 无模块权限记录 → 禁止编辑（匹配老系统 GetModulePermission 返回空数组的行为）
            if (!Session.RolePermissions.ContainsKey(moduleCode)) return false;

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

            return Session.CanModify(moduleCode);
        }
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

            var moduleCode = Session.CurrentModuleId + CurrentSubModuleId;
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
            CancelButton.IsEnabled = false;
            // 只读模式下由 SetCurrentUserControl 控制流程按钮可见性
        }
    }

    /// <summary>
    /// 按模块权限控制工具栏按钮可见性（匹配老系统 SetToolbarPermission）
    /// 老系统逻辑：超管全可见 → 按模块权限控制 → 基本信息Tab隐藏新增
    /// </summary>
    private void SetToolbarPermission()
    {
        // 未登录 → 全部显示
        if (!Session.IsLoggedIn) return;

        var moduleCode = Session.CurrentModuleId + CurrentSubModuleId;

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

        // 基本信息Tab禁用"新增"（匹配老系统逻辑：
        // 基本信息Tab属于已有项目详情页，不允许在此Tab内新建）
        if (CurrentSubModuleId == "001" && !_isNew)
        {
            CreateButton.Visibility = Visibility.Collapsed;
        }

        // Refresh和Cancel始终可见
        RefreshButton.Visibility = Visibility.Visible;
        CancelButton.Visibility = Visibility.Visible;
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
        // 新建项目
        _project = new ProjBaseInfo
        {
            CreateTime = DateTime.Now,
            BeginTime = DateTime.Now,
            Status = 0 // 未启动
        };
        ClearForm();
        BindForm();
        CreateDateEdit.EditValue = _project.CreateTime;
        EnterEditMode();
        DisableOtherTabs();
        UpdateTitle();
        SetToolbarState();
        _reports.Clear();
        ReportGrid.ItemsSource = null;
    }

    private void BtnModify_Click(object sender, RoutedEventArgs e)
    {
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

        try
        {
            var project = _db.ProjBaseInfos.Find(_project.ProjectId);
            if (project != null)
            {
                _db.ProjBaseInfos.Remove(project);
                _db.SaveChanges();
                DialogResult = true;
                Close();
            }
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
            var fresh = _db.ProjBaseInfos.Find(_project.ProjectId);
            if (fresh != null)
            {
                _project = fresh;
                BindForm();
                LoadReports();
                LoadRelatedProjects();
                LoadFlowProgress();
                LoadFlowDetails();
                LoadFileList();
            }
        }
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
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
            LoadReports();
            ClearReportEditForm();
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
    private void SaveProject()
    {
        if (_project == null) return;

        try
        {
            // 从表单读取值
            _project.ReferenceId = (short?)(ReferenceComboBox.EditValue as short?) ?? _project.ReferenceId;
            _project.InstitutionId = (byte?)(InstitutionComboBox.EditValue as byte?) ?? _project.InstitutionId;
            _project.Annual = AnnualComboBox.EditValue as string ?? _project.Annual;
            _project.ServiceTypeId = (int?)(ServiceTypeComboBox.EditValue as int?) ?? _project.ServiceTypeId;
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

            if (_isNew || _project.ProjectId == 0)
            {
                // 新增
                _project.TransationGuid = Guid.NewGuid().ToString().ToUpper();
                _project.CreateTime = DateTime.Now;
                _project.BeginTime = DateTime.Now;
                _project.Status = 0;
                _db.ProjBaseInfos.Add(_project);
            }
            else
            {
                // 修改
                var existing = _db.ProjBaseInfos.Find(_project.ProjectId);
                if (existing != null)
                {
                    existing.ReferenceId = _project.ReferenceId;
                    existing.InstitutionId = _project.InstitutionId;
                    existing.Annual = _project.Annual;
                    existing.ServiceTypeId = _project.ServiceTypeId;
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
            }

            _db.SaveChanges();

            _isEditing = false;
            SetReadOnlyMode();
            EnableOtherTabs();
            SetToolbarState();
            UpdateTitle();

            MessageBox.Show("保存成功！", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"保存失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BuildCustomerIds()
    {
        // 客户IDs保持不变（由合同选择时设置）
        if (string.IsNullOrEmpty(_project.CustomerIds) && ContractTextBox.Tag is int contractId)
        {
            var contract = _contracts.FirstOrDefault(c => c.ContractId == contractId);
            if (contract?.Customers != null)
                _project.CustomerIds = contract.Customers;
        }
    }

    private void BuildServiceTargetIds()
    {
        // 服务对象IDs保持不变（由合同选择时设置）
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
        CustomerListBox.ItemsSource = null;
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

    #region 合同选择
    private void ModifyContractButton_Click(object sender, RoutedEventArgs e)
    {
        SelectContract();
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
                // 刷新合同数据
                _contracts = _db.ContractBaseInfos.OrderBy(c => c.Name).ToList();
                BindForm();
            }
        }
    }

    private void SelectContract()
    {
        var items = _contracts.Select(c =>
        {
            var display = string.IsNullOrEmpty(c.ContractNumber)
                ? c.Name
                : $"{c.Name}({c.ContractNumber})";
            return new SelectionItem(c.ContractId.ToString(), display);
        }).ToList();

        var preSelected = ContractTextBox.Tag is int cid ? cid.ToString() : null;
        var win = new SelectionWindow("选择合同", items, preSelected);
        win.Owner = this;
        if (win.ShowDialog() == true && win.SelectedItem != null)
        {
            if (int.TryParse(win.SelectedItem.Id, out var selectedContractId))
            {
                var contract = _contracts.FirstOrDefault(c => c.ContractId == selectedContractId);
                if (contract != null)
                {
                    // 更新合同显示
                    var display = string.IsNullOrEmpty(contract.ContractNumber)
                        ? contract.Name
                        : $"{contract.Name}({contract.ContractNumber})";
                    ContractTextBox.Text = display;
                    ContractTextBox.Tag = contract.ContractId;
                    _project.ContractId = contract.ContractId;

                    // 加载客户列表
                    if (!string.IsNullOrEmpty(contract.Customers))
                    {
                        _project.CustomerIds = contract.Customers;
                        BindCustomerList();
                    }

                    // 加载服务对象列表
                    if (!string.IsNullOrEmpty(contract.ServiceOrganization))
                    {
                        _project.ServiceTargetIds = contract.ServiceOrganization;
                        BindServiceTargetList();
                    }

                    // 更新渠道
                    if (contract.ChannelId.HasValue)
                    {
                        _project.ChannelId = contract.ChannelId;
                        var ch = _channels.FirstOrDefault(c => c.ChannelId == contract.ChannelId.Value);
                        ChannelTextBox.Text = ch?.Name ?? contract.ChannelId.ToString();
                    }

                    // 更新业务人员
                    if (!string.IsNullOrEmpty(contract.SalesUserId)
                        && int.TryParse(contract.SalesUserId, out var salesUid))
                    {
                        _project.SalesUserId = salesUid;
                        SalesTextBox.Text = ResolveUserName(salesUid);
                    }
                }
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

    #region 客户/服务对象双击查看
    private void CustomerListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        var listBox = sender as ListBoxEdit;
        if (listBox?.SelectedItem is not NameItem nameItem) return;

        // 根据名称查找客户ID
        var cust = _customers.FirstOrDefault(c => c.Name == nameItem.Name);
        if (cust == null) return;

        using var db = new SageLightDbContext();
        var entity = db.CustOrganizations.Find(cust.CustId);
        if (entity != null)
        {
            var window = new CustomerWindow(entity);
            window.Owner = this;
            window.ShowDialog();
            // 刷新客户数据
            _customers = _db.CustOrganizations.OrderBy(c => c.Name).ToList();
        }
    }
    #endregion

    #region Tab切换事件
    private void ProjectTabControl_SelectionChanged(object sender, DevExpress.Xpf.Core.TabControlSelectionChangedEventArgs e)
    {
        if (ProjectTabControl.SelectedItem is DXTabItem selectedTab)
        {
            var header = selectedTab.Header?.ToString();
            System.Diagnostics.Debug.WriteLine($"切换到Tab: {header}");

            // 切换到报告信息Tab时，过滤服务子类（匹配老系统 ReportDataForm_ContentLoaded）
            if (header == "报告信息")
            {
                FilterReportSubServices();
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

            // 更新工具栏权限
            SetToolbarState();
        }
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

        try
        {
            var reports = _db.ProjReportInfos
                .Where(r => r.ProjectId == _project.ProjectId)
                .ToList();

            _reports.Clear();
            foreach (var r in reports)
            {
                // 查询报告修改历史次数（匹配老系统 HistoryRecordButton_Loaded）
                var signCount = _db.ProjSignReports.Count(s => s.ReportId == r.ReportId);

                _reports.Add(new ReportRow
                {
                    ReportId = r.ReportId,
                    SunReportNumber = r.SunReportNumber ?? "",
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

            // 加载报告文件列表
            LoadReportFileList();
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

    private void ReportGrid_SelectionChanged(object sender, RoutedEventArgs e)
    {
        _selectedReport = ReportGrid.GetFocusedRow() as ReportRow;
        if (_selectedReport != null)
            BindReportEditForm(_selectedReport);
    }

    private void BindReportEditForm(ReportRow row)
    {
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

        var newReport = new ProjReportInfo
        {
            ProjectId = _project.ProjectId,
            CreateTime = DateTime.Now,
            CreateUserId = null
        };

        try
        {
            _db.ProjReportInfos.Add(newReport);
            _db.SaveChanges();
            LoadReports();
            ClearReportEditForm();
            MessageBox.Show("报告已添加，请在下方编辑详情。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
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

        var result = MessageBox.Show("确认删除该报告？", "确认删除",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        try
        {
            var report = _db.ProjReportInfos.Find(row.ReportId);
            if (report != null)
            {
                _db.ProjReportInfos.Remove(report);
                _db.SaveChanges();
                _reports.Remove(row);
                ClearReportEditForm();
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
    private void SaveReportBtn_Click(object sender, RoutedEventArgs e)
    {
        SaveCurrentReport();
        MessageBox.Show("报告保存成功！", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    /// <summary>
    /// 报告Grid双击打开修改历史窗口（匹配老系统 HistoryRecordButton_Click）
    /// </summary>
    private void ReportGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        var row = ReportGrid.GetFocusedRow() as ReportRow;
        if (row == null || row.ReportId == 0)
        {
            MessageBox.Show("请先保存报告后再查看修改历史。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // 打开报告修改历史列表窗口
        var historyWin = new ReportHistoryWindow(row.ReportId);
        historyWin.Owner = this;
        historyWin.ShowDialog();
        // 刷新报告列表以更新修改次数
        LoadReports();
    }

    /// <summary>
    /// 保存当前报告编辑内容到数据库
    /// </summary>
    private void SaveCurrentReport()
    {
        if (_selectedReport == null) return;

        try
        {
            var report = _db.ProjReportInfos.Find(_selectedReport.ReportId);
            if (report != null)
            {
                report.SunReportNumber = ReportSubNumberTextBox.Text;
                report.SunServiceTypeId = ReportSubServiceComboBox.EditValue as int?;
                report.ReportNum = int.TryParse(ReportNumTextBox.Text, out var num) ? num : null;
                report.ReportType = ReportTypeComboBox.EditValue as short?;
                report.AccountantLeader = ReportSignTextBox.Tag as string;
                report.PreventMark = ReportPreventMarkTextBox.Text;
                report.TakenPerson = ReportTakenPersonTextBox.Text;
                report.TakenType = ReportPickupTypeComboBox.EditValue as short?;
                report.ReportTime = ReportTimePicker.EditValue as DateTime?;
                report.BeginTime = ReportBeginTimePicker.EditValue as DateTime?;
                report.EndTime = ReportEndTimePicker.EditValue as DateTime?;

                if (ReportServiceCompanyTextBox.Tag is int custId)
                    report.ServiceCampanyId = custId;

                _db.SaveChanges();
                LoadReports();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"保存报告失败: {ex.Message}");
        }
    }

    #region 报告文件管理
    /// <summary>
    /// 加载当前选中报告的文件列表
    /// </summary>
    private void LoadReportFileList()
    {
        ReportFileListBox.ItemsSource = null;
        if (_selectedReport == null || _selectedReport.ReportId == 0) return;

        try
        {
            var reportIdStr = _selectedReport.ReportId.ToString();
            var files = _db.FileManagements
                .Where(f => f.FullPath != null && f.FullPath.Contains(reportIdStr))
                .OrderByDescending(f => f.CreateTime)
                .ToList();
            ReportFileListBox.ItemsSource = files;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"加载报告文件列表失败: {ex.Message}");
        }
    }

    private void UploadReportFileBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedReport == null || _selectedReport.ReportId == 0)
        {
            MessageBox.Show("请先选择一个报告。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择要上传的报告文件",
            Multiselect = true
        };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                // 构建报告文件目录（匹配老系统 ReportFileBox.Directory）
                var baseDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Reports", _selectedReport.ReportId.ToString());
                if (!Directory.Exists(baseDir))
                    Directory.CreateDirectory(baseDir);

                foreach (var filePath in dlg.FileNames)
                {
                    var fileName = Path.GetFileName(filePath);
                    var destPath = Path.Combine(baseDir, fileName);
                    File.Copy(filePath, destPath, true);

                    // 记录到数据库
                    _db.FileManagements.Add(new FileManagement
                    {
                        Name = fileName,
                        FullPath = destPath,
                        CreateTime = DateTime.Now,
                        CreateUserId = Session.CurrentUser?.UserId ?? 0
                    });
                }
                _db.SaveChanges();
                LoadReportFileList();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"上传文件失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void DownloadReportFileBtn_Click(object sender, RoutedEventArgs e)
    {
        var selectedFile = ReportFileListBox.SelectedItem as FileManagement;
        if (selectedFile == null)
        {
            MessageBox.Show("请先选择要下载的文件。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            if (File.Exists(selectedFile.FullPath))
            {
                var dlg = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "保存报告文件",
                    FileName = selectedFile.Name
                };
                if (dlg.ShowDialog() == true)
                {
                    File.Copy(selectedFile.FullPath, dlg.FileName, true);
                    MessageBox.Show("文件下载成功！", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            else
            {
                MessageBox.Show("文件不存在，可能已被移动或删除。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"下载文件失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DeleteReportFileBtn_Click(object sender, RoutedEventArgs e)
    {
        var selectedFile = ReportFileListBox.SelectedItem as FileManagement;
        if (selectedFile == null)
        {
            MessageBox.Show("请先选择要删除的文件。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var result = MessageBox.Show($"确认删除文件 \"{selectedFile.Name}\"？", "确认删除",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        try
        {
            if (File.Exists(selectedFile.FullPath))
                File.Delete(selectedFile.FullPath);

            _db.FileManagements.Remove(selectedFile);
            _db.SaveChanges();
            LoadReportFileList();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"删除文件失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ReportFileListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        var selectedFile = ReportFileListBox.SelectedItem as FileManagement;
        if (selectedFile != null && File.Exists(selectedFile.FullPath))
        {
            try
            {
                Process.Start(new ProcessStartInfo(selectedFile.FullPath) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"打开文件失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
    #endregion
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

        var projectWindow = new ProjectWindow(row.Model);
        projectWindow.Owner = this;
        projectWindow.ShowDialog();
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

    /// <summary>
    /// 加载项目流程进度节点，匹配老系统 ProjectFlowControl.GetFlowListByTransationGUID
    /// </summary>
    private void LoadFlowProgress()
    {
        if (_project?.ProjectId == 0 || string.IsNullOrEmpty(_project?.TransationGuid))
        {
            FlowProgressBorder.Visibility = Visibility.Collapsed;
            ProjectInfoBar.Visibility = Visibility.Collapsed;
            return;
        }

        try
        {
            // 更新项目信息摘要栏
            ProjectNumberText.Text = _project.ProjectNumber ?? "";
            ProjectNameText.Text = _project.Name ?? "";
            ProjectStatusText.Text = GetStatusText(_project.Status);
            ProjectInfoBar.Visibility = Visibility.Visible;

            // 查询流程处理记录
            var flowTransations = _db.FlowDealTransations
                .Where(t => t.TransationGuid == _project.TransationGuid)
                .OrderBy(t => t.CreateTime)
                .ToList();

            if (flowTransations.Count == 0)
            {
                FlowProgressBorder.Visibility = Visibility.Collapsed;
                return;
            }

            // 构建流程节点显示列表
            var nodeItems = new List<FlowNodeItem>();
            for (int i = 0; i < flowTransations.Count; i++)
            {
                var trans = flowTransations[i];
                var nodeName = trans.Node?.NodeName
                    ?? _db.FlowNodes.Where(n => n.NodeId == trans.NodeId)
                        .Select(n => n.NodeName).FirstOrDefault()
                    ?? $"节点{trans.NodeId}";

                var completeTimeText = trans.CompleteTime?.ToString("yyyy-MM-dd HH:mm") ?? "";

                nodeItems.Add(new FlowNodeItem
                {
                    NodeName = nodeName,
                    CompleteTimeText = completeTimeText,
                    IsFirst = i == 0,
                    IsCurrent = trans.IsCurrentDeal == true,
                    IsCompleted = trans.IsCurrentDeal != true
                        && trans.CompleteTime != null,
                    IsPending = trans.IsCurrentDeal != true
                        && trans.CompleteTime == null,
                    ToolTipText = $"{nodeName}\n{completeTimeText}"
                        + (trans.ToDoUser != null ? $"\n待处理: {trans.ToDoUser}" : "")
                });
            }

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
            // 查询流程处理记录（含审批意见）
            var flowTransations = _db.FlowDealTransations
                .Where(t => t.TransationGuid == _project.TransationGuid)
                .OrderBy(t => t.CreateTime)
                .ToList();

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
            // 查询当前流程处理记录
            var currentTrans = _db.FlowDealTransations
                .FirstOrDefault(t => t.TransationGuid == _project.TransationGuid
                                  && t.IsCurrentDeal);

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

            // 匹配老系统：根据流程状态控制文件管理权限
            var processStatus = DataConfigModel.Instance.ProjectStatus
                .GetValueOrDefault("Process")?.DatabaseValue;
            var verifyStatus = DataConfigModel.Instance.ProjectStatus
                .GetValueOrDefault("Verify")?.DatabaseValue;

            bool isProcessOrVerify = _project.Status == processStatus
                                  || _project.Status == verifyStatus;

            if (dealUserContainsCurrent || IsProjectChangeUser)
            {
                // 当前处理人：基本信息文件管理允许全部操作
                // 报告文件管理：Process/Verify 状态允许全部操作，否则只允许上传下载
                if (isProcessOrVerify)
                {
                    UploadReportFileBtn.IsEnabled = true;
                    DownloadReportFileBtn.IsEnabled = true;
                    DeleteReportFileBtn.IsEnabled = true;
                }
                else
                {
                    UploadReportFileBtn.IsEnabled = true;
                    DownloadReportFileBtn.IsEnabled = true;
                    DeleteReportFileBtn.IsEnabled = false;
                }
            }
            else
            {
                // 非当前处理人：只允许下载和上传，不允许删除
                UploadReportFileBtn.IsEnabled = true;
                DownloadReportFileBtn.IsEnabled = true;
                DeleteReportFileBtn.IsEnabled = false;
            }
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
        var flowModuleId = Session.CurrentModuleId + "001";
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

            // 判断是否为分配节点（匹配老系统 isAssignNode 判断）
            var currentTrans = _db.FlowDealTransations
                .FirstOrDefault(t => t.TransationGuid == _project.TransationGuid
                                  && t.IsCurrentDeal);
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
            var flowModuleId = Session.CurrentModuleId + "001";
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
            var fresh = _db.ProjBaseInfos.Find(_project.ProjectId);
            if (fresh != null)
            {
                _project = fresh;
                BindForm();
                LoadReports();
                LoadRelatedProjects();
                LoadFileList();
            }
        }
    }

    #endregion

    #region 文件列表
    private void LoadFileList()
    {
        if (_project?.ProjectId == 0) return;

        try
        {
            // 从 File_Management 表加载关联文件
            var files = _db.FileManagements
                .Where(f => f.FullPath != null && f.FullPath.Contains(_project.ProjectId.ToString()))
                .OrderByDescending(f => f.CreateTime)
                .ToList();

            FileListBox.ItemsSource = files;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"加载文件列表失败: {ex.Message}");
        }
    }
    #endregion
}

#region 辅助模型类
public class NameItem
{
    public string Name { get; set; } = "";
}

/// <summary>
/// 流程进度节点项（匹配老系统 WorkFlowItemModel / ProjectFlowItem 显示）
/// </summary>
public class FlowNodeItem
{
    public string NodeName { get; set; } = "";
    public string CompleteTimeText { get; set; } = "";
    public string ToolTipText { get; set; } = "";
    public bool IsFirst { get; set; }
    public bool IsCurrent { get; set; }
    public bool IsCompleted { get; set; }
    public bool IsPending { get; set; }
}

public class ReportRow
{
    public int ReportId { get; set; }
    public string SunReportNumber { get; set; } = "";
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
