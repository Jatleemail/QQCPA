using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;

namespace QQCPA.Views.CustomerManagement;

public partial class ServiceUnitListPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public ServiceUnitListPage()
    {
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        var customerTypeDict = _db.SysDictionaries
            .Where(d => d.Type == DictType.CustomerType)
            .ToDictionary(d => d.DictionaryId, d => d.Name);

        var data = _db.CustOrganizations
            .Where(c => c.CustomerType != null)
            .OrderBy(c => c.Name)
            .AsEnumerable()
            .Select(c => new
            {
                c.CustId,
                c.OrganizationId,
                c.Name,
                CustomerTypeName = c.CustomerType != null && customerTypeDict.TryGetValue(c.CustomerType.Value, out var n) ? n : "",
                c.Address,
                c.Zipcode,
                c.BusinessDescription,
                c.EstablishTime,
                c.Description
            })
            .ToList();

        gridControl.ItemsSource = data;
    }

    private void BtnAdd_Click(object s, ItemClickEventArgs e)
    {
        var w = new CustomerWindow();
        if (w.ShowDialog() == true) LoadData();
    }

    private void BtnEdit_Click(object s, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow();
        if (sel != null)
        {
            var custId = (int)sel.GetType().GetProperty("CustId")!.GetValue(sel)!;
            var entity = _db.CustOrganizations.Find(custId);
            if (entity != null)
            {
                var w = new CustomerWindow(entity);
                if (w.ShowDialog() == true) LoadData();
            }
        }
    }

    private void BtnDelete_Click(object s, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow();
        if (sel == null) return;
        var custId = (int)sel.GetType().GetProperty("CustId")!.GetValue(sel)!;
        var name = (string)sel.GetType().GetProperty("Name")!.GetValue(sel)!;
        if (MessageBox.Show($"确认删除 {name}?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            var c = _db.CustOrganizations.Find(custId);
            if (c != null)
            {
                _db.CustOrganizations.Remove(c);
                _db.SaveChanges();
                LoadData();
            }
        }
    }

    private void BtnRefresh_Click(object s, ItemClickEventArgs e) => LoadData();
}
