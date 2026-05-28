using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.CustomerManagement;

public partial class ContractListPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    public ContractListPage() { InitializeComponent(); LoadData(); }
    private void LoadData() => gridControl.ItemsSource = _db.ContractBaseInfos.OrderByDescending(c => c.SignDate).ToList();
    private void BtnAdd_Click(object s, DevExpress.Xpf.Bars.ItemClickEventArgs e) { var w = new ContractWindow(); if (w.ShowDialog() == true) LoadData(); }
    private void BtnEdit_Click(object s, DevExpress.Xpf.Bars.ItemClickEventArgs e) { var sel = gridControl.GetFocusedRow() as ContractBaseInfo; if (sel != null) { var w = new ContractWindow(sel); if (w.ShowDialog() == true) LoadData(); } }
    private void BtnDelete_Click(object s, DevExpress.Xpf.Bars.ItemClickEventArgs e) { var sel = gridControl.GetFocusedRow() as ContractBaseInfo; if (sel == null) return; if (MessageBox.Show($"确认删除 {sel.Name}?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes) { var c = _db.ContractBaseInfos.Find(sel.ContractId); if (c != null) { _db.ContractBaseInfos.Remove(c); _db.SaveChanges(); LoadData(); } } }
    private void BtnRefresh_Click(object s, DevExpress.Xpf.Bars.ItemClickEventArgs e) => LoadData();
}
