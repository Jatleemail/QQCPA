using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.FinanceManagement;

public partial class InvoiceListPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    public InvoiceListPage() { InitializeComponent(); LoadData(); }
    private void LoadData() => gridControl.ItemsSource = _db.FinaInvoices.OrderByDescending(i => i.CreateTime).ToList();
    private void BtnAdd_Click(object s, ItemClickEventArgs e)
    {
        var w = new InvoiceWindow();
        if (w.ShowDialog() == true) LoadData();
    }
    private void BtnEdit_Click(object s, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as FinaInvoice;
        if (sel != null)
        {
            var w = new InvoiceWindow(sel);
            if (w.ShowDialog() == true) LoadData();
        }
    }
    private void BtnDelete_Click(object s, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as FinaInvoice;
        if (sel == null) return;
        if (MessageBox.Show($"确认删除 {sel.Title}?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            var iv = _db.FinaInvoices.Find(sel.InvoiceId);
            if (iv != null) { _db.FinaInvoices.Remove(iv); _db.SaveChanges(); LoadData(); }
        }
    }
    private void BtnRefresh_Click(object s, ItemClickEventArgs e) => LoadData();
}
