using DevExpress.Xpf.Core;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.ProjectManagement;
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

    // 项目 Tab 的 O(1) 名称查找（与 ProjectListPage.InitializeSearchControls 同口径）
    private Dictionary<int, string> _userNameLookup = new();
    private Dictionary<int, string> _serviceTypeLookup = new();
    private Dictionary<int, string> _subServiceTypeLookup = new();
    private Dictionary<short, string> _projectStatusLookup = new();

    // 新建客户默认状态（DataConfig 的 Activity）
    private short? _activeStatusId;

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

        // 新客户：直接进入两步向导
        if (_isNewCustomer)
        {
            EnterWizardMode();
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
            case "ProjectTabItem":
                SetToolbarForProjects();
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

    /// <summary>项目 Tab 只读：项目在项目模块维护，客户窗口不提供新增/修改/删除。</summary>
    private void SetToolbarForProjects()
    {
        BtnToolbarCreate.Visibility = Visibility.Collapsed;
        BtnToolbarModify.Visibility = Visibility.Collapsed;
        BtnToolbarDelete.Visibility = Visibility.Collapsed;
        BtnToolbarSave.Visibility = Visibility.Collapsed;
        BtnToolbarCancel.Visibility = Visibility.Collapsed;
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
                      : selectedTab.Name == "tabProjects" ? "ProjectTabItem"
                      : "ContractTabItem";

        if (newTab == _nowTab) return;

        // 向导模式：Tab 头已隐藏，本事件只可能由步骤条程序化切换触发，
        // 不走"未保存修改"弹窗（弹窗取消会造成步骤与内容错位）
        if (_wizardMode)
        {
            _nowTab = newTab;
            SetToolbarState();
            return;
        }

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

        // 每次切到项目 Tab 都重新查询，项目窗关闭/其他页面改动后无需额外刷新入口。
        if (newTab == "ProjectTabItem")
            LoadProjects();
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

        // 项目 Tab 名称解析字典（Level 2 服务类型 + 其直接子级子服务类型）
        var serviceTypes = _db.SysFileDictionaries
            .Where(d => d.FileType == "ServiceSystem" && d.Level == 2)
            .ToList();
        _serviceTypeLookup = serviceTypes
            .Where(s => !string.IsNullOrEmpty(s.Name))
            .GroupBy(s => s.FileDictionaryId).Select(g => g.First())
            .ToDictionary(s => s.FileDictionaryId, s => s.Name ?? "");

        var level2Ids = serviceTypes.Select(s => s.FileDictionaryId).ToList();
        _subServiceTypeLookup = _db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileType == "ServiceSystem"
                        && d.ParentId != null && level2Ids.Contains(d.ParentId.Value)
                        && !string.IsNullOrEmpty(d.Name))
            .GroupBy(d => d.FileDictionaryId).Select(g => g.First())
            .ToDictionary(d => d.FileDictionaryId, d => d.Name ?? "");

        _projectStatusLookup = _db.SysProjectDictionaries
            .Where(d => !string.IsNullOrEmpty(d.Name))
            .GroupBy(d => d.ProjectDictionaryId).Select(g => g.First())
            .ToDictionary(d => d.ProjectDictionaryId, d => d.Name ?? "");

        _userNameLookup = _salesUsers
            .Where(u => !string.IsNullOrEmpty(u.Name))
            .GroupBy(u => u.UserId).Select(g => g.First())
            .ToDictionary(u => u.UserId, u => u.Name ?? "");

        _activeStatusId = CustomerCreateService.ResolveActiveStatusId(_db);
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

    #region 项目 Tab（当前客户相关项目，只读）

    /// <summary>
    /// 加载当前客户的相关项目。口径：Proj_BaseInfo.CustomerIDs 精确包含当前客户
    /// （与项目表单的「客户」字段一致，不查合同兜底）。
    /// </summary>
    private void LoadProjects()
    {
        if (_custId <= 0)
        {
            gridProjects.ItemsSource = null;
            return;
        }

        try
        {
            var projects = CustomerProjectService.FindForCustomer(_db, _custId);
            gridProjects.ItemsSource = projects.Select(p => new ProjectListRow
            {
                ProjectId = p.ProjectId,
                ProjectNumber = p.ProjectNumber ?? "",
                Name = p.Name ?? "",
                Status = p.Status,
                StatusText = LookupProjectStatus(p.Status),
                ServiceTypeName = LookupServiceType(p.ServiceTypeId),
                SubServiceTypeName = LookupSubServiceType(p.SubServiceTypeId),
                SalesUserName = LookupUserName(p.SalesUserId),
                BeginTime = p.BeginTime,
                PmUserName = LookupUserName(p.PmuserId),
                AssistantUserName = LookupNames(p.AssistantUserIds),
                CustomerIds = p.CustomerIds,
                Model = p
            }).ToList();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"加载客户项目失败：{ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private string LookupProjectStatus(short status)
        => _projectStatusLookup.TryGetValue(status, out var name) ? name : status.ToString();

    private string LookupServiceType(int serviceTypeId)
        => _serviceTypeLookup.TryGetValue(serviceTypeId, out var name) ? name : "";

    private string LookupSubServiceType(int? subServiceTypeId)
        => subServiceTypeId.HasValue
           && _subServiceTypeLookup.TryGetValue(subServiceTypeId.Value, out var name)
            ? name : "";

    private string LookupUserName(int? userId)
        => userId.HasValue && _userNameLookup.TryGetValue(userId.Value, out var name) ? name : "";

    private string LookupNames(string? ids)
    {
        if (string.IsNullOrEmpty(ids)) return "";

        var names = new List<string>();
        foreach (var part in ids.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(part.Trim(), out var id)
                && _userNameLookup.TryGetValue(id, out var name))
                names.Add(name);
        }
        return string.Join(",", names);
    }

    /// <summary>点项目名称：打开项目窗（与 ProjectListPage 同款交互）。</summary>
    private void ProjectName_Click(object sender, MouseButtonEventArgs e) => OpenFocusedProject();

    /// <summary>双击项目行：同样打开项目窗。</summary>
    private void ProjectGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenFocusedProject();

    private void OpenFocusedProject()
    {
        if (gridProjects.GetFocusedRow() is not ProjectListRow row) return;

        // 列表行是投影结果，打开窗口要完整实体；用无跟踪查询，避免修改状态混进本窗 DbContext。
        var model = _db.ProjBaseInfos.AsNoTracking()
            .FirstOrDefault(p => p.ProjectId == row.ProjectId);
        if (model == null) return;

        if (ProjectWindowLauncher.Open(Window.GetWindow(this), model) == true)
            LoadProjects();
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
        // 进入两步向导（原逻辑 _custId=-1 但 _editItem 非空，保存会覆盖原客户——已修复）
        EnterWizardMode();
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
                newCust.Status = _activeStatusId ?? newCust.Status;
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
            using (UserAuditLogService.Suppress())
            {
                entity.Status = 0; // Abort status
                _db.SaveChanges();
            }
            UserAuditLogService.WriteExplicit("客户信息", "删除", "客户", $"{entity.Name}（标记为终止）");
        }

        MessageBox.Show("删除成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        DialogResult = true;
        Close();
    }

    private void ApplyBaseInfoToEntity(CustOrganization c)
    {
        c.Name = TxtName.Text.Trim();

        // 状态/服务类型/客户类别/负责部门/组织形式/所属行业/地址/邮编 已隐藏：
        // 这里不再写这些字段。编辑时保留数据库原值；新建实体的这些属性保持 null。
        // （新建客户的状态由 CustomerCreateService / SaveBaseInfo 的新增分支统一设为「活动」。）

        // 匹配老系统：渠道通过按钮选择；业务人员通过下拉框选择
        if (int.TryParse(_selectedChannelId, out int channelId))
            c.Channel = channelId;
        // 业务人员：多选，逗号分隔 ID/姓名
        c.Sales = string.Join(",", _selectedSalesIds);
        c.SalesName = TxtSalesName.Text;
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
        // 状态固定为「活动」；其余已隐藏字段新建时留空（编辑时由 FillBaseInfoFields 回填原值）。
        CmbStatus.SelectedItem = _statuses.FirstOrDefault(d => d.DictionaryId == _activeStatusId);
        CmbCustomerType.SelectedItem = null;
        CmbCategory.SelectedItem = null;
        CmbOrgType.SelectedItem = null;
        CmbTrade.SelectedItem = null;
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

    #region 新增向导（两步：基本信息 → 确认创建）

    /// <summary>向导期间内存暂存的联系人（未落库，最后一步与客户一起原子保存）。</summary>
    private readonly System.Collections.ObjectModel.ObservableCollection<CustConnectionPerson> _wizardContacts = new();

    /// <summary>
    /// 进入新增向导：两个入口共用——列表页「新增」打开的全新窗口（item==null），
    /// 以及已打开客户窗口的工具栏「新增」（修复原 bug：旧逻辑 _editItem 非空导致保存覆盖原客户）。
    /// 向导保存走 CustomerCreateService 的 Add 分支，永不触碰窗口原加载的客户。
    /// </summary>
    private void EnterWizardMode()
    {
        _wizardMode = true;
        _wizardStep = 0;
        _wizardContacts.Clear();
        gridContacts.ItemsSource = _wizardContacts;
        ClearBaseInfoFields();
        ClearContactForm();
        Title = "新增客户";
        // 向导模式 UI：隐藏旧工具栏/附件面板，隐藏 Tab 头，显示节点条与导航栏
        ToolbarBorder.Visibility = Visibility.Collapsed;
        filePanel.Visibility = Visibility.Collapsed;
        tabControl.ItemContainerStyle = FindResource("TabHeaderHiddenStyle") as Style;
        WizardNavBar.Visibility = Visibility.Visible;
        RefreshWizardUi();
    }

    /// <summary>按当前步刷新节点条、内容区与按钮状态。</summary>
    private void RefreshWizardUi()
    {
        FlowProgressHost.ItemsSource = CustomerWizardSteps.BuildNodes(_wizardStep);
        FlowProgressHost.Visibility = Visibility.Visible;

        bool confirmStep = _wizardStep == CustomerWizardSteps.TotalSteps - 1;
        tabControl.Visibility = confirmStep ? Visibility.Collapsed : Visibility.Visible;
        WizConfirmPanel.Visibility = confirmStep ? Visibility.Visible : Visibility.Collapsed;

        if (confirmStep)
        {
            WizSummaryText.Text =
                $"客户名称：{TxtName.Text.Trim()}\n" +
                "状态：活动\n\n" +
                "点击「保存」创建客户。";
        }
        else
        {
            // 用 SelectedItem 而不是 SelectedIndex：新增/隐藏 Tab 后索引不再等于步骤号。
            tabControl.SelectedItem = tabBaseInfo;
            ToolbarBorder.Visibility = Visibility.Collapsed;
        }

        BtnPrevStep.IsEnabled = _wizardStep > 0;
        BtnNextStep.Visibility = confirmStep ? Visibility.Collapsed : Visibility.Visible;
        BtnWizardSave.Visibility = confirmStep ? Visibility.Visible : Visibility.Collapsed;

        // 第 0 步启用基本信息表单。
        SetBaseInfoEnabled(_wizardStep == 0);
    }

    private void BtnPrevStep_Click(object sender, RoutedEventArgs e)
    {
        _wizardStep--;
        RefreshWizardUi();
    }

    private void BtnNextStep_Click(object sender, RoutedEventArgs e)
    {
        if (_wizardStep == 0)
        {
            var name = TxtName.Text.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                MessageBox.Show("名称不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (CustomerCreateService.IsDuplicateName(_db, name))
            {
                MessageBox.Show("客户名称已存在", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }
        _wizardStep++;
        RefreshWizardUi();
    }

    private void BtnWizardSave_Click(object sender, RoutedEventArgs e)
    {
        var cust = new CustOrganization
        {
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser?.UserId
        };
        ApplyBaseInfoToEntity(cust);

        // 两步向导已不再收集联系人；CustomerCreateService 负责把状态置为「活动」。
        var result = CustomerCreateService.Create(_db, cust, new List<CustConnectionPerson>());
        if (!result.Success)
        {
            MessageBox.Show($"保存失败：{result.Error}", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _custId = result.CustId;
        _wizardMode = false;
        filePanel.Bind(_custId, "/Customer/Cust");

        MessageBox.Show("保存成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        DialogResult = true;
        Close();
    }

    private void BtnWizardExit_Click(object sender, RoutedEventArgs e)
    {
        var r = MessageBox.Show("确定要退出新增向导吗？未保存的数据将丢弃。",
            "确认退出", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (r != MessageBoxResult.OK) return;

        // 退出路径不落库：未调用 CustomerCreateService，内存数据随窗口丢弃
        if (_editItem != null)
        {
            // 编辑窗内启动的向导：退出后恢复显示原客户
            _wizardMode = false;
            _wizardContacts.Clear();

            // 还原联系人编辑状态（否则残留的编辑态会把向导草稿写进原客户）
            _isEditingContact = false;
            _editingContact = null;
            SetContactFormEnabled(false);
            ClearContactForm();

            // 还原 UI
            ToolbarBorder.Visibility = Visibility.Visible;
            // 文件面板功能暂隐藏(2026-11)：这里保持 Collapsed 以配合 XAML 中的 filePanel Visibility="Collapsed"；
            // 恢复时改回 Visibility.Visible 并移除 XAML 中该属性。
            filePanel.Visibility = Visibility.Collapsed;
            WizardNavBar.Visibility = Visibility.Collapsed;
            FlowProgressHost.Visibility = Visibility.Collapsed;
            WizConfirmPanel.Visibility = Visibility.Collapsed;
            tabControl.ItemContainerStyle = null;
            tabControl.Visibility = Visibility.Visible;
            tabContacts.IsEnabled = true;
            SetBaseInfoEnabled(false);
            _initialized = false;
            tabBaseInfo.IsSelected = true;
            _initialized = true;
            _nowTab = "BaseInfoTabItem";
            Title = _editItem.Name;
            FillBaseInfoFields(_editItem);
            LoadContacts();
            SetToolbarState();
        }
        else
        {
            Close();
        }
    }

    #endregion

    #region 联系人 - 新增/修改/删除/保存/取消 (匹配老系统 ToolBarInCP)

    private void CreateContact()
    {
        if (!_wizardMode && _custId <= 0)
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

        if (_wizardMode)
        {
            // 向导模式：从内存列表移除，不落库
            _wizardContacts.Remove(cp);
            ClearContactForm();
            SetToolbarState();
            return;
        }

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

        if (_wizardMode)
        {
            // 向导模式：存内存列表，最后一步与客户一起原子落库
            if (_editingContact != null)
            {
                ApplyContactFormToEntity(_editingContact);
            }
            else
            {
                var cp = new CustConnectionPerson
                {
                    CustId = 0, // 落库时由 CustomerCreateService 经导航属性回填
                    CreateTime = DateTime.Now,
                    CreateUserId = Session.CurrentUser?.UserId
                };
                ApplyContactFormToEntity(cp);
                _wizardContacts.Add(cp);
            }

            _isEditingContact = false;
            _editingContact = null;
            SetContactFormEnabled(false);
            ClearContactForm();
            SetToolbarState();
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
