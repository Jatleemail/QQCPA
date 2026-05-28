using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.CustomerManagement;

public partial class SalesChannelWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly CustChannel? _editItem;
    private List<SysDictionary> _orgTypes = new();
    private List<SysDictionary> _sources = new();
    private List<SysDictionary> _statuses = new();
    private List<SysDictionary> _roles = new();

    public SalesChannelWindow(CustChannel? item = null)
    {
        InitializeComponent();
        _editItem = item;
        LoadComboBoxData();
        if (item != null)
        {
            TxtName.Text = item.Name;
            TxtSaleId.Text = item.SaleId;
            TxtSales.Text = item.Sales;
            TxtDes.Text = item.Des;
            DatFound.DateTime = item.FoundTime ?? DateTime.Now;
            CmbOrgType.SelectedItem = _orgTypes.FirstOrDefault(d => d.DictionaryId == item.OrganizationType);
            CmbSource.SelectedItem = _sources.FirstOrDefault(d => d.DictionaryId == item.Source);
            CmbStatus.SelectedItem = _statuses.FirstOrDefault(d => d.DictionaryId == item.Status);
            CmbRole.SelectedItem = _roles.FirstOrDefault(d => d.DictionaryId == item.Role);
        }
    }

    private void LoadComboBoxData()
    {
        _orgTypes = _db.SysDictionaries.Where(d => d.Type != null && d.Type.Contains("组织形式")).OrderBy(d => d.Sort).ToList();
        _sources = _db.SysDictionaries.Where(d => d.Type != null && d.Type.Contains("来源")).OrderBy(d => d.Sort).ToList();
        _statuses = _db.SysDictionaries.Where(d => d.Type != null && d.Type.Contains("状态")).OrderBy(d => d.Sort).ToList();
        _roles = _db.SysDictionaries.Where(d => d.Type != null && d.Type.Contains("角色")).OrderBy(d => d.Sort).ToList();

        CmbOrgType.ItemsSource = _orgTypes;
        CmbOrgType.DisplayMember = "Name";
        CmbSource.ItemsSource = _sources;
        CmbSource.DisplayMember = "Name";
        CmbStatus.ItemsSource = _statuses;
        CmbStatus.DisplayMember = "Name";
        CmbRole.ItemsSource = _roles;
        CmbRole.DisplayMember = "Name";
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
            var c = _db.CustChannels.Find(_editItem.ChannelId);
            if (c != null)
            {
                c.Name = TxtName.Text;
                c.SaleId = TxtSaleId.Text;
                c.Sales = TxtSales.Text;
                c.Des = TxtDes.Text;
                c.FoundTime = DatFound.DateTime;
                c.OrganizationType = (short?)(CmbOrgType.SelectedItem as SysDictionary)?.DictionaryId;
                c.Source = (short?)(CmbSource.SelectedItem as SysDictionary)?.DictionaryId;
                c.Status = (short?)(CmbStatus.SelectedItem as SysDictionary)?.DictionaryId;
                c.Role = (short?)(CmbRole.SelectedItem as SysDictionary)?.DictionaryId;
                _db.SaveChanges();
            }
        }
        else
        {
            _db.CustChannels.Add(new CustChannel
            {
                Name = TxtName.Text,
                SaleId = TxtSaleId.Text,
                Sales = TxtSales.Text,
                Des = TxtDes.Text,
                FoundTime = DatFound.DateTime,
                OrganizationType = (short?)(CmbOrgType.SelectedItem as SysDictionary)?.DictionaryId,
                Source = (short?)(CmbSource.SelectedItem as SysDictionary)?.DictionaryId,
                Status = (short?)(CmbStatus.SelectedItem as SysDictionary)?.DictionaryId,
                Role = (short?)(CmbRole.SelectedItem as SysDictionary)?.DictionaryId,
                CreateTime = DateTime.Now
            });
            _db.SaveChanges();
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object s, RoutedEventArgs e) => Close();
}
