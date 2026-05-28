using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.PersonnelManagement;

public partial class PersonnelPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    private SysUser? _editUser;
    private PersEmployInfo? _employInfo;

    public PersonnelPage()
    {
        InitializeComponent();
        LoadDropdowns();
    }

    public PersonnelPage(int userId) : this()
    {
        LoadUserData(userId);
    }

    private void LoadDropdowns()
    {
        var sexList = new[] { new { Name = "男", Value = "男" }, new { Name = "女", Value = "女" } };
        CmbSex.ItemsSource = sexList;
        CmbSex.DisplayMember = "Name";
        CmbSex.ValueMember = "Value";

        var eduList = new[] { "高中", "大专", "本科", "硕士", "博士" };
        CmbEducation.ItemsSource = eduList;

        CmbPosition.ItemsSource = _db.SysPositions.OrderBy(p => p.Name).ToList();
        CmbPosition.DisplayMember = "Name";
        CmbPosition.ValueMember = "PositionId";

        CmbDepartment.ItemsSource = _db.SysOrganizations.OrderBy(o => o.Name).ToList();
        CmbDepartment.DisplayMember = "Name";
        CmbDepartment.ValueMember = "OrganizationId";

        var levelList = new[] { "初级", "中级", "高级", "合伙人" };
        CmbLevel.ItemsSource = levelList;
    }

    private void LoadUserData(int userId)
    {
        _editUser = _db.SysUsers.FirstOrDefault(u => u.UserId == userId);
        if (_editUser == null) return;

        TxtName.Text = _editUser.Name;
        CmbSex.EditValue = _editUser.Sex;
        if (_editUser.Birthday.HasValue) DtBirthday.DateTime = _editUser.Birthday.Value;
        TxtIdCard.Text = _editUser.FamilyRegister;
        CmbEducation.EditValue = _editUser.Education;
        TxtMajor.Text = _editUser.Profession;
        TxtSchool.Text = _editUser.GraduateSchool;
        TxtPhone.Text = _editUser.Phone;
        TxtEmail.Text = _editUser.Email;
        TxtAddress.Text = _editUser.Address;

        _employInfo = _db.PersEmployInfos.FirstOrDefault(e => e.UserId == userId);
        if (_employInfo != null)
        {
            if (_employInfo.HireTime.HasValue) DtHireTime.DateTime = _employInfo.HireTime.Value;
            if (_employInfo.StartTime.HasValue) DtEntryDate.DateTime = _employInfo.StartTime.Value;
            else if (_employInfo.HireTime.HasValue) DtEntryDate.DateTime = _employInfo.HireTime.Value;
            DtRegularDate.EditValue = null;
            TxtDescription.Text = _employInfo.Description;
            CmbDepartment.EditValue = _employInfo.DepartmentId;
        }

        TxtQualification.Text = _editUser.Qualification;
        TxtProfession.Text = _editUser.Professional;
        CmbLevel.EditValue = _editUser.Level;
        TxtCertNo.Text = _editUser.Profession;

        LoadPositionChanges();
    }

    private void LoadPositionChanges()
    {
        if (_editUser == null) return;
        gridChanges.ItemsSource = _db.PersPositionChanges
            .Where(c => c.UserId == _editUser.UserId)
            .OrderByDescending(c => c.CreateTime)
            .ToList();
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (_editUser != null)
        {
            var user = _db.SysUsers.Find(_editUser.UserId);
            if (user != null)
            {
                user.Name = TxtName.Text;
                user.Sex = CmbSex.EditValue?.ToString() ?? "";
                user.Birthday = DtBirthday.DateTime;
                user.FamilyRegister = TxtIdCard.Text;
                user.Education = CmbEducation.EditValue?.ToString();
                user.Profession = TxtMajor.Text;
                user.GraduateSchool = TxtSchool.Text;
                user.Phone = TxtPhone.Text;
                user.Email = TxtEmail.Text;
                user.Address = TxtAddress.Text;
                _db.SaveChanges();
            }

            if (_employInfo != null)
            {
                var emp = _db.PersEmployInfos.Find(_employInfo.EmployId);
                if (emp != null)
                {
                    emp.HireTime = DtHireTime.DateTime;
                    emp.StartTime = DtEntryDate.DateTime;
                    emp.Description = TxtDescription.Text;
                    emp.DepartmentId = CmbDepartment.EditValue?.ToString();
                    _db.SaveChanges();
                }
            }
            else
            {
                _db.PersEmployInfos.Add(new PersEmployInfo
                {
                    UserId = _editUser.UserId,
                    HireTime = DtHireTime.DateTime,
                    StartTime = DtEntryDate.DateTime,
                    Description = TxtDescription.Text,
                    DepartmentId = CmbDepartment.EditValue?.ToString(),
                    CreateTime = DateTime.Now,
                    CreateUserId = Session.CurrentUser?.UserId
                });
                _db.SaveChanges();
                _employInfo = _db.PersEmployInfos.FirstOrDefault(e => e.UserId == _editUser.UserId);
            }
        }
        MessageBox.Show("基本信息保存成功", "提示", MessageBoxButton.OK);
    }

    private void BtnSaveCpa_Click(object sender, RoutedEventArgs e)
    {
        if (_editUser != null)
        {
            var user = _db.SysUsers.Find(_editUser.UserId);
            if (user != null)
            {
                user.Qualification = TxtQualification.Text;
                user.Professional = TxtProfession.Text;
                user.Level = CmbLevel.EditValue?.ToString();
                _db.SaveChanges();
            }
        }
        MessageBox.Show("从业信息保存成功", "提示", MessageBoxButton.OK);
    }

    private void BtnAddChange_Click(object sender, RoutedEventArgs e)
    {
        if (_editUser == null) return;

        var newChange = new PersPositionChange
        {
            UserId = _editUser.UserId,
            Description = "新职位变动",
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser?.UserId
        };
        _db.PersPositionChanges.Add(newChange);
        _db.SaveChanges();
        LoadPositionChanges();
    }

    private void BtnRefreshChanges_Click(object sender, RoutedEventArgs e) => LoadPositionChanges();
}
