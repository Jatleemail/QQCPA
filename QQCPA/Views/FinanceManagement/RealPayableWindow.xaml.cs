using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.FinanceManagement;

public partial class RealPayableWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly FinaRealPayable? _editItem;
    private readonly string _moduleCode;
    private bool _isEditing;

    private List<SysDictionary> _payWays = new();
    private List<SysInstitution> _institutions = new();
    private List<BankAccount> _accounts = new();

    /// <summary>
    /// 实付编辑窗口 (匹配老系统 PayableInfoWindow)
    /// </summary>
    public RealPayableWindow(FinaRealPayable? item = null, string moduleCode = "")
    {
        InitializeComponent();
        _editItem = item;
        _moduleCode = moduleCode;

        LoadComboBoxData();

        if (item != null)
        {
            Title = item.Title ?? "实付编辑";
            FillFormFields(item);
            filePanel.Bind(item.RealPayableId, "/Finance/RealPayable");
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
        BtnToolbarCreate.Tag = string.IsNullOrEmpty(_moduleCode) || Session.CanCreate(permCode);
        BtnToolbarModify.Tag = string.IsNullOrEmpty(_moduleCode) || Session.CanModify(permCode);
        BtnToolbarDelete.Tag = string.IsNullOrEmpty(_moduleCode) || Session.CanDelete(permCode);
        BtnToolbarSave.Tag = BtnToolbarCreate.Tag is true || BtnToolbarModify.Tag is true;
        BtnToolbarCancel.Tag = BtnToolbarSave.Tag;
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
        _payWays = _db.SysDictionaries
            .Where(d => d.TableName == "Fina_RealPayable" && d.Type == "RealPayableWay")
            .OrderBy(d => d.Sort).ToList();
        _institutions = _db.SysInstitutions.OrderBy(i => i.Name).ToList();
        _accounts = _db.BankAccounts.OrderBy(a => a.AccountName).ToList();

        CmbPayWay.ItemsSource = _payWays;
        CmbPayWay.DisplayMember = "Name";
        CmbInstitution.ItemsSource = _institutions;
        CmbInstitution.DisplayMember = "Name";
        CmbAccount.ItemsSource = _accounts;
        CmbAccount.DisplayMember = "AccountName";
    }

    private void FillFormFields(FinaRealPayable item)
    {
        TxtTitle.Text = item.Title;
        TxtAmount.Text = item.Amount?.ToString("F2");
        TxtPayTarget.Text = item.PayableTarget;
        TxtSerial.Text = item.SerialNumber;
        TxtDesc.Text = item.Description;
        DatPayTime.DateTime = item.PayableTime ?? DateTime.Now;

        CmbPayWay.SelectedItem = _payWays.FirstOrDefault(d => d.DictionaryId == item.RealPayableWay);
        CmbInstitution.SelectedItem = _institutions.FirstOrDefault(i => i.InstitutionId == item.InstitutionId);
        CmbAccount.SelectedItem = _accounts.FirstOrDefault(a => a.AccountId == item.AccountId);
    }

    #endregion

    #region 工具栏事件

    private void ToolbarCreate_Click(object sender, RoutedEventArgs e)
    {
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

        var result = MessageBox.Show($"确定要删除付款「{_editItem.Title}」吗？",
            "确认删除", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (result != MessageBoxResult.OK) return;

        var entity = _db.FinaRealPayables.Find(_editItem.RealPayableId);
        if (entity != null)
        {
            _db.FinaRealPayables.Remove(entity);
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
            MessageBox.Show("款项不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_editItem != null)
        {
            var p = _db.FinaRealPayables.Find(_editItem.RealPayableId);
            if (p != null)
            {
                ApplyFormToEntity(p);
                _db.SaveChanges();
            }
        }
        else
        {
            var newPayable = new FinaRealPayable
            {
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId ?? 0,
                RelationId = Guid.NewGuid().ToString()
            };
            ApplyFormToEntity(newPayable);
            _db.FinaRealPayables.Add(newPayable);
            _db.SaveChanges();
            filePanel.Bind(newPayable.RealPayableId, "/Finance/RealPayable");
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

    private void ApplyFormToEntity(FinaRealPayable p)
    {
        p.Title = TxtTitle.Text;
        p.Amount = decimal.TryParse(TxtAmount.Text, out var a) ? a : 0;
        p.RealPayableWay = (short?)(CmbPayWay.SelectedItem as SysDictionary)?.DictionaryId;
        p.PayableTarget = TxtPayTarget.Text;
        p.InstitutionId = (CmbInstitution.SelectedItem as SysInstitution)?.InstitutionId;
        p.AccountId = (CmbAccount.SelectedItem as BankAccount)?.AccountId;
        p.SerialNumber = TxtSerial.Text;
        p.PayableTime = DatPayTime.DateTime;
        p.Description = TxtDesc.Text;
    }

    private void SetFormEnabled(bool enabled)
    {
        TxtTitle.IsEnabled = enabled;
        TxtAmount.IsEnabled = enabled;
        TxtPayTarget.IsEnabled = enabled;
        TxtSerial.IsEnabled = enabled;
        TxtDesc.IsEnabled = enabled;
        DatPayTime.IsEnabled = enabled;
        CmbPayWay.IsEnabled = enabled;
        CmbInstitution.IsEnabled = enabled;
        CmbAccount.IsEnabled = enabled;
    }

    private void ClearFormFields()
    {
        TxtTitle.Text = "";
        TxtAmount.Text = "";
        TxtPayTarget.Text = "";
        TxtSerial.Text = "";
        TxtDesc.Text = "";
        DatPayTime.DateTime = DateTime.Now;
        CmbPayWay.SelectedItem = null;
        CmbInstitution.SelectedItem = null;
        CmbAccount.SelectedItem = null;
    }

    #endregion
}
