using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.FinanceManagement;

public partial class PayableListPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    public PayableListPage() { InitializeComponent(); LoadData(); }
    private void LoadData() => gridControl.ItemsSource = _db.FinaRealPayables.OrderByDescending(p => p.PayableTime).ToList();
    private void BtnAdd_Click(object s, ItemClickEventArgs e)
    {
        var w = new RealPayableWindow();
        if (w.ShowDialog() == true) LoadData();
    }
    private void BtnEdit_Click(object s, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as FinaRealPayable;
        if (sel != null)
        {
            var w = new RealPayableWindow(sel);
            if (w.ShowDialog() == true) LoadData();
        }
    }
    private void BtnDelete_Click(object s, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as FinaRealPayable;
        if (sel == null) return;
        if (MessageBox.Show($"确认删除 {sel.Title}?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            var p = _db.FinaRealPayables.Find(sel.RealPayableId);
            if (p != null) { _db.FinaRealPayables.Remove(p); _db.SaveChanges(); LoadData(); }
        }
    }
    private void BtnRefresh_Click(object s, ItemClickEventArgs e) => LoadData();
}
