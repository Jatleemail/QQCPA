using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.CustomerManagement;

public partial class ContactListPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    public ContactListPage() { InitializeComponent(); LoadData(); }
    private void LoadData() => gridControl.ItemsSource = _db.CustConnectionPeople.OrderBy(c => c.Name).ToList();
    private void BtnAdd_Click(object s, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var w = new ContactWindow();
        if (w.ShowDialog() == true) LoadData();
    }
    private void BtnEdit_Click(object s, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as CustConnectionPerson;
        if (sel != null)
        {
            var w = new ContactWindow(sel);
            if (w.ShowDialog() == true) LoadData();
        }
    }
    private void BtnDelete_Click(object s, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as CustConnectionPerson;
        if (sel == null) return;
        if (MessageBox.Show($"确认删除 {sel.Name}?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            var p = _db.CustConnectionPeople.Find(sel.Id);
            if (p != null) { _db.CustConnectionPeople.Remove(p); _db.SaveChanges(); LoadData(); }
        }
    }
    private void BtnRefresh_Click(object s, DevExpress.Xpf.Bars.ItemClickEventArgs e) => LoadData();
}
