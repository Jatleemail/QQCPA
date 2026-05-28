using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.CustomerManagement;

public partial class CustomerWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly CustOrganization? _editItem;

    public CustomerWindow(CustOrganization? item = null)
    {
        InitializeComponent();
        _editItem = item;
        LoadComboBoxData();
        if (item != null)
        {
            TxtName.Text = item.Name;
            TxtOrgId.Text = item.OrganizationId;
            TxtAddress.Text = item.Address;
            TxtZipcode.Text = item.Zipcode;
            TxtBusiness.Text = item.BusinessDescription;
            TxtDesc.Text = item.Description;
            TxtSales.Text = item.Sales;
            TxtSalesName.Text = item.SalesName;
            DatEstablish.DateTime = item.EstablishTime ?? DateTime.Now;
            CmbCategory.SelectedItem = _categories.FirstOrDefault(d => d.DictionaryId == item.CustomerCategory);
            CmbChannel.SelectedItem = _channels.FirstOrDefault(c => c.ChannelId == item.Channel);
            CmbStatus.SelectedItem = _statuses.FirstOrDefault(d => d.DictionaryId == item.Status);
            CmbOrgType.SelectedItem = _orgTypes.FirstOrDefault(d => d.DictionaryId == item.OrganizationType);
            CmbTrade.SelectedItem = _trades.FirstOrDefault(d => d.DictionaryId == item.Trade);
            CmbCustomerType.SelectedItem = _customerTypes.FirstOrDefault(d => d.DictionaryId == item.CustomerType);
        }
    }

    private List<SysDictionary> _categories = new();
    private List<SysDictionary> _statuses = new();
    private List<SysDictionary> _orgTypes = new();
    private List<SysDictionary> _trades = new();
    private List<SysDictionary> _customerTypes = new();
    private List<CustChannel> _channels = new();

    private void LoadComboBoxData()
    {
        _categories = _db.SysDictionaries.Where(d => d.Type != null && d.Type.Contains("客户类别")).OrderBy(d => d.Sort).ToList();
        _statuses = _db.SysDictionaries.Where(d => d.Type != null && d.Type.Contains("状态")).OrderBy(d => d.Sort).ToList();
        _orgTypes = _db.SysDictionaries.Where(d => d.Type != null && d.Type.Contains("组织形式")).OrderBy(d => d.Sort).ToList();
        _trades = _db.SysDictionaries.Where(d => d.Type != null && d.Type.Contains("所属行业")).OrderBy(d => d.Sort).ToList();
        _customerTypes = _db.SysDictionaries.Where(d => d.Type != null && d.Type.Contains("客户类型")).OrderBy(d => d.Sort).ToList();
        _channels = _db.CustChannels.OrderBy(c => c.Name).ToList();

        CmbCategory.ItemsSource = _categories;
        CmbCategory.DisplayMember = "Name";
        CmbCategory.SelectedItem = _categories.FirstOrDefault();

        CmbStatus.ItemsSource = _statuses;
        CmbStatus.DisplayMember = "Name";
        CmbStatus.SelectedItem = _statuses.FirstOrDefault();

        CmbOrgType.ItemsSource = _orgTypes;
        CmbOrgType.DisplayMember = "Name";
        CmbOrgType.SelectedItem = _orgTypes.FirstOrDefault();

        CmbTrade.ItemsSource = _trades;
        CmbTrade.DisplayMember = "Name";
        CmbTrade.SelectedItem = _trades.FirstOrDefault();

        CmbCustomerType.ItemsSource = _customerTypes;
        CmbCustomerType.DisplayMember = "Name";
        CmbCustomerType.SelectedItem = _customerTypes.FirstOrDefault();

        CmbChannel.ItemsSource = _channels;
        CmbChannel.DisplayMember = "Name";
        CmbChannel.SelectedItem = _channels.FirstOrDefault();
    }

    private void BtnSave_Click(object s, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtName.Text))
        {
            MessageBox.Show("名称不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_editItem != null)
        {
            var c = _db.CustOrganizations.Find(_editItem.CustId);
            if (c != null)
            {
                c.Name = TxtName.Text;
                c.OrganizationId = TxtOrgId.Text;
                c.Address = TxtAddress.Text;
                c.Zipcode = TxtZipcode.Text;
                c.BusinessDescription = TxtBusiness.Text;
                c.Description = TxtDesc.Text;
                c.Sales = TxtSales.Text;
                c.SalesName = TxtSalesName.Text;
                c.EstablishTime = DatEstablish.DateTime;
                c.CustomerCategory = (short?)(CmbCategory.SelectedItem as SysDictionary)?.DictionaryId;
                c.Channel = (CmbChannel.SelectedItem as CustChannel)?.ChannelId;
                c.Status = (short?)(CmbStatus.SelectedItem as SysDictionary)?.DictionaryId;
                c.OrganizationType = (short?)(CmbOrgType.SelectedItem as SysDictionary)?.DictionaryId;
                c.Trade = (short?)(CmbTrade.SelectedItem as SysDictionary)?.DictionaryId;
                c.CustomerType = (short?)(CmbCustomerType.SelectedItem as SysDictionary)?.DictionaryId;
                _db.SaveChanges();
            }
        }
        else
        {
            _db.CustOrganizations.Add(new CustOrganization
            {
                Name = TxtName.Text,
                OrganizationId = TxtOrgId.Text,
                Address = TxtAddress.Text,
                Zipcode = TxtZipcode.Text,
                BusinessDescription = TxtBusiness.Text,
                Description = TxtDesc.Text,
                Sales = TxtSales.Text,
                SalesName = TxtSalesName.Text,
                EstablishTime = DatEstablish.DateTime,
                CustomerCategory = (short?)(CmbCategory.SelectedItem as SysDictionary)?.DictionaryId,
                Channel = (CmbChannel.SelectedItem as CustChannel)?.ChannelId,
                Status = (short?)(CmbStatus.SelectedItem as SysDictionary)?.DictionaryId,
                OrganizationType = (short?)(CmbOrgType.SelectedItem as SysDictionary)?.DictionaryId,
                Trade = (short?)(CmbTrade.SelectedItem as SysDictionary)?.DictionaryId,
                CustomerType = (short?)(CmbCustomerType.SelectedItem as SysDictionary)?.DictionaryId,
                CreateTime = DateTime.Now
            });
            _db.SaveChanges();
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object s, RoutedEventArgs e) => Close();
}
