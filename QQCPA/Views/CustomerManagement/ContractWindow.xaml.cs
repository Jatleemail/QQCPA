using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.CustomerManagement;

public partial class ContractWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly ContractBaseInfo? _editItem;
    private List<SysDictionary> _statuses = new();
    private List<CustChannel> _channels = new();

    public ContractWindow(ContractBaseInfo? item = null)
    {
        InitializeComponent();
        _editItem = item;
        LoadComboBoxData();
        if (item != null)
        {
            TxtName.Text = item.Name;
            TxtNumber.Text = item.ContractNumber;
            TxtInstitution.Text = item.InstitutionId;
            TxtInstitutionName.Text = item.InstitutionName;
            TxtCustomers.Text = item.Customers;
            TxtServiceOrg.Text = item.ServiceOrganization;
            TxtSalesUser.Text = item.SalesUserId;
            TxtSalesName.Text = item.SalesName;
            TxtAnnual.Text = item.Annual;
            TxtSequence.Text = item.SequenceNumber;
            DatSign.DateTime = item.SignDate ?? DateTime.Now;
            DatBegin.DateTime = item.BeginDate ?? DateTime.Now;
            DatEnd.DateTime = item.EndDate ?? DateTime.Now;
            TxtDesc.Text = item.Description;
            ChkSettlement.IsChecked = item.IsSettlement;
            ChkReturn.IsChecked = item.IsReturn;
            CmbStatus.SelectedItem = _statuses.FirstOrDefault(d => d.DictionaryId == item.Status);
            CmbChannel.SelectedItem = _channels.FirstOrDefault(c => c.ChannelId == item.ChannelId);
        }
    }

    private void LoadComboBoxData()
    {
        _statuses = _db.SysDictionaries.Where(d => d.Type == DictType.Status).OrderBy(d => d.Sort).ToList();
        _channels = _db.CustChannels.OrderBy(c => c.Name).ToList();

        CmbStatus.ItemsSource = _statuses;
        CmbStatus.DisplayMember = "Name";

        CmbChannel.ItemsSource = _channels;
        CmbChannel.DisplayMember = "Name";
    }

    private void BtnSave_Click(object s, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtName.Text))
        {
            MessageBox.Show("合同名称不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_editItem != null)
        {
            var c = _db.ContractBaseInfos.Find(_editItem.ContractId);
            if (c != null)
            {
                c.Name = TxtName.Text;
                c.ContractNumber = TxtNumber.Text;
                c.InstitutionId = TxtInstitution.Text;
                c.InstitutionName = TxtInstitutionName.Text;
                c.Customers = TxtCustomers.Text;
                c.ServiceOrganization = TxtServiceOrg.Text;
                c.SalesUserId = TxtSalesUser.Text;
                c.SalesName = TxtSalesName.Text;
                c.Annual = TxtAnnual.Text;
                c.SequenceNumber = TxtSequence.Text;
                c.SignDate = DatSign.DateTime;
                c.BeginDate = DatBegin.DateTime;
                c.EndDate = DatEnd.DateTime;
                c.Description = TxtDesc.Text;
                c.IsSettlement = ChkSettlement.IsChecked;
                c.IsReturn = ChkReturn.IsChecked;
                c.Status = (short)((CmbStatus.SelectedItem as SysDictionary)?.DictionaryId ?? 0);
                c.ChannelId = (CmbChannel.SelectedItem as CustChannel)?.ChannelId;
                _db.SaveChanges();
            }
        }
        else
        {
            _db.ContractBaseInfos.Add(new ContractBaseInfo
            {
                Name = TxtName.Text,
                ContractNumber = TxtNumber.Text,
                InstitutionId = TxtInstitution.Text,
                InstitutionName = TxtInstitutionName.Text,
                Customers = TxtCustomers.Text,
                ServiceOrganization = TxtServiceOrg.Text,
                SalesUserId = TxtSalesUser.Text,
                SalesName = TxtSalesName.Text,
                Annual = TxtAnnual.Text,
                SequenceNumber = TxtSequence.Text,
                SignDate = DatSign.DateTime,
                BeginDate = DatBegin.DateTime,
                EndDate = DatEnd.DateTime,
                Description = TxtDesc.Text,
                IsSettlement = ChkSettlement.IsChecked,
                IsReturn = ChkReturn.IsChecked,
                Status = (short)((CmbStatus.SelectedItem as SysDictionary)?.DictionaryId ?? 0),
                ChannelId = (CmbChannel.SelectedItem as CustChannel)?.ChannelId,
                CreateTime = DateTime.Now
            });
            _db.SaveChanges();
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object s, RoutedEventArgs e) => Close();
}
