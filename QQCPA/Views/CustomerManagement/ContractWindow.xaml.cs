using DevExpress.Xpf.Core;
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.FinanceManagement;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace QQCPA.Views.CustomerManagement;

public partial class ContractWindow : DXWindow
{
    private const string DefaultContractModuleCode = "002002";

    private readonly SageLightDbContext _db = new();
    private readonly ContractBaseInfo? _editItem;
    private readonly string _contractModuleCode;
    private int _contractId;
    private bool _isEditing;
    private bool _hasSavedChanges;
    private bool _suppressTabGuard;

    private bool _recEditing;
    private bool _recIsNew;
    private int _recEditId;
    private int? _recProjectId;

    private bool _payEditing;
    private bool _payIsNew;
    private int _payEditId;
    private int? _payProjectId;

    private List<SysDictionary> _receiveableTypes = new();
    private List<SysDictionary> _payableTypes = new();

    public bool HasSavedChanges => _hasSavedChanges;

    // ComboBox 数据源
    private List<SysDictionary> _statuses = new();
    private List<string> _annuals = new();

    // 弹窗选择值
    private string _selectedInstitutionIds = "";
    private string _selectedInstitutionNames = "";
    private string _selectedCustomerIds = "";
    private string _selectedCustomerNames = "";
    private string _selectedServiceOrgIds = "";
    private string _selectedServiceOrgNames = "";
    private string _selectedChannelId = "";
    private string _selectedSalesIds = "";
    private string _selectedSalesNames = "";

    /// <summary>
    /// 合同编辑窗口（匹配老系统 ContractWindow Tab1 基本信息）
    /// </summary>
    public ContractWindow(ContractBaseInfo? item = null, string moduleCode = "")
    {
        InitializeComponent();
        _editItem = item;
        _contractId = item?.ContractId ?? -1;
        _contractModuleCode = ResolveContractModuleCode();

        ApplyToolbarIcons();
        LoadFinanceDictionaries();
        LoadComboBoxData();

        if (item != null)
        {
            Title = item.Name ?? "合同编辑";
            FillFormFields(item);
            // 已有合同：启用 6 个数据 Tab + 绑定附件面板
            EnableDataTabs(true);
            filePanel.Bind(item.ContractId, "/Customer/Contract");
        }
        else
        {
            // 新合同：禁用数据 Tab，待保存生成 ContractId 后启用
            EnableDataTabs(false);
        }

        SetEditingFormsDisabled();
        ApplyPermissions();
        SetToolbarState();

        // 新合同：自动进入编辑模式
        if (item == null)
        {
            ToolbarCreate_Click(this, new RoutedEventArgs());
        }
    }

    #region 权限控制

    private bool PermissionBypassed => Session.CurrentUser == null;

    private void ApplyPermissions()
    {
        // 基本信息（保持原有 001 权限语义）
        string baseCode = _contractModuleCode + "001";
        bool canCreate = PermissionBypassed || Session.CanCreate(baseCode);
        bool canModify = PermissionBypassed || Session.CanModify(baseCode);
        bool canDelete = PermissionBypassed || Session.CanDelete(baseCode);

        BtnToolbarCreate.Tag = canCreate;
        BtnToolbarModify.Tag = canModify;
        BtnToolbarDelete.Tag = canDelete;
        BtnToolbarSave.Tag = canCreate || canModify;
        BtnToolbarCancel.Tag = canCreate || canModify;

        // Tab 可见性（CanLook）
        tabReceiveable.Visibility = CanLookTab("002") ? Visibility.Visible : Visibility.Collapsed;
        tabPayable.Visibility = CanLookTab("003") ? Visibility.Visible : Visibility.Collapsed;
        tabHasReceived.Visibility = CanLookTab("004") ? Visibility.Visible : Visibility.Collapsed;
        tabHasPayable.Visibility = CanLookTab("005") ? Visibility.Visible : Visibility.Collapsed;
        tabInvoice.Visibility = CanLookTab("006") ? Visibility.Visible : Visibility.Collapsed;
        tabProjects.Visibility = CanLookTab("007") ? Visibility.Visible : Visibility.Collapsed;

        // 应收/应付操作权限
        BtnRecCreate.Tag = PermissionBypassed || Session.CanCreate(_contractModuleCode + "002");
        BtnRecModify.Tag = PermissionBypassed || Session.CanModify(_contractModuleCode + "002");
        BtnRecDelete.Tag = PermissionBypassed || Session.CanDelete(_contractModuleCode + "002");
        bool recCanEdit = BtnRecCreate.Tag is true || BtnRecModify.Tag is true;
        BtnRecSave.Tag = recCanEdit;
        BtnRecCancel.Tag = recCanEdit;

        BtnPayCreate.Tag = PermissionBypassed || Session.CanCreate(_contractModuleCode + "003");
        BtnPayModify.Tag = PermissionBypassed || Session.CanModify(_contractModuleCode + "003");
        BtnPayDelete.Tag = PermissionBypassed || Session.CanDelete(_contractModuleCode + "003");
        bool payCanEdit = BtnPayCreate.Tag is true || BtnPayModify.Tag is true;
        BtnPaySave.Tag = payCanEdit;
        BtnPayCancel.Tag = payCanEdit;

        // 已收新增入口使用财务“实收款”权限
        BtnHasReceivedCreate.Tag = PermissionBypassed || Session.CanCreate("004002001");
        BtnHasReceivedCreate.Visibility =
            (BtnHasReceivedCreate.Tag is true) ? Visibility.Visible : Visibility.Collapsed;

        SetReceiveableToolbarState();
        SetPayableToolbarState();
    }

