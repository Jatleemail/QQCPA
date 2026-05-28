using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.SystemManagement;

public partial class RolePage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public RolePage()
    {
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        gridControl.ItemsSource = _db.SysRoles.OrderBy(r => r.Name).ToList();
    }

    private void BtnAdd_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var win = new RoleEditWindow();
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnEdit_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var selected = gridControl.GetFocusedRow() as SysRole;
        if (selected == null) return;
        var win = new RoleEditWindow(selected);
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnDelete_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var selected = gridControl.GetFocusedRow() as SysRole;
        if (selected == null) return;
        if (MessageBox.Show($"确认删除角色 {selected.Name}?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            var role = _db.SysRoles.Find(selected.RoleId);
            if (role != null) { _db.SysRoles.Remove(role); _db.SaveChanges(); LoadData(); }
        }
    }

    private void BtnRefresh_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e) => LoadData();
}
