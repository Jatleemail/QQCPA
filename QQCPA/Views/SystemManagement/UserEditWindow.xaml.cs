using DevExpress.Xpf.Core;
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
        int userId;
        if (_editUser != null)
        {
            var user = _db.SysUsers.Find(_editUser.UserId);
            if (user == null) return;
            userId = user.UserId;

            user.LoginName = TxtLoginName.Text;
            user.Name = TxtName.Text;
            user.Email = TxtEmail.Text;
            user.Phone = TxtPhone.Text;
            user.Status = (short)(ChkActive.IsChecked == true ? 1 : 0);
            user.Position = CmbPosition.EditValue?.ToString();
            user.OrganizationId = CmbOrganization.EditValue?.ToString();
            user.Sex = CmbSex.EditValue?.ToString() ?? "男";

            if (!string.IsNullOrEmpty(TxtPassword.Text))
                user.EncryptPassword = MD5Helper.ComputeHash(TxtPassword.Text);

            _db.SaveChanges();

            var existingRoles = _db.SysUserRoles.Where(ur => ur.UserId == userId).ToList();
            _db.SysUserRoles.RemoveRange(existingRoles);
        }
        else
        {
            var user = new SysUser
            {
                LoginName = TxtLoginName.Text,
                Name = TxtName.Text,
                Email = TxtEmail.Text,
                Phone = TxtPhone.Text,
                Status = (short)(ChkActive.IsChecked == true ? 1 : 0),
                Position = CmbPosition.EditValue?.ToString(),
                OrganizationId = CmbOrganization.EditValue?.ToString(),
                Sex = CmbSex.EditValue?.ToString() ?? "男",
                EncryptPassword = MD5Helper.ComputeHash(TxtPassword.Text ?? "123456"),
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
