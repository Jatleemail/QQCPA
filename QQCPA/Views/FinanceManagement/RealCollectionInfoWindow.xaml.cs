using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Windows;

namespace QQCPA.Views.FinanceManagement;

public partial class RealCollectionInfoWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly FinaRealCollection? _editItem;

    public RealCollectionInfoWindow(FinaRealCollection? item = null)
    {
        InitializeComponent();
        _editItem = item;
        if (item != null)
        {
            TxtTitle.Text = item.Title;
            TxtAmount.Text = item.Amount?.ToString();
            TxtDate.DateTime = item.RealCollectionTime ?? DateTime.Now;
            TxtSerial.Text = item.SerialNumber;
            TxtInstitution.Text = item.InstitutionId?.ToString();
            TxtAccount.Text = item.AccountId?.ToString();
            TxtDesc.Text = item.Description;
        }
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
            var p = _db.FinaRealCollections.Find(_editItem.RealCollectionId);
            if (p != null)
            {
                p.Title = TxtTitle.Text;
                p.Amount = decimal.TryParse(TxtAmount.Text, out var a) ? a : 0;
                p.RealCollectionTime = TxtDate.DateTime;
                p.SerialNumber = TxtSerial.Text;
                p.InstitutionId = byte.TryParse(TxtInstitution.Text, out var inst) ? inst : null;
                p.AccountId = int.TryParse(TxtAccount.Text, out var acc) ? acc : null;
                p.Description = TxtDesc.Text;
                _db.SaveChanges();
            }
        }
        else
        {
            _db.FinaRealCollections.Add(new FinaRealCollection
            {
                Title = TxtTitle.Text,
                Amount = decimal.TryParse(TxtAmount.Text, out var a) ? a : 0,
                RealCollectionTime = TxtDate.DateTime,
                SerialNumber = TxtSerial.Text,
                InstitutionId = byte.TryParse(TxtInstitution.Text, out var inst) ? inst : null,
                AccountId = int.TryParse(TxtAccount.Text, out var acc) ? acc : null,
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
