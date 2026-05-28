using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.CustomerManagement;

public partial class SalesChannelListPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    public SalesChannelListPage() { InitializeComponent(); LoadData(); }
    private void LoadData() => gridControl.ItemsSource = _db.CustChannels.OrderBy(c => c.Name).ToList();
    private void BtnAdd_Click(object s, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var w = new SalesChannelWindow();
        if (w.ShowDialog() == true) LoadData();
    }
    private void BtnEdit_Click(object s, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as CustChannel;
        if (sel != null)
        {
            var w = new SalesChannelWindow(sel);
            if (w.ShowDialog() == true) LoadData();
        }
    }
    private void BtnDelete_Click(object s, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as CustChannel;
        if (sel == null) return;
        if (MessageBox.Show($"确认删除 {sel.Name}?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            var c = _db.CustChannels.Find(sel.ChannelId);
            if (c != null) { _db.CustChannels.Remove(c); _db.SaveChanges(); LoadData(); }
        }
    }
    private void BtnRefresh_Click(object s, DevExpress.Xpf.Bars.ItemClickEventArgs e) => LoadData();
}
