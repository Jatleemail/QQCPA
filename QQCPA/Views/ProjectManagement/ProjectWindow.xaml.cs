using DevExpress.Xpf.Bars;
using DevExpress.Xpf.Core;
using DevExpress.Xpf.Editors;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.CustomerManagement;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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
            _users = _db.SysUsers.Where(u => u.Status == 1).OrderBy(u => u.Name).ToList();
            // Fallback: if Status==1 returns nothing, load all users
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
    }

    private void SetReadOnlyMode()
    {
        _isEditing = false;
        SetFormEnabled(false);
    }

    private void SetFormEnabled(bool enabled)
    {
        // 基本信息 - 部分字段始终只读
        StatusComboBox.IsReadOnly = true; // 状态通过流程修改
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
        ReportServiceCompanyTextBox.IsReadOnly = true;
        ReportSignTextBox.IsReadOnly = true;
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

    #region 工具栏状态
    private void SetToolbarState()
    {
        if (_isEditing)
        {
            CreateButton.IsEnabled = false;
            ModifyButton.IsEnabled = false;
            SaveButton.IsEnabled = true;
            DeleteButton.IsEnabled = false;
            RefreshButton.IsEnabled = false;
            CancelButton.IsEnabled = true;
        }
        else
        {
            CreateButton.IsEnabled = true;
            ModifyButton.IsEnabled = !_isNew;
            SaveButton.IsEnabled = false;
            DeleteButton.IsEnabled = !_isNew && _project != null;
            RefreshButton.IsEnabled = !_isNew;
            CancelButton.IsEnabled = false;
        }
    }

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
    private void BtnCreate_Click(object sender, ItemClickEventArgs e)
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

    private void BtnModify_Click(object sender, ItemClickEventArgs e)
    {
        EnterEditMode();
        SetToolbarState();
    }

    private void BtnSave_Click(object sender, ItemClickEventArgs e)
    {
        SaveProject();
    }

    private void BtnDelete_Click(object sender, ItemClickEventArgs e)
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

    private void BtnRefresh_Click(object sender, ItemClickEventArgs e)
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

    private void BtnCancel_Click(object sender, ItemClickEventArgs e)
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

    #region PM搜索过滤
    private void PMComboBox_EditValueChanging(object sender, EditValueChangingEventArgs e)
    {
        // 用户输入时动态过滤下拉列表
        var searchText = e.NewValue as string;
        if (string.IsNullOrEmpty(searchText))
        {
            PMComboBox.ItemsSource = _users;
        }
        else
        {
            var filtered = _users
                .Where(u => u.Name != null && u.Name.Contains(searchText, StringComparison.OrdinalIgnoreCase))
                .ToList();
            PMComboBox.ItemsSource = filtered;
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
        // 处理Tab切换逻辑（类似老系统）
        if (ProjectTabControl.SelectedItem is DXTabItem selectedTab)
        {
            var header = selectedTab.Header?.ToString();
            System.Diagnostics.Debug.WriteLine($"切换到Tab: {header}");
        }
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
                    TakenPerson = r.TakenPerson ?? ""
                });
            }
            ReportGrid.ItemsSource = _reports;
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
        var items = _users.Select(u => new SelectionItem(u.UserId.ToString(), u.Name)).ToList();
        var preId = ReportSignTextBox.Tag as string;
        var win = new SelectionWindow("选择签字人", items, preId);
        win.Owner = this;
        if (win.ShowDialog() == true && win.SelectedItem != null)
        {
            ReportSignTextBox.Text = win.SelectedItem.Name;
            ReportSignTextBox.Tag = win.SelectedItem.Id;
        }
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
    #endregion

    #region 关联项目
    private void LoadRelatedProjects()
    {
        if (_project?.ProjectId == 0) return;

        try
        {
            // 加载同一合同下的关联项目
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

#endregion
