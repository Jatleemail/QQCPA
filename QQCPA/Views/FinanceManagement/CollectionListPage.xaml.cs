using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.FinanceManagement;

public partial class CollectionListPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    public CollectionListPage() { InitializeComponent(); LoadData(); }
    private void LoadData() => gridControl.ItemsSource = _db.FinaRealCollections.OrderByDescending(c => c.RealCollectionTime).ToList();
    private void BtnAdd_Click(object s, ItemClickEventArgs e) { _db.FinaRealCollections.Add(new FinaRealCollection { Title = "新收款", RealCollectionTime = DateTime.Now, CreateTime = DateTime.Now }); _db.SaveChanges(); LoadData(); }
    private void BtnEdit_Click(object s, ItemClickEventArgs e) { var sel = gridControl.GetFocusedRow() as FinaRealCollection; if (sel != null) { var c = _db.FinaRealCollections.Find(sel.RealCollectionId); if (c != null) { c.Title += "*"; _db.SaveChanges(); LoadData(); } } }
    private void BtnDelete_Click(object s, ItemClickEventArgs e) { var sel = gridControl.GetFocusedRow() as FinaRealCollection; if (sel == null) return; if (MessageBox.Show("确认删除?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes) { var c = _db.FinaRealCollections.Find(sel.RealCollectionId); if (c != null) { _db.FinaRealCollections.Remove(c); _db.SaveChanges(); LoadData(); } } }
    private void BtnRefresh_Click(object s, ItemClickEventArgs e) => LoadData();
}
