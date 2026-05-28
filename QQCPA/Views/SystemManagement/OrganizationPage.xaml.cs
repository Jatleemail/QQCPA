using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.SystemManagement;

public partial class OrganizationPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public OrganizationPage()
    {
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        gridControl.ItemsSource = _db.SysOrganizations
            .OrderBy(o => o.Sort)
            .ThenBy(o => o.Name)
            .ToList();
    }

    private void BtnAdd_ItemClick(object sender, ItemClickEventArgs e)
    {
        var win = new OrganizationEditWindow();
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnEdit_ItemClick(object sender, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as SysOrganization;
        if (sel == null) return;
        var win = new OrganizationEditWindow(sel);
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnDelete_ItemClick(object sender, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as SysOrganization;
        if (sel == null) return;
        if (MessageBox.Show($"确认删除部门 \"{sel.Name}\"?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            var org = _db.SysOrganizations.Find(sel.OrganizationId);
            if (org != null) { _db.SysOrganizations.Remove(org); _db.SaveChanges(); LoadData(); }
        }
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => LoadData();

    private void TableView_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as SysOrganization;
        if (sel == null) return;
        var win = new OrganizationEditWindow(sel);
        if (win.ShowDialog() == true) LoadData();
    }
}
