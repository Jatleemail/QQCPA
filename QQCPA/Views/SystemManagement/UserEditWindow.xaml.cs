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

public partial class UserEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly SysUser? _editUser;

    public bool IsSaved { get; private set; }

    public UserEditWindow(SysUser? user = null)
    {
        InitializeComponent();
        _editUser = user;

        LoadDropdowns();

        if (user != null)
        {
            TxtLoginName.Text = user.LoginName;
            TxtName.Text = user.Name;
            TxtEmail.Text = user.Email;
            TxtPhone.Text = user.Phone;
            ChkActive.IsChecked = user.Status == 1;
            CmbPosition.EditValue = user.Position;
            CmbOrganization.EditValue = user.OrganizationId;
            CmbInstitution.EditValue = null;
            CmbSex.EditValue = user.Sex;

            var userRoleIds = _db.SysUserRoles
                .Where(ur => ur.UserId == user.UserId)
                .Select(ur => ur.RoleId)
                .ToList();
            CmbRoles.EditValue = string.Join(",", userRoleIds);
        }
    }

    private void LoadDropdowns()
    {
        CmbPosition.ItemsSource = _db.SysPositions.OrderBy(p => p.Name).ToList();
        CmbPosition.DisplayMember = "Name";
        CmbPosition.ValueMember = "PositionId";

        CmbOrganization.ItemsSource = _db.SysOrganizations.OrderBy(o => o.Name).ToList();
        CmbOrganization.DisplayMember = "Name";
        CmbOrganization.ValueMember = "OrganizationId";

        CmbInstitution.ItemsSource = _db.SysInstitutions.OrderBy(i => i.Name).ToList();
        CmbInstitution.DisplayMember = "Name";
        CmbInstitution.ValueMember = "InstitutionId";

        var sexList = new[] { new { Name = "男", Value = "男" }, new { Name = "女", Value = "女" } };
        CmbSex.ItemsSource = sexList;
        CmbSex.DisplayMember = "Name";
        CmbSex.ValueMember = "Value";

        CmbRoles.ItemsSource = _db.SysRoles.OrderBy(r => r.Name).ToList();
        CmbRoles.DisplayMember = "Name";
        CmbRoles.ValueMember = "RoleId";
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        // --- 校验 ---
        var loginName = (TxtLoginName.Text ?? string.Empty).Trim();
        var name = (TxtName.Text ?? string.Empty).Trim();
        if (loginName.Length == 0) { MessageBox.Show("请填写登录名", "提示"); return; }
        if (name.Length == 0) { MessageBox.Show("请填写姓名", "提示"); return; }

        // 登录名唯一性
        var dupLogin = _db.SysUsers.AsNoTracking()
            .Any(u => u.LoginName == loginName && (_editUser == null || u.UserId != _editUser.UserId));
        if (dupLogin) { MessageBox.Show($"登录名【{loginName}】已存在，请更换", "登录名重复", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

        // 姓名唯一性（与老系统 HasSameNamesItem 一致）
        var dupName = _db.SysUsers.AsNoTracking()
            .Any(u => u.Name == name && (_editUser == null || u.UserId != _editUser.UserId));
        if (dupName) { MessageBox.Show($"用户姓名【{name}】已存在，请更换", "姓名重复", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

        // 密码一致性
        var pwd = TxtPassword.Text ?? string.Empty;
        var pwdConfirm = TxtPasswordConfirm.Text ?? string.Empty;
        if (_editUser == null || !string.IsNullOrEmpty(pwd))
        {
            if (pwd != pwdConfirm)
            {
                MessageBox.Show("两次输入的密码不一致", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }

        int userId;
        if (_editUser != null)
        {
            var user = _db.SysUsers.Find(_editUser.UserId);
            if (user == null) return;
            userId = user.UserId;

            user.LoginName = loginName;
            user.Name = name;
            user.Email = TxtEmail.Text;
            user.Phone = TxtPhone.Text;
            user.Status = (short)(ChkActive.IsChecked == true ? 1 : 0);
            user.Position = CmbPosition.EditValue?.ToString();
            user.OrganizationId = CmbOrganization.EditValue?.ToString();
            user.Sex = CmbSex.EditValue?.ToString() ?? "男";

            if (!string.IsNullOrEmpty(pwd))
                user.EncryptPassword = MD5Helper.ComputeHash(pwd);

            _db.SaveChanges();

            var existingRoles = _db.SysUserRoles.Where(ur => ur.UserId == userId).ToList();
            _db.SysUserRoles.RemoveRange(existingRoles);
        }
        else
        {
            var user = new SysUser
            {
                LoginName = loginName,
                Name = name,
                Email = TxtEmail.Text,
                Phone = TxtPhone.Text,
                Status = (short)(ChkActive.IsChecked == true ? 1 : 0),
                Position = CmbPosition.EditValue?.ToString(),
                OrganizationId = CmbOrganization.EditValue?.ToString(),
                Sex = CmbSex.EditValue?.ToString() ?? "男",
                EncryptPassword = MD5Helper.ComputeHash(string.IsNullOrEmpty(pwd) ? "123456" : pwd),
                CreateTime = DateTime.Now,
                UserGuid = Guid.NewGuid().ToString()
            };
            _db.SysUsers.Add(user);
            _db.SaveChanges();
            userId = user.UserId;
        }

        SaveRoles(userId);

        IsSaved = true;
        Close();
    }

    private void SaveRoles(int userId)
    {
        var rolesText = CmbRoles.EditValue?.ToString();
        if (string.IsNullOrWhiteSpace(rolesText)) return;

        var roleIds = rolesText.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => short.TryParse(s.Trim(), out var id) ? id : (short)0)
            .Where(id => id > 0)
            .Distinct()
            .ToList();

        foreach (var roleId in roleIds)
        {
            _db.SysUserRoles.Add(new SysUserRole
            {
                UserId = userId,
                RoleId = roleId,
                CreateTime = DateTime.Now
            });
        }
        _db.SaveChanges();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
}
