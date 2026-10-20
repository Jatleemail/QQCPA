using DevExpress.Xpf.Core;
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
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
    /// 合同编辑窗口（匹配老系统 ContractWindow Tab1 基本信息）。
    /// 合同只能由项目自动创建或在历史数据中已存在，本窗口不再支持新建。
    /// </summary>
    public ContractWindow(ContractBaseInfo item, string moduleCode = "")
    {
        if (item == null) throw new ArgumentNullException(nameof(item));

        InitializeComponent();
        _editItem = item;
        _contractId = item.ContractId;
        _contractModuleCode = ResolveContractModuleCode();

        ApplyToolbarIcons();
        LoadComboBoxData();

        Title = string.IsNullOrWhiteSpace(item.ContractNumber)
            ? item.Name ?? "合同编辑"
            : $"{item.Name}（{item.ContractNumber}）";

        FillFormFields(item);
        EnableDataTabs(true);
        filePanel.Bind(item.ContractId, "/Customer/Contract");
        BindFinanceTabs();

        if (item.IsAutoCreated)
        {
            AutoCreatedHint.Visibility = Visibility.Visible;
            SetFormEnabled(false);
        }

        ApplyPermissions();
        SetToolbarState();
    }

    private void BindFinanceTabs()
    {
        // 切换合同前先丢弃共用控件里未保存的编辑状态，避免串到新合同。
        if (receiveableTab.HasUnsavedChanges) receiveableTab.CancelEdit();
        if (payableTab.HasUnsavedChanges) payableTab.CancelEdit();

        receiveableTab.ContractId = _contractId;
        payableTab.ContractId = _contractId;
        hasReceivedTab.ContractId = _contractId;
        hasPayableTab.ContractId = _contractId;
        invoiceTab.ContractId = _contractId;
    }

    #region 权限控制

    private bool PermissionBypassed => Session.CurrentUser == null;

    private void ApplyPermissions()
    {
        // 基本信息（保持原有 001 权限语义）
        string baseCode = _contractModuleCode + "001";
        bool canModify = PermissionBypassed || Session.CanModify(baseCode);
        bool canDelete = PermissionBypassed || Session.CanDelete(baseCode);

        BtnToolbarModify.Tag = canModify;
        BtnToolbarDelete.Tag = canDelete;
        BtnToolbarSave.Tag = canModify;
        BtnToolbarCancel.Tag = canModify;

        // Tab 可见性（CanLook）
        tabReceiveable.Visibility = CanLookTab("002") ? Visibility.Visible : Visibility.Collapsed;
        tabPayable.Visibility = CanLookTab("003") ? Visibility.Visible : Visibility.Collapsed;
        tabHasReceived.Visibility = CanLookTab("004") ? Visibility.Visible : Visibility.Collapsed;
        tabHasPayable.Visibility = CanLookTab("005") ? Visibility.Visible : Visibility.Collapsed;
        tabInvoice.Visibility = CanLookTab("006") ? Visibility.Visible : Visibility.Collapsed;
        tabProjects.Visibility = CanLookTab("007") ? Visibility.Visible : Visibility.Collapsed;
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
        BtnToolbarModify.Visibility =
            (_editItem?.IsAutoCreated == true || !HasPermission("BtnToolbarModify"))
                ? Visibility.Collapsed
                : Visibility.Visible;
        BtnToolbarDelete.Visibility =
            HasPermission("BtnToolbarDelete") ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarSave.Visibility =
            HasPermission("BtnToolbarSave") ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarCancel.Visibility =
            HasPermission("BtnToolbarCancel") ? Visibility.Visible : Visibility.Collapsed;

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

    private void ToolbarModify_Click(object sender, RoutedEventArgs e)
    {
        if (_contractId <= 0) return;
        if (_editItem?.IsAutoCreated == true)
        {
            MessageBox.Show("该合同由项目自动创建，请在项目中修改。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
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
        if (_contractId <= 0) return;
        if (string.IsNullOrWhiteSpace(_selectedInstitutionIds))
        {
            MessageBox.Show("请选择机构", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            var c = _db.ContractBaseInfos.Find(_contractId);
            if (c != null)
            {
                ApplyFormToEntity(c);
                _db.SaveChanges();
            }

            _isEditing = false;
            _hasSavedChanges = true;
            SetFormEnabled(false);
            SetToolbarState();
            MessageBox.Show("保存成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"保存失败：{ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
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
        // InitializeComponent 解析首个 Tab 时会同步触发本事件，此时后面的控件还没建出来。
        if (!IsInitialized || _suppressTabGuard) return;

        var target = e.AddedItems.Count > 0 ? e.AddedItems[0] as TabItem : null;

        if (_isEditing || receiveableTab.HasUnsavedChanges || payableTab.HasUnsavedChanges)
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
            if (receiveableTab.HasUnsavedChanges) receiveableTab.CancelEdit();
            if (payableTab.HasUnsavedChanges) payableTab.CancelEdit();
        }

        if (_contractId <= 0 || target == null) return;
        if (target == tabReceiveable) receiveableTab.Load();
        else if (target == tabPayable) payableTab.Load();
        else if (target == tabHasReceived) hasReceivedTab.Load();
        else if (target == tabHasPayable) hasPayableTab.Load();
        else if (target == tabInvoice) invoiceTab.Load();
        else if (target == tabProjects) LoadProjects();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_isEditing || receiveableTab.HasUnsavedChanges || payableTab.HasUnsavedChanges)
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
    /// 启用/禁用 6 个数据 Tab：仅当 _contractId>0（已有合同）时启用。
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
        BtnToolbarModify.Glyph = LoadIcon("svgimages/xaf/action_edit.svg");
        BtnToolbarDelete.Glyph = LoadIcon("svgimages/xaf/action_delete.svg");
        BtnToolbarSave.Glyph = LoadIcon("svgimages/xaf/action_save.svg");
        BtnToolbarCancel.Glyph = LoadIcon("svgimages/xaf/action_cancel.svg");

        foreach (var btn in new[] { BtnToolbarModify, BtnToolbarDelete, BtnToolbarSave, BtnToolbarCancel })
        {
            btn.GlyphWidth = 16;
            btn.GlyphHeight = 16;
        }
    }

    #endregion
}
