using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.FinanceManagement;

public partial class RealCollectionInfoWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly FinaRealCollection? _editItem;
    private readonly string _moduleCode;
    private int _realCollectionId;
    private bool _isEditing;

    private List<SysInstitution> _institutions = new();
    private List<BankAccount> _accounts = new();

    // 已收信息列表
    public class HasReceivedDisplay
    {
        public int HasReceivedId { get; set; }
        public string Title { get; set; }
        public decimal? Amount { get; set; }
        public string ContractName { get; set; }
        public string ProjectName { get; set; }
        public string Description { get; set; }
        public DateTime? PaymentsReceivedDate { get; set; }
    }

    /// <summary>
    /// 实收编辑窗口 (匹配老系统 RealCollectionInfoWindow)
    /// </summary>
    public RealCollectionInfoWindow(FinaRealCollection? item = null, string moduleCode = "")
    {
        InitializeComponent();
        _editItem = item;
        _realCollectionId = item?.RealCollectionId ?? -1;
        _moduleCode = moduleCode;

        LoadComboBoxData();

        if (item != null)
        {
            Title = item.Title ?? "实收编辑";
            FillFormFields(item);
            LoadHasReceived();
            filePanel.Bind(item.RealCollectionId, "/Finance/RealCollection");
        }

        ApplyPermissions();
        SetToolbarState();

        if (item == null)
        {
            ToolbarCreate_Click(this, new RoutedEventArgs());
        }
    }

    #region 权限控制

    private void ApplyPermissions()
    {
        string permCode = string.IsNullOrEmpty(_moduleCode) ? "005" : _moduleCode + "001";
        bool canCreate = string.IsNullOrEmpty(_moduleCode) || Session.CanCreate(permCode);
        bool canModify = string.IsNullOrEmpty(_moduleCode) || Session.CanModify(permCode);
        bool canDelete = string.IsNullOrEmpty(_moduleCode) || Session.CanDelete(permCode);

        BtnToolbarCreate.Tag = canCreate;
        BtnToolbarModify.Tag = canModify;
        BtnToolbarDelete.Tag = canDelete;
        BtnToolbarSave.Tag = canCreate || canModify;
        BtnToolbarCancel.Tag = canCreate || canModify;
    }

    #endregion

    #region 工具栏状态

    private void SetToolbarState()
    {
        BtnToolbarCreate.Visibility = BtnToolbarCreate.Tag is true ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarModify.Visibility = BtnToolbarModify.Tag is true ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarDelete.Visibility = BtnToolbarDelete.Tag is true ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarSave.Visibility = BtnToolbarSave.Tag is true ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarCancel.Visibility = BtnToolbarCancel.Tag is true ? Visibility.Visible : Visibility.Collapsed;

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
        _institutions = _db.SysInstitutions.OrderBy(i => i.Name).ToList();
        _accounts = _db.BankAccounts.OrderBy(a => a.AccountName).ToList();

        CmbInstitution.ItemsSource = _institutions;
        CmbInstitution.DisplayMember = "Name";
        CmbAccount.ItemsSource = _accounts;
        CmbAccount.DisplayMember = "AccountName";
    }

    private void FillFormFields(FinaRealCollection item)
    {
        TxtTitle.Text = item.Title;
        TxtAmount.Text = item.Amount?.ToString("F2");
        TxtDate.DateTime = item.RealCollectionTime ?? DateTime.Now;
        TxtSerial.Text = item.SerialNumber;
        TxtDesc.Text = item.Description;

        CmbInstitution.SelectedItem = _institutions.FirstOrDefault(i => i.InstitutionId == item.InstitutionId);
        CmbAccount.SelectedItem = _accounts.FirstOrDefault(a => a.AccountId == item.AccountId);
    }

    private void LoadHasReceived()
    {
        if (_realCollectionId <= 0) return;

        var details = _db.FinaHasReceiveds
            .Where(h => h.RealCollectionId == _realCollectionId)
            .OrderBy(h => h.CreateTime)
            .Select(h => new HasReceivedDisplay
            {
                HasReceivedId = h.HasReceivedId,
                Title = h.Title,
                Amount = h.Amount,
                ContractName = _db.ContractBaseInfos.Where(c => c.ContractId == h.ContractId).Select(c => c.Name).FirstOrDefault() ?? "",
                ProjectName = _db.ProjBaseInfos.Where(p => p.ProjectId == h.ProjectId).Select(p => p.Name).FirstOrDefault() ?? "",
                Description = h.Description,
                PaymentsReceivedDate = h.PaymentsReceivedDate
            })
            .ToList();

        hasReceivedGrid.ItemsSource = details;
    }

    #endregion

    #region 工具栏事件

    private void ToolbarCreate_Click(object sender, RoutedEventArgs e)
    {
        _realCollectionId = -1;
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

        var result = MessageBox.Show($"确定要删除实收「{_editItem.Title}」吗？",
            "确认删除", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (result != MessageBoxResult.OK) return;

        var entity = _db.FinaRealCollections.Find(_editItem.RealCollectionId);
        if (entity != null)
        {
            _db.FinaRealCollections.Remove(entity);
            _db.SaveChanges();
        }

        MessageBox.Show("删除成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        DialogResult = true;
        Close();
    }

    private void ToolbarSave_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtTitle.Text))
        {
            MessageBox.Show("实收内容不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_editItem != null)
        {
            var p = _db.FinaRealCollections.Find(_editItem.RealCollectionId);
            if (p != null)
            {
                ApplyFormToEntity(p);
                _db.SaveChanges();
            }
        }
        else
        {
            var newCollection = new FinaRealCollection
            {
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId,
                RelationId = Guid.NewGuid().ToString()
            };
            ApplyFormToEntity(newCollection);
            _db.FinaRealCollections.Add(newCollection);
            _db.SaveChanges();
            _realCollectionId = newCollection.RealCollectionId;
            filePanel.Bind(newCollection.RealCollectionId, "/Finance/RealCollection");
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

    private void ApplyFormToEntity(FinaRealCollection c)
    {
        c.Title = TxtTitle.Text;
        c.Amount = decimal.TryParse(TxtAmount.Text, out var a) ? a : 0;
        c.RealCollectionTime = TxtDate.DateTime;
        c.SerialNumber = TxtSerial.Text;
        c.Description = TxtDesc.Text;
        c.InstitutionId = (CmbInstitution.SelectedItem as SysInstitution)?.InstitutionId;
        c.AccountId = (CmbAccount.SelectedItem as BankAccount)?.AccountId;
    }

    private void SetFormEnabled(bool enabled)
    {
        TxtTitle.IsEnabled = enabled;
        TxtAmount.IsEnabled = enabled;
        TxtDate.IsEnabled = enabled;
        TxtSerial.IsEnabled = enabled;
        TxtDesc.IsEnabled = enabled;
        CmbInstitution.IsEnabled = enabled;
        CmbAccount.IsEnabled = enabled;
    }

    private void ClearFormFields()
    {
        TxtTitle.Text = "";
        TxtAmount.Text = "";
        TxtDate.DateTime = DateTime.Now;
        TxtSerial.Text = "";
        TxtDesc.Text = "";
        CmbInstitution.SelectedItem = null;
        CmbAccount.SelectedItem = null;
    }

    #endregion

    #region 已收信息操作

    private void EditHasReceived_Click(object sender, RoutedEventArgs e)
    {
        var row = hasReceivedGrid.GetFocusedRow() as HasReceivedDisplay;
        if (row == null) return;

        using var db = new SageLightDbContext();
        var entity = db.FinaHasReceiveds.Find(row.HasReceivedId);
        if (entity != null)
        {
            var window = new HasReceivedWindow(entity, _moduleCode);
            if (window.ShowDialog() == true) LoadHasReceived();
        }
    }

    private void DeleteHasReceived_Click(object sender, RoutedEventArgs e)
    {
        var row = hasReceivedGrid.GetFocusedRow() as HasReceivedDisplay;
        if (row == null) return;

        var result = MessageBox.Show($"确定要删除已收信息「{row.Title}」吗？",
            "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        using var db = new SageLightDbContext();
        var entity = db.FinaHasReceiveds.Find(row.HasReceivedId);
        if (entity != null)
        {
            db.FinaHasReceiveds.Remove(entity);
            db.SaveChanges();
            LoadHasReceived();
        }
    }

    #endregion
}
