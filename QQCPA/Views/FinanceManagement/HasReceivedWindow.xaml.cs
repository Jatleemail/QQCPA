using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.FinanceManagement;

public partial class HasReceivedWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly FinaHasReceived? _editItem;
    private readonly string _moduleCode;
    private bool _isEditing;

    private List<FinaRealCollection> _realCollections = new();
    private List<ContractBaseInfo> _contracts = new();
    private List<ProjBaseInfo> _projects = new();

    public HasReceivedWindow(FinaHasReceived? item = null, string moduleCode = "")
    {
        InitializeComponent();
        _editItem = item;
        _moduleCode = moduleCode;

        LoadComboBoxData();

        if (item != null)
        {
            Title = item.Title ?? "已收信息编辑";
            FillFormFields(item);
            filePanel.Bind(item.HasReceivedId, "/Finance/HasReceived");
        }

        ApplyPermissions();
        SetToolbarState();

        if (item == null)
            ToolbarCreate_Click(this, new RoutedEventArgs());
    }

    private void ApplyPermissions()
    {
        string permCode = string.IsNullOrEmpty(_moduleCode) ? "005" : _moduleCode + "001";
        BtnToolbarCreate.Tag = string.IsNullOrEmpty(_moduleCode) || Session.CanCreate(permCode);
        BtnToolbarModify.Tag = string.IsNullOrEmpty(_moduleCode) || Session.CanModify(permCode);
        BtnToolbarSave.Tag = BtnToolbarCreate.Tag is true || BtnToolbarModify.Tag is true;
        BtnToolbarCancel.Tag = BtnToolbarSave.Tag;
    }

    private void SetToolbarState()
    {
        BtnToolbarCreate.IsEnabled = !_isEditing;
        BtnToolbarModify.IsEnabled = !_isEditing && _editItem != null;
        BtnToolbarSave.IsEnabled = _isEditing;
        BtnToolbarCancel.IsEnabled = _isEditing;
    }

    private void LoadComboBoxData()
    {
        _realCollections = _db.FinaRealCollections.OrderByDescending(r => r.CreateTime).ToList();
        _contracts = _db.ContractBaseInfos.OrderByDescending(c => c.SignDate).ToList();
        _projects = _db.ProjBaseInfos.OrderBy(p => p.Name).ToList();

        CmbRealCollection.ItemsSource = _realCollections;
        CmbRealCollection.DisplayMember = "Title";
        CmbContract.ItemsSource = _contracts;
        CmbContract.DisplayMember = "Name";
        CmbProject.ItemsSource = _projects;
        CmbProject.DisplayMember = "Name";
    }

    private void FillFormFields(FinaHasReceived item)
    {
        TxtTitle.Text = item.Title;
        TxtAmount.Text = item.Amount?.ToString("F2");
        TxtBalance.Text = item.BalanceAmount?.ToString("F2");
        TxtDesc.Text = item.Description;
        DatReceived.DateTime = item.PaymentsReceivedDate ?? DateTime.Now;
        CmbRealCollection.SelectedItem = _realCollections.FirstOrDefault(r => r.RealCollectionId == item.RealCollectionId);
        CmbContract.SelectedItem = _contracts.FirstOrDefault(c => c.ContractId == item.ContractId);
        CmbProject.SelectedItem = _projects.FirstOrDefault(p => p.ProjectId == item.ProjectId);
    }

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

    private void ToolbarSave_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtTitle.Text))
        {
            MessageBox.Show("款项不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_editItem != null)
        {
            var p = _db.FinaHasReceiveds.Find(_editItem.HasReceivedId);
            if (p != null) { ApplyFormToEntity(p); _db.SaveChanges(); }
        }
        else
        {
            var n = new FinaHasReceived { CreateTime = DateTime.Now, CreateUserId = Session.CurrentUser?.UserId };
            ApplyFormToEntity(n);
            _db.FinaHasReceiveds.Add(n);
            _db.SaveChanges();
            filePanel.Bind(n.HasReceivedId, "/Finance/HasReceived");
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
        if (_editItem != null) FillFormFields(_editItem); else ClearFormFields();
        SetToolbarState();
    }

    private void ApplyFormToEntity(FinaHasReceived p)
    {
        p.Title = TxtTitle.Text;
        p.Amount = decimal.TryParse(TxtAmount.Text, out var a) ? a : 0;
        p.BalanceAmount = decimal.TryParse(TxtBalance.Text, out var b) ? b : 0;
        p.Description = TxtDesc.Text;
        p.PaymentsReceivedDate = DatReceived.DateTime;
        p.RealCollectionId = (CmbRealCollection.SelectedItem as FinaRealCollection)?.RealCollectionId;
        p.ContractId = (CmbContract.SelectedItem as ContractBaseInfo)?.ContractId;
        p.ProjectId = (CmbProject.SelectedItem as ProjBaseInfo)?.ProjectId;
    }

    private void SetFormEnabled(bool enabled)
    {
        TxtTitle.IsEnabled = enabled; TxtAmount.IsEnabled = enabled;
        TxtBalance.IsEnabled = enabled; TxtDesc.IsEnabled = enabled;
        DatReceived.IsEnabled = enabled;
        CmbRealCollection.IsEnabled = enabled; CmbContract.IsEnabled = enabled; CmbProject.IsEnabled = enabled;
    }

    private void ClearFormFields()
    {
        TxtTitle.Text = ""; TxtAmount.Text = ""; TxtBalance.Text = ""; TxtDesc.Text = "";
        DatReceived.DateTime = DateTime.Now;
        CmbRealCollection.SelectedItem = null; CmbContract.SelectedItem = null; CmbProject.SelectedItem = null;
    }
}
