using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.SystemManagement;

public partial class AuthorityPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    // 角色 -> 用户 状态
    private List<SysRole> _roles = new();
    private List<SysUser> _allUsers = new();
    private readonly ObservableCollection<SysUser> _unassigned = new();
    private readonly ObservableCollection<SysUser> _assigned = new();

    // 待保存的用户授权变更
    private readonly HashSet<(int UserId, short RoleId)> _userRoleAdds = new();
    private readonly HashSet<(int UserId, short RoleId)> _userRoleRemoves = new();

    // 角色 -> 模块 状态
    private List<SysModule> _allModules = new();
    private ObservableCollection<RoleModuleRow> _matrix = new();
    // 关键字过滤前的完整矩阵
    private List<RoleModuleRow> _matrixAll = new();
    private short _currentMatrixRoleId;

    public AuthorityPage()
    {
        InitializeComponent();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        LoadRoles();
        LoadUsers();
        LoadModules();
        if (LstRoles.Items.Count > 0) LstRoles.SelectedIndex = 0;
        if (LstRolesModule.Items.Count > 0) LstRolesModule.SelectedIndex = 0;
    }

    private void LoadRoles()
    {
        _roles = _db.SysRoles.AsNoTracking().OrderBy(r => r.Sort).ThenBy(r => r.Name).ToList();
        LstRoles.ItemsSource = _roles;
        LstRolesModule.ItemsSource = _roles;
    }

    private void LoadUsers()
    {
        _allUsers = _db.SysUsers.AsNoTracking()
            .Where(u => u.Status != 0)
            .OrderBy(u => u.Name)
            .ToList();
    }

    private void LoadModules()
    {
        _allModules = _db.SysModules.AsNoTracking().OrderBy(m => m.Sort).ThenBy(m => m.ModuleName).ToList();
    }

    // ---------- Tab 1: 角色 → 用户 ----------

    private void LstRoles_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LstRoles.SelectedItem is not SysRole role) return;
        RefreshUserLists(role.RoleId);
    }

    private void RefreshUserLists(short roleId)
    {
        var assignedIds = _db.SysUserRoles.AsNoTracking()
            .Where(ur => ur.RoleId == roleId)
            .Select(ur => ur.UserId)
            .ToHashSet();

        // 合并待保存变更
        foreach (var add in _userRoleAdds.Where(x => x.RoleId == roleId)) assignedIds.Add(add.UserId);
        foreach (var rem in _userRoleRemoves.Where(x => x.RoleId == roleId)) assignedIds.Remove(rem.UserId);

        _assigned.Clear();
        _unassigned.Clear();
        foreach (var u in _allUsers)
        {
            if (assignedIds.Contains(u.UserId)) _assigned.Add(u);
            else _unassigned.Add(u);
        }
        LstAssigned.ItemsSource = _assigned;
        LstUnAssigned.ItemsSource = _unassigned;
    }

    private void BtnAssign_Click(object sender, RoutedEventArgs e) => MoveSelected(LstUnAssigned, true);
    private void BtnUnassign_Click(object sender, RoutedEventArgs e) => MoveSelected(LstAssigned, false);
    private void LstUnAssigned_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => MoveSelected(LstUnAssigned, true);
    private void LstAssigned_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => MoveSelected(LstAssigned, false);

    private void BtnAssignAll_Click(object sender, RoutedEventArgs e)
    {
        if (LstRoles.SelectedItem is not SysRole role) return;
        var users = _unassigned.ToList();
        foreach (var u in users) RecordChange(u, role.RoleId, true);
        RefreshUserLists(role.RoleId);
    }

    private void BtnUnassignAll_Click(object sender, RoutedEventArgs e)
    {
        if (LstRoles.SelectedItem is not SysRole role) return;
        var users = _assigned.ToList();
        foreach (var u in users) RecordChange(u, role.RoleId, false);
        RefreshUserLists(role.RoleId);
    }

    private void MoveSelected(ListBox src, bool assign)
    {
        if (LstRoles.SelectedItem is not SysRole role) return;
        var selected = src.SelectedItems.Cast<SysUser>().ToList();
        if (selected.Count == 0) return;
        foreach (var u in selected) RecordChange(u, role.RoleId, assign);
        RefreshUserLists(role.RoleId);
    }

    private void RecordChange(SysUser user, short roleId, bool assign)
    {
        var key = (user.UserId, roleId);
        if (assign)
        {
            _userRoleRemoves.Remove(key);
            _userRoleAdds.Add(key);
        }
        else
        {
            _userRoleAdds.Remove(key);
            _userRoleRemoves.Add(key);
        }
    }

    // ---------- Tab 2: 角色 → 模块 ----------

    private void LstRolesModule_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LstRolesModule.SelectedItem is not SysRole role) return;
        LoadMatrixForRole(role);
    }

    private void LoadMatrixForRole(SysRole role)
    {
        _currentMatrixRoleId = role.RoleId;
        TxtCurrentRole.Text = $"当前角色: {role.Name}";

        var existing = _db.SysRoleModules.AsNoTracking()
            .Where(rm => rm.RoleId == role.RoleId)
            .ToDictionary(rm => rm.ModuleId);

        _matrixAll = _allModules.Select(m =>
        {
            existing.TryGetValue(m.ModuleId, out var rm);
            return new RoleModuleRow
            {
                ModuleId = m.ModuleId,
                ModuleName = m.ModuleName,
                CanLook = rm?.CanLook ?? false,
                CanCreate = rm?.CanCreate ?? false,
                CanModify = rm?.CanModify ?? false,
                CanDelete = rm?.CanDelete ?? false,
                CanManage = rm?.CanManage ?? false
            };
        }).ToList();

        ApplyMatrixFilter();
    }

    private void ApplyMatrixFilter()
    {
        var keyword = TxtModuleSearch.Text?.Trim();
        IEnumerable<RoleModuleRow> q = _matrixAll;
        if (!string.IsNullOrEmpty(keyword))
            q = q.Where(r => (r.ModuleName ?? "").Contains(keyword, StringComparison.OrdinalIgnoreCase));
        _matrix = new ObservableCollection<RoleModuleRow>(q);
        gridControl.ItemsSource = _matrix;
        TxtMatrixCount.Text = $"共 {_matrix.Count} / {_matrixAll.Count} 个模块";
    }

    private void TxtModuleSearch_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e)
        => ApplyMatrixFilter();

    private void BtnSelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in _matrix) { r.CanLook = r.CanCreate = r.CanModify = r.CanDelete = r.CanManage = true; }
        gridControl.RefreshData();
    }

    private void BtnUnselectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in _matrix) { r.CanLook = r.CanCreate = r.CanModify = r.CanDelete = r.CanManage = false; }
        gridControl.RefreshData();
    }

    // ---------- 保存 / 刷新 ----------

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            // 1) 用户-角色 变更
            foreach (var rem in _userRoleRemoves)
            {
                var ur = _db.SysUserRoles.FirstOrDefault(x => x.UserId == rem.UserId && x.RoleId == rem.RoleId);
                if (ur != null) _db.SysUserRoles.Remove(ur);
            }
            foreach (var add in _userRoleAdds)
            {
                var exists = _db.SysUserRoles.Any(x => x.UserId == add.UserId && x.RoleId == add.RoleId);
                if (!exists)
                {
                    _db.SysUserRoles.Add(new SysUserRole
                    {
                        UserId = add.UserId,
                        RoleId = add.RoleId,
                        CreateTime = DateTime.Now,
                        CreateUserId = Session.CurrentUser?.UserId
                    });
                }
            }

            // 2) 角色-模块 权限矩阵（仅保存当前选中角色的矩阵）
            if (_currentMatrixRoleId > 0 && _matrixAll.Count > 0)
            {
                var existing = _db.SysRoleModules
                    .Where(rm => rm.RoleId == _currentMatrixRoleId)
                    .ToDictionary(rm => rm.ModuleId);

                foreach (var row in _matrixAll)
                {
                    var anyTrue = row.CanLook || row.CanCreate || row.CanModify || row.CanDelete || row.CanManage;
                    if (existing.TryGetValue(row.ModuleId, out var rm))
                    {
                        if (!anyTrue)
                        {
                            _db.SysRoleModules.Remove(rm);
                        }
                        else
                        {
                            rm.CanLook = row.CanLook;
                            rm.CanCreate = row.CanCreate;
                            rm.CanModify = row.CanModify;
                            rm.CanDelete = row.CanDelete;
                            rm.CanManage = row.CanManage;
                        }
                    }
                    else if (anyTrue)
                    {
                        _db.SysRoleModules.Add(new SysRoleModule
                        {
                            RoleId = _currentMatrixRoleId,
                            ModuleId = row.ModuleId,
                            CanLook = row.CanLook,
                            CanCreate = row.CanCreate,
                            CanModify = row.CanModify,
                            CanDelete = row.CanDelete,
                            CanManage = row.CanManage,
                            CreateTime = DateTime.Now,
                            CreateUserId = Session.CurrentUser?.UserId
                        });
                    }
                }
            }

            _db.SaveChanges();
            _userRoleAdds.Clear();
            _userRoleRemoves.Clear();
            MessageBox.Show("权限保存成功", "提示");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"保存失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        _userRoleAdds.Clear();
        _userRoleRemoves.Clear();
        LoadRoles();
        LoadUsers();
        LoadModules();
        if (LstRoles.SelectedItem is SysRole r1) RefreshUserLists(r1.RoleId);
        if (LstRolesModule.SelectedItem is SysRole r2) LoadMatrixForRole(r2);
    }

    private void ExportButton_Click(object sender, RoutedEventArgs e)
    {
        string? path = null;
        var exported = GridExportHelper.ExportWithFieldSelection(
            (TableView)gridControl.View,
            "选择导出字段",
            () =>
            {
                var dlg = new SaveFileDialog
                {
                    Filter = "Excel 文件 (*.xlsx)|*.xlsx",
                    FileName = $"角色权限_{DateTime.Now:yyyyMMddHHmmss}.xlsx"
                };
                if (dlg.ShowDialog() != true) return null;
                path = dlg.FileName;
                return path;
            });
        if (!exported) return;

        MessageBox.Show($"已导出到\n{path}", "导出成功");
    }

    public sealed class RoleModuleRow
    {
        public string ModuleId { get; set; }
        public string ModuleName { get; set; }
        public bool CanLook { get; set; }
        public bool CanCreate { get; set; }
        public bool CanModify { get; set; }
        public bool CanDelete { get; set; }
        public bool CanManage { get; set; }
    }
}
