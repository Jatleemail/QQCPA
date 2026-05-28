using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.SystemManagement;

public partial class ProjectNumberPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public ProjectNumberPage()
    {
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        gridControl.ItemsSource = _db.ProjNumberRules
            .OrderBy(r => r.Annual)
            .ThenBy(r => r.Sort)
            .ToList();
    }

    private void BtnAdd_ItemClick(object sender, ItemClickEventArgs e)
    {
        var rule = new ProjNumberRule
        {
            Annual = "2026",
            DigitCapacity = 4,
            InitialNumber = 1,
            SequenceNumber = 1,
            Sort = 1,
            CreateTime = System.DateTime.Now
        };
        _db.ProjNumberRules.Add(rule);
        _db.SaveChanges();
        LoadData();
    }

    private void BtnEdit_ItemClick(object sender, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as ProjNumberRule;
        if (sel == null) return;

        var win = new ProjectNumberEditWindow(sel);
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnDelete_ItemClick(object sender, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as ProjNumberRule;
        if (sel == null) return;

        if (MessageBox.Show($"确认删除编号规则?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            var r = _db.ProjNumberRules.Find(sel.NumberRoleId);
            if (r != null) { _db.ProjNumberRules.Remove(r); _db.SaveChanges(); LoadData(); }
        }
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => LoadData();

    private void TableView_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        BtnEdit_ItemClick(sender, null!);
    }
}
