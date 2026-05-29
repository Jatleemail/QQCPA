using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.FinanceManagement;

public partial class HasPayableWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly FinaHasPayable? _editItem;
    private List<SysDictionary> _payTypes = new();
    private List<SysDictionary> _targetTypes = new();
    private List<FinaRealPayable> _realPayables = new();
    private List<ContractBaseInfo> _contracts = new();
    private List<ProjBaseInfo> _projects = new();

    public HasPayableWindow(FinaHasPayable? item = null)
    {
        InitializeComponent();
        _editItem = item;
        LoadComboBoxData();
        if (item != null)
        {
            TxtTitle.Text = item.Title;
            TxtAmount.Text = item.Amount?.ToString();
            TxtBalance.Text = item.BalanceAmount?.ToString();
            TxtTargetOther.Text = item.HasPayableTargetAnother;
            TxtDesc.Text = item.Description;
            DatPayDate.DateTime = item.HasPayableDate ?? DateTime.Now;
            CmbPayType.SelectedItem = _payTypes.FirstOrDefault(d => d.DictionaryId == item.HasPayableType);
            CmbTargetType.SelectedItem = _targetTypes.FirstOrDefault(d => d.DictionaryId == item.HasPayableTargetType);
            CmbRealPayable.SelectedItem = _realPayables.FirstOrDefault(r => r.RealPayableId == item.RealPayableId);
            CmbContract.SelectedItem = _contracts.FirstOrDefault(c => c.ContractId == item.ContractId);
            CmbProject.SelectedItem = _projects.FirstOrDefault(p => p.ProjectId == item.ProjectId);
        }
    }

    private void LoadComboBoxData()
    {
        _payTypes = _db.SysDictionaries.Where(d => d.Type == DictType.HasPayableType).OrderBy(d => d.Sort).ToList();
        _targetTypes = _db.SysDictionaries.Where(d => d.Type == DictType.HasPayableTargetType).OrderBy(d => d.Sort).ToList();
        _realPayables = _db.FinaRealPayables.OrderByDescending(r => r.CreateTime).ToList();
        _contracts = _db.ContractBaseInfos.OrderByDescending(c => c.SignDate).ToList();
        _projects = _db.ProjBaseInfos.OrderBy(p => p.Name).ToList();

        CmbPayType.ItemsSource = _payTypes;
        CmbPayType.DisplayMember = "Name";
        CmbTargetType.ItemsSource = _targetTypes;
        CmbTargetType.DisplayMember = "Name";
        CmbRealPayable.ItemsSource = _realPayables;
        CmbRealPayable.DisplayMember = "Title";
        CmbContract.ItemsSource = _contracts;
        CmbContract.DisplayMember = "Name";
        CmbProject.ItemsSource = _projects;
        CmbProject.DisplayMember = "Name";
    }

    private void BtnSave_Click(object s, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtTitle.Text))
        {
            MessageBox.Show("款项不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_editItem != null)
        {
            var p = _db.FinaHasPayables.Find(_editItem.HasPayableId);
            if (p != null)
            {
                p.Title = TxtTitle.Text;
                p.Amount = decimal.TryParse(TxtAmount.Text, out var a) ? a : 0;
                p.BalanceAmount = decimal.TryParse(TxtBalance.Text, out var b) ? b : 0;
                p.HasPayableDate = DatPayDate.DateTime;
                p.Description = TxtDesc.Text;
                p.HasPayableTargetAnother = TxtTargetOther.Text;
                p.HasPayableType = (short?)(CmbPayType.SelectedItem as SysDictionary)?.DictionaryId;
                p.HasPayableTargetType = (short?)(CmbTargetType.SelectedItem as SysDictionary)?.DictionaryId;
                p.RealPayableId = (CmbRealPayable.SelectedItem as FinaRealPayable)?.RealPayableId;
                p.ContractId = (CmbContract.SelectedItem as ContractBaseInfo)?.ContractId;
                p.ProjectId = (CmbProject.SelectedItem as ProjBaseInfo)?.ProjectId;
                _db.SaveChanges();
            }
        }
        else
        {
            _db.FinaHasPayables.Add(new FinaHasPayable
            {
                Title = TxtTitle.Text,
                Amount = decimal.TryParse(TxtAmount.Text, out var a) ? a : 0,
                BalanceAmount = decimal.TryParse(TxtBalance.Text, out var b) ? b : 0,
                HasPayableDate = DatPayDate.DateTime,
                Description = TxtDesc.Text,
                HasPayableTargetAnother = TxtTargetOther.Text,
                HasPayableType = (short?)(CmbPayType.SelectedItem as SysDictionary)?.DictionaryId,
                HasPayableTargetType = (short?)(CmbTargetType.SelectedItem as SysDictionary)?.DictionaryId,
                RealPayableId = (CmbRealPayable.SelectedItem as FinaRealPayable)?.RealPayableId,
                ContractId = (CmbContract.SelectedItem as ContractBaseInfo)?.ContractId,
                ProjectId = (CmbProject.SelectedItem as ProjBaseInfo)?.ProjectId,
                CreateTime = DateTime.Now
            });
            _db.SaveChanges();
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object s, RoutedEventArgs e) => Close();
}
