using DevExpress.Xpf.Core;
using DevExpress.Xpf.Grid;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.CustomerManagement;

public partial class CustomerWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly CustOrganization? _editItem;
    private int _custId;
    private readonly string _moduleCode;
    private bool _initialized;

    // 当前状态 (匹配老系统 _NowTab / isEditor)
    private string _nowTab = "BaseInfoTabItem";
    private bool _isEditingBaseInfo;
    private bool _isEditingContact;
    private bool _isNewCustomer;

    // 按钮选择值 (匹配老系统 Tag 绑定)
    private string _selectedChannelId = "";
    private string _selectedOrgId = "";

    // ComboBox 数据源
    private List<SysDictionary> _categories = new();
    private List<SysDictionary> _statuses = new();
    private List<SysDictionary> _orgTypes = new();
    private List<SysDictionary> _trades = new();
    private List<SysDictionary> _customerTypes = new();
    private List<CustChannel> _channels = new();
    private List<SysUser> _salesUsers = new();

    // 业务人员多选（逗号分隔 ID，匹配老系统 Cust_Organization.Sales 格式）
    private List<int> _selectedSalesIds = new();

    // 联系人编辑
    private CustConnectionPerson? _editingContact;

    // 新增向导（Task 3 骨架，逻辑见 Task 4）
    private bool _wizardMode;
    private int _wizardStep;

    /// <summary>
    /// 客户编辑窗口（匹配老系统 CustomerWindow 结构）
    /// </summary>
    public CustomerWindow(CustOrganization? item = null, string moduleCode = "")
    {
        InitializeComponent();
        _editItem = item;
        _custId = item?.CustId ?? -1;
        _moduleCode = moduleCode;
        _isNewCustomer = item == null;

        LoadComboBoxData();

        if (item != null)
        {
            Title = item.Name;
            FillBaseInfoFields(item);
            // 已有客户：绑定附件面板（新客户在保存生成 CustId 后再绑定）
            filePanel.Bind(item.CustId, "/Customer/Cust");
        }

        LoadContacts();
        LoadContracts();
        ApplyPermissions();

        _initialized = true;

        // 新客户：自动进入编辑模式
        if (_isNewCustomer)
        {
            BeginBaseInfoEdit();
        }

        SetToolbarState();
    }

    #region 权限控制 (匹配老系统 SetToobarInCustInf / SetToobarInCP / SetToobarInContract)

    private void ApplyPermissions()
    {
        bool canModifyBase = string.IsNullOrEmpty(_moduleCode) || Session.CanModify(_moduleCode);
        bool canCreateContact = string.IsNullOrEmpty(_moduleCode) || Session.CanCreate(_moduleCode + "002");
        bool canModifyContact = string.IsNullOrEmpty(_moduleCode) || Session.CanModify(_moduleCode + "002");
        bool canDeleteContact = string.IsNullOrEmpty(_moduleCode) || Session.CanDelete(_moduleCode + "002");
        bool canModifyContract = string.IsNullOrEmpty(_moduleCode) || Session.CanModify(_moduleCode + "003");
        bool canDeleteContract = string.IsNullOrEmpty(_moduleCode) || Session.CanDelete(_moduleCode + "003");

        // 根据权限隐藏按钮（通过 Tag 标记传递，实际在 SetToolbarState 中处理）
        BtnToolbarCreate.Tag = canModifyBase || canCreateContact;
        BtnToolbarModify.Tag = canModifyBase || canModifyContact || canModifyContract;
        BtnToolbarDelete.Tag = canModifyBase || canDeleteContact || canDeleteContract;
        BtnToolbarSave.Tag = canModifyBase || canCreateContact || canModifyContact;
        BtnToolbarCancel.Tag = canModifyBase || canCreateContact || canModifyContact;
    }

    private bool HasPermission(string buttonName)
    {
        var btn = FindName(buttonName) as SimpleButton;
        return btn?.Tag is true;
    }

    #endregion

    #region 工具栏状态管理 (匹配老系统 SetButtonStatus)

    /// <summary>
    /// 根据当前 Tab 和编辑状态设置工具栏按钮的可见性和启用状态。
    /// 完全匹配老系统的 SetButtonStatusInCustInf / SetButtonStatusInCP / SetButtonStatusInProject。
    /// </summary>
    private void SetToolbarState()
    {
        switch (_nowTab)
        {
            case "BaseInfoTabItem":
                SetToolbarForBaseInfo();
                break;
            case "CPTabItem":
                SetToolbarForContacts();
                break;
            case "ContractTabItem":
                SetToolbarForContracts();
                break;
        }
    }

    private void SetToolbarForBaseInfo()
    {
        bool canCreate = HasPermission("BtnToolbarCreate");
        bool canModify = HasPermission("BtnToolbarModify");
        bool canDelete = HasPermission("BtnToolbarDelete");

        BtnToolbarCreate.Visibility = canCreate ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarModify.Visibility = canModify ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarDelete.Visibility = canDelete ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarSave.Visibility = (canCreate || canModify) ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarCancel.Visibility = (canCreate || canModify) ? Visibility.Visible : Visibility.Collapsed;

        // 匹配老系统 SetButtonStatusInCustInf
        BtnToolbarCreate.IsEnabled = !_isEditingBaseInfo;
        BtnToolbarModify.IsEnabled = !_isEditingBaseInfo && _editItem != null;
        BtnToolbarDelete.IsEnabled = false;
        BtnToolbarSave.IsEnabled = _isEditingBaseInfo;
        BtnToolbarCancel.IsEnabled = _isEditingBaseInfo;
    }

    private void SetToolbarForContacts()
    {
        bool canCreate = HasPermission("BtnToolbarCreate");
        bool canModify = HasPermission("BtnToolbarModify");
        bool canDelete = HasPermission("BtnToolbarDelete");

        BtnToolbarCreate.Visibility = canCreate ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarModify.Visibility = canModify ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarDelete.Visibility = canDelete ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarSave.Visibility = (canCreate || canModify) ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarCancel.Visibility = (canCreate || canModify) ? Visibility.Visible : Visibility.Collapsed;

        // 匹配老系统 SetButtonStatusInCP
        BtnToolbarCreate.IsEnabled = !_isEditingContact;
        BtnToolbarModify.IsEnabled = !_isEditingContact && gridContacts.GetFocusedRow() != null;
        BtnToolbarDelete.IsEnabled = !_isEditingContact && gridContacts.GetFocusedRow() != null;
        BtnToolbarSave.IsEnabled = _isEditingContact;
        BtnToolbarCancel.IsEnabled = _isEditingContact;
    }

    private void SetToolbarForContracts()
    {
        bool canCreate = HasPermission("BtnToolbarCreate");
        bool canModify = HasPermission("BtnToolbarModify");
        bool canDelete = HasPermission("BtnToolbarDelete");

        BtnToolbarCreate.Visibility = canCreate ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarModify.Visibility = canModify ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarDelete.Visibility = canDelete ? Visibility.Visible : Visibility.Collapsed;

        // 匹配老系统 SetButtonStatusInProject: 无保存/取消
        BtnToolbarSave.Visibility = Visibility.Collapsed;
        BtnToolbarCancel.Visibility = Visibility.Collapsed;

        BtnToolbarCreate.IsEnabled = true;
        BtnToolbarModify.IsEnabled = false;
        BtnToolbarDelete.IsEnabled = false;
    }

    #endregion

    #region Tab 切换 (匹配老系统 CustInfoTabControl_SelectionChanged)

    private void TabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source is not TabControl || !_initialized)
            return;

        var selectedTab = tabControl.SelectedItem as TabItem;
        if (selectedTab == null) return;

        string newTab = selectedTab.Name == "tabBaseInfo" ? "BaseInfoTabItem"
                      : selectedTab.Name == "tabContacts" ? "CPTabItem"
                      : "ContractTabItem";

        if (newTab == _nowTab) return;

        // 检查未保存的修改（匹配老系统逻辑）
        bool hasUnsaved = (_nowTab == "BaseInfoTabItem" && _isEditingBaseInfo)
                       || (_nowTab == "CPTabItem" && _isEditingContact);

        if (hasUnsaved)
        {
            var result = MessageBox.Show("当前有未保存的修改，是否放弃？", "提示",
                MessageBoxButton.OKCancel, MessageBoxImage.Warning);
            if (result != MessageBoxResult.OK)
            {
                // 恢复原Tab
                _initialized = false;
                switch (_nowTab)
                {
                    case "BaseInfoTabItem": tabBaseInfo.IsSelected = true; break;
                    case "CPTabItem": tabContacts.IsSelected = true; break;
                    case "ContractTabItem": tabContracts.IsSelected = true; break;
                }
                _initialized = true;
                return;
            }

            // 放弃修改
            if (_nowTab == "BaseInfoTabItem") CancelBaseInfoEdit();
            if (_nowTab == "CPTabItem") CancelContactEdit();
        }

        _nowTab = newTab;
        SetToolbarState();
    }

    #endregion

    #region 初始化数据

    private void LoadComboBoxData()
    {
        _statuses = _db.SysDictionaries.Where(d => d.Type == DictType.Status).OrderBy(d => d.Sort).ToList();
        _customerTypes = _db.SysDictionaries.Where(d => d.Type == DictType.CustomerType).OrderBy(d => d.Sort).ToList();
        _categories = _db.SysDictionaries.Where(d => d.Type == DictType.CustomerCategory).OrderBy(d => d.Sort).ToList();
        _channels = _db.CustChannels.OrderBy(c => c.Name).ToList();
        _orgTypes = _db.SysDictionaries.Where(d => d.Type == DictType.OrganizationalType).OrderBy(d => d.Sort).ToList();
        _trades = _db.SysDictionaries.Where(d => d.Type == DictType.Industry).OrderBy(d => d.Sort).ToList();
        _salesUsers = _db.SysUsers
            .OrderBy(u => u.Name)
            .Select(u => new SysUser { UserId = u.UserId, Name = u.Name })
            .ToList();

        CmbStatus.ItemsSource = _statuses;
        CmbStatus.DisplayMember = "Name";
        CmbCustomerType.ItemsSource = _customerTypes;
        CmbCustomerType.DisplayMember = "Name";
        CmbCategory.ItemsSource = _categories;
        CmbCategory.DisplayMember = "Name";
        CmbOrgType.ItemsSource = _orgTypes;
        CmbOrgType.DisplayMember = "Name";
        CmbTrade.ItemsSource = _trades;
        CmbTrade.DisplayMember = "Name";
    }

    private void FillBaseInfoFields(CustOrganization item)
    {
        TxtName.Text = item.Name;
        TxtAddress.Text = item.Address;
        TxtZipcode.Text = item.Zipcode;

        // 销售渠道（匹配老系统：禁用TextBox显示名称，Tag存储ID）
        _selectedChannelId = item.Channel?.ToString() ?? "";
        TxtChannelName.Text = _channels.FirstOrDefault(c => c.ChannelId == item.Channel)?.Name ?? "";

        // 业务人员（多选，逗号分隔 ID/姓名，匹配老系统 ModifySalesButton）
        LoadSales(item.Sales);

        // 负责部门（匹配老系统：禁用TextBox显示名称，存储ID）
        _selectedOrgId = item.OrganizationId ?? "";
        var orgName = _db.SysOrganizations
            .Where(o => o.OrganizationId == item.OrganizationId)
            .Select(o => o.Name).FirstOrDefault();
        TxtOrgName.Text = orgName ?? item.OrganizationId ?? "";

        CmbStatus.SelectedItem = _statuses.FirstOrDefault(d => d.DictionaryId == item.Status);
        CmbCustomerType.SelectedItem = _customerTypes.FirstOrDefault(d => d.DictionaryId == item.CustomerType);
        CmbCategory.SelectedItem = _categories.FirstOrDefault(d => d.DictionaryId == item.CustomerCategory);
        CmbOrgType.SelectedItem = _orgTypes.FirstOrDefault(d => d.DictionaryId == item.OrganizationType);
        CmbTrade.SelectedItem = _trades.FirstOrDefault(d => d.DictionaryId == item.Trade);
    }

    private void LoadContacts()
    {
        if (_custId <= 0) return;
        var contacts = _db.CustConnectionPeople
            .Where(c => c.CustId == _custId)
            .OrderBy(c => c.Name)
            .ToList();
        gridContacts.ItemsSource = contacts;
    }

    private void LoadContracts()
    {
        if (_custId <= 0) return;
        var custIdStr = _custId.ToString();
        var contracts = _db.ContractBaseInfos
            .Where(c => c.Customers != null && c.Customers.Contains(custIdStr))
            .OrderByDescending(c => c.CreateTime)
            .ToList();

        // 关联填充 ChannelName（匹配老系统 ContractGrid 的销售渠道列）
        var channelIds = contracts.Where(c => c.ChannelId.HasValue).Select(c => c.ChannelId.Value).Distinct().ToList();
        if (channelIds.Count > 0)
        {
            var channelMap = _db.CustChannels
                .Where(ch => channelIds.Contains(ch.ChannelId))
                .ToDictionary(ch => ch.ChannelId, ch => ch.Name);
            foreach (var c in contracts)
            {
                if (c.ChannelId.HasValue && channelMap.TryGetValue(c.ChannelId.Value, out var name))
                    c.ChannelName = name;
            }
        }

        gridContracts.ItemsSource = contracts;
    }

    #endregion

    #region 工具栏事件 (匹配老系统 myToolbar_ToolbarAction)

    private void ToolbarCreate_Click(object sender, RoutedEventArgs e)
    {
        switch (_nowTab)
        {
            case "BaseInfoTabItem": CreateBaseInfo(); break;
            case "CPTabItem": CreateContact(); break;
            case "ContractTabItem":
                MessageBox.Show("合同由项目自动创建，请到项目管理中新增项目。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                break;
        }
    }

    private void ToolbarModify_Click(object sender, RoutedEventArgs e)
    {
        switch (_nowTab)
        {
            case "BaseInfoTabItem": BeginBaseInfoEdit(); break;
            case "CPTabItem": ModifyContact(); break;
            case "ContractTabItem": ModifyContract(); break;
        }
    }

    private void ToolbarDelete_Click(object sender, RoutedEventArgs e)
    {
        switch (_nowTab)
        {
            case "BaseInfoTabItem": DeleteBaseInfo(); break;
            case "CPTabItem": DeleteContact(); break;
            case "ContractTabItem": DeleteContract(); break;
        }
    }

    private void ToolbarSave_Click(object sender, RoutedEventArgs e)
    {
        switch (_nowTab)
        {
            case "BaseInfoTabItem": SaveBaseInfo(); break;
            case "CPTabItem": SaveContact(); break;
        }
    }

    private void ToolbarCancel_Click(object sender, RoutedEventArgs e)
    {
        switch (_nowTab)
        {
            case "BaseInfoTabItem": CancelBaseInfoEdit(); break;
            case "CPTabItem": CancelContactEdit(); break;
        }
    }

    #endregion

    #region 基本信息 - 新增/编辑/删除/保存/取消 (匹配老系统 ToolBarInCustInf)

    /// <summary>
    /// 新增客户：清空表单，进入编辑模式（匹配老系统 Create 操作）
    /// </summary>
    private void CreateBaseInfo()
    {
        _custId = -1;
        _isNewCustomer = true;
        ClearBaseInfoFields();
        BeginBaseInfoEdit();
    }

    private void BeginBaseInfoEdit()
    {
        _isEditingBaseInfo = true;
        SetBaseInfoEnabled(true);
        SetToolbarState();
    }

    private void CancelBaseInfoEdit()
    {
        _isEditingBaseInfo = false;
        SetBaseInfoEnabled(false);

        // 恢复原始数据
        if (_editItem != null)
            FillBaseInfoFields(_editItem);

        SetToolbarState();
    }

    private void SaveBaseInfo()
    {
        if (string.IsNullOrWhiteSpace(TxtName.Text))
        {
            MessageBox.Show("名称不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // 检查名称重复（匹配老系统）
        var duplicate = _db.CustOrganizations
            .Any(c => c.Name == TxtName.Text.Trim() && c.CustId != _custId);
        if (duplicate)
        {
            MessageBox.Show("客户名称已存在", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            if (_editItem != null)
            {
                var c = _db.CustOrganizations.Find(_editItem.CustId);
                if (c != null)
                {
                    ApplyBaseInfoToEntity(c);
                    _db.SaveChanges();
                }
            }
            else
            {
                var newCust = new CustOrganization();
                ApplyBaseInfoToEntity(newCust);
                newCust.CreateTime = DateTime.Now;
                newCust.CreateUserId = Session.CurrentUser?.UserId;
                _db.CustOrganizations.Add(newCust);
                _db.SaveChanges();
                _custId = newCust.CustId;
                // 新客户保存后才有 CustId，此时绑定附件面板
                filePanel.Bind(newCust.CustId, "/Customer/Cust");
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"保存失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        _isEditingBaseInfo = false;
        _isNewCustomer = false;
        SetBaseInfoEnabled(false);

        // 保存成功后启用联系人和合同 Tab（匹配老系统）
        tabContacts.IsEnabled = true;
        tabContracts.IsEnabled = true;

        LoadContacts();
        LoadContracts();
        SetToolbarState();

        MessageBox.Show("保存成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        DialogResult = true;
        Close();
    }

    private void DeleteBaseInfo()
    {
        if (_editItem == null) return;

        var result = MessageBox.Show($"确定要删除客户「{_editItem.Name}」吗？",
            "确认删除", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (result != MessageBoxResult.OK) return;

        var entity = _db.CustOrganizations.Find(_editItem.CustId);
        if (entity != null)
        {
            // 匹配老系统：设置为 Abort 状态而非物理删除
            entity.Status = 0; // Abort status
            _db.SaveChanges();
        }

        MessageBox.Show("删除成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        DialogResult = true;
        Close();
    }

    private void ApplyBaseInfoToEntity(CustOrganization c)
    {
        c.Name = TxtName.Text.Trim();
        c.Address = TxtAddress.Text;
        c.Zipcode = TxtZipcode.Text;
        c.Status = (short?)(CmbStatus.SelectedItem as SysDictionary)?.DictionaryId;
        c.CustomerType = (short?)(CmbCustomerType.SelectedItem as SysDictionary)?.DictionaryId;
        c.CustomerCategory = (short?)(CmbCategory.SelectedItem as SysDictionary)?.DictionaryId;
        c.OrganizationType = (short?)(CmbOrgType.SelectedItem as SysDictionary)?.DictionaryId;
        c.Trade = (short?)(CmbTrade.SelectedItem as SysDictionary)?.DictionaryId;

        // 匹配老系统：渠道/负责部门通过按钮选择；业务人员通过下拉框选择
        if (int.TryParse(_selectedChannelId, out int channelId))
            c.Channel = channelId;
        // 业务人员：多选，逗号分隔 ID/姓名
        c.Sales = string.Join(",", _selectedSalesIds);
        c.SalesName = TxtSalesName.Text;
        c.OrganizationId = _selectedOrgId;
    }

    private void SetBaseInfoEnabled(bool enabled)
    {
        TxtName.IsEnabled = enabled;
        CmbStatus.IsEnabled = enabled;
        CmbCustomerType.IsEnabled = enabled;
        CmbCategory.IsEnabled = enabled;
        CmbOrgType.IsEnabled = enabled;
        CmbTrade.IsEnabled = enabled;
        TxtAddress.IsEnabled = enabled;
        TxtZipcode.IsEnabled = enabled;
        BtnSelectChannel.IsEnabled = enabled;
        BtnSelectSales.IsEnabled = enabled;
        BtnSelectOrg.IsEnabled = enabled;
    }

    private void ClearBaseInfoFields()
    {
        TxtName.Text = "";
        TxtAddress.Text = "";
        TxtZipcode.Text = "";
        TxtChannelName.Text = "";
        _selectedSalesIds.Clear();
        TxtSalesName.Text = "";
        TxtOrgName.Text = "";
        _selectedChannelId = "";
        _selectedOrgId = "";
        CmbStatus.SelectedItem = _statuses.FirstOrDefault();
        CmbCustomerType.SelectedItem = _customerTypes.FirstOrDefault();
        CmbCategory.SelectedItem = _categories.FirstOrDefault();
        CmbOrgType.SelectedItem = _orgTypes.FirstOrDefault();
        CmbTrade.SelectedItem = _trades.FirstOrDefault();
    }

    #endregion

    #region 按钮弹窗选择 (匹配老系统 ModifyChannelButton_Click / ModifySalesButton_Click / ModifyOrganizationButton_Click)

    private void BtnSelectChannel_Click(object sender, RoutedEventArgs e)
    {
        var items = _channels.Select(c => new SelectionItem(c.ChannelId.ToString(), c.Name)).ToList();
        var win = new SelectionWindow("选择销售渠道", items, _selectedChannelId);
        if (win.ShowDialog() == true && win.SelectedItem != null)
        {
            _selectedChannelId = win.SelectedItem.Id;
            TxtChannelName.Text = win.SelectedItem.Name;
        }
    }

    /// <summary>
    /// 业务人员多选：打开 SelectionWindow 多选模式，存逗号分隔 ID/姓名
    /// （匹配老系统 ModifySalesButton_Click + MultiSelectWindow）。
    /// </summary>
    private void BtnSelectSales_Click(object sender, RoutedEventArgs e)
    {
        var items = _salesUsers.Select(u => new SelectionItem(u.UserId.ToString(), u.Name)).ToList();
        var preselected = _selectedSalesIds.Select(i => i.ToString());
        var win = new SelectionWindow("选择业务人员", items, true, preselected);
        if (win.ShowDialog() == true)
        {
            _selectedSalesIds = win.SelectedItems
                .Select(s => int.Parse(s.Id))
                .ToList();
            TxtSalesName.Text = string.Join(",", win.SelectedItems.Select(s => s.Name));
        }
    }

    /// <summary>
    /// 从逗号分隔 Sales 字符串加载多选业务人员（匹配老系统 Sales.Split(',')）。
    /// </summary>
    private void LoadSales(string salesIdsCsv)
    {
        _selectedSalesIds.Clear();
        if (string.IsNullOrEmpty(salesIdsCsv))
        {
            TxtSalesName.Text = string.Empty;
            return;
        }
        var names = new List<string>();
        foreach (var idStr in salesIdsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(idStr, out int id))
            {
                _selectedSalesIds.Add(id);
                var u = _salesUsers.FirstOrDefault(x => x.UserId == id);
                if (u != null) names.Add(u.Name);
            }
        }
        TxtSalesName.Text = string.Join(",", names);
    }

    private void BtnSelectOrg_Click(object sender, RoutedEventArgs e)
    {
        var orgs = _db.SysOrganizations.OrderBy(o => o.Name).ToList();
        var items = orgs.Select(o => new SelectionItem(o.OrganizationId, o.Name)).ToList();
        var win = new SelectionWindow("选择负责部门", items, _selectedOrgId);
        if (win.ShowDialog() == true && win.SelectedItem != null)
        {
            _selectedOrgId = win.SelectedItem.Id;
            TxtOrgName.Text = win.SelectedItem.Name;
        }
    }

    #endregion

    #region 新增向导（骨架，逻辑 Task 4 实现）

    private void BtnPrevStep_Click(object sender, RoutedEventArgs e) { }
    private void BtnNextStep_Click(object sender, RoutedEventArgs e) { }
    private void BtnWizardSave_Click(object sender, RoutedEventArgs e) { }
    private void BtnWizardExit_Click(object sender, RoutedEventArgs e) { }

    #endregion

    #region 联系人 - 新增/修改/删除/保存/取消 (匹配老系统 ToolBarInCP)

    private void CreateContact()
    {
        if (_custId <= 0)
        {
            MessageBox.Show("请先保存客户基本信息", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _editingContact = null;
        ClearContactForm();
        SetContactFormEnabled(true);
        _isEditingContact = true;
        SetToolbarState();
        TxtCpName.Focus();
    }

    private void ModifyContact()
    {
        if (gridContacts.GetFocusedRow() is not CustConnectionPerson cp)
        {
            MessageBox.Show("请先选择要修改的联系人", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _editingContact = cp;
        FillContactForm(cp);
        SetContactFormEnabled(true);
        _isEditingContact = true;
        SetToolbarState();
        TxtCpName.Focus();
    }

    private void DeleteContact()
    {
        if (gridContacts.GetFocusedRow() is not CustConnectionPerson cp)
        {
            MessageBox.Show("请先选择要删除的联系人", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var result = MessageBox.Show($"确定要删除联系人「{cp.Name}」吗？",
            "确认删除", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (result != MessageBoxResult.OK) return;

        var entity = _db.CustConnectionPeople.Find(cp.Id);
        if (entity != null)
        {
            _db.CustConnectionPeople.Remove(entity);
            _db.SaveChanges();
        }

        LoadContacts();
        ClearContactForm();
        SetToolbarState();
    }

    private void SaveContact()
    {
        if (string.IsNullOrWhiteSpace(TxtCpName.Text))
        {
            MessageBox.Show("姓名不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_editingContact != null)
        {
            var cp = _db.CustConnectionPeople.Find(_editingContact.Id);
            if (cp != null)
            {
                ApplyContactFormToEntity(cp);
                _db.SaveChanges();
            }
        }
        else
        {
            var newCp = new CustConnectionPerson
            {
                CustId = _custId,
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId
            };
            ApplyContactFormToEntity(newCp);
            _db.CustConnectionPeople.Add(newCp);
            _db.SaveChanges();
        }

        _isEditingContact = false;
        SetContactFormEnabled(false);
        LoadContacts();
        SetToolbarState();
        MessageBox.Show("联系人保存成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void CancelContactEdit()
    {
        _isEditingContact = false;
        SetContactFormEnabled(false);

        if (gridContacts.GetFocusedRow() is CustConnectionPerson cp)
            FillContactForm(cp);
        else
            ClearContactForm();

        SetToolbarState();
    }

    private void GridContacts_FocusedRowChanged(object sender, FocusedRowChangedEventArgs e)
    {
        if (_isEditingContact) return;

        if (gridContacts.GetFocusedRow() is CustConnectionPerson cp)
            FillContactForm(cp);
        else
            ClearContactForm();

        SetToolbarState();
    }

    private void FillContactForm(CustConnectionPerson cp)
    {
        TxtCpName.Text = cp.Name;
        RbCpMale.IsChecked = cp.Sex != "女";
        RbCpFemale.IsChecked = cp.Sex == "女";
        TxtCpOfficePhone.Text = cp.OfficePhone;
        TxtCpEmail.Text = cp.Email;
        TxtCpCellphone.Text = cp.Cellphone;
        TxtCpQq.Text = cp.Qq;
        TxtCpMsn.Text = cp.Msn;
        TxtCpEnglishName.Text = cp.EnglishName;
        DatCpBirthday.DateTime = cp.Birthday ?? DateTime.Now;
        TxtCpDepartment.Text = cp.Department;
        TxtCpPost.Text = cp.Post;
        TxtCpAddress.Text = cp.Address;
        TxtCpDes.Text = cp.Des;
    }

    private void ClearContactForm()
    {
        TxtCpName.Text = "";
        RbCpMale.IsChecked = true;
        RbCpFemale.IsChecked = false;
        TxtCpOfficePhone.Text = "";
        TxtCpEmail.Text = "";
        TxtCpCellphone.Text = "";
        TxtCpQq.Text = "";
        TxtCpMsn.Text = "";
        TxtCpEnglishName.Text = "";
        DatCpBirthday.EditValue = null;
        TxtCpDepartment.Text = "";
        TxtCpPost.Text = "";
        TxtCpAddress.Text = "";
        TxtCpDes.Text = "";
    }

    private void ApplyContactFormToEntity(CustConnectionPerson cp)
    {
        cp.Name = TxtCpName.Text;
        cp.Sex = RbCpFemale.IsChecked == true ? "女" : "男";
        cp.OfficePhone = TxtCpOfficePhone.Text;
        cp.Email = TxtCpEmail.Text;
        cp.Cellphone = TxtCpCellphone.Text;
        cp.Qq = TxtCpQq.Text;
        cp.Msn = TxtCpMsn.Text;
        cp.EnglishName = TxtCpEnglishName.Text;
        cp.Birthday = DatCpBirthday.DateTime;
        cp.Department = TxtCpDepartment.Text;
        cp.Post = TxtCpPost.Text;
        cp.Address = TxtCpAddress.Text;
        cp.Des = TxtCpDes.Text;
    }

    private void SetContactFormEnabled(bool enabled)
    {
        TxtCpName.IsEnabled = enabled;
        RbCpMale.IsEnabled = enabled;
        RbCpFemale.IsEnabled = enabled;
        TxtCpOfficePhone.IsEnabled = enabled;
        TxtCpEmail.IsEnabled = enabled;
        TxtCpCellphone.IsEnabled = enabled;
        TxtCpQq.IsEnabled = enabled;
        TxtCpMsn.IsEnabled = enabled;
        TxtCpEnglishName.IsEnabled = enabled;
        DatCpBirthday.IsEnabled = enabled;
        TxtCpDepartment.IsEnabled = enabled;
        TxtCpPost.IsEnabled = enabled;
        TxtCpAddress.IsEnabled = enabled;
        TxtCpDes.IsEnabled = enabled;
        gridContacts.IsEnabled = !enabled;
    }

    #endregion

    #region 合同 - 新增/修改/删除 (匹配老系统 ToolBarInProject)

    private void ModifyContract()
    {
        if (gridContracts.GetFocusedRow() is not ContractBaseInfo contract)
        {
            MessageBox.Show("请先选择要修改的合同", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        using var db = new SageLightDbContext();
        var entity = db.ContractBaseInfos.Find(contract.ContractId);
        if (entity == null) return;

        var window = new ContractWindow(entity);
        window.ShowDialog();
        if (window.HasSavedChanges)
            LoadContracts();
    }

    private void DeleteContract()
    {
        if (gridContracts.GetFocusedRow() is not ContractBaseInfo contract)
        {
            MessageBox.Show("请先选择要删除的合同", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var result = MessageBox.Show($"确定要删除合同「{contract.Name}」吗？",
            "确认删除", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (result != MessageBoxResult.OK) return;

        using var db = new SageLightDbContext();
        var entity = db.ContractBaseInfos.Find(contract.ContractId);
        if (entity != null)
        {
            db.ContractBaseInfos.Remove(entity);
            db.SaveChanges();
        }

        LoadContracts();
    }

    /// <summary>
    /// 右键菜单 - 修改合同
    /// </summary>
    private void MenuContractModify_Click(object sender, RoutedEventArgs e)
    {
        ModifyContract();
    }

    /// <summary>
    /// 右键菜单 - 删除合同
    /// </summary>
    private void MenuContractDelete_Click(object sender, RoutedEventArgs e)
    {
        DeleteContract();
    }

    private void ModifyContractCommand_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        ModifyContract();
    }

    private void DeleteContractCommand_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        DeleteContract();
    }

    private void OpenContractCommand_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        if (e.Parameter is int contractId)
        {
            OpenContract(contractId);
            return;
        }

        if (e.Parameter != null && int.TryParse(e.Parameter.ToString(), out contractId))
        {
            OpenContract(contractId);
        }
    }

    /// <summary>
    /// 合同编号超链接点击（匹配老系统 ContractHyperLink_Click）
    /// 打开合同编辑窗口
    /// </summary>
    private void ContractHyperLink_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Documents.Hyperlink hyperlink)
            return;

        if (hyperlink.Tag is not int contractId)
            return;

        OpenContract(contractId);
    }

    private void OpenContract(int contractId)
    {
        using var db = new SageLightDbContext();
        var entity = db.ContractBaseInfos.Find(contractId);
        if (entity == null) return;

        var window = new ContractWindow(entity);
        window.ShowDialog();
        if (window.HasSavedChanges)
            LoadContracts();
    }

    #endregion
}
