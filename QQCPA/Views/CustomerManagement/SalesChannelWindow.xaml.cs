using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.CustomerManagement;

public partial class SalesChannelWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly CustChannel? _editItem;
    private readonly string _moduleCode;
    private int _channelId;
    private bool _isEditing;

    // ComboBox 数据源
    private List<SysDictionary> _statuses = new();
    private List<SysDictionary> _orgTypes = new();
    private List<SysDictionary> _sources = new();

    // 业务人员多选值
    private string _selectedSaleIds = "";
    private string _selectedSaleNames = "";

    /// <summary>
    /// 销售渠道编辑窗口（匹配老系统 SalesChannelWindow 结构）
    /// </summary>
    public SalesChannelWindow(CustChannel? item = null, string moduleCode = "")
    {
        InitializeComponent();
        _editItem = item;
        _channelId = item?.ChannelId ?? -1;
        _moduleCode = moduleCode;

        LoadComboBoxData();

        if (item != null)
        {
            Title = item.Name;
            FillFormFields(item);
        }

        ApplyPermissions();
        SetToolbarState();

        // 新渠道：自动进入编辑模式（匹配老系统 Page_Loaded → Create）
        if (item == null)
        {
            ToolbarCreate_Click(this, new RoutedEventArgs());
        }
    }

    #region 权限控制 (匹配老系统 SetToobarInChannel)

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

    #region 工具栏状态管理 (匹配老系统 SetButtonStatusInChannel)

    private void SetToolbarState()
    {
        BtnToolbarCreate.Visibility = HasPermission("BtnToolbarCreate") ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarModify.Visibility = HasPermission("BtnToolbarModify") ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarDelete.Visibility = HasPermission("BtnToolbarDelete") ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarSave.Visibility = HasPermission("BtnToolbarSave") ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarCancel.Visibility = HasPermission("BtnToolbarCancel") ? Visibility.Visible : Visibility.Collapsed;

        // 匹配老系统 SetButtonStatusInChannel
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
        // 匹配老系统 DictionaryModel 双重过滤: TableName="Cust_Channel" + Type
        _statuses = _db.SysDictionaries
            .Where(d => d.TableName == "Cust_Channel" && d.Type == "Status")
            .OrderBy(d => d.Sort).ToList();
        _orgTypes = _db.SysDictionaries
            .Where(d => d.TableName == "Cust_Channel" && d.Type == "OrganizationalType")
            .OrderBy(d => d.Sort).ToList();
        _sources = _db.SysDictionaries
            .Where(d => d.TableName == "Cust_Channel" && d.Type == "CustomerSource")
            .OrderBy(d => d.Sort).ToList();

        CmbStatus.ItemsSource = _statuses;
        CmbStatus.DisplayMember = "Name";
        CmbOrgType.ItemsSource = _orgTypes;
        CmbOrgType.DisplayMember = "Name";
        CmbSource.ItemsSource = _sources;
        CmbSource.DisplayMember = "Name";
    }

    private void FillFormFields(CustChannel item)
    {
        TxtName.Text = item.Name;
        TxtDes.Text = item.Des;
        DatFoundTime.DateTime = item.FoundTime ?? DateTime.Now;

        // 业务人员：Cust_Channel.Sales 存逗号分隔的 UserID，界面显示姓名
        _selectedSaleIds = item.Sales ?? "";
        _selectedSaleNames = ResolveSalesNames(_selectedSaleIds);
        TxtSales.Text = _selectedSaleNames;

        CmbStatus.SelectedItem = _statuses.FirstOrDefault(d => d.DictionaryId == item.Status);
        CmbOrgType.SelectedItem = _orgTypes.FirstOrDefault(d => d.DictionaryId == item.OrganizationType);
        CmbSource.SelectedItem = _sources.FirstOrDefault(d => d.DictionaryId == item.Source);
    }

    private void ClearFormFields()
    {
        TxtName.Text = "";
        TxtDes.Text = "";
        TxtSales.Text = "";
        _selectedSaleIds = "";
        _selectedSaleNames = "";
        DatFoundTime.DateTime = DateTime.Now;
        CmbStatus.SelectedItem = _statuses.FirstOrDefault();
        CmbOrgType.SelectedItem = _orgTypes.FirstOrDefault();
        CmbSource.SelectedItem = _sources.FirstOrDefault();
    }

    #endregion

    #region 工具栏事件 (匹配老系统 ToolBarInCP)

    private void ToolbarCreate_Click(object sender, RoutedEventArgs e)
    {
        _channelId = -1;
        ClearFormFields();
        SetFormEnabled(true);
        _isEditing = true;
        SetToolbarState();
        TxtName.Focus();
    }

    private void ToolbarModify_Click(object sender, RoutedEventArgs e)
    {
        if (_editItem == null) return;
        SetFormEnabled(true);
        _isEditing = true;
        SetToolbarState();
        TxtName.Focus();
    }

    private void ToolbarDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_editItem == null) return;

        var result = MessageBox.Show($"确定要删除销售渠道「{_editItem.Name}」吗？",
            "确认删除", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (result != MessageBoxResult.OK) return;

        var entity = _db.CustChannels.Find(_editItem.ChannelId);
        if (entity != null)
        {
            _db.CustChannels.Remove(entity);
            _db.SaveChanges();
        }

        MessageBox.Show("删除成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        DialogResult = true;
        Close();
    }

    private void ToolbarSave_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtName.Text))
        {
            MessageBox.Show("名称不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // 名称重复检查（匹配老系统 HasSameNameItem）
        var duplicate = _db.CustChannels.Any(c => c.Name == TxtName.Text.Trim() && c.ChannelId != _channelId);
        if (duplicate)
        {
            MessageBox.Show("销售渠道名称已存在", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_editItem != null)
        {
            var c = _db.CustChannels.Find(_editItem.ChannelId);
            if (c != null)
            {
                ApplyFormToEntity(c);
                _db.SaveChanges();
            }
        }
        else
        {
            var newChannel = new CustChannel
            {
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId
            };
            ApplyFormToEntity(newChannel);
            _db.CustChannels.Add(newChannel);
            _db.SaveChanges();
            _channelId = newChannel.ChannelId;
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

        // 恢复原始数据
        if (_editItem != null)
            FillFormFields(_editItem);
        else
            ClearFormFields();

        SetToolbarState();
    }

    private void ApplyFormToEntity(CustChannel c)
    {
        c.Name = TxtName.Text.Trim();
        c.Des = TxtDes.Text;
        c.FoundTime = DatFoundTime.DateTime;
        c.Status = (short?)(CmbStatus.SelectedItem as SysDictionary)?.DictionaryId;
        c.OrganizationType = (short?)(CmbOrgType.SelectedItem as SysDictionary)?.DictionaryId;
        c.Source = (short?)(CmbSource.SelectedItem as SysDictionary)?.DictionaryId;
        c.SaleId = _selectedSaleIds;
        // 与老系统一致：Sales 列存 UserID 串（不是姓名），姓名只用于界面展示
        c.Sales = _selectedSaleIds;
    }

    /// <summary>
    /// 把 Cust_Channel.Sales（逗号分隔 UserID）翻译成逗号分隔姓名，保持原顺序。
    /// </summary>
    private string ResolveSalesNames(string ids)
    {
        var idList = (ids ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => int.TryParse(s.Trim(), out var id) ? id : 0)
            .Where(id => id > 0)
            .ToList();
        if (idList.Count == 0) return "";

        var names = _db.SysUsers
            .Where(u => idList.Contains(u.UserId))
            .Select(u => new { u.UserId, u.Name })
            .ToDictionary(u => u.UserId, u => u.Name);

        return string.Join(",", idList.Where(names.ContainsKey).Select(id => names[id]));
    }

    private void SetFormEnabled(bool enabled)
    {
        TxtName.IsEnabled = enabled;
        TxtDes.IsEnabled = enabled;
        DatFoundTime.IsEnabled = enabled;
        CmbStatus.IsEnabled = enabled;
        CmbOrgType.IsEnabled = enabled;
        CmbSource.IsEnabled = enabled;
        BtnSelectSales.IsEnabled = enabled;
    }

    #endregion

    #region 业务人员多选 (匹配老系统 ModifyUserButton_Click → MultiSelectWindow)

    private void BtnSelectSales_Click(object sender, RoutedEventArgs e)
    {
        // 业务人员 = 非"终止"的全部用户。库中 Status 为字典值(27/28/29)，
        // 旧代码误用 Status==1 导致永远查不到人，选择窗口空白。
        var users = _db.SysUsers
            .Where(u => u.Status != UserStatus.Abort)
            .OrderBy(u => u.Name)
            .Select(u => new SelectionItem(u.UserId.ToString(), u.Name))
            .ToList();

        // 预选当前已分配的业务人员
        var currentIds = _selectedSaleIds
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Where(s => !string.IsNullOrWhiteSpace(s));

        var win = new SelectionWindow("选择业务人员", users, multiSelect: true, preselectedIds: currentIds);
        if (win.ShowDialog() == true && win.SelectedItems.Count > 0)
        {
            _selectedSaleIds = string.Join(",", win.SelectedItems.Select(i => i.Id));
            _selectedSaleNames = string.Join(",", win.SelectedItems.Select(i => i.Name));
            TxtSales.Text = _selectedSaleNames;
        }
    }

    #endregion
}