    private bool CanLookTab(string suffix)
        => PermissionBypassed || Session.HasPermission(_contractModuleCode + suffix);

    private bool HasPermission(string buttonName)
    {
        var btn = FindName(buttonName) as SimpleButton;
        return btn?.Tag is true;
    }

    #endregion

    #region 工具栏状态管理 (匹配老系统 SetButtonStatusInBaseInfo)

    private void SetToolbarState()
    {
        BtnToolbarCreate.Visibility = HasPermission("BtnToolbarCreate") ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarModify.Visibility = HasPermission("BtnToolbarModify") ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarDelete.Visibility = HasPermission("BtnToolbarDelete") ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarSave.Visibility = HasPermission("BtnToolbarSave") ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarCancel.Visibility = HasPermission("BtnToolbarCancel") ? Visibility.Visible : Visibility.Collapsed;

        BtnToolbarCreate.IsEnabled = !_isEditing;
        BtnToolbarModify.IsEnabled = !_isEditing && _contractId > 0;
        BtnToolbarDelete.IsEnabled = !_isEditing && _contractId > 0;
        BtnToolbarSave.IsEnabled = _isEditing;
        BtnToolbarCancel.IsEnabled = _isEditing;
    }

    #endregion

    #region 数据加载

    private void LoadComboBoxData()
    {
        // 状态 (匹配老系统: DictionaryModel.Instance.ContractStatus)
        _statuses = _db.SysDictionaries
            .Where(d => d.TableName == "Contract_BaseInfo" && d.Type == "Status")
            .OrderBy(d => d.Sort).ToList();
        CmbStatus.ItemsSource = _statuses;
        CmbStatus.DisplayMember = "Name";

        // 年度列表 (匹配老系统: CommonDataModel.Instance.Annual)
        _annuals = _db.ContractBaseInfos
            .Where(c => c.Annual != null)
            .Select(c => c.Annual)
            .Distinct()
            .OrderByDescending(a => a)
            .ToList()!;
        CmbAnnual.ItemsSource = _annuals;
    }

    private void FillFormFields(ContractBaseInfo item)
    {
        CmbStatus.SelectedItem = _statuses.FirstOrDefault(d => d.DictionaryId == item.Status);
        CmbAnnual.SelectedItem = _annuals.FirstOrDefault(a => a == item.Annual);

        // 机构
        _selectedInstitutionIds = item.InstitutionId ?? "";
        _selectedInstitutionNames = item.InstitutionName ?? "";
        TxtInstitutionName.Text = _selectedInstitutionNames;

        // 客户
        _selectedCustomerIds = item.Customers ?? "";
        _selectedCustomerNames = item.Customers ?? "";
        TxtCustomerName.Text = GetSplitNames("Cust_Organization", _selectedCustomerIds);

        // 服务单位
        _selectedServiceOrgIds = item.ServiceOrganization ?? "";
        _selectedServiceOrgNames = item.ServiceOrganization ?? "";
        TxtServiceOrgName.Text = GetSplitNames("Cust_Organization", _selectedServiceOrgIds);

        // 销售渠道
        _selectedChannelId = item.ChannelId?.ToString() ?? "";
        TxtChannelName.Text = DictCache.GetChannel(item.ChannelId);

        // 业务人员
        _selectedSalesIds = item.SalesUserId ?? "";
        _selectedSalesNames = item.SalesName ?? "";
        TxtSalesName.Text = _selectedSalesNames;

        // 创建人员
        if (item.CreateUserId.HasValue)
            TxtCreateUser.Text = DictCache.Users.TryGetValue(item.CreateUserId.Value, out var name) ? name : "";

        DatBeginDate.DateTime = item.BeginDate ?? DateTime.Now;
        DatEndDate.DateTime = item.EndDate ?? DateTime.Now;
        TxtDescription.Text = item.Description;
    }

