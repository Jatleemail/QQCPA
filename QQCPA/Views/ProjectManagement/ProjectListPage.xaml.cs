using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.ProjectManagement;

public partial class ProjectListPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    public ProjectListPage() { InitializeComponent(); LoadData(); }
    private void LoadData() => gridControl.ItemsSource = _db.ProjBaseInfos.OrderByDescending(p => p.CreateTime).ToList();
    private void BtnAdd_Click(object s, ItemClickEventArgs e) { var w = new ProjectWindow(); if (w.ShowDialog() == true) LoadData(); }
    private void BtnEdit_Click(object s, ItemClickEventArgs e) { var sel = gridControl.GetFocusedRow() as ProjBaseInfo; if (sel != null) { var w = new ProjectWindow(sel); if (w.ShowDialog() == true) LoadData(); } }
    private void BtnDelete_Click(object s, ItemClickEventArgs e) { var sel = gridControl.GetFocusedRow() as ProjBaseInfo; if (sel == null) return; if (MessageBox.Show($"确认删除 {sel.Name}?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes) { var p = _db.ProjBaseInfos.Find(sel.ProjectId); if (p != null) { _db.ProjBaseInfos.Remove(p); _db.SaveChanges(); LoadData(); } } }
    private void BtnRefresh_Click(object s, ItemClickEventArgs e) => LoadData();
}
