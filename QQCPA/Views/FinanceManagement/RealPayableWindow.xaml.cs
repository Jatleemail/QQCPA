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
    private List<SysDictionary> _payWays = new();

    public RealPayableWindow(FinaRealPayable? item = null)
    {
        InitializeComponent();
        _editItem = item;
        LoadComboBoxData();
        if (item != null)
        {
            TxtTitle.Text = item.Title;
            TxtAmount.Text = item.Amount?.ToString();
            TxtPayTarget.Text = item.PayableTarget;
            TxtInstitution.Text = item.InstitutionId?.ToString();
            TxtAccount.Text = item.AccountId?.ToString();
            TxtSerial.Text = item.SerialNumber;
            TxtDesc.Text = item.Description;
            DatPayTime.DateTime = item.PayableTime ?? DateTime.Now;
            CmbPayWay.SelectedItem = _payWays.FirstOrDefault(d => d.DictionaryId == item.RealPayableWay);
        }
    }

    private void LoadComboBoxData()
    {
        _payWays = _db.SysDictionaries.Where(d => d.Type == DictType.RealCollectionType).OrderBy(d => d.Sort).ToList();
        CmbPayWay.ItemsSource = _payWays;
        CmbPayWay.DisplayMember = "Name";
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
            var p = _db.FinaRealPayables.Find(_editItem.RealPayableId);
            if (p != null)
            {
                p.Title = TxtTitle.Text;
                p.Amount = decimal.TryParse(TxtAmount.Text, out var a) ? a : 0;
                p.RealPayableWay = (short?)(CmbPayWay.SelectedItem as SysDictionary)?.DictionaryId;
                p.PayableTarget = TxtPayTarget.Text;
                p.InstitutionId = byte.TryParse(TxtInstitution.Text, out var inst) ? inst : null;
                p.AccountId = int.TryParse(TxtAccount.Text, out var acc) ? acc : null;
                p.SerialNumber = TxtSerial.Text;
                p.PayableTime = DatPayTime.DateTime;
                p.Description = TxtDesc.Text;
                _db.SaveChanges();
            }
        }
        else
        {
            _db.FinaRealPayables.Add(new FinaRealPayable
            {
                Title = TxtTitle.Text,
                Amount = decimal.TryParse(TxtAmount.Text, out var a) ? a : 0,
                RealPayableWay = (short?)(CmbPayWay.SelectedItem as SysDictionary)?.DictionaryId,
                PayableTarget = TxtPayTarget.Text,
                InstitutionId = byte.TryParse(TxtInstitution.Text, out var inst) ? inst : null,
                AccountId = int.TryParse(TxtAccount.Text, out var acc) ? acc : null,
                SerialNumber = TxtSerial.Text,
                PayableTime = DatPayTime.DateTime,
                Description = TxtDesc.Text,
                CreateTime = DateTime.Now
            });
            _db.SaveChanges();
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object s, RoutedEventArgs e) => Close();
}
