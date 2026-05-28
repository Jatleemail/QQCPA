using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.SystemManagement;

public partial class InstitutionPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public InstitutionPage()
    {
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        gridControl.ItemsSource = _db.SysInstitutions
            .OrderBy(i => i.Sort)
            .ThenBy(i => i.Name)
            .ToList();
    }

    private void BtnAdd_ItemClick(object sender, ItemClickEventArgs e)
    {
        var win = new InstitutionEditWindow();
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnEdit_ItemClick(object sender, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as SysInstitution;
        if (sel == null) return;
        var win = new InstitutionEditWindow(sel);
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnDelete_ItemClick(object sender, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as SysInstitution;
        if (sel == null) return;
        if (MessageBox.Show($"确认删除机构 \"{sel.Name}\"?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            var inst = _db.SysInstitutions.Find(sel.InstitutionId);
            if (inst != null) { _db.SysInstitutions.Remove(inst); _db.SaveChanges(); LoadData(); }
        }
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => LoadData();

    private void TableView_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as SysInstitution;
        if (sel == null) return;
        var win = new InstitutionEditWindow(sel);
        if (win.ShowDialog() == true) LoadData();
    }
}
