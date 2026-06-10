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
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        LoadRoles();
    }

    private void LoadRoles()
    {
        var roles = _db.SysRoles.AsNoTracking().OrderBy(r => r.Sort).ThenBy(r => r.Name).ToList();
        RoleListBox.ItemsSource = roles;
        if (roles.Count > 0)
            RoleListBox.SelectedIndex = 0;
        else
        {
            PermissionGrid.ItemsSource = null;
            DetailHeader.Text = "模块权限";
        }
    }

    private void RoleListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var role = RoleListBox.SelectedItem as SysRole;
        if (role == null)
        {
            PermissionGrid.ItemsSource = null;
            DetailHeader.Text = "模块权限";
            return;
        }
        DetailHeader.Text = $"模块权限 — {role.Name}";

        var perms = (from rm in _db.SysRoleModules.AsNoTracking().Where(x => x.RoleId == role.RoleId)
                     join m in _db.SysModules.AsNoTracking()
                         on rm.ModuleId equals m.ModuleId
                     orderby m.Sort, m.ModuleName
                     select new
                     {
                         m.ModuleName,
                         CanLook = (rm.CanLook ?? false) ? "✓" : "",
                         CanCreate = (rm.CanCreate ?? false) ? "✓" : "",
                         CanModify = (rm.CanModify ?? false) ? "✓" : "",
                         CanDelete = (rm.CanDelete ?? false) ? "✓" : "",
                         CanManage = (rm.CanManage ?? false) ? "✓" : ""
                     }).ToList();
        PermissionGrid.ItemsSource = perms;
    }

    private void CreateButton_Click(object sender, RoutedEventArgs e)
    {
        var win = new RoleEditWindow();
        if (win.ShowDialog() == true) LoadRoles();
    }

    private void ModifyButton_Click(object sender, RoutedEventArgs e)
    {
        var role = RoleListBox.SelectedItem as SysRole;
        if (role == null) { MessageBox.Show("请先选择一个角色", "提示"); return; }
        var fresh = _db.SysRoles.AsNoTracking().FirstOrDefault(r => r.RoleId == role.RoleId);
        if (fresh == null) return;
        var win = new RoleEditWindow(fresh);
        if (win.ShowDialog() == true) LoadRoles();
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        var role = RoleListBox.SelectedItem as SysRole;
        if (role == null) { MessageBox.Show("请先选择一个角色", "提示"); return; }
        if (MessageBox.Show($"确认删除角色【{role.Name}】?\n相关用户角色关联和权限将一并删除。", "确认删除",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        var perms = _db.SysRoleModules.Where(rm => rm.RoleId == role.RoleId).ToList();
        _db.SysRoleModules.RemoveRange(perms);
        var assigns = _db.SysUserRoles.Where(ur => ur.RoleId == role.RoleId).ToList();
        _db.SysUserRoles.RemoveRange(assigns);
        var tgt = _db.SysRoles.Find(role.RoleId);
        if (tgt != null) _db.SysRoles.Remove(tgt);
        _db.SaveChanges();
        LoadRoles();
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e) => LoadRoles();
}
