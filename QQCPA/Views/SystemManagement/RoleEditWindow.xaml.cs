using DevExpress.Xpf.Core;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.SystemManagement;

public partial class RoleEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly SysRole? _editRole;

    public RoleEditWindow(SysRole? role = null)
    {
        InitializeComponent();
        _editRole = role;

        var categories = new[] { "系统", "业务", "财务", "人事", "管理" };
        CmbCategory.ItemsSource = categories;

        if (role != null)
        {
            TxtName.Text = role.Name;
            CmbCategory.EditValue = role.Category;
            TxtDescription.Text = role.Description;
            SpnSort.Value = role.Sort ?? 0;
        }

        LoadModules(role);
    }

    private void LoadModules(SysRole? role)
    {
        // 按模块编号顺序加载，父模块在子模块之前；树形视图按 ParentModuleId 自引用展开。
        var modules = _db.SysModules.AsNoTracking().OrderBy(m => m.ModuleId).ToList();
        var existingPerms = role != null
            ? _db.SysRoleModules.Where(rm => rm.RoleId == role.RoleId).ToList()
            : new List<SysRoleModule>();

        var displayList = modules.Select(m =>
        {
            var existing = existingPerms.FirstOrDefault(rm => rm.ModuleId == m.ModuleId);
            return new ModulePermissionItem
            {
                ModuleId = m.ModuleId,
                ModuleName = m.ModuleName,
                ParentModuleId = string.IsNullOrWhiteSpace(m.ParentModuleId) ? null : m.ParentModuleId,
                CanLook = existing?.CanLook ?? false,
                CanCreate = existing?.CanCreate ?? false,
                CanModify = existing?.CanModify ?? false,
                CanDelete = existing?.CanDelete ?? false,
                CanManage = existing?.CanManage ?? false
            };
        }).ToList();

        gridModules.ItemsSource = displayList;
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        var name = (TxtName.Text ?? string.Empty).Trim();
        if (name.Length == 0) { MessageBox.Show("请填写角色名称", "提示"); return; }

        // 角色名称唯一性校验（与老系统 HasSameNameItem 一致）
        var dup = _db.SysRoles.AsNoTracking()
            .Any(r => r.Name == name && (_editRole == null || r.RoleId != _editRole.RoleId));
        if (dup)
        {
            MessageBox.Show($"角色名称【{name}】已存在，请更换", "名称重复", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        int roleId;
        if (_editRole != null)
        {
            var role = _db.SysRoles.Find(_editRole.RoleId);
            if (role == null) return;
            role.Name = name;
            role.Category = CmbCategory.EditValue?.ToString();
            role.Description = TxtDescription.Text;
            role.Sort = (short?)SpnSort.Value;
            roleId = role.RoleId;

            var oldPerms = _db.SysRoleModules.Where(rm => rm.RoleId == roleId).ToList();
            _db.SysRoleModules.RemoveRange(oldPerms);
        }
        else
        {
            var role = new SysRole
            {
                Name = name,
                Category = CmbCategory.EditValue?.ToString(),
                Description = TxtDescription.Text,
                Sort = (short?)SpnSort.Value,
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId
            };
            _db.SysRoles.Add(role);
            _db.SaveChanges();
            roleId = role.RoleId;
        }
        _db.SaveChanges();

        var items = gridModules.ItemsSource as IEnumerable<ModulePermissionItem>;
        if (items != null)
        {
            foreach (var item in items)
            {
                if (item.CanLook == true || item.CanCreate == true || item.CanModify == true ||
                    item.CanDelete == true || item.CanManage == true)
                {
                    _db.SysRoleModules.Add(new SysRoleModule
                    {
                        RoleId = (short)roleId,
                        ModuleId = item.ModuleId,
                        CanLook = item.CanLook,
                        CanCreate = item.CanCreate,
                        CanModify = item.CanModify,
                        CanDelete = item.CanDelete,
                        CanManage = item.CanManage,
                        CreateTime = DateTime.Now,
                        CreateUserId = Session.CurrentUser?.UserId
                    });
                }
            }
        }
        _db.SaveChanges();
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
}

public class ModulePermissionItem
{
    public string ModuleId { get; set; } = "";
    public string ModuleName { get; set; } = "";
    public string? ParentModuleId { get; set; }
    public bool? CanLook { get; set; }
    public bool? CanCreate { get; set; }
    public bool? CanModify { get; set; }
    public bool? CanDelete { get; set; }
    public bool? CanManage { get; set; }
}
