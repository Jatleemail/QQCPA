using DevExpress.Xpf.Core;
using QQCPA.Data;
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
    private List<FinaRealCollection> _realCollections = new();
    private List<ContractBaseInfo> _contracts = new();
    private List<ProjBaseInfo> _projects = new();

    public HasReceivedWindow(FinaHasReceived? item = null)
    {
        InitializeComponent();
        _editItem = item;
        LoadComboBoxData();
        if (item != null)
        {
            TxtTitle.Text = item.Title;
            TxtAmount.Text = item.Amount?.ToString();
            TxtBalance.Text = item.BalanceAmount?.ToString();
            TxtDesc.Text = item.Description;
            DatReceived.DateTime = item.PaymentsReceivedDate ?? DateTime.Now;
            CmbRealCollection.SelectedItem = _realCollections.FirstOrDefault(r => r.RealCollectionId == item.RealCollectionId);
            CmbContract.SelectedItem = _contracts.FirstOrDefault(c => c.ContractId == item.ContractId);
            CmbProject.SelectedItem = _projects.FirstOrDefault(p => p.ProjectId == item.ProjectId);
        }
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

    private void BtnSave_Click(object s, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtTitle.Text))
        {
            MessageBox.Show("款项不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_editItem != null)
        {
            var p = _db.FinaHasReceiveds.Find(_editItem.HasReceivedId);
            if (p != null)
            {
                p.Title = TxtTitle.Text;
                p.Amount = decimal.TryParse(TxtAmount.Text, out var a) ? a : 0;
                p.BalanceAmount = decimal.TryParse(TxtBalance.Text, out var b) ? b : 0;
                p.Description = TxtDesc.Text;
                p.PaymentsReceivedDate = DatReceived.DateTime;
                p.RealCollectionId = (CmbRealCollection.SelectedItem as FinaRealCollection)?.RealCollectionId;
                p.ContractId = (CmbContract.SelectedItem as ContractBaseInfo)?.ContractId;
                p.ProjectId = (CmbProject.SelectedItem as ProjBaseInfo)?.ProjectId;
                _db.SaveChanges();
            }
        }
        else
        {
            _db.FinaHasReceiveds.Add(new FinaHasReceived
            {
                Title = TxtTitle.Text,
                Amount = decimal.TryParse(TxtAmount.Text, out var a) ? a : 0,
                BalanceAmount = decimal.TryParse(TxtBalance.Text, out var b) ? b : 0,
                Description = TxtDesc.Text,
                PaymentsReceivedDate = DatReceived.DateTime,
                RealCollectionId = (CmbRealCollection.SelectedItem as FinaRealCollection)?.RealCollectionId,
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
