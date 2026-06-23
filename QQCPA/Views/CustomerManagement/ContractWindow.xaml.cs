using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.CustomerManagement;

public partial class ContractWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly ContractBaseInfo? _editItem;
    private readonly string _moduleCode;
    private int _contractId;
    private bool _isEditing;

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
        _moduleCode = moduleCode;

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

        ApplyPermissions();
        SetToolbarState();

        // 新合同：自动进入编辑模式
        if (item == null)
        {
            ToolbarCreate_Click(this, new RoutedEventArgs());
        }
    }

    #region 权限控制

    private void ApplyPermissions()
    {
        string permCode = string.IsNullOrEmpty(_moduleCode) ? "001" : _moduleCode + "001";
        bool canCreate = string.IsNullOrEmpty(_moduleCode) || Session.CanCreate(permCode);
        bool canModify = string.IsNullOrEmpty(_moduleCode) || Session.CanModify(permCode);
        bool canDelete = string.IsNullOrEmpty(_moduleCode) || Session.CanDelete(permCode);

        BtnToolbarCreate.Tag = canCreate;
        BtnToolbarModify.Tag = canModify;
        BtnToolbarDelete.Tag = canDelete;
        BtnToolbarSave.Tag = canCreate || canModify;
        BtnToolbarCancel.Tag = canCreate || canModify;
    }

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
        BtnToolbarModify.IsEnabled = !_isEditing && _editItem != null;
        BtnToolbarDelete.IsEnabled = !_isEditing && _editItem != null;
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
        if (_editItem == null) return;
        SetFormEnabled(true);
        _isEditing = true;
        SetToolbarState();
    }

    private void ToolbarDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_editItem == null) return;

        var result = MessageBox.Show($"确定要删除合同「{_editItem.Name}」吗？",
            "确认删除", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (result != MessageBoxResult.OK) return;

        var entity = _db.ContractBaseInfos.Find(_editItem.ContractId);
        if (entity != null)
        {
            _db.ContractBaseInfos.Remove(entity);
            _db.SaveChanges();
        }

        MessageBox.Show("删除成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        DialogResult = true;
        Close();
    }

    private void ToolbarSave_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_selectedInstitutionIds))
        {
            MessageBox.Show("请选择机构", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_editItem != null)
        {
            var c = _db.ContractBaseInfos.Find(_editItem.ContractId);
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
        SetFormEnabled(false);
        SetToolbarState();

        MessageBox.Show("保存成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        DialogResult = true;
        Close();
    }

    private void ToolbarCancel_Click(object sender, RoutedEventArgs e)
    {
        _isEditing = false;
        SetFormEnabled(false);

        if (_editItem != null)
            FillFormFields(_editItem);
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
        // 编辑中切 Tab 提示保存（对齐老系统）
        if (_isEditing)
        {
            var result = MessageBox.Show("当前有未保存的修改，是否放弃？", "提示",
                MessageBoxButton.OKCancel, MessageBoxImage.Warning);
            if (result != MessageBoxResult.OK)
            {
                tabBaseInfo.IsSelected = true;
                return;
            }
            ToolbarCancel_Click(sender, e);
        }

        // 懒加载各 Tab 数据（仅在已有合同 _contractId>0 时）
        if (e.AddedItems.Count == 0 || _contractId <= 0) return;
        var tab = e.AddedItems[0] as TabItem;
        if (tab == tabReceiveable) LoadReceiveable();
        else if (tab == tabPayable) LoadPayable();
        else if (tab == tabHasReceived) LoadHasReceived();
        else if (tab == tabHasPayable) LoadHasPayable();
        else if (tab == tabInvoice) LoadInvoice();
        else if (tab == tabProjects) LoadProjects();
    }

    /// <summary>
    /// 加载应收信息 (Tab2)。Customer 模块负责 Contract_Receiveable CRUD；本切片只显示。
    /// </summary>
    private void LoadReceiveable()
    {
        using var db = new SageLightDbContext();
        gridReceiveable.ItemsSource = db.ContractReceiveables
            .Where(r => r.ContractId == _contractId)
            .OrderByDescending(r => r.CreateTime)
            .ToList();
    }

    /// <summary>
    /// 加载应付信息 (Tab3)。Customer 模块负责 Contract_Payable CRUD；本切片只显示。
    /// </summary>
    private void LoadPayable()
    {
        using var db = new SageLightDbContext();
        gridPayable.ItemsSource = db.ContractPayables
            .Where(p => p.ContractId == _contractId)
            .OrderByDescending(p => p.CreateTime)
            .ToList();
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
}
