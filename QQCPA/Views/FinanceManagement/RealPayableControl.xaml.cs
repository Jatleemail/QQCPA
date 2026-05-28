using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.FinanceManagement;

public partial class RealPayableControl : UserControl
{
    private readonly SageLightDbContext _db = new();
    public RealPayableControl() { InitializeComponent(); LoadData(); }
    private void LoadData() => gridControl.ItemsSource = _db.FinaRealPayables.OrderByDescending(p => p.CreateTime).ToList();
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
            _db.FinaRealPayables.Remove(sel);
            _db.SaveChanges();
            LoadData();
        }
    }
    private void BtnRefresh_Click(object s, ItemClickEventArgs e) => LoadData();
}
