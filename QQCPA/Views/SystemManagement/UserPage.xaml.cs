using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.SystemManagement;

public partial class UserPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public UserPage()
    {
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        gridControl.ItemsSource = _db.SysUsers
            .Include(u => u.SysUserRoles).ThenInclude(ur => ur.Role)
            .OrderBy(u => u.LoginName)
            .ToList();
    }

    private void BtnAdd_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var win = new UserEditWindow();
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnEdit_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var selected = gridControl.GetFocusedRow() as SysUser;
        if (selected == null) return;
        var win = new UserEditWindow(selected);
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnDelete_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var selected = gridControl.GetFocusedRow() as SysUser;
        if (selected == null) return;
        if (MessageBox.Show($"确认删除用户 {selected.Name}?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            var user = _db.SysUsers.Find(selected.UserId);
            if (user != null) { _db.SysUsers.Remove(user); _db.SaveChanges(); LoadData(); }
        }
    }

    private void BtnRefresh_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e) => LoadData();
}