    private string GetSplitNames(string tableName, string commaIds)
    {
        if (string.IsNullOrEmpty(commaIds)) return "";
        using var db = new SageLightDbContext();

        if (tableName == "Cust_Organization")
        {
            var ids = commaIds.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => int.TryParse(s, out var id) ? id : 0)
                .Where(id => id > 0).ToList();
            var names = db.CustOrganizations
                .Where(c => ids.Contains(c.CustId))
                .Select(c => c.Name).ToList();
            return string.Join("，", names);
        }
        return commaIds;
    }

    #endregion

    #region 工具栏事件

    private void ToolbarCreate_Click(object sender, RoutedEventArgs e)
    {
        _contractId = -1;
        ClearFormFields();
        SetFormEnabled(true);
        _isEditing = true;
        SetToolbarState();
    }

    private void ToolbarModify_Click(object sender, RoutedEventArgs e)
    {
        if (_contractId <= 0) return;
        SetFormEnabled(true);
        _isEditing = true;
        SetToolbarState();
    }

    private void ToolbarDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_contractId <= 0) return;

        var contract = _db.ContractBaseInfos.Find(_contractId);
        if (contract == null) return;

        if (_db.ProjBaseInfos.Any(p => p.ContractId == _contractId))
        {
            MessageBox.Show("合同下存在关联项目，不能删除", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var result = MessageBox.Show($"确定要删除合同「{contract.Name}」吗？",
            "确认删除", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (result != MessageBoxResult.OK) return;

        try
        {
            var receiveables = _db.ContractReceiveables.Where(r => r.ContractId == _contractId).ToList();
            var payables = _db.ContractPayables.Where(p => p.ContractId == _contractId).ToList();
            _db.ContractReceiveables.RemoveRange(receiveables);
            _db.ContractPayables.RemoveRange(payables);
            _db.ContractBaseInfos.Remove(contract);
            _db.SaveChanges();

            _hasSavedChanges = true;
            MessageBox.Show("删除成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"删除失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ToolbarSave_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_selectedInstitutionIds))
        {
            MessageBox.Show("请选择机构", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            if (_contractId > 0)
            {
                var c = _db.ContractBaseInfos.Find(_contractId);
                if (c != null)
                {
                    ApplyFormToEntity(c);
                    _db.SaveChanges();
                }
            }
            else
            {
                var newContract = new ContractBaseInfo
                {
                    CreateTime = DateTime.Now,
                    CreateUserId = Session.CurrentUser?.UserId
                };
                ApplyFormToEntity(newContract);
                _db.ContractBaseInfos.Add(newContract);
                _db.SaveChanges();
                _contractId = newContract.ContractId;
                // 新合同保存后绑定附件面板 + 启用数据 Tab
                filePanel.Bind(newContract.ContractId, "/Customer/Contract");
                EnableDataTabs(true);
            }

            _isEditing = false;
            _hasSavedChanges = true;
            SetFormEnabled(false);
            SetToolbarState();

            MessageBox.Show("保存成功，可继续录入应收/应付/已收", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"保存失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ToolbarCancel_Click(object sender, RoutedEventArgs e)
    {
        _isEditing = false;
        SetFormEnabled(false);

        var current = _contractId > 0 ? _db.ContractBaseInfos.Find(_contractId) : null;
        if (current != null)
            FillFormFields(current);
        else
            ClearFormFields();

        SetToolbarState();
    }

    private void ApplyFormToEntity(ContractBaseInfo c)
    {
        c.Status = (short)((CmbStatus.SelectedItem as SysDictionary)?.DictionaryId ?? 0);
        c.Annual = CmbAnnual.SelectedItem as string;
        c.InstitutionId = _selectedInstitutionIds;
        c.InstitutionName = _selectedInstitutionNames;
        c.Customers = _selectedCustomerIds;
        c.ServiceOrganization = _selectedServiceOrgIds;
        c.SalesUserId = _selectedSalesIds;
        c.SalesName = _selectedSalesNames;
        c.BeginDate = DatBeginDate.DateTime;
        c.EndDate = DatEndDate.DateTime;
        c.Description = TxtDescription.Text;
        if (int.TryParse(_selectedChannelId, out int chId))
            c.ChannelId = chId;
    }

    private void SetFormEnabled(bool enabled)
    {
        CmbStatus.IsEnabled = enabled;
        CmbAnnual.IsEnabled = enabled;
        DatBeginDate.IsEnabled = enabled;
        DatEndDate.IsEnabled = enabled;
        TxtDescription.IsEnabled = enabled;
        BtnSelectInstitution.IsEnabled = enabled;
        BtnSelectCustomer.IsEnabled = enabled;
        BtnSelectServiceOrg.IsEnabled = enabled;
    }

    private void ClearFormFields()
    {
        CmbStatus.SelectedItem = _statuses.FirstOrDefault();
        CmbAnnual.SelectedItem = _annuals.FirstOrDefault();
        TxtInstitutionName.Text = "";
        TxtCustomerName.Text = "";
        TxtServiceOrgName.Text = "";
        TxtChannelName.Text = "";
        TxtSalesName.Text = "";
        TxtCreateUser.Text = "";
        DatBeginDate.DateTime = DateTime.Now;
        DatEndDate.DateTime = DateTime.Now;
        TxtDescription.Text = "";
        _selectedInstitutionIds = "";
        _selectedCustomerIds = "";
        _selectedServiceOrgIds = "";
        _selectedChannelId = "";
        _selectedSalesIds = "";
    }

    #endregion

    #region Tab 切换

    private void TabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // 取消切换时恢复原 Tab，会再次触发本事件；直接返回，保留正在编辑的表单内容。
        if (_suppressTabGuard) return;

        var target = e.AddedItems.Count > 0 ? e.AddedItems[0] as TabItem : null;

        if (_isEditing || _recEditing || _payEditing)
        {
            var result = MessageBox.Show("当前有未保存的修改，是否放弃？", "提示",
                MessageBoxButton.OKCancel, MessageBoxImage.Warning);
            if (result != MessageBoxResult.OK)
            {
                var previous = e.RemovedItems.Count > 0 ? e.RemovedItems[0] as TabItem : null;
                _suppressTabGuard = true;
                (previous ?? tabBaseInfo).IsSelected = true;
                _suppressTabGuard = false;
                return;
            }

            if (_isEditing) ToolbarCancel_Click(sender, e);
            if (_recEditing) RecCancel_Click(sender, e);
            if (_payEditing) PayCancel_Click(sender, e);
        }

        // 懒加载各 Tab 数据（仅在已有合同 _contractId>0 时）
        if (_contractId <= 0 || target == null) return;
        if (target == tabReceiveable) LoadReceiveable();
        else if (target == tabPayable) LoadPayable();
        else if (target == tabHasReceived) LoadHasReceived();
        else if (target == tabHasPayable) LoadHasPayable();
        else if (target == tabInvoice) LoadInvoice();
        else if (target == tabProjects) LoadProjects();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_isEditing || _recEditing || _payEditing)
        {
            var result = MessageBox.Show("当前有未保存的修改，确定关闭吗？", "提示",
                MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
        }

        base.OnClosing(e);
    }

    private void BtnHasReceivedCreate_Click(object sender, RoutedEventArgs e)
    {
        if (_contractId <= 0)
        {
            MessageBox.Show("请先保存基本信息", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var window = new RealCollectionInfoWindow(moduleCode: "004002", contractId: _contractId)
        {
            Owner = this
        };
        if (window.ShowDialog() == true)
            LoadHasReceived();
    }

    /// <summary>
    /// 加载应收信息 (Tab2)。Customer 模块负责 Contract_Receiveable CRUD；本切片只显示。
    /// </summary>
    private void LoadReceiveable()
    {
        _recEditing = false;
        SetReceiveableFormEnabled(false);

        var list = ContractFinanceService.ListReceiveables(_contractId);
        var projects = LoadProjectDisplayMap();
        var types = _receiveableTypes.ToDictionary(d => d.DictionaryId, d => d.Name ?? "");

        gridReceiveable.ItemsSource = list.Select(r => new ReceiveableRow
        {
            Source = r,
            ProjectDisplay = r.ProjectId is int pid && projects.TryGetValue(pid, out var pn) ? pn : "",
            ReceiveableTypeDisplay = r.ReceiveableType is short t && types.TryGetValue(t, out var tn)
                ? tn
                : r.ReceiveableType?.ToString() ?? ""
        }).ToList();

        ClearReceiveableForm();
        SetReceiveableToolbarState();
    }

    /// <summary>
    /// 加载应付信息 (Tab3)。Customer 模块负责 Contract_Payable CRUD；本切片只显示。
    /// </summary>
    private void LoadPayable()
    {
        _payEditing = false;
        SetPayableFormEnabled(false);

        var list = ContractFinanceService.ListPayables(_contractId);
        var projects = LoadProjectDisplayMap();
        var types = _payableTypes.ToDictionary(d => d.DictionaryId, d => d.Name ?? "");
        var ways = _receiveableTypes.ToDictionary(d => d.DictionaryId, d => d.Name ?? "");

        gridPayable.ItemsSource = list.Select(p => new PayableRow
        {
            Source = p,
            ProjectDisplay = p.ProjectId is int pid && projects.TryGetValue(pid, out var pn) ? pn : "",
            AccountPayableTypeDisplay = p.AccountPayableType is short t && types.TryGetValue(t, out var tn)
                ? tn
                : p.AccountPayableType?.ToString() ?? "",
            AccountPayableWayDisplay = p.AccountPayableWay is short w && ways.TryGetValue(w, out var wn)
                ? wn
                : p.AccountPayableWay?.ToString() ?? ""
        }).ToList();

        ClearPayableForm();
        SetPayableToolbarState();
    }

    /// <summary>已收信息 (Tab4) 只读：Fina_HasReceived 由 Finance 模块管理。</summary>
    private void LoadHasReceived()
    {
        using var db = new SageLightDbContext();
        gridHasReceived.ItemsSource = db.FinaHasReceiveds
            .Where(h => h.ContractId == _contractId)
            .OrderByDescending(h => h.PaymentsReceivedDate)
            .ToList();
    }

    /// <summary>已付信息 (Tab5) 只读：Fina_HasPayable 由 Finance 模块管理。</summary>
    private void LoadHasPayable()
    {
        using var db = new SageLightDbContext();
        gridHasPayable.ItemsSource = db.FinaHasPayables
            .Where(h => h.ContractId == _contractId)
            .OrderByDescending(h => h.CreateTime)
            .ToList();
    }

    /// <summary>已开发票 (Tab6) 只读：Fina_Invoice 由 Finance 模块管理。</summary>
    private void LoadInvoice()
    {
        using var db = new SageLightDbContext();
        gridInvoice.ItemsSource = db.FinaInvoices
            .Where(i => i.ContractId == _contractId)
            .OrderByDescending(i => i.CreateTime)
            .ToList();
    }

    /// <summary>关联项目 (Tab7) 只读：Proj_BaseInfo where ContractId 匹配。</summary>
    private void LoadProjects()
    {
        using var db = new SageLightDbContext();
        gridProjects.ItemsSource = db.ProjBaseInfos
            .Where(p => p.ContractId == _contractId)
            .OrderByDescending(p => p.BeginTime)
            .ToList();
    }

    /// <summary>
    /// 启用/禁用 6 个数据 Tab：仅当 _contractId>0（已有合同）时启用，新建未保存前禁用。
    /// </summary>
    private void EnableDataTabs(bool enabled)
    {
        tabReceiveable.IsEnabled = enabled;
        tabPayable.IsEnabled = enabled;
        tabHasReceived.IsEnabled = enabled;
        tabHasPayable.IsEnabled = enabled;
        tabInvoice.IsEnabled = enabled;
        tabProjects.IsEnabled = enabled;
    }

    #endregion

    #region 按钮弹窗选择

    private void BtnSelectInstitution_Click(object sender, RoutedEventArgs e)
    {
        var items = _db.SysInstitutions
            .OrderBy(i => i.Name)
            .Select(i => new SelectionItem(i.InstitutionId.ToString(), i.Name))
            .ToList();

        var currentIds = _selectedInstitutionIds
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Where(s => !string.IsNullOrWhiteSpace(s));

        var win = new SelectionWindow("选择机构", items, multiSelect: true, preselectedIds: currentIds);
        if (win.ShowDialog() == true && win.SelectedItems.Count > 0)
        {
            _selectedInstitutionIds = string.Join(",", win.SelectedItems.Select(i => i.Id));
            _selectedInstitutionNames = string.Join("，", win.SelectedItems.Select(i => i.Name));
            TxtInstitutionName.Text = _selectedInstitutionNames;
        }
    }

    private void BtnSelectCustomer_Click(object sender, RoutedEventArgs e)
    {
        var items = _db.CustOrganizations
            .OrderBy(c => c.Name)
            .Select(c => new SelectionItem(c.CustId.ToString(), c.Name))
            .ToList();

        var currentIds = _selectedCustomerIds
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Where(s => !string.IsNullOrWhiteSpace(s));

        var win = new SelectionWindow("选择客户", items, multiSelect: true, preselectedIds: currentIds);
        if (win.ShowDialog() == true && win.SelectedItems.Count > 0)
        {
            _selectedCustomerIds = string.Join(",", win.SelectedItems.Select(i => i.Id));
            _selectedCustomerNames = string.Join("，", win.SelectedItems.Select(i => i.Name));
            TxtCustomerName.Text = _selectedCustomerNames;

            // 同时设置服务单位 (匹配老系统: 选客户时同时设置服务单位)
            _selectedServiceOrgIds = _selectedCustomerIds;
            _selectedServiceOrgNames = _selectedCustomerNames;
            TxtServiceOrgName.Text = _selectedCustomerNames;

            // 自动填充渠道和业务人员 (匹配老系统 lbcb_Unloaded)
            if (win.SelectedItems.Count > 0 && int.TryParse(win.SelectedItems[0].Id, out int custId))
            {
                var cust = _db.CustOrganizations.Find(custId);
                if (cust != null)
                {
                    _selectedChannelId = cust.Channel?.ToString() ?? "";
                    TxtChannelName.Text = DictCache.GetChannel(cust.Channel);
                    _selectedSalesIds = cust.Sales ?? "";
                    _selectedSalesNames = cust.SalesName ?? "";
                    TxtSalesName.Text = _selectedSalesNames;
                }
            }
        }
    }

    private void BtnSelectServiceOrg_Click(object sender, RoutedEventArgs e)
    {
        var items = _db.CustOrganizations
            .OrderBy(c => c.Name)
            .Select(c => new SelectionItem(c.CustId.ToString(), c.Name))
            .ToList();

        var currentIds = _selectedServiceOrgIds
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Where(s => !string.IsNullOrWhiteSpace(s));

        var win = new SelectionWindow("选择服务单位", items, multiSelect: true, preselectedIds: currentIds);
        if (win.ShowDialog() == true && win.SelectedItems.Count > 0)
        {
            _selectedServiceOrgIds = string.Join(",", win.SelectedItems.Select(i => i.Id));
            _selectedServiceOrgNames = string.Join("，", win.SelectedItems.Select(i => i.Name));
            TxtServiceOrgName.Text = _selectedServiceOrgNames;
        }
    }

    #endregion

    #region 财务 Tab 基础支持

    private static string ResolveContractModuleCode()
    {
        try
        {
            if (DataConfigModel.Instance.ModuleIDByPage.TryGetValue("ContractPage", out var code)
                && !string.IsNullOrWhiteSpace(code))
                return code;
        }
        catch
        {
            // 配置缺失时回退到常量
        }
        return DefaultContractModuleCode;
    }

    private static ImageSource LoadIcon(string resourcePath)
        => new DXImageExtension(resourcePath).ProvideValue(null) as ImageSource
           ?? throw new InvalidOperationException($"内置 SVG 图标不存在：{resourcePath}");

    private void ApplyToolbarIcons()
    {
        BtnToolbarCreate.Glyph = LoadIcon("svgimages/xaf/action_new.svg");
        BtnToolbarModify.Glyph = LoadIcon("svgimages/xaf/action_edit.svg");
        BtnToolbarDelete.Glyph = LoadIcon("svgimages/xaf/action_delete.svg");
        BtnToolbarSave.Glyph = LoadIcon("svgimages/xaf/action_save.svg");
        BtnToolbarCancel.Glyph = LoadIcon("svgimages/xaf/action_cancel.svg");

        BtnRecCreate.Glyph = LoadIcon("svgimages/xaf/action_new.svg");
        BtnRecModify.Glyph = LoadIcon("svgimages/xaf/action_edit.svg");
        BtnRecDelete.Glyph = LoadIcon("svgimages/xaf/action_delete.svg");
        BtnRecSave.Glyph = LoadIcon("svgimages/xaf/action_save.svg");
        BtnRecCancel.Glyph = LoadIcon("svgimages/xaf/action_cancel.svg");
        BtnRecSelectProject.Glyph = LoadIcon("svgimages/xaf/action_search.svg");

        BtnPayCreate.Glyph = LoadIcon("svgimages/xaf/action_new.svg");
        BtnPayModify.Glyph = LoadIcon("svgimages/xaf/action_edit.svg");
        BtnPayDelete.Glyph = LoadIcon("svgimages/xaf/action_delete.svg");
        BtnPaySave.Glyph = LoadIcon("svgimages/xaf/action_save.svg");
        BtnPayCancel.Glyph = LoadIcon("svgimages/xaf/action_cancel.svg");
        BtnPaySelectProject.Glyph = LoadIcon("svgimages/xaf/action_search.svg");

        BtnHasReceivedCreate.Glyph = LoadIcon("svgimages/xaf/action_new.svg");

        foreach (var btn in new[]
        {
            BtnToolbarCreate, BtnToolbarModify, BtnToolbarDelete, BtnToolbarSave, BtnToolbarCancel,
            BtnRecCreate, BtnRecModify, BtnRecDelete, BtnRecSave, BtnRecCancel,
            BtnPayCreate, BtnPayModify, BtnPayDelete, BtnPaySave, BtnPayCancel,
            BtnHasReceivedCreate
        })
        {
            btn.GlyphWidth = 16;
            btn.GlyphHeight = 16;
        }

        BtnRecSelectProject.GlyphWidth = 14;
        BtnRecSelectProject.GlyphHeight = 14;
        BtnPaySelectProject.GlyphWidth = 14;
        BtnPaySelectProject.GlyphHeight = 14;
    }

    private void LoadFinanceDictionaries()
    {
        _receiveableTypes = _db.SysDictionaries
            .Where(d => d.TableName == "Fina_RealCollection" && d.Type == "RealCollectionType")
            .OrderBy(d => d.Sort).ToList();
        _payableTypes = _db.SysDictionaries
            .Where(d => d.TableName == "Fina_HasPayableType" && d.Type == "HasPayableType")
            .OrderBy(d => d.Sort).ToList();

        CmbRecType.ItemsSource = _receiveableTypes;
        CmbRecType.DisplayMember = "Name";
        CmbPayType.ItemsSource = _payableTypes;
        CmbPayType.DisplayMember = "Name";
        CmbPayWay.ItemsSource = _receiveableTypes;
        CmbPayWay.DisplayMember = "Name";
    }

    private sealed class ReceiveableRow
    {
        public ContractReceiveable Source { get; init; } = new();
        public string Title => Source.Title ?? "";
        public string ProjectDisplay { get; init; } = "";
        public decimal? Amount => Source.Amount;
        public DateTime? BeginTime => Source.BeginTime;
        public DateTime? EndTime => Source.EndTime;
        public string ReceiveableTypeDisplay { get; init; } = "";
        public string Description => Source.Description ?? "";
    }

    private sealed class PayableRow
    {
        public ContractPayable Source { get; init; } = new();
        public string Title => Source.Title ?? "";
        public string ProjectDisplay { get; init; } = "";
        public decimal? Amount => Source.Amount;
        public string AccountPayableTypeDisplay { get; init; } = "";
        public string AccountPayableWayDisplay { get; init; } = "";
        public string Description => Source.Description ?? "";
    }

    private Dictionary<int, string> LoadProjectDisplayMap()
    {
        using var db = new SageLightDbContext();
        return db.ProjBaseInfos
            .Where(p => p.ContractId == _contractId)
            .Select(p => new { p.ProjectId, p.ProjectNumber, p.Name })
            .ToList()
            .ToDictionary(
                p => p.ProjectId,
                p => string.IsNullOrWhiteSpace(p.ProjectNumber)
                    ? p.Name ?? ""
                    : $"{p.ProjectNumber} {p.Name}".Trim());
    }

    private void SetReceiveableToolbarState()
    {
        BtnRecCreate.Visibility = BtnRecCreate.Tag is true ? Visibility.Visible : Visibility.Collapsed;
        BtnRecModify.Visibility = BtnRecModify.Tag is true ? Visibility.Visible : Visibility.Collapsed;
        BtnRecDelete.Visibility = BtnRecDelete.Tag is true ? Visibility.Visible : Visibility.Collapsed;
        BtnRecSave.Visibility = BtnRecSave.Tag is true ? Visibility.Visible : Visibility.Collapsed;
        BtnRecCancel.Visibility = BtnRecCancel.Tag is true ? Visibility.Visible : Visibility.Collapsed;

        bool hasRow = gridReceiveable.GetFocusedRow() is ReceiveableRow;
        BtnRecCreate.IsEnabled = !_recEditing;
        BtnRecModify.IsEnabled = !_recEditing && hasRow;
        BtnRecDelete.IsEnabled = !_recEditing && hasRow;
        BtnRecSave.IsEnabled = _recEditing;
        BtnRecCancel.IsEnabled = _recEditing;
    }

    private void SetPayableToolbarState()
    {
        BtnPayCreate.Visibility = BtnPayCreate.Tag is true ? Visibility.Visible : Visibility.Collapsed;
        BtnPayModify.Visibility = BtnPayModify.Tag is true ? Visibility.Visible : Visibility.Collapsed;
        BtnPayDelete.Visibility = BtnPayDelete.Tag is true ? Visibility.Visible : Visibility.Collapsed;
        BtnPaySave.Visibility = BtnPaySave.Tag is true ? Visibility.Visible : Visibility.Collapsed;
        BtnPayCancel.Visibility = BtnPayCancel.Tag is true ? Visibility.Visible : Visibility.Collapsed;

        bool hasRow = gridPayable.GetFocusedRow() is PayableRow;
        BtnPayCreate.IsEnabled = !_payEditing;
        BtnPayModify.IsEnabled = !_payEditing && hasRow;
        BtnPayDelete.IsEnabled = !_payEditing && hasRow;
        BtnPaySave.IsEnabled = _payEditing;
        BtnPayCancel.IsEnabled = _payEditing;
    }

    private void SetReceiveableFormEnabled(bool enabled)
    {
        TxtRecTitle.IsEnabled = enabled;
        TxtRecAmount.IsEnabled = enabled;
        TxtRecProjectName.IsEnabled = false;
        BtnRecSelectProject.IsEnabled = enabled;
        DatRecBegin.IsEnabled = enabled;
        DatRecEnd.IsEnabled = enabled;
        CmbRecType.IsEnabled = enabled;
        TxtRecDescription.IsEnabled = enabled;
    }

    private void SetPayableFormEnabled(bool enabled)
    {
        TxtPayTitle.IsEnabled = enabled;
        TxtPayAmount.IsEnabled = enabled;
        TxtPayProjectName.IsEnabled = false;
        BtnPaySelectProject.IsEnabled = enabled;
        CmbPayType.IsEnabled = enabled;
        CmbPayWay.IsEnabled = enabled;
        TxtPayDescription.IsEnabled = enabled;
    }

    private void SetEditingFormsDisabled()
    {
        SetReceiveableFormEnabled(false);
        SetPayableFormEnabled(false);
    }

    private void GridReceiveable_FocusedRowChanged(object sender, DevExpress.Xpf.Grid.FocusedRowChangedEventArgs e)
    {
        if (!_recEditing && gridReceiveable.GetFocusedRow() is ReceiveableRow row)
            FillReceiveableForm(row.Source);
        SetReceiveableToolbarState();
    }

    private void GridPayable_FocusedRowChanged(object sender, DevExpress.Xpf.Grid.FocusedRowChangedEventArgs e)
    {
        if (!_payEditing && gridPayable.GetFocusedRow() is PayableRow row)
            FillPayableForm(row.Source);
        SetPayableToolbarState();
    }

    private void FillReceiveableForm(ContractReceiveable source)
    {
        _recProjectId = source.ProjectId;
        TxtRecTitle.Text = source.Title ?? "";
        TxtRecAmount.Text = source.Amount?.ToString("F2") ?? "";
        TxtRecProjectName.Text = ProjectNameOf(source.ProjectId);
        DatRecBegin.EditValue = source.BeginTime;
        DatRecEnd.EditValue = source.EndTime;
        CmbRecType.SelectedItem = _receiveableTypes.FirstOrDefault(d => d.DictionaryId == source.ReceiveableType);
        TxtRecDescription.Text = source.Description ?? "";
    }

    private void ClearReceiveableForm()
    {
        _recProjectId = null;
        TxtRecTitle.Text = "";
        TxtRecAmount.Text = "";
        TxtRecProjectName.Text = "";
        DatRecBegin.EditValue = null;
        DatRecEnd.EditValue = null;
        CmbRecType.SelectedItem = null;
        TxtRecDescription.Text = "";
    }

    private void FillPayableForm(ContractPayable source)
    {
        _payProjectId = source.ProjectId;
        TxtPayTitle.Text = source.Title ?? "";
        TxtPayAmount.Text = source.Amount?.ToString("F2") ?? "";
        TxtPayProjectName.Text = ProjectNameOf(source.ProjectId);
        CmbPayType.SelectedItem = _payableTypes.FirstOrDefault(d => d.DictionaryId == source.AccountPayableType);
        CmbPayWay.SelectedItem = _receiveableTypes.FirstOrDefault(d => d.DictionaryId == source.AccountPayableWay);
        TxtPayDescription.Text = source.Description ?? "";
    }

    private void ClearPayableForm()
    {
        _payProjectId = null;
        TxtPayTitle.Text = "";
        TxtPayAmount.Text = "";
        TxtPayProjectName.Text = "";
        CmbPayType.SelectedItem = null;
        CmbPayWay.SelectedItem = null;
        TxtPayDescription.Text = "";
    }

    private string ProjectNameOf(int? projectId)
    {
        if (projectId == null) return "";
        using var db = new SageLightDbContext();
        var p = db.ProjBaseInfos.Find(projectId.Value);
        if (p == null) return "";
        return string.IsNullOrWhiteSpace(p.ProjectNumber)
            ? p.Name ?? ""
            : $"{p.ProjectNumber} {p.Name}".Trim();
    }

    private List<SelectionItem> LoadProjectSelectionItems()
    {
        using var db = new SageLightDbContext();
        return db.ProjBaseInfos
            .Where(p => p.ContractId == _contractId)
            .OrderBy(p => p.Name)
            .ToList()
            .Select(p => new SelectionItem(
                p.ProjectId.ToString(),
                string.IsNullOrWhiteSpace(p.ProjectNumber)
                    ? p.Name ?? ""
                    : $"{p.ProjectNumber} {p.Name}".Trim()))
            .ToList();
    }

    #endregion

    #region 应收信息 CRUD

    private void BtnRecSelectProject_Click(object sender, RoutedEventArgs e)
    {
        var win = new SelectionWindow("选择项目", LoadProjectSelectionItems(),
            preselectedId: _recProjectId?.ToString());
        if (win.ShowDialog() == true && win.SelectedItem != null)
        {
            _recProjectId = int.Parse(win.SelectedItem.Id);
            TxtRecProjectName.Text = win.SelectedItem.Name;
        }
    }

    private void RecCreate_Click(object sender, RoutedEventArgs e)
    {
        if (_contractId <= 0)
        {
            MessageBox.Show("请先保存基本信息", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _recEditing = true;
        _recIsNew = true;
        _recEditId = 0;
        ClearReceiveableForm();
        SetReceiveableFormEnabled(true);
        SetReceiveableToolbarState();
    }

    private void RecModify_Click(object sender, RoutedEventArgs e)
    {
        if (gridReceiveable.GetFocusedRow() is not ReceiveableRow row)
        {
            MessageBox.Show("请先选择一条应收信息", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _recEditing = true;
        _recIsNew = false;
        _recEditId = row.Source.ReceiveableId;
        FillReceiveableForm(row.Source);
        SetReceiveableFormEnabled(true);
        SetReceiveableToolbarState();
    }

    private void RecSave_Click(object sender, RoutedEventArgs e)
    {
        decimal? amount = decimal.TryParse(TxtRecAmount.Text, out var parsed) ? parsed : null;
        var error = ContractFinanceService.ValidateReceiveable(TxtRecTitle.Text, amount, _recProjectId);
        if (error != null)
        {
            MessageBox.Show(error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            var item = new ContractReceiveable
            {
                ReceiveableId = _recIsNew ? 0 : _recEditId,
                ContractId = _contractId,
                Title = TxtRecTitle.Text.Trim(),
                ProjectId = _recProjectId,
                Amount = amount,
                BeginTime = DatRecBegin.EditValue as DateTime?,
                EndTime = DatRecEnd.EditValue as DateTime?,
                ReceiveableType = (short?)(CmbRecType.SelectedItem as SysDictionary)?.DictionaryId,
                Description = TxtRecDescription.Text?.Trim()
            };
            ContractFinanceService.SaveReceiveable(item, Session.CurrentUser?.UserId ?? 0);

            _recEditing = false;
            SetReceiveableFormEnabled(false);
            LoadReceiveable();
            MessageBox.Show("保存成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"保存失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RecDelete_Click(object sender, RoutedEventArgs e)
    {
        if (gridReceiveable.GetFocusedRow() is not ReceiveableRow row)
        {
            MessageBox.Show("请先选择一条应收信息", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var confirm = MessageBox.Show($"确定要删除应收信息「{row.Title}」吗？",
            "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        var error = ContractFinanceService.DeleteReceiveable(row.Source.ReceiveableId);
        if (error != null)
        {
            MessageBox.Show(error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        LoadReceiveable();
        MessageBox.Show("删除成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void RecCancel_Click(object sender, RoutedEventArgs e)
    {
        _recEditing = false;
        SetReceiveableFormEnabled(false);
        ClearReceiveableForm();
        SetReceiveableToolbarState();
    }

    #endregion

    #region 应付信息 CRUD

    private void BtnPaySelectProject_Click(object sender, RoutedEventArgs e)
    {
        var win = new SelectionWindow("选择项目", LoadProjectSelectionItems(),
            preselectedId: _payProjectId?.ToString());
        if (win.ShowDialog() == true && win.SelectedItem != null)
        {
            _payProjectId = int.Parse(win.SelectedItem.Id);
            TxtPayProjectName.Text = win.SelectedItem.Name;
        }
    }

    private void PayCreate_Click(object sender, RoutedEventArgs e)
    {
        if (_contractId <= 0)
        {
            MessageBox.Show("请先保存基本信息", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _payEditing = true;
        _payIsNew = true;
        _payEditId = 0;
        ClearPayableForm();
        SetPayableFormEnabled(true);
        SetPayableToolbarState();
    }

    private void PayModify_Click(object sender, RoutedEventArgs e)
    {
        if (gridPayable.GetFocusedRow() is not PayableRow row)
        {
            MessageBox.Show("请先选择一条应付信息", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _payEditing = true;
        _payIsNew = false;
        _payEditId = row.Source.PayableId;
        FillPayableForm(row.Source);
        SetPayableFormEnabled(true);
        SetPayableToolbarState();
    }

    private void PaySave_Click(object sender, RoutedEventArgs e)
    {
        decimal? amount = decimal.TryParse(TxtPayAmount.Text, out var parsed) ? parsed : null;
        var error = ContractFinanceService.ValidatePayable(TxtPayTitle.Text, amount);
        if (error != null)
        {
            MessageBox.Show(error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            var item = new ContractPayable
            {
                PayableId = _payIsNew ? 0 : _payEditId,
                ContractId = _contractId,
                Title = TxtPayTitle.Text.Trim(),
                ProjectId = _payProjectId,
                Amount = amount,
                AccountPayableType = (short?)(CmbPayType.SelectedItem as SysDictionary)?.DictionaryId,
                AccountPayableWay = (short?)(CmbPayWay.SelectedItem as SysDictionary)?.DictionaryId,
                Description = TxtPayDescription.Text?.Trim()
            };
            ContractFinanceService.SavePayable(item, Session.CurrentUser?.UserId ?? 0);

            _payEditing = false;
            SetPayableFormEnabled(false);
            LoadPayable();
            MessageBox.Show("保存成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"保存失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void PayDelete_Click(object sender, RoutedEventArgs e)
    {
        if (gridPayable.GetFocusedRow() is not PayableRow row)
        {
            MessageBox.Show("请先选择一条应付信息", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var confirm = MessageBox.Show($"确定要删除应付信息「{row.Title}」吗？",
            "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        var error = ContractFinanceService.DeletePayable(row.Source.PayableId);
        if (error != null)
        {
            MessageBox.Show(error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        LoadPayable();
        MessageBox.Show("删除成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void PayCancel_Click(object sender, RoutedEventArgs e)
    {
        _payEditing = false;
        SetPayableFormEnabled(false);
        ClearPayableForm();
        SetPayableToolbarState();
    }

    #endregion
}
