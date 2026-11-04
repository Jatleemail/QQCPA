using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.FinanceManagement;

public partial class HasPayableWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly FinaHasPayable? _editItem;
    private readonly string _moduleCode;
    private bool _isEditing;

    private List<SysDictionary> _payTypes = new();
    private List<SysDictionary> _targetTypes = new();
    private List<FinaRealPayable> _realPayables = new();
    private List<ContractBaseInfo> _contracts = new();
    private List<ProjBaseInfo> _projects = new();

    public HasPayableWindow(FinaHasPayable? item = null, string moduleCode = "")
    {
        InitializeComponent();
        _editItem = item;
        _moduleCode = moduleCode;

        LoadComboBoxData();
        if (item != null) { Title = item.Title ?? "已付信息编辑"; FillFormFields(item); filePanel.Bind(item.HasPayableId, "/Finance/HasPayable"); }
        ApplyPermissions();
        SetToolbarState();
        if (item == null) ToolbarCreate_Click(this, new RoutedEventArgs());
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
        // 老系统 DictionaryModel 的键：Fina_HasPayableType / Fina_HasPayableTargetType
        _payTypes = _db.SysDictionaries.Where(d => d.TableName == "Fina_HasPayableType" && d.Type == "HasPayableType").OrderBy(d => d.Sort).ToList();
        _targetTypes = _db.SysDictionaries.Where(d => d.TableName == "Fina_HasPayableTargetType" && d.Type == "HasPayableTargetType").OrderBy(d => d.Sort).ToList();
        _realPayables = _db.FinaRealPayables.OrderByDescending(r => r.CreateTime).ToList();
        _contracts = _db.ContractBaseInfos.OrderByDescending(c => c.SignDate).ToList();
        _projects = _db.ProjBaseInfos.OrderBy(p => p.Name).ToList();
        CmbPayType.ItemsSource = _payTypes; CmbPayType.DisplayMember = "Name";
        CmbTargetType.ItemsSource = _targetTypes; CmbTargetType.DisplayMember = "Name";
        CmbRealPayable.ItemsSource = _realPayables; CmbRealPayable.DisplayMember = "Title";
        CmbContract.ItemsSource = _contracts; CmbContract.DisplayMember = "Name";
        CmbProject.ItemsSource = _projects; CmbProject.DisplayMember = "Name";
    }

    private void FillFormFields(FinaHasPayable item)
    {
        TxtTitle.Text = item.Title; TxtAmount.Text = item.Amount?.ToString("F2");
        TxtBalance.Text = item.BalanceAmount?.ToString("F2");
        TxtTargetOther.Text = item.HasPayableTargetAnother; TxtDesc.Text = item.Description;
        DatPayDate.DateTime = item.HasPayableDate ?? DateTime.Now;
        CmbPayType.SelectedItem = _payTypes.FirstOrDefault(d => d.DictionaryId == item.HasPayableType);
        CmbTargetType.SelectedItem = _targetTypes.FirstOrDefault(d => d.DictionaryId == item.HasPayableTargetType);
        CmbRealPayable.SelectedItem = _realPayables.FirstOrDefault(r => r.RealPayableId == item.RealPayableId);
        CmbContract.SelectedItem = _contracts.FirstOrDefault(c => c.ContractId == item.ContractId);
        CmbProject.SelectedItem = _projects.FirstOrDefault(p => p.ProjectId == item.ProjectId);
        TxtNumber.Text = string.IsNullOrWhiteSpace(item.HasPayableNumber)
            ? "（历史记录无编号）"
            : item.HasPayableNumber;
    }

    private void ToolbarCreate_Click(object sender, RoutedEventArgs e) { ClearFormFields(); SetFormEnabled(true); _isEditing = true; SetToolbarState(); }
    private void ToolbarModify_Click(object sender, RoutedEventArgs e) { if (_editItem == null) return; SetFormEnabled(true); _isEditing = true; SetToolbarState(); }

    private void ToolbarSave_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtTitle.Text)) { MessageBox.Show("款项不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        if (_editItem != null)
        { var p = _db.FinaHasPayables.Find(_editItem.HasPayableId); if (p != null) { ApplyFormToEntity(p); _db.SaveChanges(); } }
        else
        {
            var n = new FinaHasPayable { CreateTime = DateTime.Now, CreateUserId = Session.CurrentUser?.UserId };
            ApplyFormToEntity(n);
            if (string.IsNullOrWhiteSpace(n.HasPayableNumber))
                n.HasPayableNumber = FinanceNumberService.NextNumber(
                    _db, FinanceRecordKind.HasPayable);
            _db.FinaHasPayables.Add(n);
            _db.SaveChanges();
            filePanel.Bind(n.HasPayableId, "/Finance/HasPayable");
        }
        _isEditing = false; SetFormEnabled(false); SetToolbarState();
        MessageBox.Show("保存成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        DialogResult = true; Close();
    }

    private void ToolbarCancel_Click(object sender, RoutedEventArgs e)
    { _isEditing = false; SetFormEnabled(false); if (_editItem != null) FillFormFields(_editItem); else ClearFormFields(); SetToolbarState(); }

    private void ApplyFormToEntity(FinaHasPayable p)
    {
        p.Title = TxtTitle.Text; p.Amount = decimal.TryParse(TxtAmount.Text, out var a) ? a : 0;
        p.BalanceAmount = decimal.TryParse(TxtBalance.Text, out var b) ? b : 0;
        p.HasPayableDate = DatPayDate.DateTime; p.Description = TxtDesc.Text;
        p.HasPayableTargetAnother = TxtTargetOther.Text;
        p.HasPayableType = (short?)(CmbPayType.SelectedItem as SysDictionary)?.DictionaryId;
        p.HasPayableTargetType = (short?)(CmbTargetType.SelectedItem as SysDictionary)?.DictionaryId;
        p.RealPayableId = (CmbRealPayable.SelectedItem as FinaRealPayable)?.RealPayableId;
        p.ContractId = (CmbContract.SelectedItem as ContractBaseInfo)?.ContractId;
        p.ProjectId = (CmbProject.SelectedItem as ProjBaseInfo)?.ProjectId;
    }

    private void SetFormEnabled(bool enabled)
    {
        TxtTitle.IsEnabled = enabled; TxtAmount.IsEnabled = enabled; TxtBalance.IsEnabled = enabled;
        TxtTargetOther.IsEnabled = enabled; TxtDesc.IsEnabled = enabled; DatPayDate.IsEnabled = enabled;
        CmbPayType.IsEnabled = enabled; CmbTargetType.IsEnabled = enabled;
        CmbRealPayable.IsEnabled = enabled; CmbContract.IsEnabled = enabled; CmbProject.IsEnabled = enabled;
    }

    private void ClearFormFields()
    {
        TxtTitle.Text = ""; TxtAmount.Text = ""; TxtBalance.Text = ""; TxtTargetOther.Text = ""; TxtDesc.Text = "";
        TxtNumber.Text = "保存后自动生成";
        DatPayDate.DateTime = DateTime.Now;
        CmbPayType.SelectedItem = null; CmbTargetType.SelectedItem = null;
        CmbRealPayable.SelectedItem = null; CmbContract.SelectedItem = null; CmbProject.SelectedItem = null;
    }
}
