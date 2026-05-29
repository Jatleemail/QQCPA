using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.FinanceManagement;

public partial class InvoiceWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly FinaInvoice? _editItem;
    private List<SysDictionary> _types = new();
    private List<SysDictionary> _statuses = new();
    private List<CustOrganization> _customers = new();
    private List<ContractBaseInfo> _contracts = new();
    private List<SysUser> _users = new();

    public InvoiceWindow(FinaInvoice? item = null)
    {
        InitializeComponent();
        _editItem = item;
        LoadComboBoxData();
        if (item != null)
        {
            TxtTitle.Text = item.Title;
            TxtInvoiceCode.Text = item.InvoiceCode;
            TxtInvoiceNumber.Text = item.InvoiceNumber;
            TxtAmount.Text = item.Amount?.ToString();
            TxtInstitution.Text = item.InstitutionId?.ToString();
            TxtDesc.Text = item.Description;
            TxtCompanyName.Text = item.CompanyName;
            TxtPhone.Text = item.PhoneNumber;
            TxtAddress.Text = item.Address;
            TxtPayTaxes.Text = item.PayTaxesNumber;
            TxtOpenBank.Text = item.OpenBank;
            TxtBankNumber.Text = item.BankNumber;
            TxtAccountNumber.Text = item.AccountNumber;
            DatInvoiceDate.DateTime = item.InvoiceDate ?? DateTime.Now;
            CmbType.SelectedItem = _types.FirstOrDefault(d => d.DictionaryId == item.Type);
            CmbStatus.SelectedItem = _statuses.FirstOrDefault(d => d.DictionaryId == item.Status);
            CmbCustomer.SelectedItem = _customers.FirstOrDefault(c => c.CustId == item.CustomerId);
            CmbContract.SelectedItem = _contracts.FirstOrDefault(c => c.ContractId == item.ContractId);
            CmbInvoicingUser.SelectedItem = _users.FirstOrDefault(u => u.UserId == item.InvoicingUser);
        }
    }

    private void LoadComboBoxData()
    {
        _types = _db.SysDictionaries.Where(d => d.Type == DictType.InvoiceType).OrderBy(d => d.Sort).ToList();
        _statuses = _db.SysDictionaries.Where(d => d.Type == DictType.FinaInvoice).OrderBy(d => d.Sort).ToList();
        _customers = _db.CustOrganizations.OrderBy(c => c.Name).ToList();
        _contracts = _db.ContractBaseInfos.OrderByDescending(c => c.SignDate).ToList();
        _users = _db.SysUsers.OrderBy(u => u.Name).ToList();

        CmbType.ItemsSource = _types;
        CmbType.DisplayMember = "Name";
        CmbStatus.ItemsSource = _statuses;
        CmbStatus.DisplayMember = "Name";
        CmbCustomer.ItemsSource = _customers;
        CmbCustomer.DisplayMember = "Name";
        CmbContract.ItemsSource = _contracts;
        CmbContract.DisplayMember = "Name";
        CmbInvoicingUser.ItemsSource = _users;
        CmbInvoicingUser.DisplayMember = "Name";
    }

    private void BtnSave_Click(object s, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtTitle.Text))
        {
            MessageBox.Show("项目/标题不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_editItem != null)
        {
            var iv = _db.FinaInvoices.Find(_editItem.InvoiceId);
            if (iv != null)
            {
                iv.Title = TxtTitle.Text;
                iv.InvoiceCode = TxtInvoiceCode.Text;
                iv.InvoiceNumber = TxtInvoiceNumber.Text;
                iv.Amount = decimal.TryParse(TxtAmount.Text, out var a) ? a : 0;
                iv.InstitutionId = byte.TryParse(TxtInstitution.Text, out var inst) ? inst : null;
                iv.Description = TxtDesc.Text;
                iv.CompanyName = TxtCompanyName.Text;
                iv.PhoneNumber = TxtPhone.Text;
                iv.Address = TxtAddress.Text;
                iv.PayTaxesNumber = TxtPayTaxes.Text;
                iv.OpenBank = TxtOpenBank.Text;
                iv.BankNumber = TxtBankNumber.Text;
                iv.AccountNumber = TxtAccountNumber.Text;
                iv.InvoiceDate = DatInvoiceDate.DateTime;
                iv.Type = (short?)(CmbType.SelectedItem as SysDictionary)?.DictionaryId;
                iv.Status = (short)((CmbStatus.SelectedItem as SysDictionary)?.DictionaryId ?? 0);
                iv.CustomerId = (CmbCustomer.SelectedItem as CustOrganization)?.CustId ?? 0;
                iv.ContractId = (CmbContract.SelectedItem as ContractBaseInfo)?.ContractId;
                iv.InvoicingUser = (CmbInvoicingUser.SelectedItem as SysUser)?.UserId;
                _db.SaveChanges();
            }
        }
        else
        {
            _db.FinaInvoices.Add(new FinaInvoice
            {
                Title = TxtTitle.Text,
                InvoiceCode = TxtInvoiceCode.Text,
                InvoiceNumber = TxtInvoiceNumber.Text,
                Amount = decimal.TryParse(TxtAmount.Text, out var a) ? a : 0,
                InstitutionId = byte.TryParse(TxtInstitution.Text, out var inst) ? inst : null,
                Description = TxtDesc.Text,
                CompanyName = TxtCompanyName.Text,
                PhoneNumber = TxtPhone.Text,
                Address = TxtAddress.Text,
                PayTaxesNumber = TxtPayTaxes.Text,
                OpenBank = TxtOpenBank.Text,
                BankNumber = TxtBankNumber.Text,
                AccountNumber = TxtAccountNumber.Text,
                InvoiceDate = DatInvoiceDate.DateTime,
                Type = (short?)(CmbType.SelectedItem as SysDictionary)?.DictionaryId,
                Status = (short)((CmbStatus.SelectedItem as SysDictionary)?.DictionaryId ?? 0),
                CustomerId = (CmbCustomer.SelectedItem as CustOrganization)?.CustId ?? 0,
                ContractId = (CmbContract.SelectedItem as ContractBaseInfo)?.ContractId,
                InvoicingUser = (CmbInvoicingUser.SelectedItem as SysUser)?.UserId,
                CreateTime = DateTime.Now,
                TransationGuid = Guid.NewGuid().ToString()
            });
            _db.SaveChanges();
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object s, RoutedEventArgs e) => Close();
}
